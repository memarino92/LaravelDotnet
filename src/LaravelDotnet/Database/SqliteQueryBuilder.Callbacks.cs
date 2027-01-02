namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    public SqliteQueryBuilder Tap(Action<SqliteQueryBuilder> callback)
    {
        ArgumentNullException.ThrowIfNull(callback); callback(this); return this;
    }
    public SqliteQueryBuilder Tap<TResult>(Func<SqliteQueryBuilder, TResult> callback)
    {
        ArgumentNullException.ThrowIfNull(callback); callback(this); return this;
    }
    public SqliteQueryBuilder Pipe(Action<SqliteQueryBuilder> callback) => Tap(callback);
    public SqliteQueryBuilder Pipe(Func<SqliteQueryBuilder, SqliteQueryBuilder?> callback)
    {
        ArgumentNullException.ThrowIfNull(callback); return callback(this) ?? this;
    }
    public object Pipe(Func<SqliteQueryBuilder, object?> callback)
    {
        ArgumentNullException.ThrowIfNull(callback); return callback(this) ?? this;
    }
}
