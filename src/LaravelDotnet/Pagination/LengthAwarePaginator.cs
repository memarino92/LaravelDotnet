namespace LaravelDotnet.Pagination;

public sealed class LengthAwarePaginator<T> : IReadOnlyList<T>
{
    private readonly Dictionary<string, string?> query = [];
    private string? fragment;
    private int onEachSide = 3;
    public Func<string, string>? LabelResolver { get; set; }

    public LengthAwarePaginator<T> OnEachSide(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        onEachSide = count;
        return this;
    }

    public IReadOnlyList<IReadOnlyDictionary<string, object?>> LinkCollection()
    {
        var ranges = new List<(long Start, long End)>();
        var side = (long)onEachSide;
        var window = side + 4;
        if (LastPage < side * 2 + 8)
            ranges.Add((1, LastPage));
        else if (CurrentPage <= window)
        {
            ranges.Add((1, window + side));
            ranges.Add((LastPage - 1, LastPage));
        }
        else if (CurrentPage > LastPage - window)
        {
            ranges.Add((1, 2));
            ranges.Add((LastPage - (window + side - 1), LastPage));
        }
        else
        {
            ranges.Add((1, 2));
            ranges.Add((CurrentPage - side, CurrentPage + side));
            ranges.Add((LastPage - 1, LastPage));
        }
        var links = new List<IReadOnlyDictionary<string, object?>>();
        void Add(string? url, string label, bool active, long? page, bool includePage = true)
        {
            var link = new Dictionary<string, object?> { ["url"] = url, ["label"] = label };
            if (includePage) link["page"] = page;
            link["active"] = active; links.Add(link);
        }
        Add(PreviousPageUrl, LabelResolver?.Invoke("pagination.previous") ?? "&laquo; Previous", false, CurrentPage > 1 ? (long)CurrentPage - 1 : null);
        foreach (var (start, end) in ranges)
        {
            if (links.Count > 1) Add(null, "...", false, null, includePage: false);
            for (var page = start; ; page++)
            {
                Add(Url(page), page.ToString(System.Globalization.CultureInfo.InvariantCulture), page == CurrentPage, page);
                if (page == end) break;
            }
        }
        Add(NextPageUrl, LabelResolver?.Invoke("pagination.next") ?? "Next &raquo;", false, HasMorePages ? (long)CurrentPage + 1 : null);
        return links;
    }

    public IReadOnlyDictionary<string, object?> ToDictionary() => new Dictionary<string, object?>
    {
        ["current_page"] = CurrentPage,
        ["data"] = Items,
        ["first_page_url"] = Url(1),
        ["from"] = FirstItem,
        ["last_page"] = LastPage,
        ["last_page_url"] = Url(LastPage),
        ["links"] = LinkCollection(),
        ["next_page_url"] = NextPageUrl,
        ["path"] = Path,
        ["per_page"] = PerPage,
        ["prev_page_url"] = PreviousPageUrl,
        ["to"] = LastItem,
        ["total"] = Total
    };

    public string ToJson() => System.Text.Json.JsonSerializer.Serialize(ToDictionary());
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
