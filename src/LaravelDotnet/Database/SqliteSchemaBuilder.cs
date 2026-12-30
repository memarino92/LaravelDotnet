using System.Data.Common;

namespace LaravelDotnet.Database;

public sealed class SqliteSchemaBuilder(DbConnection connection, DbTransaction? transaction = null)
{
    public void Create(string table, Action<SqliteBlueprint> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var blueprint = new SqliteBlueprint();
        configure(blueprint);
        var (schema, name) = Parse(table);
        var create = "create table " + WrapTable(table) + " (" + blueprint.Compile() + ")";
        ExecuteStatements(new[] { create }.Concat(blueprint.CompileIndexes(schema, name)).ToArray());
    }

    public void Table(string table, Action<SqliteBlueprint> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var blueprint = new SqliteBlueprint();
        configure(blueprint);
        var target = WrapTable(table);
        var (schema, name) = Parse(table);
        var statements = blueprint.CompileAddColumns().Select(column => "alter table " + target + " add column " + column)
            .Concat(blueprint.CompileIndexes(schema, name)).ToArray();
        ExecuteStatements(statements);
    }

    private void ExecuteStatements(IReadOnlyList<string> statements)
    {
        if (statements.Count == 0) return;
        using var ownedTransaction = transaction is null ? connection.BeginTransaction() : null;
        var active = transaction ?? ownedTransaction!;
        var savepoint = "schema_" + Guid.NewGuid().ToString("N");
        active.Save(savepoint);
        try
        {
            foreach (var sql in statements)
            {
                using var command = connection.CreateCommand();
                command.Transaction = active;
                command.CommandText = sql;
                command.ExecuteNonQuery();
            }
            active.Release(savepoint);
            ownedTransaction?.Commit();
        }
        catch
        {
            active.Rollback(savepoint);
            active.Release(savepoint);
            throw;
        }
    }

    public void RenameColumn(string table, string from, string to)
    {
        ArgumentException.ThrowIfNullOrEmpty(from);
        ArgumentException.ThrowIfNullOrEmpty(to);
        Execute("alter table " + WrapTable(table) + " rename column " + Quote(from) + " to " + Quote(to));
    }

    public void DropColumns(string table, params string[] columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var target = WrapTable(table);
        var statements = columns.Select(column =>
        {
            ArgumentException.ThrowIfNullOrEmpty(column);
            return "alter table " + target + " drop column " + Quote(column);
        }).ToArray();
        ExecuteStatements(statements);
    }

    public void DropIndex(string name)
    {
        var (schema, index) = Parse(name);
        Execute("drop index " + Quote(schema) + "." + Quote(index));
    }

    public void Drop(string table) => Execute("drop table " + WrapTable(table));

    public void DropIfExists(string table) => Execute("drop table if exists " + WrapTable(table));

    public void Rename(string from, string to)
    {
        ArgumentException.ThrowIfNullOrEmpty(to);
        Execute("alter table " + WrapTable(from) + " rename to " + Quote(to));
    }

    private void Execute(string sql)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static string WrapTable(string table)
    {
        var (schema, name) = Parse(table);
        return Quote(schema) + "." + Quote(name);
    }

    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"") + "\"";

    public bool HasTable(string table) => HasObject(table, "table");
    public bool HasView(string view) => HasObject(view, "view");

    public IReadOnlyList<SqliteSchemaObject> GetTables(string? schema = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "select name, \"schema\" from pragma_table_list where type in ('table', 'virtual') and substr(name, 1, 7) <> 'sqlite_'";
        if (schema is not null)
        {
            command.CommandText += " and \"schema\" = @schema";
            AddParameter(command, "@schema", schema);
        }
        command.CommandText += " order by \"schema\", name";
        using var reader = command.ExecuteReader();
        var tables = new List<SqliteSchemaObject>();
        while (reader.Read()) tables.Add(new(reader.GetString(0), reader.GetString(1)));
        return tables;
    }

    public IReadOnlyList<string> GetTableListing(string? schema = null, bool schemaQualified = true) =>
        GetTables(schema).Select(table => schemaQualified ? table.Schema + "." + table.Name : table.Name).ToArray();

    public IReadOnlyList<SqliteSchemaObject> GetViews(string schema = "main")
    {
        ArgumentException.ThrowIfNullOrEmpty(schema);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "select name, sql from " + Quote(schema) + ".sqlite_schema where type = 'view' order by name";
        using var reader = command.ExecuteReader();
        var views = new List<SqliteSchemaObject>();
        while (reader.Read()) views.Add(new(reader.GetString(0), schema, reader.IsDBNull(1) ? null : reader.GetString(1)));
        return views;
    }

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

    public IReadOnlyList<SqliteIndex> GetIndexes(string table)
    {
        var (schema, name) = Parse(table);
        var entries = new List<(string Name, bool Unique, bool Primary)>();
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "select name, \"unique\", origin from pragma_index_list(@name, @schema) order by name";
            AddParameter(command, "@name", name);
            AddParameter(command, "@schema", schema);
            using var reader = command.ExecuteReader();
            while (reader.Read()) entries.Add((reader.GetString(0), reader.GetInt32(1) != 0, reader.GetString(2) == "pk"));
        }
        var indexes = new List<SqliteIndex>();
        foreach (var entry in entries)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "select name from pragma_index_info(@name, @schema) order by seqno";
            AddParameter(command, "@name", entry.Name);
            AddParameter(command, "@schema", schema);
            using var reader = command.ExecuteReader();
            var fields = new List<string>();
            while (reader.Read())
                if (!reader.IsDBNull(0)) fields.Add(reader.GetString(0));
            indexes.Add(new(entry.Name.ToLowerInvariant(), fields.AsReadOnly(), entry.Unique, entry.Primary));
        }
        if (!entries.Any(entry => entry.Primary))
        {
            var primary = GetColumns(table).Where(column => column.PrimaryKeyPosition > 0)
                .OrderBy(column => column.PrimaryKeyPosition).Select(column => column.Name).ToArray();
            if (primary.Length > 0) indexes.Add(new("primary", primary, true, true));
        }
        return indexes;
    }

    public bool HasIndex(string table, string name, string? type = null) =>
        GetIndexes(table).Any(index => string.Equals(index.Name, name, StringComparison.OrdinalIgnoreCase) && MatchesType(index, type));

    public bool HasIndex(string table, IEnumerable<string> columns, string? type = null)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var names = columns.ToArray();
        return GetIndexes(table).Any(index => index.Columns.SequenceEqual(names) && MatchesType(index, type));
    }

    public IReadOnlyList<SqliteForeignKey> GetForeignKeys(string table)
    {
        var (schema, name) = Parse(table);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "select id, seq, \"table\", \"from\", \"to\", on_update, on_delete from pragma_foreign_key_list(@name, @schema) order by id, seq";
        AddParameter(command, "@name", name);
        AddParameter(command, "@schema", schema);
        using var reader = command.ExecuteReader();
        var rows = new List<(int Id, string Table, string Column, string? ForeignColumn, string Update, string Delete)>();
        while (reader.Read())
            rows.Add((reader.GetInt32(0), reader.GetString(2), reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetString(5), reader.GetString(6)));
        return rows.GroupBy(row => row.Id).Select(group =>
        {
            var first = group.First();
            return new SqliteForeignKey(group.Select(row => row.Column).ToArray(), first.Table,
                group.Select(row => row.ForeignColumn).ToArray(), first.Update.ToLowerInvariant(), first.Delete.ToLowerInvariant());
        }).ToArray();
    }

    public bool HasForeignKey(string table, IEnumerable<string> columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var names = columns.ToArray();
        return GetForeignKeys(table).Any(key => key.Columns.SequenceEqual(names));
    }

    private static bool MatchesType(SqliteIndex index, string? type) => type?.ToLowerInvariant() switch
    {
        null => true,
        "primary" => index.Primary,
        "unique" => index.Unique,
        _ => false
    };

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
