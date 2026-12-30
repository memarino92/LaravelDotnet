using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public abstract partial class HasOneOrManyRelation<T> : ModelRelationQuery<T> where T : Model, new()
{
    protected override void RebindTransaction(DbTransaction transaction)
    {
        base.RebindTransaction(transaction);
        this.transaction = transaction;
    }

    private readonly DbConnection connection;
    private DbTransaction? transaction;
    private string? inverseName;
    public Model Parent { get; }
    public string ForeignKeyName { get; }
    public string LocalKeyName { get; }

    protected HasOneOrManyRelation(Model parent, DbConnection connection, string foreignKey, string localKey,
        DbTransaction? transaction) : base(connection, transaction)
    {
        Parent = parent;
        ForeignKeyName = foreignKey;
        LocalKeyName = localKey;
        this.connection = connection;
        this.transaction = transaction;
        Where(Qualify(foreignKey), parent.GetAttribute(localKey));
        QueryBuilder.WhereNotNull(Qualify(foreignKey));
    }

    protected HasOneOrManyRelation(HasOneOrManyRelation<T> source) : base(source)
    {
        connection = source.connection;
        transaction = source.transaction;
        Parent = source.Parent;
        ForeignKeyName = source.ForeignKeyName;
        LocalKeyName = source.LocalKeyName;
        inverseName = source.inverseName;
    }

    public virtual HasOneOrManyRelation<T> One() => this;

    public HasOneOrManyRelation<T> Inverse(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        inverseName = name;
        return this;
    }

    protected override void PrepareForCreate(T model)
    {
        model.SetAttribute(ForeignKeyName, Parent.GetAttribute(LocalKeyName));
        ApplyPendingAttributes(model);
        if (inverseName is not null) model.SetRelation(inverseName, Parent);
    }

    protected override void PrepareUpsertRow(IDictionary<string, object?> row)
    {
        base.PrepareUpsertRow(row);
        row[ForeignKeyName] = Parent.GetAttribute(LocalKeyName);
    }

    protected override T Hydrate(IReadOnlyDictionary<string, object?> row)
    {
        var model = base.Hydrate(row);
        if (inverseName is not null) model.SetRelation(inverseName, Parent);
        return model;
    }

    public T? Save(T model)
    {
        ArgumentNullException.ThrowIfNull(model);
        PrepareForCreate(model);
        model.EventDispatcher ??= EventDispatcher;
        return model.Save(connection, transaction) ? model : null;
    }

    public IReadOnlyList<T> SaveMany(IEnumerable<T> models)
    {
        ArgumentNullException.ThrowIfNull(models);
        var items = models.ToArray();
        foreach (var model in items) Save(model);
        return items;
    }

    public IReadOnlyList<T> CreateMany(IEnumerable<IReadOnlyDictionary<string, object?>> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var items = new List<T>();
        foreach (var attributes in records) items.Add(Create(attributes));
        return items;
    }
}
