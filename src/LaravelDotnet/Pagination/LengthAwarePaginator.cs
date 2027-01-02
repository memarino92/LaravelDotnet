using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Pagination;

public sealed class LengthAwarePaginator<T> : IReadOnlyList<T>, IArrayable, IJsonSerializable, IJsonable
{
    private readonly PaginatorUrlState urls;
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

    public object JsonSerialize() => ToDictionary();
    object IArrayable.ToArrayValue() => ToDictionary();
    public string ToJson() => ToJson(null);
    public string ToJson(JsonSerializerOptions? options) => Fluent.SerializeValue(ToDictionary(), options);
    public string ToPrettyJson(JsonSerializerOptions? options = null) => ToJson(Fluent.PrettyOptions(options));
    public string Path => urls.Path;
    public string PageName => urls.PageName;
    public string? FragmentValue => urls.Fragment;
    public IReadOnlyDictionary<string, object?> Options => urls.Options;

    public LengthAwarePaginator<T> SetPath(string path)
    {
        urls.SetPath(path);
        return this;
    }

    public LengthAwarePaginator<T> SetPageName(string name)
    {
        urls.SetPageName(name);
        return this;
    }

    public LengthAwarePaginator<T> Fragment(string? value)
    {
        urls.SetFragment(value);
        return this;
    }

    public LengthAwarePaginator<T> Appends(IReadOnlyDictionary<string, string?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        urls.AppendValues(values);
        return this;
    }
    public LengthAwarePaginator<T> Appends(object? values) { urls.AppendValues(values); return this; }
    public LengthAwarePaginator<T> Appends(string key, object? value = null) { urls.Append(key, value); return this; }
    public LengthAwarePaginator<T> WithQueryString(IReadOnlyDictionary<string, object?>? currentQuery) => Appends((object?)currentQuery);
    public LengthAwarePaginator<T> WithPath(string path) => SetPath(path);
    public LengthAwarePaginator<T> Through(Func<T, T> transform)
    {
        ArgumentNullException.ThrowIfNull(transform); return Through((item, _) => transform(item));
    }
    public LengthAwarePaginator<T> Through(Func<T, int, T> transform)
    {
        ArgumentNullException.ThrowIfNull(transform); Items = Array.AsReadOnly(Items.Select(transform).ToArray()); return this;
    }
    public string Url(long page) => urls.Url(page);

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
        : this(items, total, perPage, currentPage, null) { }

    public LengthAwarePaginator(IEnumerable<T> items, long total, int perPage, int? currentPage,
        IReadOnlyDictionary<string, object?>? options, Func<string, int>? currentPageResolver = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentOutOfRangeException.ThrowIfNegative(total);
        ArgumentOutOfRangeException.ThrowIfNegative(perPage);
        urls = new(options);
        if (urls.TryGetOption("onEachSide", out var side)) OnEachSide(Convert.ToInt32(side, System.Globalization.CultureInfo.InvariantCulture));
        Items = Array.AsReadOnly(items.ToArray());
        Total = total;
        PerPage = perPage;
        CurrentPage = urls.ResolvePage(currentPage, currentPageResolver);
        var divisor = Math.Max(1, perPage);
        LastPage = Math.Max(1, total / divisor + (total % divisor == 0 ? 0 : 1));
    }

    public IReadOnlyList<T> Items { get; private set; }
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
