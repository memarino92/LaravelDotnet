namespace LaravelDotnet.Database.Eloquent;

public partial class BelongsToManyRelation<T> where T : Model, new()
{
    public override T ForceCreate(IReadOnlyDictionary<string, object?> attributes) => ForceCreate(attributes, null);

    public T ForceCreate(IReadOnlyDictionary<string, object?> attributes,
        IReadOnlyDictionary<string, object?>? pivotAttributes = null, bool touch = true)
    {
        var model = NewModelInstance(attributes, prepare: true, force: true);
        SaveRelatedModel(model);
        if (model.Exists) Attach(model, pivotAttributes, touch);
        return model;
    }

    public override T ForceCreateQuietly(IReadOnlyDictionary<string, object?> attributes) => ForceCreateQuietly(attributes, null);

    public T ForceCreateQuietly(IReadOnlyDictionary<string, object?> attributes,
        IReadOnlyDictionary<string, object?>? pivotAttributes = null, bool touch = true) =>
        WithoutRelationEvents(() => ForceCreate(attributes, pivotAttributes, touch));
}
