namespace LaravelDotnet.Pagination;

public sealed class LengthAwarePaginator<T> : IReadOnlyList<T>
{
    private readonly Dictionary<string, string?> query = [];
    private string? fragment;
    public string Path { get; private set; } = "/";
    public string PageName { get; private set; } = "page";

    public LengthAwarePaginator<T> SetPath(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Path = path == "/" ? path : path.TrimEnd('/');
        return this;
    }

    public LengthAwarePaginator<T> SetPageName(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        PageName = name;
        return this;
    }

    public LengthAwarePaginator<T> Fragment(string? value)
    {
        fragment = value;
        return this;
    }

    public LengthAwarePaginator<T> Appends(IReadOnlyDictionary<string, string?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        foreach (var (key, value) in values)
            if (key != PageName) query[key] = value;
        return this;
    }

    public string Url(long page)
    {
        var hash = Path.IndexOf('#');
        var path = hash < 0 ? Path : Path[..hash];
        var suffix = fragment is null ? (hash < 0 ? "" : Path[hash..]) : "#" + fragment;
        var parameters = query.Where(pair => pair.Key != PageName && pair.Value is not null)
            .Select(pair => Uri.EscapeDataString(pair.Key) + "=" + Uri.EscapeDataString(pair.Value!))
            .Append(Uri.EscapeDataString(PageName) + "=" + Math.Max(1, page).ToString(System.Globalization.CultureInfo.InvariantCulture));
        return path + (path.Contains('?') ? "&" : "?") + string.Join("&", parameters) + suffix;
    }

    public string? PreviousPageUrl => OnFirstPage ? null : Url((long)CurrentPage - 1);
    public string? NextPageUrl => HasMorePages ? Url((long)CurrentPage + 1) : null;

    public IReadOnlyDictionary<int, string> GetUrlRange(int start, int end)
    {
        var urls = new Dictionary<int, string>();
        var direction = start <= end ? 1L : -1L;
        for (long page = start; ; page += direction)
        {
            urls.Add((int)page, Url(page));
            if (page == end) break;
        }
        return urls;
    }

    public int Count => Items.Count;
    public T this[int index] => Items[index];
    public IEnumerator<T> GetEnumerator() => Items.GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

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
