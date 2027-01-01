using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using LaravelDotnet.Database;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public sealed record DatabaseJobRecord(long Id, string Queue, string Payload, int Attempts, long? ReservedAt, long AvailableAt, long CreatedAt);

public partial class DatabaseQueue : IClearableQueue
{
    long IClearableQueue.Clear(string? queue) => Clear(queue);
    public string? ConnectionName { get; set; }
    QueueJob? IQueueConsumer.Pop(string? queue) => Pop(queue);
    public long PushRaw(string payload, string? queue = null) => InsertPayload(GetQueue(queue), payload, 0, 0, ActiveTransaction);
    public int Clear(string? queue = null) => ForQueue(queue).Delete(database, transaction: ActiveTransaction);
    public DatabaseJob? Pop(string? queue = null)
    {
        var selectedQueue = GetQueue(queue);
        DatabaseJobRecord? selected = null;
        try
        {
            return DatabaseTransactions.Execute(database, null, transaction =>
            {
                var now = time.GetUtcNow().ToUnixTimeSeconds();
                var row = ForQueue(selectedQueue).Where(query => query
                    .Where(available => available.WhereNull("reserved_at").Where("available_at", "<=", now))
                    .OrWhere("reserved_at", "<=", now - retryAfter)).OrderBy("id").Limit(1).Get(database, transaction: transaction).FirstOrDefault();
                if (row is null) return null;
                selected = ReadRecord(row);
                var attempts = checked(selected.Attempts + 1);
                selected = selected with { Attempts = attempts, ReservedAt = now };
                GetTable().Where("id", selected.Id).Update(database, new Dictionary<string, object?> { ["reserved_at"] = now, ["attempts"] = attempts }, transaction);
                return Job(selected, selectedQueue);
            });
        }
        catch (Exception error)
        {
            if (selected is not null && !IsConcurrencyError(error))
                try { Job(selected, selectedQueue).Fail(error); } catch { /* Keep the original reservation error. */ }
            throw;
        }
    }
    public void DeleteReserved(string? queue, long id) => DatabaseTransactions.Execute(database, null, transaction => GetTable().Where("id", id).Delete(database, transaction: transaction));
    public long Release(string? queue, DatabaseJobRecord job, double delay = 0) => InsertPayload(GetQueue(queue), job.Payload, delay, job.Attempts, ActiveTransaction);
    public void DeleteAndRelease(string? queue, DatabaseJob job, double delay = 0) => DatabaseTransactions.Execute(database, null, transaction =>
    {
        GetTable().Where("id", job.Record.Id).Delete(database, transaction: transaction);
        return InsertPayload(GetQueue(queue), job.Record.Payload, delay, job.Attempts, transaction);
    });
    private long InsertPayload(string queue, string payload, double delay, int attempts, DbTransaction? transaction, long? availableAt = null)
    {
        var now = time.GetUtcNow();
        return GetTable().InsertGetId(database, BuildDatabaseRecord(queue, payload, availableAt ?? now.AddSeconds(delay).ToUnixTimeSeconds(), attempts), transaction: transaction);
    }
    protected virtual IReadOnlyDictionary<string, object?> BuildDatabaseRecord(string queue, string payload, long availableAt, int attempts = 0)
        => new Dictionary<string, object?> { ["queue"] = queue, ["attempts"] = attempts, ["reserved_at"] = null,
            ["available_at"] = availableAt, ["created_at"] = time.GetUtcNow().ToUnixTimeSeconds(), ["payload"] = payload };
    private DatabaseJob Job(DatabaseJobRecord record, string? queue = null) => new(this, record, ConnectionName, value => { events?.DispatchEvent(value); }, queue);
    private static DatabaseJobRecord ReadRecord(IReadOnlyDictionary<string, object?> row) => new(Convert.ToInt64(row["id"], CultureInfo.InvariantCulture), (string)row["queue"]!, (string)row["payload"]!,
        Convert.ToInt32(row["attempts"], CultureInfo.InvariantCulture), row["reserved_at"] is null ? null : Convert.ToInt64(row["reserved_at"], CultureInfo.InvariantCulture),
        Convert.ToInt64(row["available_at"], CultureInfo.InvariantCulture), Convert.ToInt64(row["created_at"], CultureInfo.InvariantCulture));
    private static bool IsConcurrencyError(Exception error) => error is DbException { SqlState: "40001" } ||
        new[] { "Deadlock found when trying to get lock", "deadlock detected", "The database file is locked", "database is locked", "database table is locked", "A table in the database is locked", "has been chosen as the deadlock victim", "Lock wait timeout exceeded; try restarting transaction", "WSREP detected deadlock/conflict and aborted the transaction. Try restarting the transaction", "Record has changed since last read in table" }
            .Any(message => error.Message.Contains(message, StringComparison.Ordinal));
}

public sealed class DatabaseJob : QueueJob
{
    private readonly DatabaseQueue database;
    private readonly string queue;
    private IServiceProvider? executionServices;
    internal DatabaseJob(DatabaseQueue database, DatabaseJobRecord record, string? connection, Action<Events.JobFailed> dispatchFailed, string? queue = null)
        : base(new(), record.Payload, connection, _ => { }, dispatchFailed) { this.database = database; Record = record; this.queue = queue ?? record.Queue; }
    public DatabaseJobRecord Record { get; }
    public override string Id => Record.Id.ToString(CultureInfo.InvariantCulture);
    public override string Queue => queue;
    public override int Attempts => Record.Attempts;
    internal override void PrepareForExecution(IServiceProvider services) => executionServices = services;
    public override ValueTask FireAsync(IServiceProvider services)
    {
        executionServices = services;
        return DatabaseQueue.IsObjectCommand(this) ? new CallQueuedHandler(services).CallAsync(this, database.RestoreCommand(this, services)) : services.GetRequiredService<QueueHandlerRegistry>().FireAsync(this, services);
    }
    protected override void OnFailed(Exception? error)
    {
        if (executionServices is not { } provider) return;
        var context = SynchronizationContext.Current;
        try { SynchronizationContext.SetSynchronizationContext(null); (DatabaseQueue.IsObjectCommand(this) ? new CallQueuedHandler(provider).FailedAsync(database.RestoreCommand(this, provider), error, this) : provider.GetRequiredService<QueueHandlerRegistry>().FailedAsync(this, error, provider)).AsTask().GetAwaiter().GetResult(); }
        finally { SynchronizationContext.SetSynchronizationContext(context); }
    }
    public override object? Backoff => Payload.GetValueOrDefault("backoff") ?? Payload.GetValueOrDefault("delay");
    public override Dictionary<string, object?> Payload
    {
        get
        {
            using var json = JsonDocument.Parse(RawBody);
            return json.RootElement.EnumerateObject().ToDictionary(property => property.Name, property => Read(property.Value), StringComparer.Ordinal);
        }
    }
    public override void Delete() { base.Delete(); database.DeleteReserved(Queue, Record.Id); }
    public override void Release(object? delay) { base.Release(delay); database.DeleteAndRelease(Queue, this, delay is null ? 0 : Convert.ToDouble(delay, CultureInfo.InvariantCulture)); }
    private static object? Read(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => null, JsonValueKind.True => true, JsonValueKind.False => false, JsonValueKind.String => value.GetString(),
        JsonValueKind.Number => value.TryGetInt64(out var integer) ? (object)integer : value.GetDouble(),
        JsonValueKind.Array => value.EnumerateArray().Select(Read).ToArray(),
        JsonValueKind.Object => value.EnumerateObject().ToDictionary(field => field.Name, field => Read(field.Value), StringComparer.Ordinal),
        _ => null
    };
}
