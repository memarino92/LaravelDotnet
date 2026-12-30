using System.Data.Common;

namespace LaravelDotnet.Database;

public sealed class SqliteMigrator(DbConnection connection, string repositoryTable = "migrations",
    LaravelDotnet.Events.EventDispatcher? events = null)
{
    public IReadOnlyList<string> Reset(IEnumerable<Migration> migrations)
    {
        ArgumentNullException.ThrowIfNull(migrations);
        var available = migrations.ToDictionary(migration => migration.Name, StringComparer.Ordinal);
        var repository = new SqliteMigrationRepository(connection, repositoryTable);
        if (!repository.RepositoryExists()) return [];
        return RollbackNames(repository.GetRan().Reverse(), available);
    }

    public IReadOnlyList<string> Rollback(IEnumerable<Migration> migrations, int steps = 0)
    {
        ArgumentNullException.ThrowIfNull(migrations);
        ArgumentOutOfRangeException.ThrowIfNegative(steps);
        var available = migrations.ToDictionary(migration => migration.Name, StringComparer.Ordinal);
        var repository = new SqliteMigrationRepository(connection, repositoryTable);
        if (!repository.RepositoryExists()) return [];
        var records = steps == 0 ? repository.GetLast() : repository.GetMigrations(steps);
        return RollbackNames(records.Select(record => record.Migration), available);
    }

    private IReadOnlyList<string> RollbackNames(IEnumerable<string> names, IReadOnlyDictionary<string, Migration> available)
    {
        var rolledBack = new List<string>();
        foreach (var name in names)
        {
            if (!available.TryGetValue(name, out var migration)) continue;
            ArgumentNullException.ThrowIfNull(migration.Down);
            using var transaction = connection.BeginTransaction();
            var history = new SqliteMigrationRepository(connection, repositoryTable, transaction);
            if (!history.GetRan().Contains(migration.Name, StringComparer.Ordinal)) continue;
            Invoke(migration, "down", migration.Down, transaction);
            history.Delete(migration.Name);
            transaction.Commit();
            rolledBack.Add(migration.Name);
        }
        return rolledBack;
    }

    public IReadOnlyList<string> Run(IEnumerable<Migration> migrations, bool step = false)
    {
        ArgumentNullException.ThrowIfNull(migrations);
        var ordered = migrations.OrderBy(migration => migration.Name, StringComparer.Ordinal).ToArray();
        foreach (var migration in ordered)
        {
            ArgumentException.ThrowIfNullOrEmpty(migration.Name);
            ArgumentNullException.ThrowIfNull(migration.Up);
            ArgumentNullException.ThrowIfNull(migration.Down);
        }
        if (ordered.Select(migration => migration.Name).Distinct(StringComparer.Ordinal).Count() != ordered.Length)
            throw new ArgumentException("Migration names must be unique.", nameof(migrations));
        var repository = new SqliteMigrationRepository(connection, repositoryTable);
        if (!repository.RepositoryExists()) repository.CreateRepository();
        var ran = repository.GetRan().ToHashSet(StringComparer.Ordinal);
        var batch = repository.GetNextBatchNumber();
        var applied = new List<string>();
        foreach (var migration in ordered.Where(migration => !ran.Contains(migration.Name)))
        {
            using var transaction = connection.BeginTransaction();
            var history = new SqliteMigrationRepository(connection, repositoryTable, transaction);
            if (history.GetRan().Contains(migration.Name, StringComparer.Ordinal)) continue;
            Invoke(migration, "up", migration.Up, transaction);
            history.Log(migration.Name, batch);
            transaction.Commit();
            applied.Add(migration.Name);
            if (step) batch = checked(batch + 1);
        }
        return applied;
    }

    private void Invoke(Migration migration, string method, Action<DbConnection, DbTransaction> callback, DbTransaction transaction)
    {
        events?.DispatchEvent(new MigrationStarted(migration, method, migration.Name));
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        callback(connection, transaction);
        var duration = Math.Round(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds, 2);
        events?.DispatchEvent(new MigrationEnded(migration, method, migration.Name, duration));
    }
}
