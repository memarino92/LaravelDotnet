using LaravelDotnet.Database.Eloquent;

namespace LaravelDotnet.Database;

public sealed partial class SqliteJoinClause
{
    public SqliteJoinClause JoinSub(SqliteQueryBuilder source, string alias, object first, object second) => JoinSub(source, alias, first, "=", second);
    public SqliteJoinClause JoinSub(SqliteQueryBuilder source, string alias, object first, string comparison, object second) =>
        AddNestedSubqueryJoin("inner", source, alias, join => join.On(first, comparison, second));
    public SqliteJoinClause JoinSub(SqliteQueryBuilder source, string alias, Action<SqliteJoinClause> configure) =>
        AddNestedSubqueryJoin("inner", source, alias, configure);
    public SqliteJoinClause JoinSub(Action<SqliteQueryBuilder> source, string alias, object first, object second) => JoinSub(source, alias, first, "=", second);
    public SqliteJoinClause JoinSub(Action<SqliteQueryBuilder> source, string alias, object first, string comparison, object second) =>
        AddNestedSubqueryJoin("inner", BuildJoinSubquery(source), alias, join => join.On(first, comparison, second));
    public SqliteJoinClause JoinSub(Action<SqliteQueryBuilder> source, string alias, Action<SqliteJoinClause> configure) =>
        AddNestedSubqueryJoin("inner", BuildJoinSubquery(source), alias, configure);
    public SqliteJoinClause JoinSub<TModel>(ModelQuery<TModel> source, string alias, object first, object second) where TModel : Model, new() => JoinSub(source, alias, first, "=", second);
    public SqliteJoinClause JoinSub<TModel>(ModelQuery<TModel> source, string alias, object first, string comparison, object second) where TModel : Model, new() =>
        AddNestedSubqueryJoin("inner", ModelJoinSubquery(source), alias, join => join.On(first, comparison, second));
    public SqliteJoinClause JoinSub<TModel>(ModelQuery<TModel> source, string alias, Action<SqliteJoinClause> configure) where TModel : Model, new() =>
        AddNestedSubqueryJoin("inner", ModelJoinSubquery(source), alias, configure);
    public SqliteJoinClause LeftJoinSub(SqliteQueryBuilder source, string alias, object first, object second) => LeftJoinSub(source, alias, first, "=", second);
    public SqliteJoinClause LeftJoinSub(SqliteQueryBuilder source, string alias, object first, string comparison, object second) =>
        AddNestedSubqueryJoin("left", source, alias, join => join.On(first, comparison, second));
    public SqliteJoinClause LeftJoinSub(SqliteQueryBuilder source, string alias, Action<SqliteJoinClause> configure) =>
        AddNestedSubqueryJoin("left", source, alias, configure);
    public SqliteJoinClause LeftJoinSub(Action<SqliteQueryBuilder> source, string alias, object first, object second) => LeftJoinSub(source, alias, first, "=", second);
    public SqliteJoinClause LeftJoinSub(Action<SqliteQueryBuilder> source, string alias, object first, string comparison, object second) =>
        AddNestedSubqueryJoin("left", BuildJoinSubquery(source), alias, join => join.On(first, comparison, second));
    public SqliteJoinClause LeftJoinSub(Action<SqliteQueryBuilder> source, string alias, Action<SqliteJoinClause> configure) =>
        AddNestedSubqueryJoin("left", BuildJoinSubquery(source), alias, configure);
    public SqliteJoinClause LeftJoinSub<TModel>(ModelQuery<TModel> source, string alias, object first, object second) where TModel : Model, new() => LeftJoinSub(source, alias, first, "=", second);
    public SqliteJoinClause LeftJoinSub<TModel>(ModelQuery<TModel> source, string alias, object first, string comparison, object second) where TModel : Model, new() =>
        AddNestedSubqueryJoin("left", ModelJoinSubquery(source), alias, join => join.On(first, comparison, second));
    public SqliteJoinClause LeftJoinSub<TModel>(ModelQuery<TModel> source, string alias, Action<SqliteJoinClause> configure) where TModel : Model, new() =>
        AddNestedSubqueryJoin("left", ModelJoinSubquery(source), alias, configure);
    public SqliteJoinClause RightJoinSub(SqliteQueryBuilder source, string alias, object first, object second) => RightJoinSub(source, alias, first, "=", second);
    public SqliteJoinClause RightJoinSub(SqliteQueryBuilder source, string alias, object first, string comparison, object second) =>
        AddNestedSubqueryJoin("right", source, alias, join => join.On(first, comparison, second));
    public SqliteJoinClause RightJoinSub(SqliteQueryBuilder source, string alias, Action<SqliteJoinClause> configure) =>
        AddNestedSubqueryJoin("right", source, alias, configure);
    public SqliteJoinClause RightJoinSub(Action<SqliteQueryBuilder> source, string alias, object first, object second) => RightJoinSub(source, alias, first, "=", second);
    public SqliteJoinClause RightJoinSub(Action<SqliteQueryBuilder> source, string alias, object first, string comparison, object second) =>
        AddNestedSubqueryJoin("right", BuildJoinSubquery(source), alias, join => join.On(first, comparison, second));
    public SqliteJoinClause RightJoinSub(Action<SqliteQueryBuilder> source, string alias, Action<SqliteJoinClause> configure) =>
        AddNestedSubqueryJoin("right", BuildJoinSubquery(source), alias, configure);
    public SqliteJoinClause RightJoinSub<TModel>(ModelQuery<TModel> source, string alias, object first, object second) where TModel : Model, new() => RightJoinSub(source, alias, first, "=", second);
    public SqliteJoinClause RightJoinSub<TModel>(ModelQuery<TModel> source, string alias, object first, string comparison, object second) where TModel : Model, new() =>
        AddNestedSubqueryJoin("right", ModelJoinSubquery(source), alias, join => join.On(first, comparison, second));
    public SqliteJoinClause RightJoinSub<TModel>(ModelQuery<TModel> source, string alias, Action<SqliteJoinClause> configure) where TModel : Model, new() =>
        AddNestedSubqueryJoin("right", ModelJoinSubquery(source), alias, configure);
    public SqliteJoinClause CrossJoinSub(SqliteQueryBuilder source, string alias) =>
        AddNestedSubqueryJoin("cross", source, alias, null);
    public SqliteJoinClause CrossJoinSub(Action<SqliteQueryBuilder> source, string alias) =>
        AddNestedSubqueryJoin("cross", BuildJoinSubquery(source), alias, null);
    public SqliteJoinClause CrossJoinSub<TModel>(ModelQuery<TModel> source, string alias) where TModel : Model, new() =>
        AddNestedSubqueryJoin("cross", ModelJoinSubquery(source), alias, null);

    private SqliteJoinClause AddNestedSubqueryJoin(string kind, SqliteQueryBuilder source, string alias, Action<SqliteJoinClause>? configure)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrEmpty(alias);
        if (kind != "cross") ArgumentNullException.ThrowIfNull(configure);
        var childScope = FormattableString.Invariant($"{scope}_n{nextNestedJoin++}");
        var imported = new List<(string Name, object Value)>();
        var sql = SqliteQueryBuilder.ImportQueryBindings(source, source.ToSql(), value =>
        {
            var name = FormattableString.Invariant($"@j{childScope}_sub{imported.Count}");
            imported.Add((name, value ?? DBNull.Value)); return name;
        });
        var child = new SqliteJoinClause(childScope);
        configure?.Invoke(child);
        var tableSql = "(" + sql + ") as " + SqliteQueryBuilder.Wrap(alias);
        nestedJoins.Add(kind + " join " + child.CompileTable(tableSql) + child.Compile());
        nestedBindings.AddRange(imported);
        nestedBindings.AddRange(child.Bindings);
        return this;
    }
}
