using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    private Dictionary<string, Action<ModelQuery<T>>> eagerRecipes { get => queryState.eagerRecipes; set => queryState.eagerRecipes = value; }
    private List<Action<ModelQuery<T>>> onCloneCallbacks { get => queryState.onCloneCallbacks; set => queryState.onCloneCallbacks = value; }

    /// <summary>Copy query state while retaining the connection, transaction, and related parent.</summary>
    public virtual ModelQuery<T> Clone() => CopyQuery();

    protected ModelQuery<T> CloneForTransaction(DbTransaction transaction)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        return CopyQuery(transaction, rebind: true, notify: false);
    }

    protected virtual void RebindTransaction(DbTransaction transaction) => this.transaction = transaction;

    private ModelQuery<T> CopyQuery(DbTransaction? transaction = null, bool rebind = false, bool notify = true)
    {
        var clone = (ModelQuery<T>)MemberwiseClone();
        clone.queryState = queryState.Copy();
        if (rebind) clone.RebindTransaction(transaction!);
        clone.QueryBuilder = QueryBuilder.Clone();
        clone.queryCasts = new(queryCasts, StringComparer.Ordinal);
        clone.pendingAttributes = new(pendingAttributes, StringComparer.Ordinal);
        clone.aggregateAliases = new(aggregateAliases, StringComparer.Ordinal);
        clone.onCloneCallbacks = new(onCloneCallbacks);
        clone.eagerLoads = new(StringComparer.Ordinal);
        clone.eagerRecipes = new(StringComparer.Ordinal);
        clone.deferNestedEagerLoads = false;
        clone.quietCreationDepth = 0;
        foreach (var recipe in eagerRecipes.Values) recipe(clone);
        clone.CopyCloneState();
        if (notify)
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
