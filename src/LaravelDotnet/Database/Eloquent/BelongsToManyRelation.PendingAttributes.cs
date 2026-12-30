namespace LaravelDotnet.Database.Eloquent;

public partial class BelongsToManyRelation<T> where T : Model, new()
{
    private Dictionary<string, object?> pivotValues = new(StringComparer.Ordinal);

    public override BelongsToManyRelation<T> WithAttributes(string attribute, object? value, bool asConditions = true)
    { base.WithAttributes(attribute, value, asConditions); return this; }

    public override BelongsToManyRelation<T> WithAttributes(IReadOnlyDictionary<string, object?> attributes, bool asConditions = true)
    { base.WithAttributes(attributes, asConditions); return this; }

    public virtual BelongsToManyRelation<T> WithPivotValue(string column, object? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(column);
        ArgumentNullException.ThrowIfNull(value);
        pivotValues[column] = value;
        return WherePivot(column, value);
    }

    public virtual BelongsToManyRelation<T> WithPivotValue(IReadOnlyDictionary<string, object?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        foreach (var (column, value) in values) WithPivotValue(column, value);
        return this;
    }
}
