using System.Globalization;
using System.Text.Json;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using LaravelDotnet.Support;

namespace LaravelDotnet.Queue.Failed;

/// <summary>Application-partitioned DynamoDB failures using an application-owned AWS client.</summary>
public sealed class DynamoDbFailedJobProvider(IAmazonDynamoDB client, string applicationName, string table, TimeProvider? clock = null) : IFailedJobProvider
{
    private readonly IAmazonDynamoDB dynamo = client ?? throw new ArgumentNullException(nameof(client));
    private readonly string application = applicationName ?? throw new ArgumentNullException(nameof(applicationName));
    private readonly string tableName = table ?? throw new ArgumentNullException(nameof(table));
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private const string TtlMessage = "DynamoDb failed job storage may not be flushed. Please use DynamoDb's TTL features on your expires_at attribute.";
    public object? Log(string connection, string queue, string payload, Exception exception) => Sync(() => LogAsync(connection, queue, payload, exception));
    public async Task<object?> LogAsync(string connection, string queue, string payload, Exception exception, CancellationToken cancellationToken = default)
    {
        using var json = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 512 });
        var id = json.RootElement.GetProperty("uuid").GetString() ?? throw new InvalidOperationException("A DynamoDB failure payload requires a string uuid."); var failedAt = time.GetUtcNow();
        await dynamo.PutItemAsync(new PutItemRequest
        {
            TableName = tableName,
            Item = new(StringComparer.Ordinal)
            {
                ["application"] = Text(application), ["uuid"] = Text(id), ["connection"] = Text(connection), ["queue"] = Text(queue),
                ["payload"] = Text(payload), ["exception"] = Text(exception.ToString()),
                ["failed_at"] = Number(failedAt.ToUnixTimeSeconds()), ["expires_at"] = Number(failedAt.AddDays(7).ToUnixTimeSeconds()),
            },
        }, cancellationToken).ConfigureAwait(false);
        return id;
    }
    public IReadOnlyList<object?> Ids(string? queue = null) => Sync(() => IdsAsync(queue));
    public async Task<IReadOnlyList<object?>> IdsAsync(string? queue = null, CancellationToken cancellationToken = default) =>
        (await AllAsync(cancellationToken).ConfigureAwait(false)).Where(job => queue is null || Arr.ValuesEqual(job.Queue, queue, strict: false)).Select(job => job.Id).ToArray();
    public IReadOnlyList<FailedJob> All() => Sync(() => AllAsync());
    public async Task<IReadOnlyList<FailedJob>> AllAsync(CancellationToken cancellationToken = default)
    {
        var response = await dynamo.QueryAsync(new QueryRequest
        {
            TableName = tableName, Select = Select.ALL_ATTRIBUTES, KeyConditionExpression = "application = :application",
            ExpressionAttributeValues = new(StringComparer.Ordinal) { [":application"] = Text(application) }, ScanIndexForward = false,
        }, cancellationToken).ConfigureAwait(false);
        return (response.Items ?? []).OrderByDescending(Timestamp).Select(Read).ToArray();
    }
    public FailedJob? Find(object? id) => Sync(() => FindAsync(id));
    public async Task<FailedJob?> FindAsync(object? id, CancellationToken cancellationToken = default)
    {
        var response = await dynamo.GetItemAsync(new GetItemRequest { TableName = tableName, Key = Key(id) }, cancellationToken).ConfigureAwait(false);
        return response.Item is { Count: > 0 } item ? Read(item) : null;
    }
    public bool Forget(object? id) => Sync(() => ForgetAsync(id));
    public async Task<bool> ForgetAsync(object? id, CancellationToken cancellationToken = default)
    {
        await dynamo.DeleteItemAsync(new DeleteItemRequest { TableName = tableName, Key = Key(id) }, cancellationToken).ConfigureAwait(false); return true;
    }
    public void Flush(double? hours = null, string? queue = null) => throw new NotSupportedException(TtlMessage);
    public long Prune(DateTimeOffset before) => throw new NotSupportedException("DynamoDB failed job storage uses the expires_at TTL attribute instead of pruning.");
    public long Count(string? connection = null, string? queue = null) => throw new NotSupportedException("DynamoDB failed job storage does not support counting.");
    private Dictionary<string, AttributeValue> Key(object? id) => new(StringComparer.Ordinal) { ["application"] = Text(application), ["uuid"] = Text(DataString.Read(id, false) ?? throw new ArgumentNullException(nameof(id))) };
    private static AttributeValue Text(string value) => new() { S = value };
    private static AttributeValue Number(long value) => new() { N = value.ToString(CultureInfo.InvariantCulture) };
    private static long Timestamp(Dictionary<string, AttributeValue> item) => DataNumber.Integer(item["failed_at"].N, 0, strict: false) ?? 0;
    private static FailedJob Read(Dictionary<string, AttributeValue> item) => new(item["uuid"].S, item["connection"].S, item["queue"].S, item["payload"].S, item["exception"].S, DateTimeOffset.FromUnixTimeSeconds(Timestamp(item)));
    private static T Sync<T>(Func<Task<T>> callback)
    {
        var context = SynchronizationContext.Current;
        try { SynchronizationContext.SetSynchronizationContext(null); return callback().GetAwaiter().GetResult(); }
        finally { SynchronizationContext.SetSynchronizationContext(context); }
    }
}
