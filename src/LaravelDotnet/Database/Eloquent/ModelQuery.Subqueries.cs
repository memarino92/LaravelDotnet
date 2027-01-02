namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> : ISqlSubquerySource where T : Model, new()
{
    public ModelQuery<T> Where(SqliteQueryBuilder query, object? value) { QueryBuilder.Where(query, value); return this; }
    public ModelQuery<T> Where(SqliteQueryBuilder query, string comparison, object? value) { QueryBuilder.Where(query, comparison, value); return this; }
    public ModelQuery<T> OrWhere(SqliteQueryBuilder query, object? value) { QueryBuilder.OrWhere(query, value); return this; }
    public ModelQuery<T> OrWhere(SqliteQueryBuilder query, string comparison, object? value) { QueryBuilder.OrWhere(query, comparison, value); return this; }
    public ModelQuery<T> Where(SqlExpression expression, object? value) { QueryBuilder.Where(expression, value); return this; }
    public ModelQuery<T> Where(SqlExpression expression, string comparison, object? value) { QueryBuilder.Where(expression, comparison, value); return this; }
    public ModelQuery<T> OrWhere(SqlExpression expression, object? value) { QueryBuilder.OrWhere(expression, value); return this; }
    public ModelQuery<T> OrWhere(SqlExpression expression, string comparison, object? value) { QueryBuilder.OrWhere(expression, comparison, value); return this; }
    public ModelQuery<T> Where(Action<SqliteQueryBuilder> query, object? value) { QueryBuilder.Where(query, value); return this; }
    public ModelQuery<T> Where(Action<SqliteQueryBuilder> query, string comparison, object? value) { QueryBuilder.Where(query, comparison, value); return this; }
    public ModelQuery<T> OrWhere(Action<SqliteQueryBuilder> query, object? value) { QueryBuilder.OrWhere(query, value); return this; }
    public ModelQuery<T> OrWhere(Action<SqliteQueryBuilder> query, string comparison, object? value) { QueryBuilder.OrWhere(query, comparison, value); return this; }
    public ModelQuery<T> WhereSubquery(string column, Action<SqliteQueryBuilder> query) { QueryBuilder.WhereSubquery(column, query); return this; }
    public ModelQuery<T> WhereSubquery(string column, string comparison, Action<SqliteQueryBuilder> query) { QueryBuilder.WhereSubquery(column, comparison, query); return this; }
    public ModelQuery<T> OrWhereSubquery(string column, Action<SqliteQueryBuilder> query) { QueryBuilder.OrWhereSubquery(column, query); return this; }
    public ModelQuery<T> OrWhereSubquery(string column, string comparison, Action<SqliteQueryBuilder> query) { QueryBuilder.OrWhereSubquery(column, comparison, query); return this; }
    public ModelQuery<T> Where<TOther>(ModelQuery<TOther> query, object? value) where TOther : Model, new() => Where(ScalarModelSource(query), value);
    public ModelQuery<T> Where<TOther>(ModelQuery<TOther> query, string comparison, object? value) where TOther : Model, new() => Where(ScalarModelSource(query), comparison, value);
    public ModelQuery<T> OrWhere<TOther>(ModelQuery<TOther> query, object? value) where TOther : Model, new() => OrWhere(ScalarModelSource(query), value);
    public ModelQuery<T> OrWhere<TOther>(ModelQuery<TOther> query, string comparison, object? value) where TOther : Model, new() => OrWhere(ScalarModelSource(query), comparison, value);
    private static SqliteQueryBuilder ScalarModelSource<TOther>(ModelQuery<TOther> query) where TOther : Model, new()
    {
        ArgumentNullException.ThrowIfNull(query); return query.ToBase();
    }
}
