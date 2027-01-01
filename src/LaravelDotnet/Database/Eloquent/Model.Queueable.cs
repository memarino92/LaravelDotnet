using LaravelDotnet.Queue;
using System.Reflection;

namespace LaravelDotnet.Database.Eloquent;

public abstract partial class Model : IQueueableEntity
{
    private sealed record QueueRelationFrame(Model Model, QueueRelationFrame? Parent);
    private static readonly AsyncLocal<QueueRelationFrame?> queueRelationFrame = new();
    public string? ConnectionName { get; set; }
    public virtual object? GetQueueableId() => GetKey();
    public virtual string? GetQueueableConnection() => ConnectionName;
    protected virtual bool IsQueueableRelation(string name) => GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Any(method => method.Name == name);
    public virtual IReadOnlyList<string> GetQueueableRelations()
    {
        var previous = queueRelationFrame.Value;
        for (var frame = previous; frame is not null; frame = frame.Parent)
            if (ReferenceEquals(frame.Model, this)) return [];
        queueRelationFrame.Value = new(this, previous);
        try
        {
            var result = new List<string>(); var seen = new HashSet<string>(StringComparer.Ordinal);
            void Add(string name) { if (seen.Add(name)) result.Add(name); }
            foreach (var (name, relation) in relations)
            {
                if (!IsQueueableRelation(name)) continue;
                Add(name);
                if (relation is IQueueableCollection collection)
                    foreach (var child in collection.GetQueueableRelations()) Add(name + "." + child);
                if (relation is IEnumerable<Model> models && relation is not IQueueableCollection)
                    foreach (var child in new ModelCollection(models).GetQueueableRelations()) Add(name + "." + child);
                if (relation is IQueueableEntity entity)
                    foreach (var child in entity.GetQueueableRelations()) Add(name + "." + child);
            }
            return result;
        }
        finally { queueRelationFrame.Value = previous; }
    }
}
