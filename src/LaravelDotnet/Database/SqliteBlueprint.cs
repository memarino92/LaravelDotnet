namespace LaravelDotnet.Database;

public sealed class SqliteBlueprint
{
    private readonly List<SqliteColumnDefinition> columns = [];

    public SqliteColumnDefinition Id(string name = "id") => Integer(name).AutoIncrement();
    public SqliteColumnDefinition Integer(string name) => Add(name, "integer");
    public SqliteColumnDefinition BigInteger(string name) => Integer(name);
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
        var column = new SqliteColumnDefinition(name, type);
        columns.Add(column);
        return column;
    }

    internal string Compile()
    {
        if (columns.Count == 0) throw new InvalidOperationException("A table requires at least one column.");
        return string.Join(", ", columns.Select(column => column.Compile()));
    }
}
