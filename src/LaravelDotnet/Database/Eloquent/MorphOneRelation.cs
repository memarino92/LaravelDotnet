using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public sealed partial class MorphOneRelation<T> : MorphOneOrManyRelation<T> where T : Model, new()
{
    protected override IReadOnlyList<string> GetOneOfManyGroups() => [ForeignKeyName, MorphType];

    public override MorphOneRelation<T> Clone() => (MorphOneRelation<T>)base.Clone();

    internal MorphOneRelation(MorphOneOrManyRelation<T> source) : base(source) { }

    private ModelDefault<T>? defaultModel;
    internal MorphOneRelation(Model parent, DbConnection connection, string typeColumn, string idColumn,
        string localKey, DbTransaction? transaction) : base(parent, connection, typeColumn, idColumn, localKey, transaction) { }

    public new MorphOneRelation<T> Inverse(string name) { base.Inverse(name); return this; }
    public MorphOneRelation<T> WithDefault(bool enabled = true)
    { defaultModel = enabled ? ModelDefault<T>.Empty : null; return this; }
    public MorphOneRelation<T> WithDefault(ModelDefault<T> definition)
    { ArgumentNullException.ThrowIfNull(definition); defaultModel = definition; return this; }
    public MorphOneRelation<T> WithDefault(IReadOnlyDictionary<string, object?> attributes) =>
        WithDefault(ModelDefault<T>.WithAttributes(attributes));
    public MorphOneRelation<T> WithDefault(Action<T, Model> configure) => WithDefault(ModelDefault<T>.Configure(configure));
    public override T? GetResults() => (Parent.GetAttribute(LocalKeyName) is null ? null : First())
        ?? defaultModel?.Create(Parent, EventDispatcher, PrepareForCreate);
}
