using Mpeg4Lib.Util;
using System.Buffers.Binary;
using System.Numerics;
using System.Collections;
using System.Runtime.InteropServices;
using Mpeg4Lib.Collections;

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

		sampleSizes_variable = file.ReadIntoIntList(origSampleCount);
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
