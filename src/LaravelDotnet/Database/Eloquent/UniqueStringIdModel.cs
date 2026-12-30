namespace LaravelDotnet.Database.Eloquent;

/// <summary>Base for generated string identifiers with route-binding validation.</summary>
public abstract class UniqueStringIdModel : Model
{
    public override bool UsesUniqueIds => true;
    public override IReadOnlyCollection<string> UniqueIds => UsesUniqueIds ? [KeyName] : base.UniqueIds;
    public override string KeyType => UniqueIds.Contains(KeyName, StringComparer.Ordinal) ? "string" : base.KeyType;
    public override bool Incrementing => !UniqueIds.Contains(KeyName, StringComparer.Ordinal) && base.Incrementing;
    public abstract override string NewUniqueId();
    protected abstract bool IsValidUniqueId(object? value);

    public override ModelQuery<TModel> ResolveRouteBindingQuery<TModel>(ModelQuery<TModel> query, object? value, string? field = null)
    {
        var column = field ?? RouteKeyName;
        if (UniqueIds.Contains(column, StringComparer.Ordinal) && !IsValidUniqueId(value))
            throw new ModelNotFoundException(GetType(), [value]);
        return base.ResolveRouteBindingQuery(query, value, field);
    }
}
