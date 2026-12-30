namespace LaravelDotnet.Pagination;

public sealed class LengthAwarePaginator<T>
{
    public LengthAwarePaginator(IEnumerable<T> items, long total, int perPage, int currentPage = 1)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentOutOfRangeException.ThrowIfNegative(total);
        ArgumentOutOfRangeException.ThrowIfNegative(perPage);
        Items = Array.AsReadOnly(items.ToArray());
        Total = total;
        PerPage = perPage;
        CurrentPage = Math.Max(1, currentPage);
        var divisor = Math.Max(1, perPage);
        LastPage = Math.Max(1, total / divisor + (total % divisor == 0 ? 0 : 1));
    }

    public IReadOnlyList<T> Items { get; }
    public long Total { get; }
    public int PerPage { get; }
    public int CurrentPage { get; }
    public long LastPage { get; }
    public bool HasMorePages => CurrentPage < LastPage;
    public bool OnFirstPage => CurrentPage <= 1;
    public bool OnLastPage => !HasMorePages;
    public bool HasPages => CurrentPage != 1 || HasMorePages;
    public long? FirstItem => Items.Count == 0 ? null : ((long)CurrentPage - 1) * PerPage + 1;
    public long? LastItem => FirstItem + Items.Count - 1;
}
