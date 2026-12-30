using System.Collections;
using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;
using LaravelDotnet.Database;

namespace LaravelDotnet.Validation;

/// <summary>Laravel database-presence counts using caller-owned SQLite write connections and transactions.</summary>
public sealed class SqlitePresenceVerifier : IPresenceVerifier
{
    private readonly Func<string?, DbConnection> resolveConnection;
    private readonly Func<DbConnection, DbTransaction?>? resolveTransaction;
    private static readonly Regex JsonQuotes = new(@"(\\+)?'", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));
    private static readonly Regex JsonIndexes = new(@"(\[[^\]]+\])+$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));

    public SqlitePresenceVerifier(DbConnection connection, DbTransaction? transaction = null)
        : this(name => name is null ? connection : throw new InvalidOperationException("Named presence connections require a resolver."), _ => transaction)
    {
        ArgumentNullException.ThrowIfNull(connection);
    }

    public SqlitePresenceVerifier(Func<string?, DbConnection> resolveConnection, Func<DbConnection, DbTransaction?>? resolveTransaction = null)
    {
        ArgumentNullException.ThrowIfNull(resolveConnection);
        this.resolveConnection = resolveConnection;
        this.resolveTransaction = resolveTransaction;
    }

    public long GetCount(string collection, string column, object? value, object? excludeId = null, string? idColumn = null,
        IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null)
    {
        var connection = Connection(connectionName);
        var query = new SqliteQueryBuilder(collection);
        Equal(query, Column(column, castJson: true), PrepareValue(value));
        if (excludeId is not null && !Equals(excludeId, "NULL"))
            Equal(query, Column(string.IsNullOrEmpty(idColumn) || idColumn == "0" ? "id" : idColumn, castJson: false), excludeId, "<>");
        AddConditions(query, extra);
        return query.Count(connection, transaction: resolveTransaction?.Invoke(connection));
    }

    public long GetMultiCount<T>(string collection, string column, IEnumerable<T> values,
        IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        var candidates = values.Select(value => PrepareValue(value)).ToArray();
        if (candidates.Any(value => value is IEnumerable and not string and not byte[]))
            throw new ArgumentException("Presence values must be a flat sequence.", nameof(values));
        var connection = Connection(connectionName);
        var expression = Column(column, castJson: true);
        var query = new SqliteQueryBuilder(collection);
        query.WhereRaw(candidates.Length == 0 ? "0 = 1" : expression + " in (" + string.Join(", ", candidates.Select(_ => "?")) + ")", candidates);
        AddConditions(query, extra);
        query.SelectRaw("count(distinct " + expression + ") as aggregate");
        using var command = query.CreateCommand(connection, resolveTransaction?.Invoke(connection));
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private DbConnection Connection(string? name) => resolveConnection(name) ?? throw new InvalidOperationException("The presence connection resolver returned null.");

    private static object? PrepareValue(object? value) => value switch
    {
        bool flag => flag ? "1" : "0",
        byte or sbyte or short or ushort or int or uint or long or ulong => Convert.ToString(value, CultureInfo.InvariantCulture),
        _ => value
    };

    private static void Equal(SqliteQueryBuilder query, string expression, object? value, string comparison = "=") =>
        query.WhereRaw(value is null ? expression + (comparison == "=" ? " is null" : " is not null") : expression + " " + comparison + " ?",
            value is null ? [] : [value]);

    private static void AddConditions(SqliteQueryBuilder query, IReadOnlyDictionary<string, object?>? conditions)
    {
        if (conditions is null) return;
        foreach (var (key, value) in conditions)
        {
            if (value is Action<SqliteQueryBuilder> callback) { query.Where(callback); continue; }
            AddCondition(query, key, value);
        }
    }

    internal static void AddCondition(SqliteQueryBuilder query, string key, object? value)
    {
        var expression = Column(key, castJson: false);
        switch (value)
        {
            case "NULL": query.WhereRaw(expression + " is null"); break;
            case "NOT_NULL": query.WhereRaw(expression + " is not null"); break;
            case string text when text.StartsWith('!'): Equal(query, expression, text[1..], "!="); break;
            default: Equal(query, expression, value); break;
        }
    }

    internal static void AddComparison(SqliteQueryBuilder query, string column, string comparison, object? value) =>
        Equal(query, Column(column, castJson: false), value, comparison);

    private static string Column(string column, bool castJson)
    {
        ArgumentException.ThrowIfNullOrEmpty(column);
        var arrow = column.IndexOf("->", StringComparison.Ordinal);
        if (arrow < 0) return SqliteQueryBuilder.Wrap(column);
        var field = SqliteQueryBuilder.Wrap(column[..arrow]);
        // Laravel's CompilesJsonPaths: quote SQL literals and preserve array-index suffixes.
        var selector = JsonQuotes.Replace(column[(arrow + 2)..], "''");
        var parts = selector.Split("->", StringSplitOptions.None).Select(segment =>
        {
            var indexes = JsonIndexes.Match(segment);
            if (!indexes.Success) return "\"" + segment + "\"";
            var key = segment[..indexes.Index];
            return (key.Length > 0 && key != "0" ? "\"" + key + "\"" : "") + indexes.Value;
        });
        var path = string.Join('.', parts);
        var extraction = "json_extract(" + field + ", '$" + (path.StartsWith('[') ? "" : ".") + path + "')";
        return castJson ? "cast(" + extraction + " as text)" : extraction;
    }
}
