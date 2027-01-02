namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public ModelQuery<T> WhereExists(SqliteQueryBuilder query) { QueryBuilder.WhereExists(query); return this; }
    public ModelQuery<T> WhereExists(Action<SqliteQueryBuilder> configure) { QueryBuilder.WhereExists(configure); return this; }
    public ModelQuery<T> WhereExists<TOther>(ModelQuery<TOther> query) where TOther : Model, new() => WhereExists(ScalarModelSource(query));
    public ModelQuery<T> WhereNotExists(SqliteQueryBuilder query) { QueryBuilder.WhereNotExists(query); return this; }
    public ModelQuery<T> WhereNotExists(Action<SqliteQueryBuilder> configure) { QueryBuilder.WhereNotExists(configure); return this; }
    public ModelQuery<T> WhereNotExists<TOther>(ModelQuery<TOther> query) where TOther : Model, new() => WhereNotExists(ScalarModelSource(query));
    public ModelQuery<T> OrWhereExists(SqliteQueryBuilder query) { QueryBuilder.OrWhereExists(query); return this; }
    public ModelQuery<T> OrWhereExists(Action<SqliteQueryBuilder> configure) { QueryBuilder.OrWhereExists(configure); return this; }
    public ModelQuery<T> OrWhereExists<TOther>(ModelQuery<TOther> query) where TOther : Model, new() => OrWhereExists(ScalarModelSource(query));
    public ModelQuery<T> OrWhereNotExists(SqliteQueryBuilder query) { QueryBuilder.OrWhereNotExists(query); return this; }
    public ModelQuery<T> OrWhereNotExists(Action<SqliteQueryBuilder> configure) { QueryBuilder.OrWhereNotExists(configure); return this; }
    public ModelQuery<T> OrWhereNotExists<TOther>(ModelQuery<TOther> query) where TOther : Model, new() => OrWhereNotExists(ScalarModelSource(query));
}
