using System.Data.Common;
using System.Reflection;
using System.Runtime.ExceptionServices;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Support;

namespace LaravelDotnet.Queue;

/// <summary>Reloads queued model identities through application-owned write connections.</summary>
public sealed class ModelIdentifierRestorer(Func<string?, DbConnection> connectionResolver, MorphMap? morphMap = null)
{
    public object? Restore(object? value)
    {
        if (value is not ModelIdentifier identifier) return value;
        var ids = CollectionIds(identifier.Id);
        if (ids is not null && (identifier.GetClass(morphMap) is null || ids.Length == 0)) return CreateCollection(identifier.CollectionClass, []);
        var type = identifier.GetClass(morphMap) ?? throw new InvalidOperationException("A model identifier requires a model class.");
        if (!typeof(Model).IsAssignableFrom(type)) throw new InvalidOperationException("A model identifier must name an Eloquent model.");
        try { return GetType().GetMethod(nameof(RestoreTyped), BindingFlags.Instance | BindingFlags.NonPublic)!.MakeGenericMethod(type).Invoke(this, [identifier, ids]); }
        catch (TargetInvocationException error) when (error.InnerException is not null) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
    }
    private object RestoreTyped<T>(ModelIdentifier identifier, object?[]? ids) where T : Model, new()
    {
        var connection = connectionResolver(identifier.Connection);
        var prototype = new T { ConnectionName = identifier.Connection };
        var requestedIds = ids ?? new[] { identifier.Id };
        var query = prototype.NewQueryForRestoration(connection, requestedIds);
        if (ids is null)
        {
            var model = identifier.Id is null ? throw new ModelNotFoundException(typeof(T), [null]) : (query.Get().FirstOrDefault() as T ?? throw new ModelNotFoundException(typeof(T)));
            model.ConnectionName = identifier.Connection; LoadMissing(model, identifier.Relations, connection); return model;
        }
        var found = query.Get();
        if (typeof(Pivot).IsAssignableFrom(typeof(T)))
        {
            foreach (var model in found) model.ConnectionName = identifier.Connection;
            return new ModelCollection(found);
        }
        var keyed = new Dictionary<string, Model>(StringComparer.Ordinal);
        foreach (var model in found) keyed[Key(model.GetQueueableId())] = model;
        var ordered = new List<Model>();
        foreach (var id in ids)
            if (keyed.TryGetValue(Key(id), out var model)) { model.ConnectionName = identifier.Connection; ordered.Add(model); }
        foreach (var model in ordered) LoadMissing(model, identifier.Relations, connection);
        var result = CreateCollection(identifier.CollectionClass, ordered);
        result.RestoredKeys = ids.Select((id, index) => (id, index)).Where(entry => keyed.ContainsKey(Key(entry.id))).Select(entry => entry.index + ((Array)identifier.Id!).GetLowerBound(0)).ToArray();
        return result;
    }
    private static object?[]? CollectionIds(object? value)
    {
        if (value is byte[] || value is not Array array) return null;
        if (array.Rank != 1) throw new ArgumentException("Model collection IDs require a one-dimensional array.", nameof(ModelIdentifier.Id));
        return array.Cast<object?>().ToArray();
    }
    private static string Key(object? value) => DataString.Read(value, false) ?? "";
    private static ModelCollection CreateCollection(Type? type, IEnumerable<Model> models)
    {
        if (type is null || type == typeof(ModelCollection)) return new(models);
        if (!typeof(ModelCollection).IsAssignableFrom(type)) throw new InvalidOperationException("The collection class must derive from ModelCollection.");
        var result = (ModelCollection)(Activator.CreateInstance(type) ?? throw new InvalidOperationException("The model collection requires a public parameterless constructor."));
        result.AddRange(models); return result;
    }
    private static void LoadMissing(Model model, IEnumerable<string> relations, DbConnection connection)
    {
        foreach (var path in relations)
        {
            IEnumerable<Model> current = [model];
            foreach (var name in path.Split('.'))
            {
                var next = new List<Model>();
                foreach (var parent in current)
                {
                    var related = parent.GetRelated(name, connection);
                    if (related is Model child) next.Add(child);
                    else if (related is IEnumerable<Model> children) next.AddRange(children);
                }
                current = next;
            }
        }
    }
}
