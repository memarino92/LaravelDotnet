using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public T FirstOrCreate(IReadOnlyDictionary<string, object?>? attributes = null,
        IReadOnlyDictionary<string, object?>? values = null) =>
        FirstOrCreate(attributes ?? new Dictionary<string, object?>(), () => values ?? new Dictionary<string, object?>());

    public virtual T FirstOrCreate(IReadOnlyDictionary<string, object?> attributes,
        Func<IReadOnlyDictionary<string, object?>> valuesFactory)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(valuesFactory);
        return Clone().WhereAttributes(attributes).First() ?? CreateOrFirst(attributes, valuesFactory);
    }

    public T CreateOrFirst(IReadOnlyDictionary<string, object?>? attributes = null,
        IReadOnlyDictionary<string, object?>? values = null) =>
        CreateOrFirst(attributes ?? new Dictionary<string, object?>(), () => values ?? new Dictionary<string, object?>());

    public virtual T CreateOrFirst(IReadOnlyDictionary<string, object?> attributes,
        Func<IReadOnlyDictionary<string, object?>> valuesFactory)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(valuesFactory);
        try
        {
            return WithSavepointIfNeeded(() => Create(MergeCreationAttributes(attributes, valuesFactory())));
        }
        catch (DbException error) when (SqliteErrors.IsUniqueConstraintViolation(error))
        {
            if (WhereAttributes(attributes).First() is { } found) return found;
            throw;
        }
    }

    public T UpdateOrCreate(IReadOnlyDictionary<string, object?> attributes,
        IReadOnlyDictionary<string, object?>? values = null) =>
        UpdateOrCreate(attributes, () => values ?? new Dictionary<string, object?>());

    public T UpdateOrCreate(IReadOnlyDictionary<string, object?> attributes,
        Func<IReadOnlyDictionary<string, object?>> valuesFactory)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(valuesFactory);
        var model = FirstOrCreate(attributes, valuesFactory);
        return UpdateExistingOrCreated(model, valuesFactory);
    }

    protected T UpdateExistingOrCreated(T model, Func<IReadOnlyDictionary<string, object?>> valuesFactory)
    {
        if (!model.WasRecentlyCreated)
        {
            model.Fill(valuesFactory());
            model.Save(connection, transaction);
        }
        return model;
    }

    internal ModelQuery<T> WhereAttributes(IReadOnlyDictionary<string, object?> attributes)
    {
        foreach (var (key, value) in attributes) Where(key, value);
        return this;
    }

    protected static IReadOnlyDictionary<string, object?> MergeCreationAttributes(
        IReadOnlyDictionary<string, object?> attributes, IReadOnlyDictionary<string, object?> values)
    {
        var merged = new Dictionary<string, object?>(attributes, StringComparer.Ordinal);
        foreach (var (key, value) in values) merged[key] = value;
        return merged;
    }

    protected ModelQuery<T> NewQueryWithoutConstraints() => new(connection, transaction)
    {
        EventDispatcher = EventDispatcher,
        // Carry removed global scopes, excluding explicit relationship filters.
        trashedMode = softDeleteScopeRemoved ? 1 : 0,
        softDeleteScopeRemoved = softDeleteScopeRemoved,
        queryCasts = new(queryCasts, StringComparer.Ordinal)
    };

    protected TResult WithSavepointIfNeeded<TResult>(Func<TResult> action)
    {
        if (transaction is null || !transaction.SupportsSavepoints) return action();
        var savepoint = "create_" + Guid.NewGuid().ToString("N");
        transaction.Save(savepoint);
        try
        {
            var result = action();
            transaction.Release(savepoint);
            return result;
        }
        catch
        {
            transaction.Rollback(savepoint);
            transaction.Release(savepoint);
            throw;
        }
    }
}
