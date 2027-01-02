namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public ModelQuery<T> OrderBy(SqliteQueryBuilder query, string direction = "asc") { QueryBuilder.OrderBy(query, direction); return this; }
    public ModelQuery<T> OrderBy(Action<SqliteQueryBuilder> configure, string direction = "asc") { QueryBuilder.OrderBy(configure, direction); return this; }
    public ModelQuery<T> OrderBy<TOther>(ModelQuery<TOther> query, string direction = "asc") where TOther : Model, new() => OrderBy(ScalarModelSource(query), direction);
    public ModelQuery<T> OrderByDesc(SqliteQueryBuilder query) => OrderBy(query, "desc");
    public ModelQuery<T> OrderByDesc(Action<SqliteQueryBuilder> configure) => OrderBy(configure, "desc");
    public ModelQuery<T> OrderByDesc<TOther>(ModelQuery<TOther> query) where TOther : Model, new() => OrderBy(query, "desc");
}
