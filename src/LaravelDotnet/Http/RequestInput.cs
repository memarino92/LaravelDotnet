using System.Globalization;
using System.Text.Json;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Http;

/// <summary>A snapshot of Laravel request input. Body keys take precedence over query keys at the root.</summary>
public sealed partial class RequestInput
{
    private sealed record InputState(Dictionary<string, object?> Query, Dictionary<string, object?> Body,
        Dictionary<string, object?> Combined, Dictionary<string, object?> All);
    private volatile InputState state;
    private Dictionary<string, object?> combined => state.Combined;
    private readonly bool useQuery;
    private readonly object updateLock = new();
    private readonly Dictionary<string, object?> files;
    private readonly Dictionary<string, object?> routeParameters;

    internal RequestInput(Dictionary<string, object?> query, Dictionary<string, object?> body, Dictionary<string, object?> files,
        bool useQuery, IDictionary<string, object?> routeParameters)
    {
        this.useQuery = useQuery;
        this.routeParameters = Arr.CopyMap(routeParameters);
        NormalizeNestedLists(files);
        this.files = files;
        NormalizeNestedLists(query);
        NormalizeNestedLists(body);
        state = CreateState(query, body);
    }

    private InputState CreateState(Dictionary<string, object?> query, Dictionary<string, object?> body)
    {
        var combined = new Dictionary<string, object?>(body, StringComparer.Ordinal);
        foreach (var pair in query) combined.TryAdd(pair.Key, pair.Value);
        return new(query, body, combined, files.Count == 0 ? combined : MergeFiles(combined, files));
    }

    private static Dictionary<string, object?> MergeFiles(object input, object uploads)
    {
        var result = Arr.Entries(input).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        foreach (var (key, file) in Arr.Entries(uploads))
        {
            result.TryGetValue(key, out var value);
            if (value is null or System.Collections.ICollection { Count: 0 }
                || value is string text && text.AsSpan().Trim(" \t\n\r\0\v").IsEmpty)
                result[key] = file;
            else if (Arr.Accessible(value) && Arr.Accessible(file))
            {
                var merged = MergeFiles(value, file!);
                result[key] = Arr.IsList(merged) ? merged.Values.ToArray() : merged;
            }
        }
        return result;
    }

    public object? Query(string key, object? fallback = null) => state.Query.TryGetValue(key, out var value) ? Arr.Copy(value) : fallback;
    public object? Body(string key, object? fallback = null) => state.Body.TryGetValue(key, out var value) ? Arr.Copy(value) : fallback;
    public Dictionary<string, object?> AllInput() => Arr.CopyMap(state.All);

    public Dictionary<string, object?> AllInput(params string[] keys)
    {
        var all = state.All;
        if (keys.Length == 0) return Arr.CopyMap(all);
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var key in keys) Arr.SetPath(result, key, Arr.Copy(Arr.Get(all, key)));
        return result;
    }
    public string[] Keys() => [.. combined.Keys, .. files.Keys];

    public Dictionary<string, object?> AllFiles() => Arr.CopyMap(files);
    public object? File(string key, object? fallback = null) => Read(files, key.Split('.'), fallback);
    public bool HasFile(string key) => File(key) switch
    {
        IFormFile => true,
        object?[] list => list.Any(item => item is IFormFile),
        Dictionary<string, object?> map => map.Values.Any(item => item is IFormFile),
        _ => false
    };

    private static void NormalizeNestedLists(Dictionary<string, object?> map)
    {
        foreach (var (key, value) in map)
        {
            if (value is not Dictionary<string, object?> child) continue;
            NormalizeNestedLists(child);
            if (child.Count > 0 && child.Keys.Select((name, i) => name == i.ToString(CultureInfo.InvariantCulture)).All(match => match))
                map[key] = child.Values.ToArray();
        }
    }

    public object? Input(string path, object? fallback = null) => Read(combined, path.Split('.'), fallback);

    private static object? Read(object? current, ReadOnlySpan<string> path, object? fallback)
    {
        for (var i = 0; i < path.Length; i++)
        {
            var segment = path[i];
            if (segment == "*")
            {
                if (!Arr.Accessible(current)) return fallback;
                var result = new List<object?>();
                var tail = path[(i + 1)..];
                var flatten = tail.Contains("*");
                foreach (var pair in Arr.Entries(current!))
                {
                    var value = Read(pair.Value, tail, null);
                    if (!flatten) result.Add(value);
                    else if (value is object?[] matches) result.AddRange(matches);
                }
                return result.ToArray();
            }
            if (segment is "{first}" or "{last}")
            {
                if (!Arr.Accessible(current)) return fallback;
                var entries = Arr.Entries(current!);
                segment = (segment == "{first}" ? entries.FirstOrDefault() : entries.LastOrDefault()).Key;
                if (segment is null) return fallback;
            }
            else if (segment is @"\*" or @"\{first}" or @"\{last}") segment = segment[1..];
            if (!Arr.TryKey(current, segment, out current)) return fallback;
        }
        return Arr.Copy(current);
    }
}

public static class RequestInputExtensions
{
    public static async Task<RequestInput> ReadLaravelInputAsync(this HttpRequest request,
        CancellationToken cancellationToken = default)
    {
        var query = RequestUrlExtensions.ParseQuery(request, preserveDots: false);
        Dictionary<string, object?> body = new(StringComparer.Ordinal);
        Dictionary<string, object?> files = new(StringComparer.Ordinal);
        var useFormFields = !HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method);
        if (request.IsJson())
        {
            request.EnableBuffering();
            var initialPosition = request.Body.Position;
            try
            {
                request.Body.Position = 0;
                using var json = await JsonDocument.ParseAsync(request.Body, cancellationToken: cancellationToken);
                var value = ConvertJson(json.RootElement);
                if (value is Dictionary<string, object?> map) body = map;
                else if (value is object?[] list)
                    for (var i = 0; i < list.Length; i++) body[i.ToString(CultureInfo.InvariantCulture)] = list[i];
                else if (value is not null) body["0"] = value;
            }
            catch (JsonException) { /* Laravel casts an invalid or empty JSON body to an empty input bag. */ }
            finally { request.Body.Position = initialPosition; }
        }
        else if (request.HasFormContentType && (useFormFields ||
            request.ContentType!.StartsWith("multipart/form-data", StringComparison.OrdinalIgnoreCase)))
        {
            var form = await request.ReadFormAsync(cancellationToken);
            if (useFormFields)
                body = RequestUrlExtensions.ParseFields(form.SelectMany(field =>
                    field.Value.Select(value => KeyValuePair.Create(field.Key, value ?? ""))), preserveDots: false);
            if (form.Files.Count > 0)
                files = RequestUrlExtensions.ParseFields(form.Files.Select(file => KeyValuePair.Create(file.Name, file)),
                    preserveDots: false);
        }
        return new(query, body, files, useQuery: !useFormFields && !request.IsJson(), request.RouteValues);
    }

    private static object? ConvertJson(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var map = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var property in value.EnumerateObject()) map[property.Name] = ConvertJson(property.Value);
            return map;
        }
        return value.ValueKind switch
        {
            JsonValueKind.Array => value.EnumerateArray().Select(ConvertJson).ToArray(),
            JsonValueKind.String => value.GetString(), JsonValueKind.True => true, JsonValueKind.False => false,
            JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
            JsonValueKind.Number => value.GetDouble(), _ => null
        };
    }
}
