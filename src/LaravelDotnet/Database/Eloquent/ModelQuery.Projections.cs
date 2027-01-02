namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public ModelQuery<T> Select() { QueryBuilder.Select(); return this; }
    public ModelQuery<T> Select(params string[] columns) { QueryBuilder.Select(columns); return this; }
    public ModelQuery<T> AddSelect(params string[] columns) { QueryBuilder.AddSelect(columns); return this; }
    public ModelQuery<T> SelectRaw(string sql, params object?[] values) { QueryBuilder.SelectRaw(sql, values); return this; }
    public ModelQuery<T> SelectSub(SqliteQueryBuilder query, string alias) { QueryBuilder.SelectSub(query, alias); return this; }
    public ModelQuery<T> SelectSub(Action<SqliteQueryBuilder> configure, string alias) { QueryBuilder.SelectSub(configure, alias); return this; }
    public ModelQuery<T> SelectSub<TOther>(ModelQuery<TOther> query, string alias) where TOther : Model, new() => SelectSub(ScalarModelSource(query), alias);
    public ModelQuery<T> SelectExpression(string expression, string alias) { QueryBuilder.SelectExpression(expression, alias); return this; }
    public ModelQuery<T> SelectExpression(SqlExpression expression, string alias) { QueryBuilder.SelectExpression(expression, alias); return this; }
}
