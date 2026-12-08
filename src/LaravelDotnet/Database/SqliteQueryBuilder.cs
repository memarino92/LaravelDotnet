using System.Data.Common;

namespace LaravelDotnet.Database;

public sealed class SqliteQueryBuilder(string table)
{
    private readonly string from = Wrap(table);
    private List<string>? columns;
    private bool distinct;

    public SqliteQueryBuilder Select(params string[] columns)
    {
        Array.ForEach(columns, column => ArgumentException.ThrowIfNullOrEmpty(column));
        this.columns = columns.ToList();
        return this;
    }

    public SqliteQueryBuilder AddSelect(params string[] columns)
    {
        Array.ForEach(columns, column => ArgumentException.ThrowIfNullOrEmpty(column));
        foreach (var column in columns)
        {
            this.columns ??= [];
            if (!this.columns.Contains(column))
            {
                this.columns.Add(column);
            }
        }
        return this;
    }

    public SqliteQueryBuilder Distinct()
    {
        distinct = true;
        return this;
    }

    public string ToSql()
    {
        var projection = columns is null ? "*" : string.Join(", ", columns.Select(Wrap));
        return $"select {(distinct ? "distinct " : "")}{projection} from {from}";
    }

    public DbCommand CreateCommand(DbConnection connection, DbTransaction? transaction = null)
    {
        var command = connection.CreateCommand();
        command.CommandText = ToSql();
        command.Transaction = transaction;
        return command;
    }

    private static string Wrap(string identifier)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);
        var aliasIndex = identifier.IndexOf(" as ", StringComparison.OrdinalIgnoreCase);
        var path = aliasIndex < 0 ? identifier : identifier[..aliasIndex];
        var segments = path.Split('.');
        var name = string.Join(".", segments.Select(segment => segment == "*" ? "*" : Quote(segment)));
        return aliasIndex < 0 ? name : $"{name} as {Quote(identifier[(aliasIndex + 4)..])}";
    }

    private static string Quote(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";
}
