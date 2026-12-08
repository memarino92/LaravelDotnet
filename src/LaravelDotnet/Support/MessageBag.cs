using System.Text.Json;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Support;

/// <summary>Collects validation messages by field, preserving field and message order.</summary>
public sealed class MessageBag
{
    private readonly OrderedDictionary<string, List<string>> groups = new(StringComparer.Ordinal);

    public MessageBag() { }

    public MessageBag(IEnumerable<KeyValuePair<string, string[]>> messages)
    {
        foreach (var (key, entries) in messages)
            groups.Add(key, entries.Distinct(StringComparer.Ordinal).ToList());
    }

    public string Format { get; set; } = ":message";
    public int Count => groups.Values.Sum(messages => messages.Count);
    public IReadOnlyList<string> Keys => groups.Keys.ToArray();

    public MessageBag Add(string key, string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!groups.TryGetValue(key, out var entries))
            groups[key] = [message];
        else if (!entries.Contains(message, StringComparer.Ordinal))
            entries.Add(message);
        return this;
    }

    public MessageBag AddIf(bool condition, string key, string message) => condition ? Add(key, message) : this;

    public MessageBag Merge(MessageBag other) => Merge(other.ToDictionary());

    public MessageBag Merge(IEnumerable<KeyValuePair<string, string[]>> messages)
    {
        foreach (var (key, entries) in messages)
        {
            if (groups.TryGetValue(key, out var existing))
                existing.AddRange(entries);
            else
                groups.Add(key, [.. entries]);
        }
        return this;
    }

    public MessageBag Forget(string key)
    {
        groups.Remove(key);
        return this;
    }

    public bool Has(params string[]? keys) => Count > 0 && (keys is null || keys.All(key => First(key).Length > 0));
    public bool HasAny(params string[]? keys) => keys is null ? Count > 0 : keys.Any(key => Has(key));
    public bool Missing(params string[]? keys) => !HasAny(keys);

    public string First(string? key = null, string? format = null)
        => SelectGroups(key).SelectMany(group => FormatGroup(group, format)).FirstOrDefault() ?? "";

    public string[] Get(string key, string? format = null)
        => SelectGroups(key).SelectMany(group => FormatGroup(group, format)).ToArray();

    public Dictionary<string, string[]> Match(string pattern, string? format = null)
        => SelectGroups(pattern).ToDictionary(group => group.Key, group => FormatGroup(group, format).ToArray(), StringComparer.Ordinal);

    public string[] All(string? format = null) => groups.SelectMany(group => FormatGroup(group, format)).ToArray();
    public string[] Unique(string? format = null) => All(format).Distinct(StringComparer.Ordinal).ToArray();

    public Dictionary<string, string[]> ToDictionary()
        => groups.ToDictionary(group => group.Key, group => group.Value.ToArray(), StringComparer.Ordinal);

    public string ToJson(JsonSerializerOptions? options = null) => JsonSerializer.Serialize(ToDictionary(), options);
    public override string ToString() => ToJson();

    private IEnumerable<KeyValuePair<string, List<string>>> SelectGroups(string? key)
    {
        if (key is null)
            return groups;
        if (groups.TryGetValue(key, out var exact))
            return [KeyValuePair.Create(key, exact)];
        if (!key.Contains('*'))
            return [];
        var pattern = @"\A" + Regex.Escape(key).Replace(@"\*", ".*") + @"\z";
        return groups.Where(group => Regex.IsMatch(group.Key, pattern, RegexOptions.Singleline | RegexOptions.NonBacktracking));
    }

    private IEnumerable<string> FormatGroup(KeyValuePair<string, List<string>> group, string? format)
    {
        var template = string.IsNullOrEmpty(format) ? Format : format;
        return template == ":message" ? group.Value :
            group.Value.Select(message => template.Replace(":message", message).Replace(":key", group.Key));
    }
}
