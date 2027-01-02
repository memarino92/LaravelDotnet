namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public ModelQuery<T> WhereJsonContains(string column, object? value) { QueryBuilder.WhereJsonContains(column, value); return this; }
    public ModelQuery<T> OrWhereJsonContains(string column, object? value) { QueryBuilder.OrWhereJsonContains(column, value); return this; }
    public ModelQuery<T> WhereJsonDoesntContain(string column, object? value) { QueryBuilder.WhereJsonDoesntContain(column, value); return this; }
    public ModelQuery<T> OrWhereJsonDoesntContain(string column, object? value) { QueryBuilder.OrWhereJsonDoesntContain(column, value); return this; }
    public ModelQuery<T> WhereJsonContainsKey(string column) { QueryBuilder.WhereJsonContainsKey(column); return this; }
    public ModelQuery<T> OrWhereJsonContainsKey(string column) { QueryBuilder.OrWhereJsonContainsKey(column); return this; }
    public ModelQuery<T> WhereJsonDoesntContainKey(string column) { QueryBuilder.WhereJsonDoesntContainKey(column); return this; }
    public ModelQuery<T> OrWhereJsonDoesntContainKey(string column) { QueryBuilder.OrWhereJsonDoesntContainKey(column); return this; }
    public ModelQuery<T> WhereJsonLength(string column, object? value) { QueryBuilder.WhereJsonLength(column, value); return this; }
    public ModelQuery<T> WhereJsonLength(string column, string comparison, object? value) { QueryBuilder.WhereJsonLength(column, comparison, value); return this; }
    public ModelQuery<T> OrWhereJsonLength(string column, object? value) { QueryBuilder.OrWhereJsonLength(column, value); return this; }
    public ModelQuery<T> OrWhereJsonLength(string column, string comparison, object? value) { QueryBuilder.OrWhereJsonLength(column, comparison, value); return this; }
}
