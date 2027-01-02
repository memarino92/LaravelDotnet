using LaravelDotnet.Database.Eloquent;

namespace LaravelDotnet.Database;

public sealed partial class SqliteJoinClause
{
    public SqliteJoinClause WhereIn(string column, SqliteQueryBuilder query) =>
        AddSubqueryMembership("and", SqliteQueryBuilder.Wrap(column), query, false);
    public SqliteJoinClause WhereIn(string column, Action<SqliteQueryBuilder> configure)
    {
        var identifier = SqliteQueryBuilder.Wrap(column);
        return AddSubqueryMembership("and", identifier, BuildMembershipQuery(configure), false);
    }
    public SqliteJoinClause WhereIn<TModel>(string column, ModelQuery<TModel> query) where TModel : Model, new() =>
        AddSubqueryMembership("and", SqliteQueryBuilder.Wrap(column), ModelMembershipQuery(query), false);
    public SqliteJoinClause WhereIn(ISqlExpression column, SqliteQueryBuilder query) =>
        AddSubqueryMembership("and", SqlExpressionText.Capture(column), query, false);
    public SqliteJoinClause WhereIn(ISqlExpression column, Action<SqliteQueryBuilder> configure)
    {
        var identifier = SqlExpressionText.Capture(column);
        return AddSubqueryMembership("and", identifier, BuildMembershipQuery(configure), false);
    }
    public SqliteJoinClause WhereIn<TModel>(ISqlExpression column, ModelQuery<TModel> query) where TModel : Model, new() =>
        AddSubqueryMembership("and", SqlExpressionText.Capture(column), ModelMembershipQuery(query), false);
    public SqliteJoinClause WhereNotIn(string column, SqliteQueryBuilder query) =>
        AddSubqueryMembership("and", SqliteQueryBuilder.Wrap(column), query, true);
    public SqliteJoinClause WhereNotIn(string column, Action<SqliteQueryBuilder> configure)
    {
        var identifier = SqliteQueryBuilder.Wrap(column);
        return AddSubqueryMembership("and", identifier, BuildMembershipQuery(configure), true);
    }
    public SqliteJoinClause WhereNotIn<TModel>(string column, ModelQuery<TModel> query) where TModel : Model, new() =>
        AddSubqueryMembership("and", SqliteQueryBuilder.Wrap(column), ModelMembershipQuery(query), true);
    public SqliteJoinClause WhereNotIn(ISqlExpression column, SqliteQueryBuilder query) =>
        AddSubqueryMembership("and", SqlExpressionText.Capture(column), query, true);
    public SqliteJoinClause WhereNotIn(ISqlExpression column, Action<SqliteQueryBuilder> configure)
    {
        var identifier = SqlExpressionText.Capture(column);
        return AddSubqueryMembership("and", identifier, BuildMembershipQuery(configure), true);
    }
    public SqliteJoinClause WhereNotIn<TModel>(ISqlExpression column, ModelQuery<TModel> query) where TModel : Model, new() =>
        AddSubqueryMembership("and", SqlExpressionText.Capture(column), ModelMembershipQuery(query), true);
    public SqliteJoinClause OrWhereIn(string column, SqliteQueryBuilder query) =>
        AddSubqueryMembership("or", SqliteQueryBuilder.Wrap(column), query, false);
    public SqliteJoinClause OrWhereIn(string column, Action<SqliteQueryBuilder> configure)
    {
        var identifier = SqliteQueryBuilder.Wrap(column);
        return AddSubqueryMembership("or", identifier, BuildMembershipQuery(configure), false);
    }
    public SqliteJoinClause OrWhereIn<TModel>(string column, ModelQuery<TModel> query) where TModel : Model, new() =>
        AddSubqueryMembership("or", SqliteQueryBuilder.Wrap(column), ModelMembershipQuery(query), false);
    public SqliteJoinClause OrWhereIn(ISqlExpression column, SqliteQueryBuilder query) =>
        AddSubqueryMembership("or", SqlExpressionText.Capture(column), query, false);
    public SqliteJoinClause OrWhereIn(ISqlExpression column, Action<SqliteQueryBuilder> configure)
    {
        var identifier = SqlExpressionText.Capture(column);
        return AddSubqueryMembership("or", identifier, BuildMembershipQuery(configure), false);
    }
    public SqliteJoinClause OrWhereIn<TModel>(ISqlExpression column, ModelQuery<TModel> query) where TModel : Model, new() =>
        AddSubqueryMembership("or", SqlExpressionText.Capture(column), ModelMembershipQuery(query), false);
    public SqliteJoinClause OrWhereNotIn(string column, SqliteQueryBuilder query) =>
        AddSubqueryMembership("or", SqliteQueryBuilder.Wrap(column), query, true);
    public SqliteJoinClause OrWhereNotIn(string column, Action<SqliteQueryBuilder> configure)
    {
        var identifier = SqliteQueryBuilder.Wrap(column);
        return AddSubqueryMembership("or", identifier, BuildMembershipQuery(configure), true);
    }
    public SqliteJoinClause OrWhereNotIn<TModel>(string column, ModelQuery<TModel> query) where TModel : Model, new() =>
        AddSubqueryMembership("or", SqliteQueryBuilder.Wrap(column), ModelMembershipQuery(query), true);
    public SqliteJoinClause OrWhereNotIn(ISqlExpression column, SqliteQueryBuilder query) =>
        AddSubqueryMembership("or", SqlExpressionText.Capture(column), query, true);
    public SqliteJoinClause OrWhereNotIn(ISqlExpression column, Action<SqliteQueryBuilder> configure)
    {
        var identifier = SqlExpressionText.Capture(column);
        return AddSubqueryMembership("or", identifier, BuildMembershipQuery(configure), true);
    }
    public SqliteJoinClause OrWhereNotIn<TModel>(ISqlExpression column, ModelQuery<TModel> query) where TModel : Model, new() =>
        AddSubqueryMembership("or", SqlExpressionText.Capture(column), ModelMembershipQuery(query), true);

    private static SqliteQueryBuilder BuildMembershipQuery(Action<SqliteQueryBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var query = new SqliteQueryBuilder(); configure(query); return query;
    }
    private static SqliteQueryBuilder ModelMembershipQuery<TModel>(ModelQuery<TModel> query) where TModel : Model, new()
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.ToBase();
    }
    private SqliteJoinClause AddSubqueryMembership(string conjunction, string identifier, SqliteQueryBuilder query, bool negate)
    {
        ArgumentNullException.ThrowIfNull(query);
        var sql = SqliteQueryBuilder.ImportQueryBindings(query, query.ToSql(), Bind);
        return Append(conjunction, identifier + (negate ? " not in (" : " in (") + sql + ")");
    }
}
