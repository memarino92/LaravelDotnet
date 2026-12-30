using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public sealed class HasManyRelation<T> : HasOneOrManyRelation<T> where T : Model, new()
{
    public override HasManyRelation<T> Clone() => (HasManyRelation<T>)base.Clone();

    public override HasOneRelation<T> One() => new(this);

    public override HasManyRelation<T> WithAttributes(string attribute, object? value, bool asConditions = true)
    { base.WithAttributes(attribute, value, asConditions); return this; }

    public override HasManyRelation<T> WithAttributes(IReadOnlyDictionary<string, object?> attributes, bool asConditions = true)
    { base.WithAttributes(attributes, asConditions); return this; }

    internal HasManyRelation(Model parent, DbConnection connection, string foreignKey, string localKey,
        DbTransaction? transaction) : base(parent, connection, foreignKey, localKey, transaction) { }

    public new HasManyRelation<T> Inverse(string name) { base.Inverse(name); return this; }
}
