using Mpeg4Lib.Util;
using System;
using System.Buffers.Binary;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Mpeg4Lib.Boxes;

public class Stz2Box : FullBox, IStszBox
{
	public override long RenderSize => base.RenderSize + 8 + Count * FieldSize / 8 + (FieldSize == 4 && Count % 2 == 1 ? 1 : 0);
	public int Count => SampleSizes.Count;
	public IList<ushort> SampleSizes { get; protected init; }
	public long TotalSize => SampleSizes.Sum(s => (long)s);
	public int this[int index] => SampleSizes[index];
	public int FieldSize { get; }
	public IEnumerator<int> GetEnumerator() => SampleSizes.Select(s => (int)s).GetEnumerator();
	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

	public Stz2Box(Stream file, BoxHeader header, IBox? parent)
		: base(file, header, parent)
	{
		Span<byte> reserved = stackalloc byte[4];
		file.ReadExactly(reserved);
		FieldSize = reserved[3];
		var sampleCount = file.ReadUInt32BE();

		if (FieldSize is not (8 or 16))
			throw new InvalidDataException($"Stsz field size ({FieldSize}). Valid values are 8 or 16.");
		if (sampleCount > int.MaxValue)
			throw new NotSupportedException($"Mpeg4Lib does not support MPEG-4 files with more than {int.MaxValue} samples");

		var sampleSizes = new List<ushort>((int)sampleCount);
		CollectionsMarshal.SetCount(sampleSizes, (int)sampleCount);
		Span<ushort> shortSpan = CollectionsMarshal.AsSpan(sampleSizes);
		SampleSizes = sampleSizes;

		if (FieldSize is 16)
		{
			file.ReadExactly(MemoryMarshal.AsBytes(shortSpan));
			if (BitConverter.IsLittleEndian)
			{
				BinaryPrimitives.ReverseEndianness(shortSpan, shortSpan);
			}
		}
		else
		{
			Span<byte> bytes = file.ReadBlock((int)sampleCount);
			for (int i = 0; i < sampleCount; i++)
			{
				shortSpan[i] = bytes[i];
			}
		}
	}

	private Stz2Box(byte[] versionFlags, BoxHeader header, IBox parent, IList<ushort> sampleSizes, int fieldSize)
		: base(versionFlags, header, parent)
	{
		if (fieldSize != 16 && fieldSize != 8 && fieldSize != 4)
			throw new InvalidDataException($"Stsz field size ({fieldSize}). Valid values are 4, 8, or 16.");

		FieldSize = fieldSize;
		SampleSizes = sampleSizes;
	}

	public static Stz2Box Create(IBox parent, IList<ushort> sampleSizes)
	{
		int size = 8 + 12 /* empty Box size*/;
		BoxHeader header = new BoxHeader((uint)size, "stz2");

		var stszBox = new Stz2Box([0, 0, 0, 0], header, parent, sampleSizes, 16);

		parent.Children.Add(stszBox);
		return stszBox;
	}

	bool AllEightBit()
		=> TryGetShortSpan(out Span<ushort> shortSpan) ? shortSpan.AllLessThanOrEqual(byte.MaxValue)
		: SampleSizes.All(s => s <= byte.MaxValue);

	bool TryGetShortSpan(out Span<ushort> shortSpan)
	{
		if (SampleSizes is List<ushort> list)
		{
			shortSpan = CollectionsMarshal.AsSpan(list);
		}
		else if (SampleSizes is ushort[] array)
		{
			shortSpan = array;
		}
		else
		{
			shortSpan = default;
			return false;
		}
		return true;
	}

	protected override void Render(Stream file)
	{
		base.Render(file);
		Span<byte> fieldSize = stackalloc byte[4];
		fieldSize[3] = (byte)(AllEightBit() ? 8 : 16);
		file.Write(fieldSize);
		file.WriteInt32BE(SampleSizes.Count);

		if (fieldSize[3] is 16)
		{
			if (TryGetShortSpan(out Span<ushort> shortSpan))
			{
				if (BitConverter.IsLittleEndian)
				{
					BinaryPrimitives.ReverseEndianness(shortSpan, shortSpan);
				}
				file.Write(MemoryMarshal.AsBytes(shortSpan));
			}
			else
			{
				foreach (var size in SampleSizes)
				{
					file.WriteUInt16BE(size);
				}
			}
		}
		else
		{
			foreach (var size in SampleSizes)
			{
				file.WriteByte((byte)size);
			}
		}
	}
}
