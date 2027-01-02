namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public ModelQuery<T> WhereIntegerInRaw<TValue>(string column, IEnumerable<TValue> values) { QueryBuilder.WhereIntegerInRaw(column, values); return this; }
    public ModelQuery<T> OrWhereIntegerInRaw<TValue>(string column, IEnumerable<TValue> values) { QueryBuilder.OrWhereIntegerInRaw(column, values); return this; }
    public ModelQuery<T> WhereIntegerNotInRaw<TValue>(string column, IEnumerable<TValue> values) { QueryBuilder.WhereIntegerNotInRaw(column, values); return this; }
    public ModelQuery<T> OrWhereIntegerNotInRaw<TValue>(string column, IEnumerable<TValue> values) { QueryBuilder.OrWhereIntegerNotInRaw(column, values); return this; }
}
