namespace LaravelDotnet.Database;

public sealed class SqliteForeignKeyDefinition
{
    private readonly string[] columns;
    private string[]? references;
    private string? table;
    private string? onDelete;
    private string? onUpdate;

    internal SqliteForeignKeyDefinition(string[] columns)
    {
        this.columns = Validate(columns);
    }

    public SqliteForeignKeyDefinition References(params string[] columns) { references = Validate(columns); return this; }
    public SqliteForeignKeyDefinition On(string table) { ArgumentException.ThrowIfNullOrEmpty(table); this.table = table; return this; }
    public SqliteForeignKeyDefinition OnDelete(string action) { onDelete = Action(action); return this; }
    public SqliteForeignKeyDefinition OnUpdate(string action) { onUpdate = Action(action); return this; }
    public SqliteForeignKeyDefinition CascadeOnDelete() => OnDelete("cascade");
    public SqliteForeignKeyDefinition CascadeOnUpdate() => OnUpdate("cascade");
    public SqliteForeignKeyDefinition RestrictOnDelete() => OnDelete("restrict");
    public SqliteForeignKeyDefinition NullOnDelete() => OnDelete("set null");

    internal string Compile()
    {
        if (table is null || references is null || columns.Length != references.Length)
            throw new InvalidOperationException("A foreign key requires a table and matching referenced columns.");
        var sql = "foreign key (" + string.Join(", ", columns.Select(Quote)) + ") references " + Quote(table) +
            " (" + string.Join(", ", references.Select(Quote)) + ")";
        if (onDelete is not null) sql += " on delete " + onDelete;
        if (onUpdate is not null) sql += " on update " + onUpdate;
        return sql;
    }

    private static string[] Validate(string[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Length == 0) throw new ArgumentException("At least one column is required.", nameof(values));
        Array.ForEach(values, value => ArgumentException.ThrowIfNullOrEmpty(value));
        return values.ToArray();
    }

    private static string Action(string action) => action?.ToLowerInvariant() switch
    {
        "cascade" => "cascade",
        "restrict" => "restrict",
        "set null" => "set null",
        "set default" => "set default",
        "no action" => "no action",
        _ => throw new ArgumentException("Expected a SQLite referential action.", nameof(action))
    };

    private static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
}
