namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    public SqliteQueryBuilder WhereExists(Action<SqliteQueryBuilder> configure) => WhereExists(BuildScalarQuery(configure));
    public SqliteQueryBuilder WhereNotExists(Action<SqliteQueryBuilder> configure) => WhereNotExists(BuildScalarQuery(configure));
    public SqliteQueryBuilder OrWhereExists(Action<SqliteQueryBuilder> configure) => OrWhereExists(BuildScalarQuery(configure));
    public SqliteQueryBuilder OrWhereNotExists(Action<SqliteQueryBuilder> configure) => OrWhereNotExists(BuildScalarQuery(configure));
}
