using System.Collections;

namespace Mpeg4Lib.Collections;

/// <summary>
/// A fixed-space queue which can optionally grow or shrink
/// </summary>
public class DropQueue<T>(int capacity = 4) : IReadOnlyList<T>
{
	private T[] _buffer = new T[capacity];
	public int Count { get; private set; }
	public T this[int index] => _buffer[(zeroIndex + index) % Count];
	private int zeroIndex = 0;

	/// <summary>
	/// Pushes a new item to the front of the queue, dropping the oldest item, leaving the <see cref="Count"/> unchanged.
	/// </summary>
	public T PushFront(T item)
	{
		//Drop the oldest sample
		var dropped = _buffer[zeroIndex];
		_buffer[zeroIndex] = item;
		zeroIndex = (zeroIndex + 1) % Count;
		return dropped;
	}
	/// <summary>
	/// Pushes a new item to the back of the queue, dropping the newest item, leaving the <see cref="Count"/> unchanged.
	/// </summary>
	public T PushBack(T item)
	{
		zeroIndex--;
		if (zeroIndex < 0)
			zeroIndex += Count;
		var dropped = _buffer[zeroIndex];
		_buffer[zeroIndex] = item;
		return dropped;
	}
	/// <summary>
	/// Drops the oldest item in the queue, decreasing the <see cref="Count"/> by 1.
	/// </summary>
	/// <returns>The item removed from the queue.</returns>
	public T Drop()
	{
		var item = _buffer[zeroIndex];
		Count--;
		if (zeroIndex == Count)
		{
			zeroIndex = 0;
		}
		else
		{
			Array.Copy(_buffer, zeroIndex + 1, _buffer, zeroIndex, Count - zeroIndex);
		}
		return item;
	}
	/// <summary>
	/// Adds a new item to the queue, increasing the <see cref="Count"/> by 1.
	/// </summary>
	public void Add(T item)
	{
		if (Count == _buffer.Length)
		{
			Array.Resize(ref _buffer, _buffer.Length * 2);
		}
		if (zeroIndex == 0)
		{
			_buffer[Count] = item;
		}
		else
		{
			Array.Copy(_buffer, zeroIndex, _buffer, zeroIndex + 1, Count - zeroIndex);
			_buffer[zeroIndex] = item;
			zeroIndex++;
		}
		Count++;
	}

	public IEnumerator<T> GetEnumerator()
	{
		for (int i = 0; i < Count; i++)
		{
			var index = (zeroIndex + i) % Count;
			yield return _buffer[index];
		}
	}

	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
