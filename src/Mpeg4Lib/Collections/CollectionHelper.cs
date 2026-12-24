using Mpeg4Lib.Util;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Mpeg4Lib.Collections;

internal static class CollectionHelper
{
	/// <summary>  128 KB buffer for reading sample sizes in batches </summary>
	const int ReadBufferBytes = 128 * 1024;

	public static PackedIntList<uint> ToPackedList(this Span<uint> list, int capacity = 0)
	{
		if (list.Length == 0)
			return capacity > 0 ? new PackedIntList<uint>(1, capacity) : new PackedIntList<uint>();
		uint max = list.Max();
		int numBits = sizeof(uint) * 8 - BitOperations.LeadingZeroCount(max);
		var packedList = new PackedIntList<uint>(numBits, capacity > 0 ? capacity : list.Length);
		packedList.AddRange(list);
		return packedList;
	}

	public static uint Max(this Span<uint> list)
	{
		uint max = 0;
		for (int i = 0; i < list.Length; i++)
		{
			if (list[i] > max)
				max = list[i];
		}
		return max;
	}

	public static PackedIntList<uint> ReadIntoIntList(this Stream file, int sampleCount)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(sampleCount, nameof(sampleCount));
		if (sampleCount == 0)
			return new PackedIntList<uint>();

		const int batchedReadSize = ReadBufferBytes / sizeof(uint); 
#if DEBUG
		var sw = System.Diagnostics.Stopwatch.StartNew();
		int samplesAdded = 0;
#endif
		uint[] uintBuffer = new uint[batchedReadSize];
		PackedIntList<uint>? intList = null;
		while (sampleCount > 0)
		{
			int readCount = Math.Min(sampleCount, batchedReadSize);
			Span<uint> uintsRead = uintBuffer.AsSpan(0, readCount);

			file.ReadExactly(MemoryMarshal.AsBytes(uintsRead));
			if (BitConverter.IsLittleEndian)
			{
				BinaryPrimitives.ReverseEndianness(uintsRead, uintsRead);
			}
			if (intList is null)
			{
				//Create the PackedIntList after first block has been read so we can get a reasonably good
				//estimate of the largest integer size required. If the first block is all small numbers, we
				//may have to resize later, but that's better than allocating a large list for small numbers.
				intList = uintsRead.ToPackedList(sampleCount);
			}
			else
			{
				intList.AddRange(uintsRead);
			}
			sampleCount -= readCount;
#if DEBUG
			sw.Stop();
			System.Diagnostics.Debug.Assert(intList.Count == samplesAdded + readCount, $"PackedIntList.Add() failed to correctly store all sample sizes. Expected {samplesAdded + readCount}, got {intList.Count}");
			for (int i = 0; i < readCount; i++)
			{
				System.Diagnostics.Debug.Assert(uintsRead[i] == intList[samplesAdded + i], $"PackedIntList.Add() failed to correctly store sample size at index {i}. Expected {uintsRead[i]}, got {intList[samplesAdded + i]}");
			}
			samplesAdded += readCount;
			sw.Start();
#endif
		}
#if DEBUG
		sw.Stop();
		System.Diagnostics.Debug.WriteLine($"PackedIntList.Add() took {sw.ElapsedMilliseconds} ms for {sampleCount} samples");
#endif
		return intList ?? throw new InvalidOperationException("Failed to read sample sizes into PackedIntList");
	}	

	public static DeltaIntCollection ReadIntoDeltaIntCollection(this Stream file, int sampleCount)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(sampleCount, nameof(sampleCount));
		if (sampleCount == 0)
			return new DeltaIntCollection(new PackedIntList<uint>());

		const int batchedReadSize = ReadBufferBytes / sizeof(uint);
#if DEBUG
		var sw = System.Diagnostics.Stopwatch.StartNew();
		int samplesAdded = 0;
#endif
		uint firstSample = file.ReadUInt32BE(), lastAdded = firstSample;
		int totalSamples = sampleCount--;

		uint[] uintBuffer = new uint[batchedReadSize];
		PackedIntList<uint>? intList = null;
		while (sampleCount > 0)
		{
			int readCount = Math.Min(sampleCount, batchedReadSize);
			Span<uint> uintsRead = uintBuffer.AsSpan(0, readCount);

			file.ReadExactly(MemoryMarshal.AsBytes(uintsRead));
			if (BitConverter.IsLittleEndian)
			{
				BinaryPrimitives.ReverseEndianness(uintsRead, uintsRead);
			}
			//Convert to deltas
			for (int i = 0; i < readCount; i++)
			{
				if (uintsRead[i] < lastAdded)
					throw new ArgumentException("Sample numbers must be in increasing order", nameof(file));
				uint diff = uintsRead[i] - lastAdded;
				lastAdded = uintsRead[i];
				uintsRead[i] = diff;
			}
			if (intList is null)
			{
				//Create the PackedIntList after first block has been read so we can get a reasonably good
				//estimate of the largest integer size required. If the first block is all small numbers, we
				//may have to resize later, but that's better than allocating a large list for small numbers.
				intList = uintsRead.ToPackedList(totalSamples);
			}
			else
			{
				intList.AddRange(uintsRead);
			}
			sampleCount -= readCount;
#if DEBUG
			sw.Stop(); 
			samplesAdded += readCount;
			System.Diagnostics.Debug.Assert(intList.Count == samplesAdded, $"PackedIntList.Add() failed to correctly store all sample sizes. Expected {samplesAdded + readCount}, got {intList.Count}");
			sw.Start();
#endif
		}
#if DEBUG
		sw.Stop();
		System.Diagnostics.Debug.WriteLine($"PackedIntList.Add() took {sw.ElapsedMilliseconds} ms for {sampleCount} samples");
#endif
		intList ??= new PackedIntList<uint>();
		return new DeltaIntCollection(intList, firstSample, lastAdded);
	}
}
