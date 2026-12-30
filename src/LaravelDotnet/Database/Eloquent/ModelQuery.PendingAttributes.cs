namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    private Dictionary<string, object?> pendingAttributes { get => queryState.pendingAttributes; set => queryState.pendingAttributes = value; }

    public virtual ModelQuery<T> WithAttributes(string attribute, object? value, bool asConditions = true) =>
        WithAttributes(new Dictionary<string, object?> { [attribute] = value }, asConditions);

    public virtual ModelQuery<T> WithAttributes(IReadOnlyDictionary<string, object?> attributes, bool asConditions = true)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        foreach (var (name, value) in attributes)
        {
            ArgumentException.ThrowIfNullOrEmpty(name);
            if (asConditions) Where(Qualify(name), value);
            pendingAttributes[name] = value;
        }
        return this;
    }

    public virtual T Make(IReadOnlyDictionary<string, object?>? attributes = null) =>
        NewModelInstance(attributes ?? new Dictionary<string, object?>(), prepare: true);

    protected virtual IReadOnlyDictionary<string, object?> GetCreationAttributes(IReadOnlyDictionary<string, object?> attributes, bool force) =>
        MergePendingAttributes(attributes);

    protected Dictionary<string, object?> MergePendingAttributes(IReadOnlyDictionary<string, object?> attributes)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        var values = new Dictionary<string, object?>(pendingAttributes, StringComparer.Ordinal);
        foreach (var (name, value) in attributes) values[name] = value;
        return values;
    }

    protected void ApplyPendingAttributes(T model)
    {
        var values = model.GetAttributes();
        foreach (var (name, value) in pendingAttributes)
            if (!values.ContainsKey(name)) model.SetAttribute(name, value);
    }
}
