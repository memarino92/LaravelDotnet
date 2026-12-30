using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public sealed class ModelQuery<T> where T : Model, new()
{
    private readonly DbConnection connection;
    private readonly DbTransaction? transaction;
    private readonly Dictionary<string, object?> creationAttributes = [];

    internal ModelQuery<T> WithCreationAttribute(string key, object? value)
    {
        creationAttributes[key] = value;
        return this;
    }
    public SqliteQueryBuilder QueryBuilder { get; }
    public LaravelDotnet.Events.EventDispatcher? EventDispatcher { get; set; }

    public ModelQuery(DbConnection connection, DbTransaction? transaction = null)
    {
        ArgumentNullException.ThrowIfNull(connection);
        this.connection = connection;
        this.transaction = transaction;
        QueryBuilder = new(new T().Table);
    }

    public ModelQuery<T> Where(string column, object? value) { QueryBuilder.Where(column, value); return this; }
    public ModelQuery<T> Where(string column, string comparison, object? value) { QueryBuilder.Where(column, comparison, value); return this; }
    public ModelQuery<T> OrderBy(string column, string direction = "asc") { QueryBuilder.OrderBy(column, direction); return this; }
    public ModelQuery<T> Limit(long count) { QueryBuilder.Limit(count); return this; }
    public IReadOnlyList<T> Get() => QueryBuilder.Get(connection, transaction: transaction).Select(Hydrate).ToArray();
    public T? First() => QueryBuilder.First(connection, transaction: transaction) is { } row ? Hydrate(row) : null;
    public T? Find(object id) => Where(new T().KeyName, id).First();
    public T FirstOrFail() => First() ?? throw new ModelNotFoundException(typeof(T));
    public T FindOrFail(object id) => Find(id) ?? throw new ModelNotFoundException(typeof(T), [id]);
    public long Count() => QueryBuilder.Count(connection, transaction: transaction);
    public bool Exists() => QueryBuilder.Exists(connection, transaction);

    public T Create(IReadOnlyDictionary<string, object?> attributes)
    {
        var model = new T { EventDispatcher = EventDispatcher };
        model.Fill(attributes);
        model.ForceFill(creationAttributes);
        model.Save(connection, transaction);
        return model;
    }

    private T Hydrate(IReadOnlyDictionary<string, object?> row) => Model.Hydrate<T>(row, EventDispatcher);
}
