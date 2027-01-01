using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using LaravelDotnet.Database;
using LaravelDotnet.Support;

namespace LaravelDotnet.Queue.Failed;

public sealed record FailedJob(object? Id, string Connection, string Queue, string Payload, string Exception, DateTimeOffset FailedAt);

/// <summary>SQLite failed-job persistence on an application-owned connection.</summary>
public class DatabaseFailedJobProvider(DbConnection database, string table = "failed_jobs", TimeProvider? clock = null) : IFailedJobProvider, ICountableFailedJobProvider, IPrunableFailedJobProvider
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    protected virtual bool UsesUuid => false;
    private string IdColumn => UsesUuid ? "uuid" : "id";
    public SqliteQueryBuilder GetTable() => new(table);
    public void CreateRepository()
    {
        using var command = database.CreateCommand();
        command.CommandText = "CREATE TABLE IF NOT EXISTS \"" + table.Replace("\"", "\"\"") + "\" (id INTEGER PRIMARY KEY AUTOINCREMENT," + (UsesUuid ? "uuid TEXT NOT NULL UNIQUE," : "") + "connection TEXT NOT NULL,queue TEXT NOT NULL,payload TEXT NOT NULL,exception TEXT NOT NULL,failed_at TEXT NOT NULL)";
        command.ExecuteNonQuery();
    }
    public object Log(string connection, string queue, string payload, Exception exception)
    {
        var values = new Dictionary<string, object?> { ["connection"] = connection, ["queue"] = queue, ["payload"] = payload, ["exception"] = exception.ToString(), ["failed_at"] = Stamp(time.GetUtcNow()) };
        if (UsesUuid)
        {
            using var json = JsonDocument.Parse(payload); var uuid = json.RootElement.GetProperty("uuid");
            values["uuid"] = uuid.ValueKind == JsonValueKind.String ? uuid.GetString() : uuid.ValueKind == JsonValueKind.Null ? null : uuid.GetRawText();
            GetTable().Insert(database, values); return values["uuid"]!;
        }
        return GetTable().InsertGetId(database, values);
    }
    public IReadOnlyList<object?> Ids(string? queue = null)
    {
        var query = OrderedTable(); if (queue is not null) query.Where("queue", queue);
        return query.Get(database).Select(row => UsesUuid || row[IdColumn] is long or int ? row[IdColumn] : (object?)DataString.Read(row[IdColumn], false)).ToArray();
    }
    public IReadOnlyList<FailedJob> All() => OrderedTable().Get(database).Select(Read).ToArray();
    public FailedJob? Find(object? id) => GetTable().Where(IdColumn, id).Get(database).FirstOrDefault() is { } row ? Read(row) : null;
    public bool Forget(object? id) => GetTable().Where(IdColumn, id).Delete(database) > 0;
    public void Flush(double? hours = null, string? queue = null)
    {
        var query = GetTable(); if (hours is not null && hours != 0) query.Where("failed_at", "<=", Stamp(time.GetUtcNow().AddHours(-hours.Value)));
        if (queue is not null) query.Where("queue", queue); query.Delete(database);
    }
    public long Prune(DateTimeOffset before)
    {
        long total = 0; int deleted;
        do { deleted = GetTable().Where("failed_at", "<", Stamp(before)).Limit(1000).Delete(database); total += deleted; } while (deleted != 0);
        return total;
    }
    public long Count(string? connection = null, string? queue = null)
    {
        var query = GetTable(); if (Arr.Truthy(connection)) query.Where("connection", connection); if (Arr.Truthy(queue)) query.Where("queue", queue);
        return query.Count(database);
    }
    private SqliteQueryBuilder OrderedTable()
    {
        if (UsesUuid)
        {
            using var schema = database.CreateCommand(); schema.CommandText = "SELECT COUNT(*) FROM pragma_table_info($table) WHERE name='id'";
            var parameter = schema.CreateParameter(); parameter.ParameterName = "$table"; parameter.Value = table; schema.Parameters.Add(parameter);
            if (Convert.ToInt64(schema.ExecuteScalar(), CultureInfo.InvariantCulture) == 0) return GetTable().OrderByRaw("'id' desc");
        }
        return GetTable().OrderBy("id", "desc");
    }
    private FailedJob Read(IReadOnlyDictionary<string, object?> row) => new(row[IdColumn]!, Text(row["connection"]), Text(row["queue"]), Text(row["payload"]), Text(row["exception"]), DateTimeOffset.Parse(Text(row["failed_at"]), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal));
    private static string Text(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
    private static string Stamp(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
}

public sealed class DatabaseUuidFailedJobProvider(DbConnection database, string table = "failed_jobs", TimeProvider? clock = null) : DatabaseFailedJobProvider(database, table, clock)
{ protected override bool UsesUuid => true; }
