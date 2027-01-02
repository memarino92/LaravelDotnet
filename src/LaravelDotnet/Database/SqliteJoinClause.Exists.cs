using LaravelDotnet.Database.Eloquent;

namespace LaravelDotnet.Database;

public sealed partial class SqliteJoinClause
{
    public SqliteJoinClause WhereExists(SqliteQueryBuilder query) => AddExists("and", query, false);
    public SqliteJoinClause WhereExists(Action<SqliteQueryBuilder> configure) => AddExists("and", BuildJoinSubquery(configure), false);
    public SqliteJoinClause WhereExists<TModel>(ModelQuery<TModel> query) where TModel : Model, new() => AddExists("and", ModelJoinSubquery(query), false);
    public SqliteJoinClause WhereNotExists(SqliteQueryBuilder query) => AddExists("and", query, true);
    public SqliteJoinClause WhereNotExists(Action<SqliteQueryBuilder> configure) => AddExists("and", BuildJoinSubquery(configure), true);
    public SqliteJoinClause WhereNotExists<TModel>(ModelQuery<TModel> query) where TModel : Model, new() => AddExists("and", ModelJoinSubquery(query), true);
    public SqliteJoinClause OrWhereExists(SqliteQueryBuilder query) => AddExists("or", query, false);
    public SqliteJoinClause OrWhereExists(Action<SqliteQueryBuilder> configure) => AddExists("or", BuildJoinSubquery(configure), false);
    public SqliteJoinClause OrWhereExists<TModel>(ModelQuery<TModel> query) where TModel : Model, new() => AddExists("or", ModelJoinSubquery(query), false);
    public SqliteJoinClause OrWhereNotExists(SqliteQueryBuilder query) => AddExists("or", query, true);
    public SqliteJoinClause OrWhereNotExists(Action<SqliteQueryBuilder> configure) => AddExists("or", BuildJoinSubquery(configure), true);
    public SqliteJoinClause OrWhereNotExists<TModel>(ModelQuery<TModel> query) where TModel : Model, new() => AddExists("or", ModelJoinSubquery(query), true);

    private SqliteJoinClause AddExists(string conjunction, SqliteQueryBuilder query, bool negate)
    {
        ArgumentNullException.ThrowIfNull(query);
        var sql = SqliteQueryBuilder.ImportQueryBindings(query, query.ToSql(), Bind);
        return Append(conjunction, (negate ? "not exists (" : "exists (") + sql + ")");
    }
}
