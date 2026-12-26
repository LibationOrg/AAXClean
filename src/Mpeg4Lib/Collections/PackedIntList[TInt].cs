using System.Collections;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Mpeg4Lib.Collections;

public class PackedIntList<TInt> : IList<TInt> where TInt : IBinaryInteger<TInt>, IUnsignedNumber<TInt>, IBitwiseOperators<TInt, TInt, TInt>
{
	public int IntSize => _intSizeInBits;
	public int Count => _numInts;
	public bool IsReadOnly => false;

	private int _numInts;
	private int _intSizeInBits;
	private int _singleBufferSize;
	private byte[]?[] _buffers;
	private int _lastAllocatedBufferIndex;

	public TInt this[int index]
	{
		get
		{
			if (index < 0 || index >= _numInts)
				throw new ArgumentOutOfRangeException(nameof(index));
			GetBufferIndecies(index, out int bufferIndex, out int bufferOffset, out int bitIndex);
			return GetValue(ref bufferIndex, ref bufferOffset, ref bitIndex);
		}
		set
		{
			if (index < 0 || index >= _numInts)
				throw new ArgumentOutOfRangeException(nameof(index));
			ExpandIntegerSizeIfNeeded(value);
			GetBufferIndecies(index, out int bufferIndex, out int bufferOffset, out int bitIndex);
			SetValue(value, ref bufferIndex, ref bufferOffset, ref bitIndex);
		}
	}

	private int GetByteCount(int numItems) => ((numItems * _intSizeInBits) + 7) / 8;

	public PackedIntList() : this(1, 1024) { }
	public PackedIntList(int intSizeInBits, int capacity)
	{
		_intSizeInBits = intSizeInBits;
		_singleBufferSize = GetByteCount(capacity);
		_buffers = new byte[1][];
		_buffers[0] = new byte[_singleBufferSize];
	}

	private PackedIntList(int intSizeInBits, int singleBufferSize, byte[]?[] buffers, int lastAllocatedBufferIndex, int numInts)
	{
		_intSizeInBits = intSizeInBits;
		_singleBufferSize = singleBufferSize;
		_buffers = buffers;
		_lastAllocatedBufferIndex = lastAllocatedBufferIndex;
		_numInts = numInts;
	}

	public PackedIntList<TOther> Cast<TOther>()
		where TOther : IBinaryInteger<TOther>, IUnsignedNumber<TOther>, IBitwiseOperators<TOther, TOther, TOther>
	{
		int otherSize = int.CreateTruncating(TOther.PopCount(TOther.AllBitsSet));
		if (otherSize < _intSizeInBits)
			throw new InvalidOperationException($"Cannot cast PackedIntList<{typeof(TInt).Name}> to PackedIntList<{typeof(TOther).Name}> because the source type is larger than the target type.");

		return new PackedIntList<TOther>(_intSizeInBits, _singleBufferSize, _buffers, _lastAllocatedBufferIndex, _numInts);
	}

	private void Grow(int bufferSize)
	{
		int lastBufferIndexNeeded = (bufferSize - 1) / _singleBufferSize;
		if (lastBufferIndexNeeded > _lastAllocatedBufferIndex)
		{
			if (lastBufferIndexNeeded >= _buffers.Length)
				Array.Resize(ref _buffers, Math.Max(_buffers.Length * 2, lastBufferIndexNeeded + 1));

			while (_lastAllocatedBufferIndex < lastBufferIndexNeeded)
				_buffers[++_lastAllocatedBufferIndex] = new byte[_singleBufferSize];
		}
	}

	public void AddRange(params Span<TInt> values)
	{
		if (values.Length == 0)
			return;
		int nddedCapacity = GetByteCount(_numInts + values.Length);
		Grow(nddedCapacity);
		GetBufferIndecies(_numInts, out int bufferIndex, out int bufferOffset, out int bitIndex);
		for (int i = 0; i < values.Length; i++, _numInts++)
		{
			if (ExpandIntegerSizeIfNeeded(values[i]))
			{
				nddedCapacity = GetByteCount(_numInts + values.Length);
				Grow(nddedCapacity);
				GetBufferIndecies(_numInts, out bufferIndex, out bufferOffset, out bitIndex);
			}
			SetValue(values[i], ref bufferIndex, ref bufferOffset, ref bitIndex);
		}
	}

	public void AddRange(ICollection<TInt> values)
	{
		if (values.Count == 0)
			return;
		int nddedCapacity = GetByteCount(_numInts + values.Count);
		Grow(nddedCapacity);
		GetBufferIndecies(_numInts, out int bufferIndex, out int bufferOffset, out int bitIndex);

		foreach (TInt value in values)
		{
			if (ExpandIntegerSizeIfNeeded(value))
			{
				nddedCapacity = GetByteCount(_numInts + values.Count);
				Grow(nddedCapacity);
				GetBufferIndecies(_numInts, out bufferIndex, out bufferOffset, out bitIndex);
			}
			SetValue(value, ref bufferIndex, ref bufferOffset, ref bitIndex);
			_numInts++;
		}
	}

	private bool ExpandIntegerSizeIfNeeded(TInt newValue)
	{
		int newIntSize = newValue.GetShortestBitLength();
		if (newIntSize <= _intSizeInBits)
			return false;

		long singleBufferItemCapacity = _singleBufferSize * 8L / _intSizeInBits;
		var newList = new PackedIntList<TInt>(newIntSize, int.CreateChecked(singleBufferItemCapacity));
		foreach (TInt v in Enumerate())
			newList.Add(v);
		_buffers = newList._buffers;
		_lastAllocatedBufferIndex = newList._lastAllocatedBufferIndex;
		_intSizeInBits = newList._intSizeInBits;
		_singleBufferSize = newList._singleBufferSize;
		return true;
	}

	public void Add(TInt item)
	{
		ExpandIntegerSizeIfNeeded(item);
		int nddedCapacity = GetByteCount(_numInts + 1);
		Grow(nddedCapacity);
		GetBufferIndecies(_numInts, out int bufferIndex, out int bufferOffset, out int bitIndex);
		SetValue(item, ref bufferIndex, ref bufferOffset, ref bitIndex);
		_numInts++;
	}

	public IEnumerable<TInt> Enumerate(int startIndex = 0)
	{
		GetBufferIndecies(startIndex, out int bufferIndex, out int bufferOffset, out int bitIndex);
		while (startIndex++ < _numInts)
		{
			yield return GetValue(ref bufferIndex, ref bufferOffset, ref bitIndex);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private void GetBufferIndecies(int index, out int bufferIndex, out int bufferOffset, out int bitIndex)
	{
		checked
		{
			int byteIndex = (int)Math.DivRem(index * (long)_intSizeInBits, 8, out long bitIndexL);
			bufferIndex = (int)Math.DivRem(byteIndex, _singleBufferSize, out long bufferOffsetL);
			bitIndex = (int)bitIndexL;
			bufferOffset = (int)bufferOffsetL;
		}
	}

	private void SetValue(TInt value, ref int bufferIndex, ref int bufferOffset, ref int bitIndex)
	{
		int numBits = _intSizeInBits;
		while (numBits > 0)
		{
			int bitsToWrite = Math.Min(numBits, 8 - bitIndex);
			int writeBytesMask = ((1 << bitsToWrite) - 1) << bitIndex;

			byte b = (byte)(_buffers[bufferIndex]![bufferOffset] & ~writeBytesMask);
			b |= (byte)(byte.CreateTruncating((value >> (numBits - bitsToWrite)) << bitIndex) & writeBytesMask);
			_buffers[bufferIndex]![bufferOffset] = b;

			numBits -= bitsToWrite;
			AdvanceBufferIndex(ref bufferIndex, ref bufferOffset, ref bitIndex, bitsToWrite);
		}
	}

	private TInt GetValue(ref int bufferIndex, ref int bufferOffset, ref int bitIndex)
	{
		TInt value = TInt.Zero;
		int numBits = _intSizeInBits;
		while (numBits > 0)
		{
			int bitsToRead = Math.Min(numBits, 8 - bitIndex);
			byte readBytesMask = (byte)((1 << bitsToRead) - 1);

			value <<= bitsToRead;
			value |= TInt.CreateTruncating((byte)((_buffers[bufferIndex]![bufferOffset] >> bitIndex) & readBytesMask));

			numBits -= bitsToRead;
			AdvanceBufferIndex(ref bufferIndex, ref bufferOffset, ref bitIndex, bitsToRead);
		}
		return value;
	}

	private void AdvanceBufferIndex(ref int bufferIndex, ref int bufferOffset, ref int bitIndex, int numBits)
	{
		bitIndex += numBits;
		if (bitIndex == 8)
		{
			bufferOffset++;
			bitIndex = 0;
			if (bufferOffset == _singleBufferSize)
			{
				bufferIndex++;
				bufferOffset = 0;
			}
		}
	}

	public IEnumerator<TInt> GetEnumerator() => Enumerate().GetEnumerator();
	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

	public void Clear()
	{
		while (_lastAllocatedBufferIndex > 0)
			_buffers[_lastAllocatedBufferIndex--] = null;
		Array.Clear(_buffers[0]!);
		_numInts = 0;
	}

	public bool Contains(TInt item)
	{
		foreach (TInt v in Enumerate())
			if (v == item)
				return true;
		return false;
	}

	public void CopyTo(TInt[] array, int arrayIndex)
	{
		foreach (TInt v in Enumerate())
			array[arrayIndex++] = v;
	}

	public bool Remove(TInt item)
	{
		int index = IndexOf(item);
		if (index >= 0)
		{
			RemoveAt(index);
			return true;
		}
		return false;
	}

	public int IndexOf(TInt item)
	{
		int index = 0;
		foreach (TInt v in Enumerate())
		{
			if (v == item)
				return index;
			index++;
		}
		return -1;
	}

	public void Insert(int index, TInt item)
	{
		ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _numInts, nameof(index));

		int toMove = _numInts - index;
		if (toMove == 0)
		{
			Add(item);
		}
		else
		{
			GetBufferIndecies(index, out int start_bufferIndex, out int start_bufferOffset, out int start_bitIndex);
			GetBufferIndecies(index + 1, out int end_bufferIndex, out int end_bufferOffset, out int end_bitIndex);

			TInt value1 = GetValue(ref start_bufferIndex, ref start_bufferOffset, ref start_bitIndex);
			while (--toMove > 0)
			{
				TInt value2 = GetValue(ref start_bufferIndex, ref start_bufferOffset, ref start_bitIndex);
				SetValue(value1, ref end_bufferIndex, ref end_bufferOffset, ref end_bitIndex);
				value1 = value2;
			}

			Add(value1);
			GetBufferIndecies(index, out start_bufferIndex, out start_bufferOffset, out start_bitIndex);
			SetValue(item, ref start_bufferIndex, ref start_bufferOffset, ref start_bitIndex);
		}
	}

	public void RemoveAt(int index)
	{
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _numInts, nameof(index));

		int toMove = _numInts - index - 1;
		if (toMove > 0)
		{
			GetBufferIndecies(index, out int start_bufferIndex, out int start_bufferOffset, out int start_bitIndex);
			GetBufferIndecies(index + 1, out int end_bufferIndex, out int end_bufferOffset, out int end_bitIndex);

			while (toMove-- > 0)
			{
				TInt value = GetValue(ref end_bufferIndex, ref end_bufferOffset, ref end_bitIndex);
				SetValue(value, ref start_bufferIndex, ref start_bufferOffset, ref start_bitIndex);
			}
		}
		_numInts--;
	}
}