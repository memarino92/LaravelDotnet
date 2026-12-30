using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public sealed partial class HasOneThroughRelation<T, TThrough> : HasOneOrManyThroughRelation<T, TThrough>
    where T : Model, new() where TThrough : Model, new()
{
    public override HasOneThroughRelation<T, TThrough> Clone() => (HasOneThroughRelation<T, TThrough>)base.Clone();

    internal HasOneThroughRelation(HasOneOrManyThroughRelation<T, TThrough> source) : base(source) { }

    private ModelDefault<T>? defaultModel;
    internal HasOneThroughRelation(Model parent, DbConnection connection, string? firstKey, string? secondKey,
        string? localKey, string? secondLocalKey, DbTransaction? transaction, bool constrainParent = true,
        string? queryAlias = null, string scopePath = "r", string? outerQualifier = null)
        : base(parent, connection, firstKey, secondKey, localKey, secondLocalKey, transaction, constrainParent, queryAlias, scopePath, outerQualifier) { }

    public new HasOneThroughRelation<T, TThrough> WithTrashedParents(bool include = true)
    { base.WithTrashedParents(include); return this; }
    public HasOneThroughRelation<T, TThrough> WithDefault(bool enabled = true)
    { defaultModel = enabled ? ModelDefault<T>.Empty : null; return this; }
    public HasOneThroughRelation<T, TThrough> WithDefault(ModelDefault<T> definition)
    { ArgumentNullException.ThrowIfNull(definition); defaultModel = definition; return this; }
    public HasOneThroughRelation<T, TThrough> WithDefault(IReadOnlyDictionary<string, object?> attributes) =>
        WithDefault(ModelDefault<T>.WithAttributes(attributes));
    public HasOneThroughRelation<T, TThrough> WithDefault(Action<T, Model> configure) => WithDefault(ModelDefault<T>.Configure(configure));
    public override T? GetResults() => (Parent.GetAttribute(LocalKey) is null ? null : First())
        ?? defaultModel?.Create(Parent, EventDispatcher);
}
