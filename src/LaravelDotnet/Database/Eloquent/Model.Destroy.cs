using System.Collections;
using System.Data.Common;
using LaravelDotnet.Events;

namespace LaravelDotnet.Database.Eloquent;

public abstract partial class Model
{
    public static int Destroy<T>(DbConnection connection, params object?[] ids) where T : Model, new() =>
        DestroyModels<T>(connection, ids, false, null, null);

    public static int Destroy<T>(DbConnection connection, object? ids, DbTransaction? transaction = null,
        EventDispatcher? events = null) where T : Model, new() => DestroyModels<T>(connection, ids, false, transaction, events);

    public static int Destroy<T>(DbConnection connection, IEnumerable<object?> ids, DbTransaction? transaction = null,
        EventDispatcher? events = null) where T : Model, new() => DestroyModels<T>(connection, ids, false, transaction, events);

    public static int ForceDestroy<T>(DbConnection connection, params object?[] ids) where T : Model, new() =>
        DestroyModels<T>(connection, ids, true, null, null);

    public static int ForceDestroy<T>(DbConnection connection, object? ids, DbTransaction? transaction = null,
        EventDispatcher? events = null) where T : Model, new() => DestroyModels<T>(connection, ids, true, transaction, events);

    public static int ForceDestroy<T>(DbConnection connection, IEnumerable<object?> ids, DbTransaction? transaction = null,
        EventDispatcher? events = null) where T : Model, new() => DestroyModels<T>(connection, ids, true, transaction, events);

    private static int DestroyModels<T>(DbConnection connection, object? ids, bool force, DbTransaction? transaction,
        EventDispatcher? events) where T : Model, new()
    {
        if (force && !new T().UsesSoftDeletes) throw new InvalidOperationException("This model does not use soft deletes.");
        var keys = DestroyKeys(ids);
        if (keys.Length == 0) return 0;
        var query = Query<T>(connection, transaction);
        query.EventDispatcher = events;
        if (force) query.WithTrashed();
        var count = 0;
        foreach (var model in query.FindMany(keys))
            if (force ? model.ForceDelete(connection, transaction) : model.Delete(connection, transaction)) count++;
        return count;
    }

    private static object?[] DestroyKeys(object? ids)
    {
        if (ids is null) return [];
        if (ids is Model model) return [model.GetKey()];
        if (ids is string or byte[] || ids is not IEnumerable) return [ids];
        var values = ids is IDictionary dictionary ? dictionary.Values : (IEnumerable)ids;
        return values.Cast<object?>().Select(value => value is Model item ? item.GetKey() : value).ToArray();
    }
}
