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

    public IReadOnlyList<string> GetColumnListing(string table) =>
        GetColumns(table).Select(column => column.Name).ToArray();

    public IReadOnlyList<SqliteColumn> GetColumns(string table)
    {
        var (schema, name) = Parse(table);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "select name, type, \"notnull\", dflt_value, pk, hidden from pragma_table_xinfo(@name, @schema) order by cid";
        AddParameter(command, "@name", name);
        AddParameter(command, "@schema", schema);
        using var reader = command.ExecuteReader();
        var columns = new List<SqliteColumn>();
        while (reader.Read())
        {
            var generation = reader.GetInt32(5) switch { 2 => "virtual", 3 => "stored", _ => null };
            columns.Add(new(reader.GetString(0), reader.GetString(1).ToLowerInvariant(), reader.GetInt32(2) == 0,
                reader.IsDBNull(3) ? null : reader.GetString(3), reader.GetInt32(4), generation));
        }
        return columns;
    }

    public string GetColumnType(string table, string column, bool fullDefinition = false)
    {
        var metadata = GetColumns(table).FirstOrDefault(item => string.Equals(item.Name, column, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"There is no column with name [{column}] on table [{table}].");
        return fullDefinition ? metadata.Type : metadata.TypeName;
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
