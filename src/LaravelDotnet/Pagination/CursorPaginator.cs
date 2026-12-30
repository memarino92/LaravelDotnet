namespace LaravelDotnet.Pagination;

public sealed class CursorPaginator<T> : IReadOnlyList<T>
{
    private readonly Cursor? cursor;
    private readonly Func<T, IReadOnlyDictionary<string, object?>> parameters;
    private readonly bool hasMore;

    public CursorPaginator(IEnumerable<T> items, int perPage,
        Func<T, IReadOnlyDictionary<string, object?>> parameters, Cursor? cursor = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentOutOfRangeException.ThrowIfNegative(perPage);
        var fetched = items.ToArray();
        hasMore = fetched.Length > perPage;
        var page = fetched.Take(perPage).ToArray();
        if (cursor?.PointsToPreviousItems == true) Array.Reverse(page);
        Items = Array.AsReadOnly(page);
        PerPage = perPage;
        this.parameters = parameters;
        this.cursor = cursor;
    }

    public IReadOnlyList<T> Items { get; }
    public int PerPage { get; }
    public int Count => Items.Count;
    public T this[int index] => Items[index];
    public bool HasMorePages => cursor?.PointsToPreviousItems == true || hasMore;
    public bool OnFirstPage => cursor is null || (cursor.PointsToPreviousItems && !hasMore);
    public bool OnLastPage => !HasMorePages;
    public bool HasPages => !OnFirstPage || hasMore;
    public Cursor? PreviousCursor => Items.Count == 0 || cursor is null ||
        (cursor.PointsToPreviousItems && !hasMore) ? null : new(parameters(Items[0]), false);
    public Cursor? NextCursor => Items.Count == 0 ||
        ((cursor is null || cursor.PointsToNextItems) && !hasMore) ? null : new(parameters(Items[^1]), true);
    public IEnumerator<T> GetEnumerator() => Items.GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
