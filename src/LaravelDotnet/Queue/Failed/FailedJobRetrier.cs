using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using LaravelDotnet.Queue.Events;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue.Failed;

public sealed class FailedJobRetryOptions
{
    public IReadOnlyList<object?> Ids { get; set; } = [];
    public string? Queue { get; set; }
    public IReadOnlyList<string> Ranges { get; set; } = [];
}
public sealed record FailedJobRetryResult(long Retried, long Missing);

/// <summary>Requeues failed payloads and forgets their provider keys only after a successful push.</summary>
public sealed class FailedJobRetrier(IFailedJobProvider failures, Func<string, IQueue> connection, EventDispatcher? events = null,
    IServiceProvider? services = null, TimeProvider? clock = null, IQueueCommandCodec? codec = null)
{
    public FailedJobRetryResult Retry(FailedJobRetryOptions options, TextWriter? output = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options); output ??= TextWriter.Null;
        ArgumentNullException.ThrowIfNull(options.Ids); ArgumentNullException.ThrowIfNull(options.Ranges);
        cancellationToken.ThrowIfCancellationRequested();
        long retried = 0, missing = 0;
        using var ids = SelectIds(options, output).GetEnumerator();
        var foundIds = ids.MoveNext();
        if (foundIds) output.WriteLine("Pushing failed queue jobs back onto the queue.");
        while (foundIds)
        {
            cancellationToken.ThrowIfCancellationRequested(); var id = ids.Current;
            var lookup = failures is IFailedJobRetryLookupProvider groups ? groups.FindForRetry(id) : FailedJobRetryLookup.Single(failures.Find(id));
            if (lookup.Jobs is { } jobs)
            {
                using var iterator = jobs.GetEnumerator();
                if (!iterator.MoveNext()) { output.WriteLine($"Unable to find any failed jobs with ID [{Label(id)}]."); missing++; }
                else while (true)
                {
                    RetryOne(iterator.Current.Key, iterator.Current.Value);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!iterator.MoveNext()) break;
                }
            }
            else if (lookup.Job is { } job) RetryOne(NormalizeKey(id), job);
            else { output.WriteLine($"Unable to find failed job with ID [{Label(id)}]."); missing++; }
            foundIds = ids.MoveNext();
        }
        if (retried + missing == 0) output.WriteLine("No retryable jobs found.");
        else output.WriteLine();
        return new(retried, missing);

        void RetryOne(object? key, FailedJob job)
        {
            cancellationToken.ThrowIfCancellationRequested(); events?.DispatchEvent(new JobRetryRequested(job));
            cancellationToken.ThrowIfCancellationRequested();
            output.Write($"  {Label(key)} ... ");
            try
            {
                var queue = connection(job.Connection); var target = connection(job.Connection);
                var payload = Refresh(job.Payload, queue);
                var queueOptions = Options(queue, job);
                if (target is not IRawQueue raw) throw new InvalidOperationException("The queue connection does not support raw retry payloads.");
                raw.PushRaw(payload, job.Queue, queueOptions);
                output.WriteLine("DONE");
            }
            catch { output.WriteLine("FAIL"); throw; }
            failures.Forget(key); retried++;
        }
    }

    private IEnumerable<object?> SelectIds(FailedJobRetryOptions options, TextWriter output)
    {
        if (options.Ids.Count == 1 && options.Ids[0] is "all") { foreach (var id in failures.Ids()) yield return id; yield break; }
        if (Arr.Truthy(options.Queue))
        {
            var selected = failures.Ids(options.Queue);
            if (selected.Count == 0) output.WriteLine($"Unable to find failed jobs for queue [{options.Queue}].");
            foreach (var id in selected) yield return id;
            yield break;
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in options.Ids.Concat(RangeIds(options.Ranges)))
            if (seen.Add(Label(id)) && Arr.Truthy(id)) yield return id;
    }
    private static IEnumerable<object?> RangeIds(IReadOnlyList<string> ranges)
    {
        foreach (var range in ranges)
        {
            var parts = range.Split('-');
            if (parts.Length != 2 || parts.Any(part => part.Length == 0 || part.Any(value => value is < '0' or > '9'))) continue;
            if (!long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var first) || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var last))
                throw new ArgumentOutOfRangeException(nameof(ranges), "Retry ranges require 64-bit integer bounds.");
            var step = first <= last ? 1 : -1;
            var characters = parts[0].Length == 1 && parts[1].Length == 1;
            for (var value = first; ; value += step) { yield return characters ? (object)value.ToString(CultureInfo.InvariantCulture) : value; if (value == last) break; }
        }
    }
    private string Refresh(string original, IQueue queue)
    {
        var payload = JsonNode.Parse(original);
        if (payload is not JsonObject root) return payload?.ToJsonString() ?? "null";
        if (root["attempts"] is not null) root["attempts"] = 0;
        object? command;
        try { command = Restore(root, queue); }
        catch (ModelNotFoundException) { return root.ToJsonString(); }
        if (command is not null)
        {
            var type = command.GetType();
            if (type.GetMethod("RetryUntil", Type.EmptyTypes) is not null || type.GetProperty("RetryUntil") is not null || type.GetField("RetryUntil") is not null || type.GetCustomAttribute<RetryForAttribute>(inherit: true) is not null)
                root["retryUntil"] = JsonSerializer.SerializeToNode(QueueConfiguration.Expiration(command, clock));
        }
        return root.ToJsonString();
    }
    private IReadOnlyDictionary<string, object?> Options(IQueue queue, FailedJob job)
    {
        if (queue is not IQueueableOptionsProvider options) return new Dictionary<string, object?>();
        if (JsonNode.Parse(job.Payload) is not JsonObject payload || payload["data"] is not JsonObject data || data["command"] is null) return new Dictionary<string, object?>();
        object? command;
        try { command = Restore(payload, queue); }
        catch (ModelNotFoundException) { return new Dictionary<string, object?>(); }
        return options.GetQueueableOptions(command, job.Queue, job.Payload);
    }
    private object? Restore(JsonObject payload, IQueue queue)
    {
        if (payload["data"] is not JsonObject data || data["command"] is null) return null;
        if (queue is IQueueRetryCommandRestorer restorer) return restorer.RestoreCommandForRetry(payload.ToJsonString(), services);
        var decoder = (queue as IQueueCommandCodecProvider)?.CommandCodec ?? codec ?? services?.GetService<IQueueCommandCodec>()
            ?? throw new InvalidOperationException("Unable to extract job payload: register a durable command codec.");
        return QueueRetryPayload.Restore(payload.ToJsonString(), decoder, services?.GetService<LaravelDotnet.Encryption.IEncrypter>(), services);
    }
    private static string Label(object? value) => DataString.Read(value, false) ?? "";
    private static object? NormalizeKey(object? id)
    {
        if (id is not string text) return id;
        return long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) && number.ToString(CultureInfo.InvariantCulture) == text ? number : text;
    }
}
