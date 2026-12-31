using System.Collections;
using System.Globalization;
using System.Text;
using LaravelDotnet.Database;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

/// <summary>A fluent database rule usable in native declaration arrays or registered through JSON/native DatabaseRules options.</summary>
public abstract class DatabaseValidationRule
{
    internal abstract DatabaseRuleSnapshot Snapshot();
}

internal sealed record DatabaseRuleSnapshot(bool Unique, string?[] Parameters, IReadOnlyDictionary<string, object?> Conditions,
    string? Connection, string? QualifiedTable);

public abstract class DatabaseValidationRule<TSelf> : DatabaseValidationRule where TSelf : DatabaseValidationRule<TSelf>
{
    private sealed record Condition(string Column, string Operator, string? Value);
    private readonly string table;
    private readonly string? column;
    private readonly bool unique;
    private readonly List<Condition> conditions = [];
    private readonly List<Action<SqliteQueryBuilder>> callbacks = [];
    private string? connection;
    private bool qualifiedTable;
    protected virtual object? IgnoredId => null;
    protected virtual string IgnoredColumn => "id";
    private TSelf Self => (TSelf)this;

    protected DatabaseValidationRule(string table, string? column, bool unique)
    {
        ArgumentException.ThrowIfNullOrEmpty(table);
        this.table = table; this.column = column; this.unique = unique;
    }

    public TSelf OnConnection(string? name) { connection = name; return Self; }
    internal TSelf PreserveQualifiedTable() { qualifiedTable = true; return Self; }

    public TSelf Where(string column, object? value = null)
    {
        if (value is IArrayable || value is IEnumerable and not string) return AddMembership(column, Items(value), false);
        if (value is null) return WhereNull(column);
        conditions.Add(new(column, "=", Scalar(value))); return Self;
    }

    public TSelf Where(Action<SqliteQueryBuilder> callback) => Using(callback);

    public TSelf WhereNot(string column, object? value)
    {
        if (value is IArrayable || value is IEnumerable and not string) return AddMembership(column, Items(value), true);
        conditions.Add(new(column, "!=", Scalar(value))); return Self;
    }

    public TSelf WhereNull(string column) { conditions.Add(new(column, "NULL", null)); return Self; }
    public TSelf WhereNotNull(string column) { conditions.Add(new(column, "NOT_NULL", null)); return Self; }
    public TSelf WithoutTrashed(string column = "deleted_at") => WhereNull(column);
    public TSelf OnlyTrashed(string column = "deleted_at") => WhereNotNull(column);

    public TSelf WhereIn<T>(string column, IEnumerable<T> values) => AddMembership(column, values.Cast<object?>(), false);
    public TSelf WhereNotIn<T>(string column, IEnumerable<T> values) => AddMembership(column, values.Cast<object?>(), true);
    public TSelf WhereIn(string column, Enum value) => AddMembership(column, [value], false);
    public TSelf WhereNotIn(string column, Enum value) => AddMembership(column, [value], true);

    private TSelf AddMembership(string column, IEnumerable<object?> values, bool negate)
    {
        var snapshot = values.Select(value => value is Enum choice ? EnumNames.BackingValue(choice) : Arr.Copy(value)).ToArray();
        if (snapshot.Any(value => value is IEnumerable and not string and not byte[]))
            throw new ArgumentException("Database membership values must be a flat sequence.", nameof(values));
        return Using(query => { if (negate) query.WhereNotIn(column, snapshot); else query.WhereIn(column, snapshot); });
    }

    private static IEnumerable<object?> Items(object value)
    {
        if (value is IArrayable arrayable) value = arrayable.ToArrayValue() ?? Array.Empty<object?>();
        return Arr.Accessible(value) ? Arr.Entries(value).Select(pair => pair.Value) : ((IEnumerable)value).Cast<object?>();
    }

    private static string Scalar(object? value) => value is false ? "0" : Str.StringValue(value is Enum choice ? EnumNames.BackingValue(choice) : value);

    public TSelf Using(Action<SqliteQueryBuilder> callback)
    {
        ArgumentNullException.ThrowIfNull(callback); callbacks.Add(callback); return Self;
    }

    public IReadOnlyList<Action<SqliteQueryBuilder>> QueryCallbacks() => Array.AsReadOnly(callbacks.ToArray());

    public TSelf When(bool condition, Action<TSelf> callback, Action<TSelf>? fallback = null)
    {
        ArgumentNullException.ThrowIfNull(callback);
        if (condition) callback(Self); else fallback?.Invoke(Self);
        return Self;
    }
    public TSelf Unless(bool condition, Action<TSelf> callback, Action<TSelf>? fallback = null) => When(!condition, callback, fallback);

    public Dictionary<string, object?> QueryConditions()
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        void AddCallback(Action<SqliteQueryBuilder> callback)
        {
            var key = 0; while (result.ContainsKey(key.ToString(CultureInfo.InvariantCulture))) key++;
            result.Add(key.ToString(CultureInfo.InvariantCulture), callback);
        }
        foreach (var condition in conditions)
        {
            var value = condition.Value;
            if (condition.Operator == "=" && (value is "NULL" or "NOT_NULL" || value!.StartsWith('!')) || result.ContainsKey(condition.Column))
            {
                AddCallback(query =>
                {
                    if (condition.Operator == "NULL") SqlitePresenceVerifier.AddCondition(query, condition.Column, "NULL");
                    else if (condition.Operator == "NOT_NULL") SqlitePresenceVerifier.AddCondition(query, condition.Column, "NOT_NULL");
                    else SqlitePresenceVerifier.AddComparison(query, condition.Column, condition.Operator, value);
                });
            }
            else result.Add(condition.Column, Format(condition));
        }
        foreach (var callback in callbacks) AddCallback(callback);
        return result;
    }

    private static string Format(Condition condition) => condition.Operator switch
    { "=" => condition.Value!, "!=" => "!" + condition.Value, _ => condition.Operator };

    internal override DatabaseRuleSnapshot Snapshot()
    {
        var parameters = new List<string?> { Target(), column ?? "NULL" };
        if (unique)
        {
            parameters.Add(Arr.Truthy(IgnoredId) ? AddSlashes(Scalar(IgnoredId)) : "NULL");
            parameters.Add(IgnoredColumn);
        }
        foreach (var condition in conditions) { parameters.Add(condition.Column); parameters.Add(Format(condition)); }
        return new(unique, parameters.ToArray(), QueryConditions(), connection, qualifiedTable ? table : null);
    }

    public override string ToString()
    {
        var target = Target();
        var parts = new List<string> { target, column ?? "NULL" };
        if (unique) { parts.Add(Arr.Truthy(IgnoredId) ? "\"" + AddSlashes(Scalar(IgnoredId)) + "\"" : "NULL"); parts.Add(IgnoredColumn); }
        foreach (var condition in conditions)
        { parts.Add(condition.Column); parts.Add("\"" + Format(condition).Replace("\"", "\"\"") + "\""); }
        return (unique ? "unique:" : "exists:") + string.Join(',', parts);
    }

    private string Target() => connection is null ? table : connection + "." +
        (qualifiedTable || !table.Contains('.') ? table : table[(table.IndexOf('.') + 1)..]);

    private static string AddSlashes(string value)
    {
        var result = new StringBuilder();
        foreach (var character in value)
        {
            if (character is '\\' or '\'' or '"') result.Append('\\');
            if (character == '\0') result.Append("\\0"); else result.Append(character);
        }
        return result.ToString();
    }
}
