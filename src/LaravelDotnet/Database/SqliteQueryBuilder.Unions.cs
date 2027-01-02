using System.Data.Common;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    private readonly List<(SqliteQueryBuilder Query, bool All)> unions = [];
    private readonly List<(string Column, string Sql)> unionOrders = [];
    private readonly List<object?> unionOrderValues = [];
    private long? unionLimit;
    private long? unionOffset;
    internal bool HasUnions => unions.Count > 0;

    /// <summary>Adds an independent snapshot of a union arm.</summary>
    public SqliteQueryBuilder Union(SqliteQueryBuilder query, bool all = false)
    {
        ArgumentNullException.ThrowIfNull(query);
        unions.Add((query.Clone(), all));
        return this;
    }

    public SqliteQueryBuilder UnionAll(SqliteQueryBuilder query) => Union(query, all: true);

    private string CompileUnions(string first)
    {
        var sql = "select * from (" + first + ")";
        for (var index = 0; index < unions.Count; index++)
        {
            var arm = unions[index];
            sql += (arm.All ? " union all " : " union ") + "select * from (" + PrefixUnionParameters(arm.Query.ToSql(), index) + ")";
        }
        if (unionOrders.Count > 0) sql += " order by " + string.Join(", ", unionOrders.Select(order => order.Sql));
        if (unionLimit.HasValue || unionOffset.HasValue) sql += FormattableString.Invariant($" limit {unionLimit ?? -1}");
        if (unionOffset.HasValue) sql += FormattableString.Invariant($" offset {unionOffset.Value}");
        return sql;
    }

    private static string PrefixUnionParameters(string sql, int index)
    {
        const string tokens = """'(?:''|[^'])*'|"(?:""|[^"])*"|\x60(?:\x60\x60|[^\x60])*\x60|\[[^\]]*\]|--[^\r\n]*|/\*[\s\S]*?\*/|@[A-Za-z_][A-Za-z0-9_]*""";
        return Regex.Replace(sql, tokens, match => match.Value.StartsWith('@') ? UnionParameterName(index, match.Value) : match.Value);
    }

    private static string UnionParameterName(int index, string name) => FormattableString.Invariant($"@u{index}_{name[1..]}");

    private IEnumerable<(string Name, object? Value)> AllBindingValues()
    {
        for (var i = 0; i < fromValues.Count; i++) yield return (FormattableString.Invariant($"@f{i}"), fromValues[i]);
        foreach (var binding in bindings) yield return (binding.Name, binding.Value);
        for (var i = 0; i < selectValues.Count; i++) yield return (FormattableString.Invariant($"@s{i}"), selectValues[i]);
        for (var i = 0; i < groupValues.Count; i++) yield return (FormattableString.Invariant($"@g{i}"), groupValues[i]);
        for (var i = 0; i < havingValues.Count; i++) yield return (FormattableString.Invariant($"@h{havingBindingOffset + i}"), havingValues[i]);
        for (var i = 0; i < orderValues.Count; i++) yield return (FormattableString.Invariant($"@o{i}"), orderValues[i]);
        foreach (var binding in UnionBindingValues()) yield return binding;
    }

    private IEnumerable<(string Name, object? Value)> UnionBindingValues()
    {
        for (var i = 0; i < unionOrderValues.Count; i++) yield return (FormattableString.Invariant($"@uo{i}"), unionOrderValues[i]);
        for (var index = 0; index < unions.Count; index++)
            foreach (var binding in unions[index].Query.AllBindingValues())
                yield return (UnionParameterName(index, binding.Name), binding.Value);
    }

    private object? UnionAggregate(DbConnection connection, string function, object column, DbTransaction? transaction)
    {
        var argument = (distinct && column is not "*" ? "distinct " : "") + WrapAggregateOperand(column);
        var sql = $"select {function}({argument}) as \"aggregate\" from ({ToSql()}) as \"temp_table\"";
        using var command = CreateCommand(connection, transaction, sql);
        var result = command.ExecuteScalar();
        return result is DBNull ? null : result;
    }

    private static void ReverseCursorOrders(List<(string Column, string Sql)> target)
    {
        for (var index = 0; index < target.Count; index++)
            if (target[index].Column.Length > 0)
                target[index] = CompileOrder(target[index].Column, target[index].Sql.EndsWith(" desc", StringComparison.Ordinal) ? "asc" : "desc");
    }

    private void AddCursorConditions((string Column, bool Descending)[] ordering, object?[] values, bool backwards)
    {
        var expressions = ordering.Select(order => ResolveCursorExpression(order.Column)).ToArray();
        Where(outer =>
        {
            for (var index = 0; index < ordering.Length; index++)
            {
                var position = index;
                outer.OrWhere(group =>
                {
                    for (var previous = 0; previous < position; previous++) group.WhereRaw(expressions[previous] + " = ?", values[previous]);
                    var comparison = ordering[position].Descending != backwards ? "<" : ">";
                    group.WhereRaw(expressions[position] + " " + comparison + " ?", values[position]);
                });
            }
        });
        foreach (var union in unions) union.Query.AddCursorConditions(ordering, values, backwards);
    }
}
