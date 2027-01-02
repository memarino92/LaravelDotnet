namespace LaravelDotnet.Database;

public sealed partial class SqliteQueryBuilder
{
    private readonly List<Action<SqliteQueryBuilder>> beforeQueryCallbacks = [];
    private bool applyingBeforeQueryCallbacks;

    /// <summary>Pending callbacks, in registration order.</summary>
    public IReadOnlyList<Action<SqliteQueryBuilder>> BeforeQueryCallbacks => beforeQueryCallbacks.AsReadOnly();

    /// <summary>Registers a mutation to apply before compilation or execution.</summary>
    public SqliteQueryBuilder BeforeQuery(Action<SqliteQueryBuilder> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        beforeQueryCallbacks.Add(callback);
        return this;
    }

    /// <summary>Applies the pending snapshot, clearing all callbacks on success.</summary>
    public void ApplyBeforeQueryCallbacks()
    {
        if (applyingBeforeQueryCallbacks)
            throw new InvalidOperationException("A before-query callback cannot compile or execute the same query recursively.");
        applyingBeforeQueryCallbacks = true;
        try
        {
            foreach (var callback in beforeQueryCallbacks.ToArray()) callback(this);
            beforeQueryCallbacks.Clear();
        }
        finally { applyingBeforeQueryCallbacks = false; }
    }
}
