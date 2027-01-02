using System.Data.Common;

namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    /// <summary>Deletes all table rows and resets its SQLite identity sequence.</summary>
    public void Truncate(DbConnection connection, DbTransaction? transaction = null)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ApplyBeforeQueryCallbacks();
        if (HasSubquerySource || string.IsNullOrEmpty(table) || table.Contains(" as ", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Truncate requires a table source without an alias.");
        var segments = table.Split('.');
        if (segments.Length > 2 || segments.Any(string.IsNullOrEmpty))
            throw new ArgumentException("Truncate requires a table or schema.table reference.");
        var schema = segments.Length == 2 ? Quote(segments[0]) + "." : "";
        using (var sequence = connection.CreateCommand())
        {
            sequence.Transaction = transaction;
            sequence.CommandText = $"delete from {schema}sqlite_sequence where name = @name";
            AddParameter(sequence, "@name", segments[^1]);
            ExecuteStatement(sequence, connection);
        }
        using var rows = connection.CreateCommand();
        rows.Transaction = transaction;
        rows.CommandText = $"delete from {from}";
        ExecuteStatement(rows, connection);
    }
}
