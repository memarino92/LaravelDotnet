using System.Globalization;

namespace LaravelDotnet.Database;

public sealed class SqliteColumnDefinition
{
    private readonly string name;
    private readonly string type;
    private bool nullable;
    private bool primary;
    private bool unique;
    private bool autoIncrement;
    private bool hasDefault;
    private object? defaultValue;

    internal SqliteColumnDefinition(string name, string type)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        this.name = name;
        this.type = type;
    }

    public SqliteColumnDefinition Nullable(bool value = true) { nullable = value; return this; }
    public SqliteColumnDefinition Primary() { primary = true; return this; }
    public SqliteColumnDefinition Unique() { unique = true; return this; }
    public SqliteColumnDefinition AutoIncrement() { autoIncrement = true; primary = true; return this; }
    public SqliteColumnDefinition Default(object? value) { defaultValue = value; hasDefault = true; return this; }

    internal string Compile()
    {
        if (autoIncrement && type != "integer")
            throw new InvalidOperationException("SQLite auto-increment requires an integer column.");
        var sql = "\"" + name.Replace("\"", "\"\"") + "\" " + type;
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
        SqlExpression expression => expression.Sql,
        bool boolean => boolean ? "1" : "0",
        byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal =>
            Convert.ToString(value, CultureInfo.InvariantCulture)!,
        _ => "'" + Convert.ToString(value, CultureInfo.InvariantCulture)!.Replace("'", "''") + "'"
    };
}
