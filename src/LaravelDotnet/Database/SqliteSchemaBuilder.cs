using System.Data.Common;

namespace LaravelDotnet.Database;

public sealed class SqliteSchemaBuilder(DbConnection connection, DbTransaction? transaction = null)
{
    public bool HasTable(string table) => HasObject(table, "table");
    public bool HasView(string view) => HasObject(view, "view");

    private bool HasObject(string name, string type)
    {
        var (schema, table) = Parse(name);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"select exists(select 1 from \"{schema.Replace("\"", "\"\"")}\".sqlite_schema where type = @type and name = @name collate nocase)";
        AddParameter(command, "@type", type);
        AddParameter(command, "@name", table);
        return Convert.ToBoolean(command.ExecuteScalar());
    }

    public IReadOnlyList<string> GetColumnListing(string table)
    {
        var (schema, name) = Parse(table);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "select name from pragma_table_xinfo(@name, @schema) order by cid";
        AddParameter(command, "@name", name);
        AddParameter(command, "@schema", schema);
        using var reader = command.ExecuteReader();
        var columns = new List<string>();
        while (reader.Read()) columns.Add(reader.GetString(0));
        return columns;
    }

    public bool HasColumn(string table, string column) =>
        GetColumnListing(table).Contains(column, StringComparer.OrdinalIgnoreCase);

    public bool HasColumns(string table, IEnumerable<string> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var available = GetColumnListing(table).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return columns.All(available.Contains);
    }

    private static (string Schema, string Table) Parse(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        var separator = name.IndexOf('.');
        return separator < 0 ? ("main", name) : (name[..separator], name[(separator + 1)..]);
    }

    private static void AddParameter(DbCommand command, string name, string value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
