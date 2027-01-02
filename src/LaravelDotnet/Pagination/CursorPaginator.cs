using System.Collections.ObjectModel;
using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Pagination;

public sealed class CursorPaginator<T> : IReadOnlyList<T>, IArrayable, IJsonSerializable, IJsonable
{
    private readonly Cursor? cursor;
    private readonly Func<T, IReadOnlyDictionary<string, object?>> parameters;
    private readonly bool hasMore;
    private readonly PaginatorUrlState urls;

    public CursorPaginator(IEnumerable<T> items, int perPage,
        Func<T, IReadOnlyDictionary<string, object?>> parameters, Cursor? cursor = null)
        : this(items, perPage, parameters, cursor, null) { }

    public CursorPaginator(IEnumerable<T> items, int perPage,
        Func<T, IReadOnlyDictionary<string, object?>> parameters, Cursor? cursor, IReadOnlyDictionary<string, object?>? options)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentOutOfRangeException.ThrowIfNegative(perPage);
        urls = new(options, "cursorName", "cursor");
        var fetched = items.ToArray();
        hasMore = fetched.Length > perPage;
        var page = fetched.Take(perPage).ToArray();
        if (cursor?.PointsToPreviousItems == true) Array.Reverse(page);
        Items = Array.AsReadOnly(page);
        PerPage = perPage;
        this.parameters = parameters;
        this.cursor = cursor;
    }

    public IReadOnlyList<T> Items { get; private set; }
    public int PerPage { get; }
    public int Count => Items.Count;
    public T this[int index] => Items[index];
    public bool HasMorePages => cursor?.PointsToPreviousItems == true || hasMore;
    public bool OnFirstPage => cursor is null || (cursor.PointsToPreviousItems && !hasMore);
    public bool OnLastPage => !HasMorePages;
    public bool HasPages => !OnFirstPage || HasMorePages;
    public Cursor? PreviousCursor => Items.Count == 0 || cursor is null ||
        (cursor.PointsToPreviousItems && !hasMore) ? null : GetCursorForItem(Items[0], false);
    public Cursor? NextCursor => Items.Count == 0 ||
        ((cursor is null || cursor.PointsToNextItems) && !hasMore) ? null : GetCursorForItem(Items[^1], true);
    public Cursor? CurrentCursor => cursor;
    public string Path => urls.Path;
    public string CursorName => urls.PageName;
    public string? FragmentValue => urls.Fragment;
    public IReadOnlyDictionary<string, object?> Options => urls.Options;
    public string? PreviousPageUrl => PreviousCursor is { } previous ? Url(previous) : null;
    public string? NextPageUrl => NextCursor is { } next ? Url(next) : null;
    public string Url(Cursor? value) => urls.CursorUrl(value);
    public CursorPaginator<T> SetPath(string path) { urls.SetPath(path); return this; }
    public CursorPaginator<T> WithPath(string path) => SetPath(path);
    public CursorPaginator<T> SetCursorName(string name) { urls.SetPageName(name); return this; }
    public CursorPaginator<T> Fragment(string? value) { urls.SetFragment(value); return this; }
    public CursorPaginator<T> Appends(IReadOnlyDictionary<string, object?>? values) { urls.AppendValues(values); return this; }
    public CursorPaginator<T> Appends(string key, object? value = null) { urls.Append(key, value); return this; }
    public CursorPaginator<T> WithQueryString(IReadOnlyDictionary<string, object?>? currentQuery) => Appends(currentQuery);
    public IReadOnlyDictionary<string, object?> GetParametersForItem(T item) => new ReadOnlyDictionary<string, object?>(Arr.CopyMap(parameters(item)));
    public Cursor GetCursorForItem(T item, bool isNext = true) => new(GetParametersForItem(item), isNext);
    public CursorPaginator<T> Through(Func<T, T> transform)
    {
        ArgumentNullException.ThrowIfNull(transform); return Through((item, _) => transform(item));
    }
    public CursorPaginator<T> Through(Func<T, int, T> transform)
    {
        ArgumentNullException.ThrowIfNull(transform); Items = Array.AsReadOnly(Items.Select(transform).ToArray()); return this;
    }
    public IReadOnlyDictionary<string, object?> ToDictionary() => new Dictionary<string, object?>
    {
        ["data"] = Items, ["path"] = Path, ["per_page"] = PerPage,
        ["next_cursor"] = NextCursor?.Encode(), ["next_page_url"] = NextPageUrl,
        ["prev_cursor"] = PreviousCursor?.Encode(), ["prev_page_url"] = PreviousPageUrl,
    };
    public object JsonSerialize() => ToDictionary();
    object IArrayable.ToArrayValue() => ToDictionary();
    public string ToJson(JsonSerializerOptions? options = null) => Fluent.SerializeValue(ToDictionary(), options);
    public string ToPrettyJson(JsonSerializerOptions? options = null) => ToJson(Fluent.PrettyOptions(options));
    public IEnumerator<T> GetEnumerator() => Items.GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
