using LaravelDotnet.Support;

namespace LaravelDotnet.Database.Eloquent;

public partial class BelongsToManyRelation<T> : INamedModelRelation where T : Model, new()
{
    private string? relationName;
    private string? inverseRelationName;
    public string RelationName => relationName ?? InferRelationName(typeof(T));
    public string InverseRelationName => inverseRelationName ?? InferRelationName(Parent.GetType());

    public BelongsToManyRelation<T> Named(string name, string? inverseName = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (inverseName is not null) ArgumentException.ThrowIfNullOrEmpty(inverseName);
        relationName = name;
        inverseRelationName = inverseName;
        return this;
    }

    void INamedModelRelation.SetRelationName(string name) => relationName = name;

    private static string InferRelationName(Type type)
    {
        var name = Str.PluralStudly(type.Name);
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    public IReadOnlyList<object?> AllRelatedIds() => CurrentIds();

    public void TouchIfTouching()
    {
        if (new T().Touches(InverseRelationName)) Parent.Touch(connection, transaction: transaction);
        if (Parent.Touches(RelationName)) Touch();
    }
}
