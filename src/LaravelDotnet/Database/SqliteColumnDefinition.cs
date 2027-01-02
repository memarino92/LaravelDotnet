using System.Globalization;

namespace LaravelDotnet.Database;

public sealed class SqliteColumnDefinition
{
    private readonly string name;
    private readonly string type;
    private readonly SqliteBlueprint blueprint;
    private bool nullable;
    private bool primary;
    private bool unique;
    private bool autoIncrement;
    private bool hasDefault;
    private object? defaultValue;
    private string? generatedExpression;
    private bool stored;
    private string? collation;

    internal SqliteColumnDefinition(string name, string type, SqliteBlueprint blueprint)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        this.name = name;
        this.type = type;
        this.blueprint = blueprint;
    }

    public SqliteForeignKeyDefinition Constrained(string? table = null, string column = "id")
    {
        ArgumentException.ThrowIfNullOrEmpty(column);
        table ??= LaravelDotnet.Support.Str.Plural(LaravelDotnet.Support.Str.BeforeLast(name, "_" + column));
        return blueprint.Foreign(name).References(column).On(table);
    }

    public SqliteColumnDefinition Nullable(bool value = true) { nullable = value; return this; }
    public SqliteColumnDefinition Primary() { primary = true; return this; }
    public SqliteColumnDefinition Unique() { unique = true; return this; }
    public SqliteColumnDefinition AutoIncrement() { autoIncrement = true; primary = true; return this; }
    public SqliteColumnDefinition Default(object? value) { defaultValue = value; hasDefault = true; return this; }
    public SqliteColumnDefinition VirtualAs(string expression) => Generated(expression, false);
    public SqliteColumnDefinition StoredAs(string expression) => Generated(expression, true);
    public SqliteColumnDefinition Collation(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        collation = name;
        return this;
    }

    private SqliteColumnDefinition Generated(string expression, bool stored)
    {
        ArgumentException.ThrowIfNullOrEmpty(expression);
        generatedExpression = expression;
        this.stored = stored;
        return this;
    }

    internal string Compile()
    {
        if (autoIncrement && type != "integer")
            throw new InvalidOperationException("SQLite auto-increment requires an integer column.");
        if (generatedExpression is not null && (hasDefault || primary))
            throw new InvalidOperationException("Generated columns cannot have a default or primary key.");
        var sql = "\"" + name.Replace("\"", "\"\"") + "\" " + type;
        if (generatedExpression is not null)
            sql += " as (" + generatedExpression + ")" + (stored ? " stored" : "");
        if (collation is not null) sql += " collate \"" + collation.Replace("\"", "\"\"") + "\"";
        if (primary) sql += " primary key";
        if (autoIncrement) sql += " autoincrement";
        if (unique) sql += " unique";
        sql += nullable ? " null" : " not null";
        if (hasDefault) sql += " default " + Literal(defaultValue);
        return sql;
    }

    private static string Literal(object? value) => value switch
    {
        null => "null",
        ISqlExpression expression => SqlExpressionText.Capture(expression),
        bool boolean => boolean ? "1" : "0",
        byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal =>
            Convert.ToString(value, CultureInfo.InvariantCulture)!,
        _ => "'" + Convert.ToString(value, CultureInfo.InvariantCulture)!.Replace("'", "''") + "'"
    };
}
