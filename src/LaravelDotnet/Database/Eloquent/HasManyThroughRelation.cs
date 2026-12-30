using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public sealed class HasManyThroughRelation<T, TThrough> : HasOneOrManyThroughRelation<T, TThrough>
    where T : Model, new() where TThrough : Model, new()
{
    public override HasManyThroughRelation<T, TThrough> Clone() => (HasManyThroughRelation<T, TThrough>)base.Clone();

    internal HasManyThroughRelation(Model parent, DbConnection connection, string? firstKey, string? secondKey,
        string? localKey, string? secondLocalKey, DbTransaction? transaction, bool constrainParent = true,
        string? queryAlias = null, string scopePath = "r", string? outerQualifier = null)
        : base(parent, connection, firstKey, secondKey, localKey, secondLocalKey, transaction, constrainParent, queryAlias, scopePath, outerQualifier) { }

    public new HasManyThroughRelation<T, TThrough> WithTrashedParents(bool include = true)
    { base.WithTrashedParents(include); return this; }
}
