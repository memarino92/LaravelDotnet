using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public sealed class MorphManyRelation<T> : MorphOneOrManyRelation<T> where T : Model, new()
{
    public override MorphManyRelation<T> Clone() => (MorphManyRelation<T>)base.Clone();

    public override MorphOneRelation<T> One() => new(this);

    public override MorphManyRelation<T> WithAttributes(string attribute, object? value, bool asConditions = true)
    { base.WithAttributes(attribute, value, asConditions); return this; }

    public override MorphManyRelation<T> WithAttributes(IReadOnlyDictionary<string, object?> attributes, bool asConditions = true)
    { base.WithAttributes(attributes, asConditions); return this; }

    internal MorphManyRelation(Model parent, DbConnection connection, string typeColumn, string idColumn,
        string localKey, DbTransaction? transaction) : base(parent, connection, typeColumn, idColumn, localKey, transaction) { }

    public new MorphManyRelation<T> Inverse(string name) { base.Inverse(name); return this; }
}
