using System.Collections;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    public SqliteQueryBuilder WhereJsonContains(string column, object? value) => AddJsonContains("and", column, value, false);
    public SqliteQueryBuilder OrWhereJsonContains(string column, object? value) => AddJsonContains("or", column, value, false);
    public SqliteQueryBuilder WhereJsonDoesntContain(string column, object? value) => AddJsonContains("and", column, value, true);
    public SqliteQueryBuilder OrWhereJsonDoesntContain(string column, object? value) => AddJsonContains("or", column, value, true);
    public SqliteQueryBuilder WhereJsonContainsKey(string column) => AddJsonKey("and", column, false);
    public SqliteQueryBuilder OrWhereJsonContainsKey(string column) => AddJsonKey("or", column, false);
    public SqliteQueryBuilder WhereJsonDoesntContainKey(string column) => AddJsonKey("and", column, true);
    public SqliteQueryBuilder OrWhereJsonDoesntContainKey(string column) => AddJsonKey("or", column, true);
    public SqliteQueryBuilder WhereJsonLength(string column, object? value) => AddJsonLength("and", column, "=", value);
    public SqliteQueryBuilder WhereJsonLength(string column, string comparison, object? value) => AddJsonLength("and", column, comparison, value);
    public SqliteQueryBuilder OrWhereJsonLength(string column, object? value) => AddJsonLength("or", column, "=", value);
    public SqliteQueryBuilder OrWhereJsonLength(string column, string comparison, object? value) => AddJsonLength("or", column, comparison, value);

    private SqliteQueryBuilder AddJsonContains(string conjunction, string column, object? value, bool negate)
    {
        value = NormalizeJsonInput(value);
        if (value is not (null or string or bool or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal or ISqlExpression))
            throw new ArgumentException("SQLite JSON containment expects a scalar or SQL expression.", nameof(value));
        var (field, path) = WrapJsonFieldAndPath(column);
        AddPredicate(conjunction, (negate ? "not " : "") + $"exists (select 1 from json_each({field}{path}) where \"json_each\".\"value\" is {Bind(value)})");
        return this;
    }
    private SqliteQueryBuilder AddJsonKey(string conjunction, string column, bool negate)
    {
        var (field, path) = WrapJsonFieldAndPath(column);
        AddPredicate(conjunction, (negate ? "not " : "") + $"json_type({field}{path}) is not null");
        return this;
    }
    private SqliteQueryBuilder AddJsonLength(string conjunction, string column, string comparison, object? value)
    {
        ValidateComparison(comparison); value = NormalizeJsonInput(value);
        if (value is null && comparison is not ("=" or "!=" or "<>")) throw new ArgumentException("Illegal operator and value combination.", nameof(value));
        if (value is not ISqlExpression)
        {
            while (value is IEnumerable sequence and not string)
                value = value is IDictionary dictionary ? dictionary.Values.Cast<object?>().FirstOrDefault() : sequence.Cast<object?>().FirstOrDefault();
            value = DataNumber.Integer(value, 0, strict: false) ?? 0L;
        }
        var (field, path) = WrapJsonFieldAndPath(column);
        AddPredicate(conjunction, $"json_array_length({field}{path}) {comparison} {Bind(value)}");
        return this;
    }
    private static object? NormalizeJsonInput(object? value) => value switch
    {
        JsonElement json => JsonData.ConvertJson(json), JsonDocument document => JsonData.ConvertJson(document.RootElement),
        JsonNode node => JsonData.ConvertJson(JsonSerializer.SerializeToElement(node)), DBNull => null, _ => value
    };
    private static string WrapJsonSelector(string column)
    {
        var (field, path) = WrapJsonFieldAndPath(column);
        return $"json_extract({field}{path})";
    }
    private static (string Field, string Path) WrapJsonFieldAndPath(string column)
    {
        ArgumentException.ThrowIfNullOrEmpty(column);
        var separator = column.IndexOf("->", StringComparison.Ordinal);
        if (separator < 0) return (Wrap(column), "");
        var field = Wrap(column[..separator]);
        var path = Regex.Replace(column[(separator + 2)..], @"(\\+)?'", "''");
        var segments = path.Split("->", StringSplitOptions.None).Select(segment =>
        {
            var index = Regex.Match(segment, @"(\[[^\]]+\])+$");
            if (!index.Success) return "\"" + segment + "\"";
            var key = segment[..index.Index];
            return (key.Length > 0 && key != "0" ? "\"" + key + "\"" : "") + index.Value;
        });
        var jsonPath = string.Join('.', segments);
        return (field, ", '$" + (jsonPath.StartsWith('[') ? "" : ".") + jsonPath + "'");
    }
}
