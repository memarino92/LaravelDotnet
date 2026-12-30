using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public sealed class BelongsToRelation<T> : ModelRelationQuery<T> where T : Model, new()
{
    public override BelongsToRelation<T> Clone() => (BelongsToRelation<T>)base.Clone();

    private ModelDefault<T>? defaultModel;
    public BelongsToRelation<T> WithDefault(bool enabled = true)
    { defaultModel = enabled ? ModelDefault<T>.Empty : null; return this; }
    public BelongsToRelation<T> WithDefault(ModelDefault<T> definition)
    { ArgumentNullException.ThrowIfNull(definition); defaultModel = definition; return this; }
    public BelongsToRelation<T> WithDefault(IReadOnlyDictionary<string, object?> attributes) =>
        WithDefault(ModelDefault<T>.WithAttributes(attributes));
    public BelongsToRelation<T> WithDefault(Action<T, Model> configure) => WithDefault(ModelDefault<T>.Configure(configure));

    public override T? GetResults() => (Child.GetAttribute(ForeignKeyName) is null ? null : First())
        ?? defaultModel?.Create(Child, EventDispatcher);

    public Model Child { get; }
    public string ForeignKeyName { get; }
    public string OwnerKeyName { get; }
    public string RelationName { get; }

    internal BelongsToRelation(Model child, DbConnection connection, string foreignKey, string ownerKey,
        string relationName, DbTransaction? transaction) : base(connection, transaction)
    {
        ArgumentException.ThrowIfNullOrEmpty(relationName);
        Child = child;
        ForeignKeyName = foreignKey;
        OwnerKeyName = ownerKey;
        RelationName = relationName;
        Where(ownerKey, child.GetAttribute(foreignKey));
        QueryBuilder.WhereNotNull(ownerKey);
    }

    public Model Associate(object? owner)
    {
        Child.SetAttribute(ForeignKeyName, owner is Model model ? model.GetAttribute(OwnerKeyName) : owner);
        if (owner is Model related) Child.SetRelation(RelationName, related);
        else Child.UnsetRelation(RelationName);
        return Child;
    }

    public Model Dissociate()
    {
        Child.SetAttribute(ForeignKeyName, null);
        Child.SetRelation(RelationName, null);
        return Child;
    }
}
