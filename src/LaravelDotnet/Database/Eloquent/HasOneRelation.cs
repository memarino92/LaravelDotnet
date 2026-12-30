using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public sealed partial class HasOneRelation<T> : HasOneOrManyRelation<T> where T : Model, new()
{
    protected override IReadOnlyList<string> GetOneOfManyGroups() => [ForeignKeyName];

    public override HasOneRelation<T> Clone() => (HasOneRelation<T>)base.Clone();

    internal HasOneRelation(HasOneOrManyRelation<T> source) : base(source) { }

    private ModelDefault<T>? defaultModel;
    public HasOneRelation<T> WithDefault(bool enabled = true)
    { defaultModel = enabled ? ModelDefault<T>.Empty : null; return this; }
    public HasOneRelation<T> WithDefault(ModelDefault<T> definition)
    { ArgumentNullException.ThrowIfNull(definition); defaultModel = definition; return this; }
    public HasOneRelation<T> WithDefault(IReadOnlyDictionary<string, object?> attributes) =>
        WithDefault(ModelDefault<T>.WithAttributes(attributes));
    public HasOneRelation<T> WithDefault(Action<T, Model> configure) => WithDefault(ModelDefault<T>.Configure(configure));

    internal HasOneRelation(Model parent, DbConnection connection, string foreignKey, string localKey,
        DbTransaction? transaction) : base(parent, connection, foreignKey, localKey, transaction) { }

    public new HasOneRelation<T> Inverse(string name) { base.Inverse(name); return this; }

    public override T? GetResults() => (Parent.GetAttribute(LocalKeyName) is null ? null : First())
        ?? defaultModel?.Create(Parent, EventDispatcher, PrepareForCreate);
}
