using System.Data.Common;

namespace LaravelDotnet.Database.Eloquent;

public static class ModelLoadingExtensions
{
    public static T LoadAggregates<T>(this T model, DbConnection connection, Action<ModelQuery<T>> configure,
        DbTransaction? transaction = null) where T : Model, new()
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(configure);
        var query = new ModelQuery<T>(connection, transaction) { EventDispatcher = model.EventDispatcher };
        configure(query);
        return query.LoadAggregates(model);
    }

    public static T Load<T>(this T model, DbConnection connection, Action<ModelQuery<T>> configure,
        DbTransaction? transaction = null) where T : Model, new()
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(configure);
        var query = new ModelQuery<T>(connection, transaction) { EventDispatcher = model.EventDispatcher };
        configure(query);
        return query.Load(model);
    }

    public static T LoadMissing<T>(this T model, DbConnection connection, Action<ModelQuery<T>> configure,
        DbTransaction? transaction = null) where T : Model, new()
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(configure);
        var query = new ModelQuery<T>(connection, transaction) { EventDispatcher = model.EventDispatcher };
        configure(query);
        return query.LoadMissing(model);
    }
}
