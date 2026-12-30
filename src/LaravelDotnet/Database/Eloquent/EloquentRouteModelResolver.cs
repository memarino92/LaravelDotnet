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
        var result = Model.Query<T>(connection).Where(bindingField ?? model.RouteKeyName, key).First();
        return ValueTask.FromResult(result);
    }
}
