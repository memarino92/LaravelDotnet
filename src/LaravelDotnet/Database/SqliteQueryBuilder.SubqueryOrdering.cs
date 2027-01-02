namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    public SqliteQueryBuilder OrderBy(SqliteQueryBuilder query, string direction = "asc")
    {
        ArgumentNullException.ThrowIfNull(query);
        var normalized = direction?.ToLowerInvariant();
        if (normalized is not ("asc" or "desc")) throw new ArgumentException("Order direction must be asc or desc.", nameof(direction));
        var sql = ImportSubquery(query, query.ToSql(), BindOrder);
        (HasUnions ? unionOrders : orders).Add(("", "(" + sql + ") " + normalized));
        return this;
    }
    public SqliteQueryBuilder OrderBy(Action<SqliteQueryBuilder> configure, string direction = "asc") => OrderBy(BuildScalarQuery(configure), direction);
    public SqliteQueryBuilder OrderByDesc(SqliteQueryBuilder query) => OrderBy(query, "desc");
    public SqliteQueryBuilder OrderByDesc(Action<SqliteQueryBuilder> configure) => OrderBy(configure, "desc");
}
