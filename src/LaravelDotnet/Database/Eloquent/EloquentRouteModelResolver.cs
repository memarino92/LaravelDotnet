using System.Data.Common;
using LaravelDotnet.Routing;

namespace LaravelDotnet.Database.Eloquent;

public sealed class EloquentRouteModelResolver<T>(DbConnection connection) : IRouteModelResolver<T>
    where T : Model, new()
{
    public ValueTask<T?> ResolveAsync(string key, string? bindingField, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var model = new T();
        try
        {
            var query = model.ResolveRouteBindingQuery(Model.Query<T>(connection), key, bindingField);
            return ValueTask.FromResult(query.First());
        }
        catch (ModelNotFoundException)
        {
            return ValueTask.FromResult<T?>(null);
        }
    }
}
