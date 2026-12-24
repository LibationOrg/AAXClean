using Mpeg4Lib.Util;
using System.Buffers.Binary;
using System.Numerics;
using System.Collections;
using System.Runtime.InteropServices;

namespace Mpeg4Lib.Boxes;

/*
 * When reading stsz from a stream, begin by assuming all sample sizes are <= ushort.MaxValue
 * to save on memory. If a sample size > ushort.MaxValue is encountered, convert to a List<int>.
 */
public class StszBox : FullBox, IStszBox
{
	public override long RenderSize => base.RenderSize + 8 + Count * sizeof(int);
	public int SampleSize { get; }
	private readonly int origSampleCount;
	public int Count => sampleSizes_variable?.Count ?? origSampleCount;
	public long TotalSize => sampleSizes_variable?.Sum(s => (long)s) ?? (long)SampleSize * origSampleCount;
	public int this[int index] => sampleSizes_variable?[index] is uint v ? (int)v : SampleSize;
	public IEnumerator<int> GetEnumerator() => sampleSizes_variable?.Select(s => (int)s).GetEnumerator() ?? Enumerable.Repeat(SampleSize, origSampleCount).GetEnumerator();
	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	private readonly IList<uint>? sampleSizes_variable;

	public StszBox(Stream file, BoxHeader header, IBox? parent)
		: base(file, header, parent)
	{
		SampleSize = file.ReadInt32BE();
		var sampleCountU = file.ReadUInt32BE();

		//Technically we're losing half the capacity by using a List<T> with int.MaxValue capacity, but at
		//1024 sample per frame and 44100 Hz, this still allows for > 577 days of audio.
		if (sampleCountU > int.MaxValue)
			throw new NotSupportedException($"Mpeg4Lib does not support MPEG-4 files with more than {int.MaxValue} samples");
		
		origSampleCount = (int)sampleCountU;
		if (SampleSize > 0 || origSampleCount == 0)
			return;

		sampleSizes_variable = ReadIntoIntList(file, origSampleCount);
	}

	private static PackedIntList<uint> ReadIntoIntList(Stream file, int sampleCount)
	{
		const int batchedReadSize = 1024 * 1024 / sizeof(uint); // 1 MB
#if DEBUG
		var sw = System.Diagnostics.Stopwatch.StartNew();
		int samplesAdded = 0;
#endif
		uint[] hMem = new uint[batchedReadSize];

		PackedIntList<uint>? sampleSizes_variable = null;
		while (sampleCount > 0)
		{
			int readCount = Math.Min(sampleCount, batchedReadSize);
			Span<uint> intListSpan = hMem.AsSpan(0, readCount);

			file.ReadExactly(MemoryMarshal.AsBytes(intListSpan));
			if (BitConverter.IsLittleEndian)
			{
				BinaryPrimitives.ReverseEndianness(intListSpan, intListSpan);
			}
			if (sampleSizes_variable is null)
			{
				//Create the PackedIntList after first block has been read so we can get a reasonably good
				//estimate of the largest integer size required. If the first block is all small samples, we
				//may have to resize later, but that's better than allocating a large list for small samples.
				uint maxSize = MaxSizeInList(intListSpan);
				int numBits = sizeof(uint) * 8 - BitOperations.LeadingZeroCount(maxSize);
				sampleSizes_variable = new(numBits, sampleCount);
			}
			sampleSizes_variable.AddRange(intListSpan);
			sampleCount -= readCount;
#if DEBUG
			sw.Stop();
			System.Diagnostics.Debug.Assert(sampleSizes_variable.Count == samplesAdded + readCount, $"PackedIntList.Add() failed to correctly store all sample sizes. Expected {samplesAdded + readCount}, got {sampleSizes_variable.Count}");
			for (int i = 0; i < readCount; i++)
			{
				System.Diagnostics.Debug.Assert(intListSpan[i] == sampleSizes_variable[samplesAdded + i], $"PackedIntList.Add() failed to correctly store sample size at index {i}. Expected {intListSpan[i]}, got {sampleSizes_variable[samplesAdded + i]}");
			}
			samplesAdded += readCount;
			sw.Start();
#endif
		}
#if DEBUG
		sw.Stop();
		System.Diagnostics.Debug.WriteLine($"PackedIntList.Add() took {sw.ElapsedMilliseconds} ms for {sampleCount} samples");
#endif
		return sampleSizes_variable ?? throw new InvalidOperationException("Failed to read sample sizes into PackedIntList");
	}

	static uint MaxSizeInList(Span<uint> list)
	{
		uint max = 0;
		for (int i = 0; i < list.Length; i++)
		{
			if (list[i] > max)
				max = list[i];
		}
		return max;
	}

	private StszBox(byte[] versionFlags, BoxHeader header, IBox parent, IList<uint> sampleSizes)
		: base(versionFlags, header, parent)
	{
		sampleSizes_variable = sampleSizes;
	}

	public static StszBox Create(IBox parent, IList<uint> sampleSizes)
	{
		int size = 8 + 12 /* empty Box size*/;
		BoxHeader header = new BoxHeader((uint)size, "stsz");
		var stszBox = new StszBox([0, 0, 0, 0], header, parent, sampleSizes);
		parent.Children.Add(stszBox);
		return stszBox;
	}

	protected unsafe override void Render(Stream file)
	{
		base.Render(file);
		file.WriteInt32BE(SampleSize);
		file.WriteUInt32BE((uint)Count);

		if (sampleSizes_variable is not null)
		{
			foreach (var size in sampleSizes_variable)
			{
				file.WriteUInt32BE(size);
			}
		}
	}
}
