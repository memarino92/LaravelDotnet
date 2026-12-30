using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public sealed class HasOneRelation<T> : HasOneOrManyRelation<T> where T : Model, new()
{
    internal HasOneRelation(Model parent, DbConnection connection, string foreignKey, string localKey,
        DbTransaction? transaction) : base(parent, connection, foreignKey, localKey, transaction) { }

    public new HasOneRelation<T> Inverse(string name) { base.Inverse(name); return this; }

    public T? GetResults() => Parent.GetAttribute(LocalKeyName) is null ? null : First();
}
