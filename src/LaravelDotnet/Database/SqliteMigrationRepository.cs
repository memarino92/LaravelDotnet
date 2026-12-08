using System.Data.Common;

namespace LaravelDotnet.Database;

public sealed record MigrationRecord(long Id, string Migration, int Batch);

public sealed class SqliteMigrationRepository
{
    private readonly DbConnection connection;
    private readonly string table;
    private readonly string tableName;
    private readonly DbTransaction? transaction;

    public SqliteMigrationRepository(DbConnection connection, string tableName = "migrations", DbTransaction? transaction = null)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrEmpty(tableName);
        this.connection = connection;
        this.transaction = transaction;
        this.tableName = tableName;
        table = "\"" + tableName.Replace("\"", "\"\"") + "\"";
    }

    public bool RepositoryExists()
    {
        using var command = Command("SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = @name COLLATE NOCASE");
        Bind(command, "@name", tableName);
        return command.ExecuteScalar() is not null;
    }

    public void CreateRepository()
    {
        using var command = Command($"CREATE TABLE {table} (id INTEGER PRIMARY KEY AUTOINCREMENT, migration TEXT NOT NULL, batch INTEGER NOT NULL)");
        command.ExecuteNonQuery();
    }

    public void Log(string migration, int batch)
    {
        using var command = Command($"INSERT INTO {table} (migration, batch) VALUES (@migration, @batch)");
        Bind(command, "@migration", migration);
        Bind(command, "@batch", batch);
        command.ExecuteNonQuery();
    }

    public IReadOnlyDictionary<string, int> GetMigrationBatches()
    {
        using var command = Command($"SELECT migration, batch FROM {table} ORDER BY batch, migration");
        using var reader = command.ExecuteReader();
        var batches = new Dictionary<string, int>(StringComparer.Ordinal);
        while (reader.Read())
        {
            batches[reader.GetString(0)] = reader.GetInt32(1);
        }
        return batches;
    }

    public void DeleteRepository()
    {
        using var command = Command($"DROP TABLE {table}");
        command.ExecuteNonQuery();
    }

    public void Delete(string migration)
    {
        using var command = Command($"DELETE FROM {table} WHERE migration = @migration");
        Bind(command, "@migration", migration);
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<string> GetRan()
    {
        using var command = Command($"SELECT migration FROM {table} ORDER BY batch, migration");
        using var reader = command.ExecuteReader();
        var names = new List<string>();
        while (reader.Read()) names.Add(reader.GetString(0));
        return names;
    }

    public int? GetLastBatchNumber()
    {
        using var command = Command($"SELECT MAX(batch) FROM {table}");
        var value = command.ExecuteScalar();
        return value is DBNull or null ? null : Convert.ToInt32(value);
    }

    public int GetNextBatchNumber() => checked((GetLastBatchNumber() ?? 0) + 1);

    public IReadOnlyList<MigrationRecord> GetLast()
    {
        using var command = Command($"SELECT id, migration, batch FROM {table} WHERE batch = (SELECT MAX(batch) FROM {table}) ORDER BY migration DESC");
        return ReadRecords(command);
    }

    public IReadOnlyList<MigrationRecord> GetMigrations(int steps)
    {
        using var command = Command($"SELECT id, migration, batch FROM {table} WHERE batch >= 1 ORDER BY batch DESC, migration DESC LIMIT @steps");
        Bind(command, "@steps", steps);
        return ReadRecords(command);
    }

    public IReadOnlyList<MigrationRecord> GetMigrationsByBatch(int batch)
    {
        using var command = Command($"SELECT id, migration, batch FROM {table} WHERE batch = @batch ORDER BY migration DESC");
        Bind(command, "@batch", batch);
        return ReadRecords(command);
    }

    private static IReadOnlyList<MigrationRecord> ReadRecords(DbCommand command)
    {
        using var reader = command.ExecuteReader();
        var records = new List<MigrationRecord>();
        while (reader.Read()) records.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetInt32(2)));
        return records;
    }

    private DbCommand Command(string sql)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        return command;
    }

    private static void Bind(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
