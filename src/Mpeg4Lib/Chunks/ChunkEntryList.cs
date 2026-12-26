using Mpeg4Lib.Boxes;
using Mpeg4Lib.Collections;
using System.Collections;

namespace Mpeg4Lib.Chunks;

/// <summary>
/// A readonly list of <see cref="ChunkEntry"/> from a <see cref="TrakBox"/>
/// </summary>
public class ChunkEntryList : IReadOnlyCollection<ChunkEntry>
{
	private readonly ChunkOffsetList ChunkOffsets;
	private readonly IStszBox Stsz;
	private readonly SttsBox Stts;
	private readonly StscBox Stsc;
	private readonly uint TrackId;
	private readonly OrderedEnumerableSet<uint>? SyncSampleNumbers;
	public int Count { get; }

	public ChunkEntryList(TrakBox track)
	{
		TrackId = track.Tkhd.TrackID;
		Stsz = track.Mdia.Minf.Stbl.Stsz ?? throw new ArgumentNullException(nameof(track));
		IChunkOffsets coBox = track.Mdia.Minf.Stbl.COBox;
		ArgumentOutOfRangeException.ThrowIfGreaterThan(coBox.EntryCount, (uint)int.MaxValue, "COBox.EntryCount");
		ChunkOffsets = coBox.ChunkOffsets;
		Count = (int)coBox.EntryCount;
		Stts = track.Mdia.Minf.Stbl.Stts;
		Stsc = track.Mdia.Minf.Stbl.Stsc;
		//A present stss identifies the track's sync samples; absent means every sample is sync
		//(ISO/IEC 14496-12), which callers see as SyncFlags = null (no explicit information).
		if (track.Mdia.Minf.Stbl.Stss is StssBox stss)
			SyncSampleNumbers = new OrderedEnumerableSet<uint>(stss.SampleNumbers);
	}

	public IEnumerator<ChunkEntry> GetEnumerator()
		=> EnumerateChunks().GetEnumerator();

	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

	private IEnumerable<ChunkEntry> EnumerateChunks()
	{
		long startSample = 0;
		foreach (ChunkFrames chunkFrames in Stsc.EnumerateChunkFrameTable((uint)Count))
		{
			long chunkOffset = ChunkOffsets[(int)chunkFrames.ChunkIndex];

			(int[] frameSizes, int totalChunkSize) = Stsz.GetFrameSizes(chunkFrames.FirstFrameIndex, chunkFrames.NumberOfFrames);

			uint[] frameDurations = Stts.EnumerateFrameDeltas(chunkFrames.FirstFrameIndex).Take(frameSizes.Length).ToArray();

			bool[]? syncFlags = null;
			if (SyncSampleNumbers is not null)
			{
				syncFlags = new bool[frameSizes.Length];
				for (int i = 0; i < syncFlags.Length; i++)
					syncFlags[i] = SyncSampleNumbers.Contains((uint)(chunkFrames.FirstFrameIndex + i + 1));
			}

			var entry = new ChunkEntry
			{
				TrackId = TrackId,
				FrameSizes = frameSizes,
				ChunkIndex = chunkFrames.ChunkIndex,
				ChunkSize = totalChunkSize,
				ChunkOffset = chunkOffset,
				FirstSample = startSample,
				FrameDurations = frameDurations,
				SyncFlags = syncFlags
			};

			startSample += entry.FrameDurations.Sum(d => d);
			yield return entry;
		}
	}
}
