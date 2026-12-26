namespace Mpeg4Lib.Boxes.SampleGroupDescription;

/// <summary>
/// ISO/IEC 14496-12 § 10.4
/// </summary>
internal class RandomAccessPointEntry : SampleGroupDescriptionEntry
{
	public override long RenderSize => sizeof(sbyte);
	public bool NumLeadingSamplesKnown { get; set; }
	public sbyte NumLeadingSamples { get; set; }
	public RandomAccessPointEntry(Stream file) : base("rap ")
	{
		int value = file.ReadByte();
		NumLeadingSamplesKnown = (value & 0x80) != 0;
		NumLeadingSamples = (sbyte)(value & 0x7F);
	}

	public override void Save(Stream file)
	{
		byte value = (byte)(NumLeadingSamples & 0x7F);
		if (NumLeadingSamplesKnown)
		{
			value |= 0x80;
		}
		file.WriteByte(value);
	}
}