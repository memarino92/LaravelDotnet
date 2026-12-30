namespace LaravelDotnet.Database.Eloquent;

public abstract partial class Model
{
    public virtual ModelQuery<TModel> ResolveRouteBindingQuery<TModel>(ModelQuery<TModel> query, object? value, string? field = null)
        where TModel : Model, new()
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.Where(field ?? RouteKeyName, value);
    }
}
