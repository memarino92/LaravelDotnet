namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    public int Increment(string column, decimal amount = 1, IReadOnlyDictionary<string, object?>? extra = null) =>
        IncrementEach(new Dictionary<string, decimal> { [column] = amount }, extra);

    public int Decrement(string column, decimal amount = 1, IReadOnlyDictionary<string, object?>? extra = null) =>
        DecrementEach(new Dictionary<string, decimal> { [column] = amount }, extra);

    public int IncrementEach(IReadOnlyDictionary<string, decimal> amounts, IReadOnlyDictionary<string, object?>? extra = null) =>
        AdjustQuery(amounts, extra, false);

    public int DecrementEach(IReadOnlyDictionary<string, decimal> amounts, IReadOnlyDictionary<string, object?>? extra = null) =>
        AdjustQuery(amounts, extra, true);

    public T IncrementOrCreate(IReadOnlyDictionary<string, object?> attributes, string column = "count",
        decimal defaultValue = 1, decimal step = 1, IReadOnlyDictionary<string, object?>? extra = null)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentException.ThrowIfNullOrEmpty(column);
        var values = extra is null ? new Dictionary<string, object?>() : new Dictionary<string, object?>(extra);
        values[column] = defaultValue;
        var model = FirstOrCreate(attributes, values);
        if (!model.WasRecentlyCreated) model.Increment(connection, column, step, extra, transaction);
        return model;
    }

    private int AdjustQuery(IReadOnlyDictionary<string, decimal> amounts, IReadOnlyDictionary<string, object?>? extra, bool decrement)
    {
        ArgumentNullException.ThrowIfNull(amounts);
        foreach (var column in amounts.Keys) ArgumentException.ThrowIfNullOrEmpty(column);
        ApplyScopes();
        var model = new T();
        model.MergeCasts(queryCasts);
        return model.WriteAtomicAdjustment(connection, QueryBuilder, amounts, extra, decrement, transaction, tableQualifier);
    }
}
