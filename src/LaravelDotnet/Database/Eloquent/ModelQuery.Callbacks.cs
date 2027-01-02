namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public ModelQuery<T> BeforeQuery(Action<SqliteQueryBuilder> callback)
    {
        QueryBuilder.BeforeQuery(callback); return this;
    }

    public ModelQuery<T> Tap(Action<ModelQuery<T>> callback)
    {
        ArgumentNullException.ThrowIfNull(callback); callback(this); return this;
    }
    public ModelQuery<T> Tap<TResult>(Func<ModelQuery<T>, TResult> callback)
    {
        ArgumentNullException.ThrowIfNull(callback); callback(this); return this;
    }
    public ModelQuery<T> Pipe(Action<ModelQuery<T>> callback) => Tap(callback);
    public ModelQuery<T> Pipe(Func<ModelQuery<T>, ModelQuery<T>?> callback)
    {
        ArgumentNullException.ThrowIfNull(callback); return callback(this) ?? this;
    }
    public object Pipe(Func<ModelQuery<T>, object?> callback)
    {
        ArgumentNullException.ThrowIfNull(callback); return callback(this) ?? this;
    }
}
