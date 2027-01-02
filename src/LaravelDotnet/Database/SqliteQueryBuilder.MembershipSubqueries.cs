namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    public SqliteQueryBuilder WhereIn(string column, SqliteQueryBuilder query) => AddSubqueryMembership("and", column, query, false);
    public SqliteQueryBuilder WhereNotIn(string column, SqliteQueryBuilder query) => AddSubqueryMembership("and", column, query, true);
    public SqliteQueryBuilder OrWhereIn(string column, SqliteQueryBuilder query) => AddSubqueryMembership("or", column, query, false);
    public SqliteQueryBuilder OrWhereNotIn(string column, SqliteQueryBuilder query) => AddSubqueryMembership("or", column, query, true);
    public SqliteQueryBuilder WhereIn(string column, Action<SqliteQueryBuilder> configure) => WhereIn(column, BuildScalarQuery(configure));
    public SqliteQueryBuilder WhereNotIn(string column, Action<SqliteQueryBuilder> configure) => WhereNotIn(column, BuildScalarQuery(configure));
    public SqliteQueryBuilder OrWhereIn(string column, Action<SqliteQueryBuilder> configure) => OrWhereIn(column, BuildScalarQuery(configure));
    public SqliteQueryBuilder OrWhereNotIn(string column, Action<SqliteQueryBuilder> configure) => OrWhereNotIn(column, BuildScalarQuery(configure));

    private SqliteQueryBuilder AddSubqueryMembership(string conjunction, string column, SqliteQueryBuilder query, bool negate)
    {
        ArgumentNullException.ThrowIfNull(query);
        var identifier = Wrap(column);
        var sql = ImportSubquery(query, query.ToSql());
        AddPredicate(conjunction, identifier + (negate ? " not in (" : " in (") + sql + ")");
        return this;
    }
}
