namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public ModelQuery<T> WhereIn<TValue>(string column, IEnumerable<TValue> values) { QueryBuilder.WhereIn(column, values); return this; }
    public ModelQuery<T> WhereIn(string column, SqliteQueryBuilder query) { QueryBuilder.WhereIn(column, query); return this; }
    public ModelQuery<T> WhereIn(string column, Action<SqliteQueryBuilder> configure) { QueryBuilder.WhereIn(column, configure); return this; }
    public ModelQuery<T> WhereIn<TOther>(string column, ModelQuery<TOther> query) where TOther : Model, new() => WhereIn(column, ScalarModelSource(query));
    public ModelQuery<T> WhereNotIn<TValue>(string column, IEnumerable<TValue> values) { QueryBuilder.WhereNotIn(column, values); return this; }
    public ModelQuery<T> WhereNotIn(string column, SqliteQueryBuilder query) { QueryBuilder.WhereNotIn(column, query); return this; }
    public ModelQuery<T> WhereNotIn(string column, Action<SqliteQueryBuilder> configure) { QueryBuilder.WhereNotIn(column, configure); return this; }
    public ModelQuery<T> WhereNotIn<TOther>(string column, ModelQuery<TOther> query) where TOther : Model, new() => WhereNotIn(column, ScalarModelSource(query));
    public ModelQuery<T> OrWhereIn<TValue>(string column, IEnumerable<TValue> values) { QueryBuilder.OrWhereIn(column, values); return this; }
    public ModelQuery<T> OrWhereIn(string column, SqliteQueryBuilder query) { QueryBuilder.OrWhereIn(column, query); return this; }
    public ModelQuery<T> OrWhereIn(string column, Action<SqliteQueryBuilder> configure) { QueryBuilder.OrWhereIn(column, configure); return this; }
    public ModelQuery<T> OrWhereIn<TOther>(string column, ModelQuery<TOther> query) where TOther : Model, new() => OrWhereIn(column, ScalarModelSource(query));
    public ModelQuery<T> OrWhereNotIn<TValue>(string column, IEnumerable<TValue> values) { QueryBuilder.OrWhereNotIn(column, values); return this; }
    public ModelQuery<T> OrWhereNotIn(string column, SqliteQueryBuilder query) { QueryBuilder.OrWhereNotIn(column, query); return this; }
    public ModelQuery<T> OrWhereNotIn(string column, Action<SqliteQueryBuilder> configure) { QueryBuilder.OrWhereNotIn(column, configure); return this; }
    public ModelQuery<T> OrWhereNotIn<TOther>(string column, ModelQuery<TOther> query) where TOther : Model, new() => OrWhereNotIn(column, ScalarModelSource(query));
}
