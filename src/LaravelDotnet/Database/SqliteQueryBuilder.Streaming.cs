using System.Data.Common;

namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    public IEnumerable<IReadOnlyDictionary<string, object?>> Cursor(DbConnection connection, DbTransaction? transaction = null)
    {
        ArgumentNullException.ThrowIfNull(connection);
        columns ??= ["*"];
        return ReadCursor(connection, transaction);
    }

    private IEnumerable<IReadOnlyDictionary<string, object?>> ReadCursor(DbConnection connection, DbTransaction? transaction)
    {
        using var command = CreateCommand(connection, transaction);
        using var reader = command.ExecuteReader();
        var names = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray();
        while (reader.Read()) yield return ReadRow(reader, names, removeGroupLimitKey: false);
    }
}
