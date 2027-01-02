namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public ModelQuery<T> WhereIn<TValue>(ISqlExpression column, IEnumerable<TValue> values) { QueryBuilder.WhereIn(column, values); return this; }
    public ModelQuery<T> WhereIn(ISqlExpression column, SqliteQueryBuilder query) { QueryBuilder.WhereIn(column, query); return this; }
    public ModelQuery<T> WhereIn(ISqlExpression column, Action<SqliteQueryBuilder> configure) { QueryBuilder.WhereIn(column, configure); return this; }
    public ModelQuery<T> WhereIn<TOther>(ISqlExpression column, ModelQuery<TOther> query) where TOther : Model, new() => WhereIn(column, ScalarModelSource(query));
    public ModelQuery<T> WhereNotIn<TValue>(ISqlExpression column, IEnumerable<TValue> values) { QueryBuilder.WhereNotIn(column, values); return this; }
    public ModelQuery<T> WhereNotIn(ISqlExpression column, SqliteQueryBuilder query) { QueryBuilder.WhereNotIn(column, query); return this; }
    public ModelQuery<T> WhereNotIn(ISqlExpression column, Action<SqliteQueryBuilder> configure) { QueryBuilder.WhereNotIn(column, configure); return this; }
    public ModelQuery<T> WhereNotIn<TOther>(ISqlExpression column, ModelQuery<TOther> query) where TOther : Model, new() => WhereNotIn(column, ScalarModelSource(query));
    public ModelQuery<T> OrWhereIn<TValue>(ISqlExpression column, IEnumerable<TValue> values) { QueryBuilder.OrWhereIn(column, values); return this; }
    public ModelQuery<T> OrWhereIn(ISqlExpression column, SqliteQueryBuilder query) { QueryBuilder.OrWhereIn(column, query); return this; }
    public ModelQuery<T> OrWhereIn(ISqlExpression column, Action<SqliteQueryBuilder> configure) { QueryBuilder.OrWhereIn(column, configure); return this; }
    public ModelQuery<T> OrWhereIn<TOther>(ISqlExpression column, ModelQuery<TOther> query) where TOther : Model, new() => OrWhereIn(column, ScalarModelSource(query));
    public ModelQuery<T> OrWhereNotIn<TValue>(ISqlExpression column, IEnumerable<TValue> values) { QueryBuilder.OrWhereNotIn(column, values); return this; }
    public ModelQuery<T> OrWhereNotIn(ISqlExpression column, SqliteQueryBuilder query) { QueryBuilder.OrWhereNotIn(column, query); return this; }
    public ModelQuery<T> OrWhereNotIn(ISqlExpression column, Action<SqliteQueryBuilder> configure) { QueryBuilder.OrWhereNotIn(column, configure); return this; }
    public ModelQuery<T> OrWhereNotIn<TOther>(ISqlExpression column, ModelQuery<TOther> query) where TOther : Model, new() => OrWhereNotIn(column, ScalarModelSource(query));
    public ModelQuery<T> WhereIntegerInRaw<TValue>(ISqlExpression column, IEnumerable<TValue> values) { QueryBuilder.WhereIntegerInRaw(column, values); return this; }
    public ModelQuery<T> OrWhereIntegerInRaw<TValue>(ISqlExpression column, IEnumerable<TValue> values) { QueryBuilder.OrWhereIntegerInRaw(column, values); return this; }
    public ModelQuery<T> WhereIntegerNotInRaw<TValue>(ISqlExpression column, IEnumerable<TValue> values) { QueryBuilder.WhereIntegerNotInRaw(column, values); return this; }
    public ModelQuery<T> OrWhereIntegerNotInRaw<TValue>(ISqlExpression column, IEnumerable<TValue> values) { QueryBuilder.OrWhereIntegerNotInRaw(column, values); return this; }
}
