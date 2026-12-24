using Mpeg4Lib.Collections;

namespace Mpeg4Lib.Boxes;

public interface IChunkOffsets : IBox
{
	uint EntryCount { get; }
	ChunkOffsetList ChunkOffsets { get; }

	public static IChunkOffsets Create(StblBox stbl, ChunkOffsetList offsets)
	{
		if (offsets.Count == 0)
			return StcoBox.CreateBlank(stbl, offsets);
		offsets.Sort();
		long maxOffset = offsets[^1];
		return maxOffset > uint.MaxValue ? Co64Box.CreateBlank(stbl, offsets) : StcoBox.CreateBlank(stbl, offsets);
	}
}
