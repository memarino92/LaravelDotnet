namespace LaravelDotnet.Routing;

/// <summary>The URL generation operations used by Laravel's URI factories.</summary>
public interface IUriUrlGenerator
{
    string To(string path);
    string Route(object? name, object? parameters, bool absolute);
    string SignedRoute(object? name, object? parameters, object? expiration, bool absolute);
    string Action(object? action, object? parameters, bool absolute);
}
