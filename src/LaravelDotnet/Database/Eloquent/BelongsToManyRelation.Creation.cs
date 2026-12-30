using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public partial class BelongsToManyRelation<T> where T : Model, new()
{
    public override T FirstOrCreate(IReadOnlyDictionary<string, object?> attributes,
        Func<IReadOnlyDictionary<string, object?>> valuesFactory) => FirstOrCreate(attributes, valuesFactory, null);

    public T FirstOrCreate(IReadOnlyDictionary<string, object?> attributes,
        IReadOnlyDictionary<string, object?> values, IReadOnlyDictionary<string, object?>? pivotAttributes) =>
        FirstOrCreate(attributes, () => values, pivotAttributes);

    public T FirstOrCreate(IReadOnlyDictionary<string, object?> attributes,
        Func<IReadOnlyDictionary<string, object?>> valuesFactory, IReadOnlyDictionary<string, object?>? pivotAttributes)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(valuesFactory);
        if (Clone().WhereAttributes(attributes).First() is { } attached) return attached;
        var found = NewQueryWithoutConstraints().WhereAttributes(attributes).First();
        if (found is null) return CreateOrFirst(attributes, valuesFactory, pivotAttributes);
        try
        {
            WithSavepointIfNeeded(() => { Attach(found, pivotAttributes); return found; });
        }
        catch (DbException error) when (SqliteErrors.IsUniqueConstraintViolation(error))
        {
            // An attachment with this key was committed before our insert.
        }
        return found;
    }

    public override T CreateOrFirst(IReadOnlyDictionary<string, object?> attributes,
        Func<IReadOnlyDictionary<string, object?>> valuesFactory) => CreateOrFirst(attributes, valuesFactory, null);

    public T CreateOrFirst(IReadOnlyDictionary<string, object?> attributes,
        IReadOnlyDictionary<string, object?> values, IReadOnlyDictionary<string, object?>? pivotAttributes) =>
        CreateOrFirst(attributes, () => values, pivotAttributes);

    public T CreateOrFirst(IReadOnlyDictionary<string, object?> attributes,
        Func<IReadOnlyDictionary<string, object?>> valuesFactory, IReadOnlyDictionary<string, object?>? pivotAttributes)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(valuesFactory);
        try
        {
            return WithSavepointIfNeeded(() => Create(MergeCreationAttributes(attributes, valuesFactory()), pivotAttributes));
        }
        catch (DbException error) when (SqliteErrors.IsUniqueConstraintViolation(error))
        {
            var found = NewQueryWithoutConstraints().WhereAttributes(attributes).First();
            if (found is null) throw;
            try
            {
                WithSavepointIfNeeded(() => { Attach(found, pivotAttributes); return found; });
                return found;
            }
            catch (DbException attachError) when (SqliteErrors.IsUniqueConstraintViolation(attachError))
            {
                if (Clone().WhereAttributes(attributes).First() is { } attached) return attached;
                throw;
            }
        }
    }

    public T UpdateOrCreate(IReadOnlyDictionary<string, object?> attributes,
        IReadOnlyDictionary<string, object?> values, IReadOnlyDictionary<string, object?>? pivotAttributes) =>
        UpdateOrCreate(attributes, () => values, pivotAttributes);

    public T UpdateOrCreate(IReadOnlyDictionary<string, object?> attributes,
        Func<IReadOnlyDictionary<string, object?>> valuesFactory, IReadOnlyDictionary<string, object?>? pivotAttributes) =>
        UpdateExistingOrCreated(FirstOrCreate(attributes, valuesFactory, pivotAttributes), valuesFactory);
}
