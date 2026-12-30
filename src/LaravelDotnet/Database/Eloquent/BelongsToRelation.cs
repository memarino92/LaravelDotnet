using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public sealed class BelongsToRelation<T> : ModelQuery<T> where T : Model, new()
{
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
