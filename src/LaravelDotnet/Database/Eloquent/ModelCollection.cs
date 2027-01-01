using LaravelDotnet.Queue;

namespace LaravelDotnet.Database.Eloquent;

/// <summary>Models with queueable collection identity and common loaded relationships.</summary>
public class ModelCollection : List<Model>, IQueueableCollection
{
    public IReadOnlyList<int>? RestoredKeys { get; internal set; }
    public ModelCollection() { }
    public ModelCollection(IEnumerable<Model> models) : base(models) { }
    protected virtual Type GetQueueableModelClass(Model model) => model.GetType();
    public virtual Type? GetQueueableClass()
    {
        if (Count == 0) return null;
        var type = GetQueueableModelClass(this[0]);
        if (this.Any(model => GetQueueableModelClass(model) != type)) throw new InvalidOperationException("Queueing collections with multiple model types is not supported.");
        return type;
    }
    public virtual IReadOnlyList<object?> GetQueueableIds() => this.Select(model => model.GetQueueableId()).ToArray();
    public virtual IReadOnlyList<string> GetQueueableRelations()
    {
        if (Count == 0) return [];
        var relations = this[0].GetQueueableRelations();
        foreach (var model in this.Skip(1))
        {
            var available = model.GetQueueableRelations().ToHashSet(StringComparer.Ordinal);
            relations = relations.Where(available.Contains).ToArray();
        }
        return relations;
    }
    public virtual string? GetQueueableConnection()
    {
        if (Count == 0) return null;
        var connection = this[0].ConnectionName;
        if (this.Any(model => model.ConnectionName != connection)) throw new InvalidOperationException("Queueing collections with multiple model connections is not supported.");
        return connection;
    }
}
