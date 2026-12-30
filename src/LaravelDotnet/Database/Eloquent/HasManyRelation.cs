using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public sealed class HasManyRelation<T> : HasOneOrManyRelation<T> where T : Model, new()
{
    public override HasManyRelation<T> Clone() => (HasManyRelation<T>)base.Clone();

    internal HasManyRelation(Model parent, DbConnection connection, string foreignKey, string localKey,
        DbTransaction? transaction) : base(parent, connection, foreignKey, localKey, transaction) { }

    public new HasManyRelation<T> Inverse(string name) { base.Inverse(name); return this; }
}
