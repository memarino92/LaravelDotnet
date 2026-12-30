using System.Data.Common;

namespace LaravelDotnet.Database;

public sealed class SqliteMigrator(DbConnection connection, string repositoryTable = "migrations")
{
    public IReadOnlyList<string> Rollback(IEnumerable<Migration> migrations, int steps = 0)
    {
        ArgumentNullException.ThrowIfNull(migrations);
        ArgumentOutOfRangeException.ThrowIfNegative(steps);
        var available = migrations.ToDictionary(migration => migration.Name, StringComparer.Ordinal);
        var repository = new SqliteMigrationRepository(connection, repositoryTable);
        if (!repository.RepositoryExists()) return [];
        var records = steps == 0 ? repository.GetLast() : repository.GetMigrations(steps);
        var rolledBack = new List<string>();
        foreach (var record in records)
        {
            if (!available.TryGetValue(record.Migration, out var migration)) continue;
            ArgumentNullException.ThrowIfNull(migration.Down);
            using var transaction = connection.BeginTransaction();
            var history = new SqliteMigrationRepository(connection, repositoryTable, transaction);
            if (!history.GetRan().Contains(migration.Name, StringComparer.Ordinal)) continue;
            migration.Down(connection, transaction);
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
            migration.Up(connection, transaction);
            history.Log(migration.Name, batch);
            transaction.Commit();
            applied.Add(migration.Name);
            if (step) batch = checked(batch + 1);
        }
        return applied;
    }
}
