namespace Mpeg4Lib.Collections;

public class BitWriter(int capacity = 1)
{
	private int byteIndex = 0;
	private int bitIndex = 0;
	public int Position => (byteIndex * 8) + bitIndex;
	private byte[] bytes = new byte[capacity];

	public byte[] ToByteArray() => bytes.ToArray();

	public void Write(uint value, int numBits)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(numBits, 0, nameof(numBits));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(numBits, sizeof(uint) * 8, nameof(numBits));

		while (numBits > 0)
		{
			if (bitIndex == 0)
				Array.Resize(ref bytes, byteIndex + 1);

			int bitsToWrite = Math.Min(numBits, 8 - bitIndex);
			value &= numBits == 32 ? uint.MaxValue : (1u << numBits) - 1;

			bytes[byteIndex] |= (byte)((value >> (numBits - bitsToWrite)) << (8 - bitIndex - bitsToWrite));

			numBits -= bitsToWrite;
			bitIndex += bitsToWrite;
			if (bitIndex == 8)
			{
				byteIndex++;
				bitIndex = 0;
			}
		}
	}
}
