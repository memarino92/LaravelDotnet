namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    private Dictionary<string, Action<ModelQuery<T>>> eagerRecipes = new(StringComparer.Ordinal);
    private List<Action<ModelQuery<T>>> onCloneCallbacks = [];

    /// <summary>Copy query state while retaining the connection, transaction, and related parent.</summary>
    public virtual ModelQuery<T> Clone()
    {
        var clone = (ModelQuery<T>)MemberwiseClone();
        clone.QueryBuilder = QueryBuilder.Clone();
        clone.queryCasts = new(queryCasts, StringComparer.Ordinal);
        clone.aggregateAliases = new(aggregateAliases, StringComparer.Ordinal);
        clone.onCloneCallbacks = new(onCloneCallbacks);
        clone.eagerLoads = new(StringComparer.Ordinal);
        clone.eagerRecipes = new(StringComparer.Ordinal);
        clone.deferNestedEagerLoads = false;
        clone.quietCreationDepth = 0;
        foreach (var recipe in eagerRecipes.Values) recipe(clone);
        clone.CopyCloneState();
        foreach (var callback in clone.onCloneCallbacks.ToArray()) callback(clone);
        return clone;
    }

    public ModelQuery<T> OnClone(Action<ModelQuery<T>> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        onCloneCallbacks.Add(callback);
        return this;
    }

    /// <summary>Detach mutable state owned by a derived query.</summary>
    protected virtual void CopyCloneState() { }
}
