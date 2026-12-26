using System.Collections;

namespace Mpeg4Lib.Collections;

/// <summary>
/// A collection of unsigned integers in increasing order, delta encoded.
/// </summary>
public class DeltaIntCollection : ICollection<uint>
{
	//Store only the differences between consecutive sample numbers, which are usually small (1 bit in the case of AAC-LC audio).
	private ICollection<uint> Deltas { get; }
	public int Count => hasAny ? 1 + Deltas.Count : 0;
	public bool IsReadOnly => false;

	private bool hasAny;
	private uint startNumber;
	private uint lastAdded;
	public void Add(uint number)
	{
		if (hasAny)
		{
			Deltas.Add(number - lastAdded);
		}
		else
		{
			startNumber = number;
			hasAny = true;
		}
		lastAdded = number;
	}
	public DeltaIntCollection(ICollection<uint> deltas)
	{
		Deltas = deltas;
	}
	public DeltaIntCollection(ICollection<uint> deltas, uint first, uint last) : this(deltas)
	{
		startNumber = first;
		hasAny = true;
		lastAdded = last;
	}

	public void Clear()
	{
		Deltas.Clear();
		lastAdded = 0;
	}

	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	public IEnumerator<uint> GetEnumerator() => EnumerateSamples().GetEnumerator();

	private IEnumerable<uint> EnumerateSamples()
	{
		if (!hasAny)
			yield break;
		uint startNumber = this.startNumber;
		yield return startNumber;
		foreach (uint delta in Deltas)
		{
			startNumber += delta;
			yield return startNumber;
		}
	}

	public void CopyTo(uint[] array, int arrayIndex)
	{
		ArgumentNullException.ThrowIfNull(array, nameof(array));
		if (arrayIndex < 0 || arrayIndex >= array.Length)
			throw new ArgumentOutOfRangeException(nameof(arrayIndex));
		if (array.Length - arrayIndex < Count)
			throw new ArgumentException("Not enough space in destination array", nameof(array));
		foreach (uint sampleNumber in EnumerateSamples())
			array[arrayIndex++] = sampleNumber;
	}

	public bool Remove(uint item) => throw new NotSupportedException();
	public bool Contains(uint item) => throw new NotSupportedException();
}
