using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.Queue.Failed;

public sealed record FailedJobListEntry(
    [property: JsonPropertyName("id")] object? Id,
    [property: JsonPropertyName("connection")] string Connection,
    [property: JsonPropertyName("queue")] string Queue,
    [property: JsonPropertyName("class")] string ClassName,
    [property: JsonPropertyName("failed_at")] string FailedAt);

/// <summary>Lists failed jobs without restoring or executing stored commands.</summary>
public sealed partial class FailedJobListing(IFailedJobProvider failures)
{
    public IReadOnlyList<FailedJobListEntry> Get(string? queue = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var rows = failures.All();
        var result = new List<FailedJobListEntry>();
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Arr.Truthy(queue) && !Arr.ValuesEqual(row.Queue, queue, strict: false)) continue;
            result.Add(new(row.Id, row.Connection, row.Queue, ExtractName(row.Payload), row.FailedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)));
        }
        return result;
    }

    public int Write(TextWriter output, string? queue = null, bool json = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        var rows = Get(queue, cancellationToken);
        if (json) output.WriteLine(JsonSerializer.Serialize(rows));
        else if (rows.Count == 0) output.WriteLine("No failed jobs found.");
        else
        {
            output.WriteLine();
            foreach (var row in rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                output.WriteLine($"{row.FailedAt} {DataString.Read(row.Id, false)}  {row.Connection}@{row.Queue} {row.ClassName}");
            }
            output.WriteLine();
        }
        return 0;
    }

    private static string ExtractName(string payload)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return "";
            var fallback = ReadString(root, "job");
            if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object ||
                !data.TryGetProperty("command", out var command) || command.ValueKind == JsonValueKind.Null) return TruthyName(fallback);
            var display = ReadString(root, "displayName");
            if (Arr.Truthy(display)) return display;
            if (command.ValueKind != JsonValueKind.String) return TruthyName(fallback);
            var body = command.GetString()!;
            // Durable .NET commands carry their type as metadata; never hydrate merely to label a row.
            try
            {
                using var encoded = JsonDocument.Parse(body);
                if (ReadString(encoded.RootElement, "format") == "laraveldotnet-command-v1" && Arr.Truthy(ReadString(data, "commandName")))
                    return ReadString(data, "commandName");
            }
            catch (JsonException) { }
            var match = QuotedName().Match(body);
            return TruthyName(match.Success ? match.Groups[1].Value : fallback);
        }
        catch (JsonException) { return ""; }
    }

    private static string TruthyName(string value) => Arr.Truthy(value) ? value : "";
    private static string ReadString(JsonElement value, string key) => value.ValueKind == JsonValueKind.Object &&
        value.TryGetProperty(key, out var property) && property.ValueKind == JsonValueKind.String ? property.GetString()! : "";

    [GeneratedRegex("\"([^\"]+)\"")]
    private static partial Regex QuotedName();
}
