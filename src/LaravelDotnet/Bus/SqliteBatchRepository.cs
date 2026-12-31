using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.Json;
using LaravelDotnet.Encryption;
using LaravelDotnet.Support;

namespace LaravelDotnet.Bus;

public interface IBatchRepository : IBatchLookup
{
    IReadOnlyList<Batch> Get(int limit = 50, string? before = null);
    Batch Store(string name = "", IReadOnlyDictionary<string, object?>? options = null);
    void IncrementTotalJobs(string batchId, long amount);
    UpdatedBatchJobCounts DecrementPendingJobs(string batchId, string jobId);
    UpdatedBatchJobCounts IncrementFailedJobs(string batchId, string jobId);
    void MarkAsFinished(string batchId);
    void Cancel(string batchId);
    void Delete(string batchId);
    T Transaction<T>(Func<T> callback);
    void RollBack();
}
public interface IPrunableBatchRepository : IBatchRepository
{
    long Prune(DateTimeOffset before);
    long PruneUnfinished(DateTimeOffset before);
    long PruneCancelled(DateTimeOffset before);
}
public interface IBatchOptionsSerializer
{
    byte[] Serialize(IReadOnlyDictionary<string, object?> options);
    IReadOnlyDictionary<string, object?> Deserialize(ReadOnlySpan<byte> data);
}
/// <summary>PHP scalar/array option storage with stable named callback references.</summary>
public sealed class PhpBatchOptionsSerializer : IBatchOptionsSerializer
{
    public byte[] Serialize(IReadOnlyDictionary<string, object?> options) => PhpSerialization.Serialize(BatchCallbackStorage.Encode(options));
    public IReadOnlyDictionary<string, object?> Deserialize(ReadOnlySpan<byte> data)
    {
        try
        {
            return BatchCallbackStorage.Decode(PhpSerialization.Deserialize(data)) is PhpValueArray array
                ? array.ToDictionary(pair => Convert.ToString(pair.Key, CultureInfo.InvariantCulture)!, pair => pair.Value, StringComparer.Ordinal)
                : throw new InvalidDataException("Stored batch options must contain a PHP array.");
        }
        catch (Exception error) when (error is ArgumentException or FormatException or OverflowException)
        { throw new InvalidDataException("Stored batch options are malformed.", error); }
    }
}

/// <summary>Durable SQLite batch metadata and atomic job counters over an application-owned connection.</summary>
public sealed class SqliteBatchRepository : IPrunableBatchRepository
{
    private DbConnection connection;
    private readonly IServiceProvider? services;
    private readonly string table;
    private readonly TimeProvider clock;
    private readonly Func<string> createId;
    private readonly IBatchOptionsSerializer serializer;
    private readonly Lock gate = new();
    private DbTransaction? transaction;
    private bool rolledBack;
    public SqliteBatchRepository(DbConnection connection, string tableName = "job_batches", TimeProvider? clock = null,
        Func<string>? createId = null, IBatchOptionsSerializer? serializer = null, IServiceProvider? services = null)
    {
        ArgumentNullException.ThrowIfNull(connection); ArgumentException.ThrowIfNullOrEmpty(tableName);
        this.services = services; this.connection = connection; table = "\"" + tableName.Replace("\"", "\"\"") + "\"";
        this.clock = clock ?? TimeProvider.System; this.createId = createId ?? (() => Guid.CreateVersion7().ToString());
        this.serializer = serializer ?? new PhpBatchOptionsSerializer();
    }
    public DbConnection GetConnection() => connection;
    public void SetConnection(DbConnection value)
    {
        ArgumentNullException.ThrowIfNull(value);
        lock (gate) { if (transaction is not null) throw new InvalidOperationException("Cannot replace the batch connection during a transaction."); connection = value; }
    }
    public void CreateRepository()
    {
        lock (gate) Execute($"CREATE TABLE {table} (id TEXT PRIMARY KEY, name TEXT NOT NULL, total_jobs INTEGER NOT NULL, pending_jobs INTEGER NOT NULL, failed_jobs INTEGER NOT NULL, failed_job_ids TEXT NOT NULL, options BLOB, created_at INTEGER NOT NULL, cancelled_at INTEGER, finished_at INTEGER)");
    }
    public Batch Store(string name = "", IReadOnlyDictionary<string, object?>? options = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        lock (gate)
        {
            var id = createId(); var bytes = serializer.Serialize(options ?? new Dictionary<string, object?>());
            Execute($"INSERT INTO {table} (id,name,total_jobs,pending_jobs,failed_jobs,failed_job_ids,options,created_at,cancelled_at,finished_at) VALUES (@id,@name,0,0,0,'[]',@options,@created,NULL,NULL)", ("@id", id), ("@name", name), ("@options", bytes), ("@created", clock.GetUtcNow().ToUnixTimeSeconds()));
            return Find(id)!;
        }
    }
    public Batch? Find(string batchId)
    {
        ArgumentNullException.ThrowIfNull(batchId);
        lock (gate) { using var command = Command($"SELECT * FROM {table} WHERE id=@id", ("@id", batchId)); using var reader = command.ExecuteReader(); return reader.Read() ? Read(reader) : null; }
    }
    public IReadOnlyList<Batch> Get(int limit = 50, string? before = null)
    {
        lock (gate)
        {
            var filter = before is not (null or "" or "0");
            using var command = Command($"SELECT * FROM {table}" + (filter ? " WHERE id < @before" : "") + " ORDER BY id DESC LIMIT @limit", ("@before", before), ("@limit", Math.Max(-1, limit)));
            using var reader = command.ExecuteReader(); var values = new List<Batch>(); while (reader.Read()) values.Add(Read(reader)); return values;
        }
    }
    public void IncrementTotalJobs(string batchId, long amount)
    { lock (gate) Execute($"UPDATE {table} SET total_jobs=total_jobs+@amount,pending_jobs=pending_jobs+@amount,finished_at=NULL WHERE id=@id", ("@id", batchId), ("@amount", amount)); }
    public UpdatedBatchJobCounts DecrementPendingJobs(string batchId, string jobId) => UpdateCounts(batchId, jobId, false);
    public UpdatedBatchJobCounts IncrementFailedJobs(string batchId, string jobId) => UpdateCounts(batchId, jobId, true);
    private UpdatedBatchJobCounts UpdateCounts(string batchId, string jobId, bool failure)
    {
        ArgumentNullException.ThrowIfNull(jobId);
        return Transaction(() =>
        {
            var batch = Find(batchId) ?? throw new KeyNotFoundException($"Batch [{batchId}] was not found.");
            var pending = failure ? batch.PendingJobs : checked(batch.PendingJobs - 1);
            var failed = failure ? checked(batch.FailedJobs + 1) : batch.FailedJobs;
            var ids = failure ? batch.FailedJobIds.Append(jobId).Distinct(StringComparer.Ordinal).ToArray() : batch.FailedJobIds.Where(id => id != jobId).ToArray();
            Execute($"UPDATE {table} SET pending_jobs=@pending,failed_jobs=@failed,failed_job_ids=@ids WHERE id=@id", ("@pending", pending), ("@failed", failed), ("@ids", JsonSerializer.Serialize(ids)), ("@id", batchId));
            return new UpdatedBatchJobCounts(pending, failed);
        });
    }
    public void MarkAsFinished(string batchId)
    { lock (gate) Execute($"UPDATE {table} SET finished_at=@now WHERE id=@id", ("@now", clock.GetUtcNow().ToUnixTimeSeconds()), ("@id", batchId)); }
    public void Cancel(string batchId)
    { lock (gate) Execute($"UPDATE {table} SET cancelled_at=@now,finished_at=@now WHERE id=@id", ("@now", clock.GetUtcNow().ToUnixTimeSeconds()), ("@id", batchId)); }
    public void Delete(string batchId) { lock (gate) Execute($"DELETE FROM {table} WHERE id=@id", ("@id", batchId)); }
    public long Prune(DateTimeOffset before) => PruneWhere("finished_at IS NOT NULL AND finished_at < @before", before);
    public long PruneUnfinished(DateTimeOffset before) => PruneWhere("finished_at IS NULL AND created_at < @before", before);
    public long PruneCancelled(DateTimeOffset before) => PruneWhere("cancelled_at IS NOT NULL AND created_at < @before", before);
    private long PruneWhere(string where, DateTimeOffset before)
    {
        lock (gate)
        {
            long total = 0; int deleted;
            do { deleted = Execute($"DELETE FROM {table} WHERE id IN (SELECT id FROM {table} WHERE {where} LIMIT 1000)", ("@before", before.ToUnixTimeSeconds())); total += deleted; } while (deleted != 0);
            return total;
        }
    }
    public T Transaction<T>(Func<T> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        lock (gate)
        {
            if (transaction is not null)
            {
                var active = transaction; var savepoint = "batch_" + Guid.NewGuid().ToString("N"); active.Save(savepoint);
                try { var result = callback(); if (!rolledBack) active.Release(savepoint); return result; }
                catch { if (!rolledBack) { active.Rollback(savepoint); active.Release(savepoint); } throw; }
            }
            using var owned = connection.BeginTransaction(); transaction = owned; rolledBack = false;
            try { var result = callback(); if (!rolledBack) owned.Commit(); return result; }
            catch { if (!rolledBack) owned.Rollback(); throw; }
            finally { transaction = null; rolledBack = false; }
        }
    }
    public void RollBack() { lock (gate) { if (transaction is not null && !rolledBack) { transaction.Rollback(); rolledBack = true; } } }
    private DbCommand Command(string sql, params (string Name, object? Value)[] values)
    {
        if (rolledBack) throw new InvalidOperationException("The batch transaction has been rolled back.");
        var command = connection.CreateCommand(); command.Transaction = transaction; command.CommandText = sql;
        foreach (var (name, value) in values) { var parameter = command.CreateParameter(); parameter.ParameterName = name; parameter.Value = value ?? DBNull.Value; command.Parameters.Add(parameter); }
        return command;
    }
    private int Execute(string sql, params (string Name, object? Value)[] values) { using var command = Command(sql, values); return command.ExecuteNonQuery(); }
    private Batch Read(DbDataReader row)
    {
        long Number(string key) => Convert.ToInt64(row[key], CultureInfo.InvariantCulture);
        DateTimeOffset? Date(string key) => row[key] is DBNull ? null : DateTimeOffset.FromUnixTimeSeconds(Number(key));
        var raw = row["options"]; var options = serializer.Deserialize(raw is DBNull ? [] : raw is byte[] bytes ? bytes : Encoding.UTF8.GetBytes((string)raw));
        return new Batch((string)row["id"], (string)row["name"], Number("total_jobs"), Number("pending_jobs"), Number("failed_jobs"),
            JsonSerializer.Deserialize<string[]>((string)row["failed_job_ids"]), options, Date("created_at"), Date("cancelled_at"), Date("finished_at"), repository: this, services: services);
    }
}
