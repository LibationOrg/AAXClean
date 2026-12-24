using Mpeg4Lib.Boxes;
using Mpeg4Lib.Collections;

namespace AAXClean.FrameFilters.Audio;

internal class TextTrackWriter : IDisposable
{
	public TrakBox TextTrack { get; }

	private PackedIntList<uint> TextSampleSizes { get; } = new(16, 50);
	private List<string> ChapterTitles { get; } = new();
	private ChunkOffsetList TextChunks { get; } = new();
	private SttsBox Stts { get; }
	private StblBox Stbl { get; }
	public TextTrackWriter(TrakBox textTrack, uint timescale)
	{
		ArgumentNullException.ThrowIfNull(textTrack, nameof(textTrack));
		TextTrack = textTrack;
		Stbl = TextTrack.Mdia.Minf.Stbl;
		Stts = Stbl.Stts;
		Stbl.Stsc.Samples.Add(new StscBox.StscChunkEntry(1, 1, 1));
		TextTrack.Mdia.Mdhd.Timescale = timescale;
	}

	public void WriteEntry(ChapterEntry entry, Stream output)
	{
		TextChunks.Add(output.Position);
		ChapterTitles.Add(entry.Title);
		Stts.Samples.Add(new SttsBox.SampleEntry(sampleCount: 1, entry.SamplesInFrame));
		TextSampleSizes.Add((uint)entry.FrameData.Length);
		output.Write(entry.FrameData.Span);
	}

	public void CompleteAdding()
	{
		WriteChapterMetadata();
		StszBox.Create(Stbl, TextSampleSizes);
		IChunkOffsets.Create(Stbl, TextChunks);
	}

	private void WriteChapterMetadata()
	{
		AppleListBox? chapterNames =
			TextTrack
			?.GetChild<UdtaBox>()
			?.GetChild<MetaBox>()
			?.GetChild<AppleListBox>();

		if (chapterNames is null) return;

		chapterNames.Children.Clear();
		foreach (var title in ChapterTitles)
		{
			chapterNames.AddTag("©nam", title);
			chapterNames.AddTag("©cmt", title);
		}
	}

	public void Dispose()
	{
		TextSampleSizes.Clear();
		ChapterTitles.Clear();
		TextChunks.Clear();
		TextTrack.Dispose();
	}
}
