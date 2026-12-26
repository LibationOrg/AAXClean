using Mpeg4Lib.Util;

namespace Mpeg4Lib.Boxes;

/// <summary>
/// Sample to Group Box ISO/IEC 14496-12 § 8.9.2
/// </summary>
internal class SbgpBox : FullBox
{
	public override long RenderSize => base.RenderSize + (2 * sizeof(uint)) + (Version >= 1 ? sizeof(uint) : 0) + (Entries.Count * sizeof(uint) * 2);
	public uint GroupingType { get; }
	public uint GroupingTypeParameter { get; }
	public List<SbgpEntry> Entries { get; }

	public SbgpBox(Stream file, BoxHeader header, IBox? parent) : base(file, header, parent)
	{
		GroupingType = file.ReadUInt32BE();
		if (Version == 1)
		{
			GroupingTypeParameter = file.ReadUInt32BE();
		}
		else if (Version >= 2)
		{
			throw new NotSupportedException($"Version {Version} is not supported for {nameof(SbgpBox)}.");
		}
		uint entryCount = file.ReadUInt32BE();
		Entries = [with((int)entryCount)];
		for (int i = 0; i < entryCount; i++)
		{
			uint sampleCount = file.ReadUInt32BE();
			uint groupDescriptionIndex = file.ReadUInt32BE();
			Entries.Add(new SbgpEntry(sampleCount, groupDescriptionIndex));
		}
	}
	protected override void Render(Stream file)
	{
		base.Render(file);
		file.WriteUInt32BE(GroupingType);
		if (Version == 1)
		{
			file.WriteUInt32BE(GroupingTypeParameter);
		}
		file.WriteInt32BE(Entries.Count);
		foreach (SbgpEntry entry in Entries)
		{
			file.WriteUInt32BE(entry.SampleCount);
			file.WriteUInt32BE(entry.GroupDescriptionIndex);
		}
	}

	public record struct SbgpEntry(uint SampleCount, uint GroupDescriptionIndex);
}
