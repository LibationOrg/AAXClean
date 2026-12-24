namespace Mpeg4Lib.Collections;

/// <summary>
/// A set of <see cref="TItem"/> that is ordered and can be enumerated in ascending order. 
/// The <see cref="Contains(TItem)"/> method requires items to be checked in ascending order.
/// </summary>
public class OrderedEnumerableSet<TItem> where TItem : struct, IComparable<TItem>
{
	private IEnumerator<TItem> CollectionEnumerator { get; }
	private TItem CurrentItem { get; set; }
	private TItem NextItem { get; set; }
	private bool ReachedEnd { get; set; }
	private TItem? LastCheckedItem { get; set; }
	public OrderedEnumerableSet(IEnumerable<TItem> collection)
	{
		CollectionEnumerator = collection.GetEnumerator();
		if (!CollectionEnumerator.MoveNext())
		{
			throw new ArgumentException("Collection is empty.", nameof(collection));
		}
		Advance();
	}

	private bool Advance()
	{
		if (ReachedEnd) return false;
		CurrentItem = CollectionEnumerator.Current;
		ReachedEnd = !CollectionEnumerator.MoveNext();
		if (!ReachedEnd)
		{
			NextItem = CollectionEnumerator.Current;
		}
		return true;
	}

	public bool Contains(TItem item)
	{
		if (LastCheckedItem.HasValue && item.CompareTo(LastCheckedItem.Value) < 0)
			throw new InvalidOperationException($"Sample index {item} is less than the last checked sample index {LastCheckedItem}. Sample indices must be checked in ascending order.");
		
		LastCheckedItem = item;
		do
		{
			var currentCompare = item.CompareTo(CurrentItem);
			if (currentCompare == 0)
				return true;
			if (currentCompare < 0 || (currentCompare > 0 && item.CompareTo(NextItem) < 0))
				return false;
		} while (Advance());

		return false;
	}
}