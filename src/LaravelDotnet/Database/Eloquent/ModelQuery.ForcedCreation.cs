namespace LaravelDotnet.Database.Eloquent;

public partial class ModelQuery<T> where T : Model, new()
{
    private int quietCreationDepth { get => queryState.quietCreationDepth; set => queryState.quietCreationDepth = value; }

    public virtual T ForceCreate(IReadOnlyDictionary<string, object?> attributes)
    {
        var model = NewModelInstance(attributes, prepare: true, force: true);
        SaveCreatedModel(model);
        return model;
    }

    public virtual T CreateQuietly(IReadOnlyDictionary<string, object?> attributes) =>
        WithoutCreationEvents(() => Create(attributes));

    public virtual T ForceCreateQuietly(IReadOnlyDictionary<string, object?> attributes) =>
        WithoutCreationEvents(() => ForceCreate(attributes));

    private bool SaveCreatedModel(T model) => quietCreationDepth > 0
        ? model.SaveQuietly(connection, transaction)
        : model.Save(connection, transaction);

    private TResult WithoutCreationEvents<TResult>(Func<TResult> action)
    {
        quietCreationDepth++;
        try { return action(); }
        finally { quietCreationDepth--; }
    }
}
