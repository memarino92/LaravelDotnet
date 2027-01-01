using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using LaravelDotnet.Database;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue;

public sealed record InspectedJob(string? Uuid, string? Queue, string? Name, int Attempts, JsonElement Payload, DateTimeOffset? CreatedAt)
{
    public static InspectedJob FromPayload(string payload, int? attempts = null, string? queue = null)
    {
        using var document = JsonDocument.Parse(payload);
        var value = document.RootElement.Clone();
        string? Text(string key) => value.TryGetProperty(key, out var field) && field.ValueKind != JsonValueKind.Null ? field.GetString() : null;
        return new(Text("uuid"), queue, Text("displayName"), attempts ?? (value.TryGetProperty("attempts", out var count) ? count.GetInt32() : 0), value,
            value.TryGetProperty("createdAt", out var created) && created.ValueKind != JsonValueKind.Null ? DateTimeOffset.FromUnixTimeSeconds(created.GetInt64()) : null);
    }
}

/// <summary>SQLite queue storage on an application-owned connection.</summary>
public partial class DatabaseQueue(DbConnection database, string table = "jobs", string defaultQueue = "default", TimeProvider? clock = null, int retryAfter = 60, LaravelDotnet.Events.EventDispatcher? events = null, IQueueCommandCodec? codec = null,
    bool dispatchAfterCommit = false, IQueueTransactions? transactions = null, IServiceProvider? services = null, LaravelDotnet.Encryption.IEncrypter? encrypter = null, QueueRoutes? routes = null) : IQueue, IQueueConnection, IQueueConsumer, IQueueCommandCodecProvider
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    public SqliteQueryBuilder GetTable() => new(table);
    public IQueueCommandCodec CommandCodec => RequireCodec();
    public string GetQueue(string? queue = null)
    {
        var selected = Arr.Truthy(queue) ? queue! : defaultQueue;
        return (routes ?? services?.GetService<QueueRoutes>())?.ForwardedQueue(selected, ConnectionName) ?? selected;
    }
    public void CreateRepository()
    {
        using var command = database.CreateCommand();
        command.Transaction = ActiveTransaction;
        command.CommandText = "CREATE TABLE IF NOT EXISTS \"" + table.Replace("\"", "\"\"") + "\" (id INTEGER PRIMARY KEY AUTOINCREMENT,queue TEXT NOT NULL,payload TEXT NOT NULL,attempts INTEGER NOT NULL,reserved_at INTEGER NULL,available_at INTEGER NOT NULL,created_at INTEGER NOT NULL)";
        command.ExecuteNonQuery();
    }
    public long Size(string? queue = null) => ForQueue(queue).Count(database, transaction: ActiveTransaction);
    public long PendingSize(string? queue = null) => State(ForQueue(queue), "pending").Count(database, transaction: ActiveTransaction);
    public long DelayedSize(string? queue = null) => State(ForQueue(queue), "delayed").Count(database, transaction: ActiveTransaction);
    public long ReservedSize(string? queue = null) => State(ForQueue(queue), "reserved").Count(database, transaction: ActiveTransaction);
    public long TotalSize() => GetTable().Count(database, transaction: ActiveTransaction);
    public long TotalPendingSize() => State(GetTable(), "pending").Count(database, transaction: ActiveTransaction);
    public long TotalDelayedSize() => State(GetTable(), "delayed").Count(database, transaction: ActiveTransaction);
    public long TotalReservedSize() => State(GetTable(), "reserved").Count(database, transaction: ActiveTransaction);
    public IReadOnlyList<InspectedJob> PendingJobs(string? queue = null) => Inspect(State(ForQueue(queue), "pending"));
    public IReadOnlyList<InspectedJob> DelayedJobs(string? queue = null) => Inspect(State(ForQueue(queue), "delayed"));
    public IReadOnlyList<InspectedJob> ReservedJobs(string? queue = null) => Inspect(State(ForQueue(queue), "reserved"));
    public IReadOnlyList<InspectedJob> AllPendingJobs() => Inspect(State(GetTable(), "pending"));
    public IReadOnlyList<InspectedJob> AllDelayedJobs() => Inspect(State(GetTable(), "delayed"));
    public IReadOnlyList<InspectedJob> AllReservedJobs() => Inspect(State(GetTable(), "reserved"));
    private SqliteQueryBuilder ForQueue(string? queue) => GetTable().Where("queue", GetQueue(queue));
    private SqliteQueryBuilder State(SqliteQueryBuilder query, string state) => state == "reserved" ? query.WhereNotNull("reserved_at") : query.WhereNull("reserved_at").Where("available_at", state == "pending" ? "<=" : ">", time.GetUtcNow().ToUnixTimeSeconds());
    private IReadOnlyList<InspectedJob> Inspect(SqliteQueryBuilder query) => query.Get(database, transaction: ActiveTransaction).Select(row => InspectedJob.FromPayload((string)row["payload"]!, Convert.ToInt32(row["attempts"], CultureInfo.InvariantCulture), (string)row["queue"]!)).ToArray();
}
