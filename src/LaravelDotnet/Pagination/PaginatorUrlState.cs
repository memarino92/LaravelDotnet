using System.Collections.ObjectModel;
using LaravelDotnet.Support;

namespace LaravelDotnet.Pagination;

internal sealed class PaginatorUrlState
{
    private readonly Dictionary<string, object?> options;
    private readonly Dictionary<string, object?> query = new(StringComparer.Ordinal);
    public PaginatorUrlState(IReadOnlyDictionary<string, object?>? options = null, string nameOption = "pageName", string defaultName = "page")
    {
        PageName = defaultName;
        this.options = options is null ? [] : Arr.CopyMap(options);
        if (this.options.TryGetValue("path", out var path)) SetPath(path as string ?? throw new ArgumentException("Paginator path must be a string.", nameof(options)));
        if (this.options.TryGetValue(nameOption, out var name)) SetPageName(name as string ?? throw new ArgumentException("Paginator parameter name must be a string.", nameof(options)));
        if (this.options.TryGetValue("fragment", out var hash)) Fragment = hash is null or string ? (string?)hash : throw new ArgumentException("Paginator fragment must be a string or null.", nameof(options));
        if (this.options.TryGetValue("query", out var parameters))
        {
            if (!Arr.Accessible(parameters)) throw new ArgumentException("Paginator query must be a collection.", nameof(options));
            foreach (var pair in Arr.Entries(parameters!)) query[pair.Key] = Arr.Copy(pair.Value);
        }
        if (Path != "/") Path = Path.TrimEnd('/');
    }
    public string Path { get; private set; } = "/";
    public string PageName { get; private set; } = "page";
    public string? Fragment { get; private set; }
    public IReadOnlyDictionary<string, object?> Options => new ReadOnlyDictionary<string, object?>(Arr.CopyMap(options));
    public bool TryGetOption(string name, out object? value) => options.TryGetValue(name, out value);
    public int ResolvePage(int? page, Func<string, int>? resolver)
        => Math.Max(1, page is null or 0 ? resolver?.Invoke(PageName) ?? 1 : page.Value);
    public void SetPath(string path) { ArgumentNullException.ThrowIfNull(path); Path = path; }
    public void SetPageName(string name) { ArgumentNullException.ThrowIfNull(name); PageName = name; }
    public void SetFragment(string? value) { if (value is not null) Fragment = value; }
    public void Append(string key, object? value)
    {
        ArgumentNullException.ThrowIfNull(key); if (key != PageName) query[key] = Arr.Copy(value);
    }
    public void AppendValues(object? values)
    {
        if (values is null) return;
        if (!Arr.Accessible(values)) throw new ArgumentException("Paginator query must be a collection.", nameof(values));
        foreach (var pair in Arr.Entries(values))
            // Array keys are coerced to integers by PHP, unlike a directly supplied string key.
            if (pair.Key != PageName || Arr.TryNumericKey(pair.Key, out _)) query[pair.Key] = Arr.Copy(pair.Value);
    }
    public string Url(long page) => BuildUrl(Math.Max(1, page), includeParameter: true);
    public string CursorUrl(Cursor? cursor) => BuildUrl(cursor?.Encode(), cursor is not null);
    private string BuildUrl(object? value, bool includeParameter)
    {
        var parameters = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (query.Count == 0) { if (includeParameter) parameters[PageName] = value; }
        else
        {
            var nextIndex = 0;
            foreach (var pair in query) parameters[Arr.ReindexNumericKey(pair.Key, ref nextIndex)] = pair.Value;
            if (includeParameter) parameters[Arr.ReindexNumericKey(PageName, ref nextIndex)] = value;
        }
        return Path + (Path.Contains('?') ? "&" : "?") + Arr.Query(parameters) + (string.IsNullOrEmpty(Fragment) || Fragment == "0" ? "" : "#" + Fragment);
    }
}
