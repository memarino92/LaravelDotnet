namespace LaravelDotnet.Database;

public sealed class SqliteBlueprint
{
    private readonly List<SqliteColumnDefinition> columns = [];
    private readonly List<string> constraints = [];
    private readonly List<SqliteForeignKeyDefinition> foreignKeys = [];
    private readonly List<(string[] Columns, string? Name, bool Unique)> indexes = [];

    public void Index(IEnumerable<string> columns, string? name = null) => AddIndex(columns, name, false);
    public void Unique(IEnumerable<string> columns, string name) => AddIndex(columns, name, true);

    private void AddIndex(IEnumerable<string> columns, string? name, bool unique)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var fields = columns.ToArray();
        if (fields.Length == 0) throw new ArgumentException("An index requires columns.", nameof(columns));
        Array.ForEach(fields, field => ArgumentException.ThrowIfNullOrEmpty(field));
        indexes.Add((fields, name, unique));
    }

    internal IEnumerable<string> CompileIndexes(string schema, string table)
    {
        static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        foreach (var index in indexes)
        {
            var name = index.Name ?? (table + "_" + string.Join("_", index.Columns) + (index.Unique ? "_unique" : "_index")).ToLowerInvariant();
            ArgumentException.ThrowIfNullOrEmpty(name);
            yield return "create " + (index.Unique ? "unique " : "") + "index " + Quote(schema) + "." + Quote(name) +
                " on " + Quote(table) + " (" + string.Join(", ", index.Columns.Select(Quote)) + ")";
        }
    }

    public SqliteForeignKeyDefinition Foreign(params string[] columns)
    {
        var key = new SqliteForeignKeyDefinition(columns);
        foreignKeys.Add(key);
        return key;
    }

    public void Primary(params string[] columns) => AddConstraint("primary key", columns);
    public void Unique(params string[] columns) => AddConstraint("unique", columns);

    private void AddConstraint(string kind, string[] columns)
    {
        ArgumentNullException.ThrowIfNull(columns);
        if (columns.Length == 0) throw new ArgumentException("A constraint requires at least one column.", nameof(columns));
        var identifiers = columns.Select(column =>
        {
            ArgumentException.ThrowIfNullOrEmpty(column);
            return "\"" + column.Replace("\"", "\"\"") + "\"";
        });
        constraints.Add(kind + " (" + string.Join(", ", identifiers) + ")");
    }

    public SqliteColumnDefinition Id(string name = "id") => Integer(name).AutoIncrement();
    public SqliteColumnDefinition ForeignId(string name) => Integer(name);
    public SqliteColumnDefinition ForeignUuid(string name) => Uuid(name);
    public SqliteColumnDefinition ForeignUlid(string name) => Ulid(name);
    public SqliteColumnDefinition Integer(string name) => Add(name, "integer");
    public SqliteColumnDefinition BigInteger(string name) => Integer(name);
    public SqliteColumnDefinition TinyInteger(string name) => Integer(name);
    public SqliteColumnDefinition SmallInteger(string name) => Integer(name);
    public SqliteColumnDefinition MediumInteger(string name) => Integer(name);
    public SqliteColumnDefinition UnsignedBigInteger(string name) => Integer(name);
    public SqliteColumnDefinition Float(string name) => Add(name, "float");
    public SqliteColumnDefinition Double(string name) => Add(name, "double");
    public SqliteColumnDefinition Decimal(string name, int total = 8, int places = 2)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(total);
        ArgumentOutOfRangeException.ThrowIfNegative(places);
        if (places > total) throw new ArgumentOutOfRangeException(nameof(places));
        return Add(name, "numeric");
    }
    public SqliteColumnDefinition Char(string name, int length = 255) => String(name, length);
    public SqliteColumnDefinition MediumText(string name) => Text(name);
    public SqliteColumnDefinition LongText(string name) => Text(name);
    public SqliteColumnDefinition Json(string name) => Text(name);
    public SqliteColumnDefinition Jsonb(string name) => Text(name);
    public SqliteColumnDefinition Uuid(string name) => String(name);
    public SqliteColumnDefinition Ulid(string name) => String(name, 26);
    public SqliteColumnDefinition Date(string name) => Add(name, "date");
    public SqliteColumnDefinition Time(string name) => Add(name, "time");
    public SqliteColumnDefinition Timestamp(string name) => DateTime(name);
    public SqliteColumnDefinition Year(string name) => Integer(name);
    public void Timestamps()
    {
        Timestamp("created_at").Nullable();
        Timestamp("updated_at").Nullable();
    }
    public SqliteColumnDefinition SoftDeletes(string name = "deleted_at") => Timestamp(name).Nullable();
    public SqliteColumnDefinition String(string name, int length = 255)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
        return Add(name, "varchar");
    }
    public SqliteColumnDefinition Text(string name) => Add(name, "text");
    public SqliteColumnDefinition Boolean(string name) => Add(name, "tinyint(1)");
    public SqliteColumnDefinition DateTime(string name) => Add(name, "datetime");
    public SqliteColumnDefinition Binary(string name) => Add(name, "blob");

    private SqliteColumnDefinition Add(string name, string type)
    {
        var column = new SqliteColumnDefinition(name, type, this);
        columns.Add(column);
        return column;
    }

    internal IReadOnlyList<string> CompileAddColumns()
    {
        if (constraints.Count > 0 || foreignKeys.Count > 0)
            throw new InvalidOperationException("Adding table constraints to existing SQLite tables requires a table rebuild.");
        return columns.Select(column => column.Compile()).ToArray();
    }

    internal string Compile()
    {
        if (columns.Count == 0) throw new InvalidOperationException("A table requires at least one column.");
        return string.Join(", ", columns.Select(column => column.Compile()).Concat(constraints)
            .Concat(foreignKeys.Select(key => key.Compile())));
    }
}
