namespace LaravelDotnet.Database.Eloquent;

public abstract partial class HasOneOrManyRelation<T> where T : Model, new()
{
    public override HasOneOrManyRelation<T> WithAttributes(string attribute, object? value, bool asConditions = true)
    { base.WithAttributes(attribute, value, asConditions); return this; }

    public override HasOneOrManyRelation<T> WithAttributes(IReadOnlyDictionary<string, object?> attributes, bool asConditions = true)
    { base.WithAttributes(attributes, asConditions); return this; }

    protected override IReadOnlyDictionary<string, object?> GetCreationAttributes(IReadOnlyDictionary<string, object?> attributes, bool force) =>
        force ? MergePendingAttributes(attributes) : attributes;

    public IReadOnlyList<T> MakeMany(IEnumerable<IReadOnlyDictionary<string, object?>> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        return records.Select(Make).ToArray();
    }
}
