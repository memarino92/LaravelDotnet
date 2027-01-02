using System.Collections.ObjectModel;
using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Pagination;

/// <summary>A simple paginator that detects another page from a look-ahead item, without a total count.</summary>
public sealed class Paginator<T> : IReadOnlyList<T>, IArrayable, IJsonSerializable, IJsonable
{
    private readonly Dictionary<string, object?> options;
    private readonly Dictionary<string, object?> query = new(StringComparer.Ordinal);
    private string? fragment;
    private bool hasMore;
    public Paginator(IEnumerable<T> items, int perPage, int? currentPage = null,
        IReadOnlyDictionary<string, object?>? options = null, Func<string, int>? currentPageResolver = null)
    {
        ArgumentNullException.ThrowIfNull(items); ArgumentOutOfRangeException.ThrowIfNegative(perPage);
        this.options = options is null ? [] : Arr.CopyMap(options);
        if (this.options.TryGetValue("path", out var path)) SetPath(path as string ?? throw new ArgumentException("Paginator path must be a string.", nameof(options)));
        if (this.options.TryGetValue("pageName", out var name)) SetPageName(name as string ?? throw new ArgumentException("Paginator page name must be a string.", nameof(options)));
        if (this.options.TryGetValue("fragment", out var hash)) fragment = hash is null or string ? (string?)hash : throw new ArgumentException("Paginator fragment must be a string or null.", nameof(options));
        if (this.options.TryGetValue("query", out var parameters))
        {
            if (!Arr.Accessible(parameters)) throw new ArgumentException("Paginator query must be a collection.", nameof(options));
            foreach (var pair in Arr.Entries(parameters!)) query[pair.Key] = Arr.Copy(pair.Value);
        }
        var resolved = currentPage is null or 0 ? currentPageResolver?.Invoke(PageName) ?? 1 : currentPage.Value;
        CurrentPage = Math.Max(1, resolved); PerPage = perPage;
        if (Path != "/") Path = Path.TrimEnd('/');
        var fetched = items.ToArray(); hasMore = fetched.Length > perPage; Items = Array.AsReadOnly(fetched.Take(perPage).ToArray());
    }
    public IReadOnlyList<T> Items { get; private set; }
    public int PerPage { get; }
    public int CurrentPage { get; }
    public string Path { get; private set; } = "/";
    public string PageName { get; private set; } = "page";
    public string? FragmentValue => fragment;
    public IReadOnlyDictionary<string, object?> Options => new ReadOnlyDictionary<string, object?>(Arr.CopyMap(options));
    public bool HasMorePages => hasMore;
    public bool OnFirstPage => CurrentPage <= 1;
    public bool OnLastPage => !hasMore;
    public bool HasPages => CurrentPage != 1 || hasMore;
    public long? FirstItem => Count == 0 ? null : ((long)CurrentPage - 1) * PerPage + 1;
    public long? LastItem => FirstItem + Count - 1;
    public int Count => Items.Count;
    public T this[int index] => Items[index];
    public string? PreviousPageUrl => OnFirstPage ? null : Url((long)CurrentPage - 1);
    public string? NextPageUrl => hasMore ? Url((long)CurrentPage + 1) : null;
    public Paginator<T> SetPath(string path) { ArgumentNullException.ThrowIfNull(path); Path = path; return this; }
    public Paginator<T> WithPath(string path) => SetPath(path);
    public Paginator<T> SetPageName(string name) { ArgumentNullException.ThrowIfNull(name); PageName = name; return this; }
    public Paginator<T> Fragment(string? value) { if (value is not null) fragment = value; return this; }
    public Paginator<T> Appends(string key, object? value)
    {
        ArgumentNullException.ThrowIfNull(key); if (key != PageName) query[key] = Arr.Copy(value); return this;
    }
    public Paginator<T> Appends(IReadOnlyDictionary<string, object?>? values)
    {
        if (values is not null) foreach (var pair in values) Appends(pair.Key, pair.Value); return this;
    }
    public Paginator<T> WithQueryString(IReadOnlyDictionary<string, object?>? currentQuery) => Appends(currentQuery);
    public Paginator<T> HasMorePagesWhen(bool value = true) { hasMore = value; return this; }
    public Paginator<T> Through(Func<T, T> transform)
    {
        ArgumentNullException.ThrowIfNull(transform); return Through((item, _) => transform(item));
    }
    public Paginator<T> Through(Func<T, int, T> transform)
    {
        ArgumentNullException.ThrowIfNull(transform); Items = Array.AsReadOnly(Items.Select(transform).ToArray()); return this;
    }
    public string Url(long page)
    {
        var parameters = new Dictionary<string, object?>(query, StringComparer.Ordinal) { [PageName] = Math.Max(1, page) };
        return Path + (Path.Contains('?') ? "&" : "?") + Arr.Query(parameters) + (string.IsNullOrEmpty(fragment) || fragment == "0" ? "" : "#" + fragment);
    }
    public IReadOnlyDictionary<int, string> GetUrlRange(int start, int end)
    {
        var result = new Dictionary<int, string>(); var direction = start <= end ? 1L : -1L;
        for (long page = start; ; page += direction) { result[(int)page] = Url(page); if (page == end) break; }
        return new ReadOnlyDictionary<int, string>(result);
    }
    public IReadOnlyDictionary<string, object?> ToDictionary() => new Dictionary<string, object?>
    {
        ["current_page"] = CurrentPage, ["current_page_url"] = Url(CurrentPage), ["data"] = Items,
        ["first_page_url"] = Url(1), ["from"] = FirstItem, ["next_page_url"] = NextPageUrl,
        ["path"] = Path, ["per_page"] = PerPage, ["prev_page_url"] = PreviousPageUrl, ["to"] = LastItem,
    };
    public object JsonSerialize() => ToDictionary();
    object IArrayable.ToArrayValue() => ToDictionary();
    public string ToJson(JsonSerializerOptions? options = null) => Fluent.SerializeValue(ToDictionary(), options);
    public string ToPrettyJson(JsonSerializerOptions? options = null) => ToJson(Fluent.PrettyOptions(options));
    public IEnumerator<T> GetEnumerator() => Items.GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
