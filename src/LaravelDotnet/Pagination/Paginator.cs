using System.Collections.ObjectModel;
using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Pagination;

/// <summary>A simple paginator that detects another page from a look-ahead item, without a total count.</summary>
public sealed class Paginator<T> : IReadOnlyList<T>, IArrayable, IJsonSerializable, IJsonable
{
    private readonly PaginatorUrlState urls;
    private bool hasMore;
    public Paginator(IEnumerable<T> items, int perPage, int? currentPage = null,
        IReadOnlyDictionary<string, object?>? options = null, Func<string, int>? currentPageResolver = null)
    {
        ArgumentNullException.ThrowIfNull(items); ArgumentOutOfRangeException.ThrowIfNegative(perPage);
        urls = new(options); CurrentPage = urls.ResolvePage(currentPage, currentPageResolver); PerPage = perPage;
        var fetched = items.ToArray(); hasMore = fetched.Length > perPage; Items = Array.AsReadOnly(fetched.Take(perPage).ToArray());
    }
    public IReadOnlyList<T> Items { get; private set; }
    public int PerPage { get; }
    public int CurrentPage { get; }
    public string Path => urls.Path;
    public string PageName => urls.PageName;
    public string? FragmentValue => urls.Fragment;
    public IReadOnlyDictionary<string, object?> Options => urls.Options;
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
    public Paginator<T> SetPath(string path) { urls.SetPath(path); return this; }
    public Paginator<T> WithPath(string path) => SetPath(path);
    public Paginator<T> SetPageName(string name) { urls.SetPageName(name); return this; }
    public Paginator<T> Fragment(string? value) { urls.SetFragment(value); return this; }
    public Paginator<T> Appends(string key, object? value)
    {
        urls.Append(key, value); return this;
    }
    public Paginator<T> Appends(IReadOnlyDictionary<string, object?>? values)
    {
        urls.AppendValues(values); return this;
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
    public string Url(long page) => urls.Url(page);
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
