using LaravelDotnet.Routing;

namespace LaravelDotnet.Support;

public partial class UriValue
{
    private static readonly AsyncLocal<Func<IUriUrlGenerator>?> UrlGeneratorResolver = new();
    public static Func<IUriUrlGenerator>? SetUrlGeneratorResolver(Func<IUriUrlGenerator>? resolver)
    {
        var previous = UrlGeneratorResolver.Value; UrlGeneratorResolver.Value = resolver; return previous;
    }
    public static IUriUrlGenerator GetUrlGenerator() => UrlGeneratorResolver.Value?.Invoke() ?? throw new InvalidOperationException("No URI URL generator has been configured for this execution flow.");
    public static UriValue To(string path) => new(GetUrlGenerator().To(path));
    public static UriValue Route(object? name) => Route(name, new Dictionary<string, object?>());
    public static UriValue Route(object? name, object? parameters, bool absolute = true) => new(GetUrlGenerator().Route(name, parameters, absolute));
    public static UriValue SignedRoute(object? name) => SignedRoute(name, new Dictionary<string, object?>());
    public static UriValue SignedRoute(object? name, object? parameters, object? expiration = null, bool absolute = true) => new(GetUrlGenerator().SignedRoute(name, parameters, expiration, absolute));
    public static UriValue TemporarySignedRoute(object? name, object? expiration) => TemporarySignedRoute(name, expiration, new Dictionary<string, object?>());
    public static UriValue TemporarySignedRoute(object? name, object? expiration, object? parameters, bool absolute = true) => SignedRoute(name, parameters, expiration, absolute);
    public static UriValue Action(object? action) => Action(action, new Dictionary<string, object?>());
    public static UriValue Action(object? action, object? parameters, bool absolute = true) => new(GetUrlGenerator().Action(action, parameters, absolute));
    public static TResult WithUrlGenerator<TResult>(IUriUrlGenerator generator, Func<TResult> callback)
    {
        ArgumentNullException.ThrowIfNull(generator); ArgumentNullException.ThrowIfNull(callback);
        var previous = SetUrlGeneratorResolver(() => generator);
        try { return callback(); }
        finally { SetUrlGeneratorResolver(previous); }
    }
    public static async Task<TResult> WithUrlGeneratorAsync<TResult>(IUriUrlGenerator generator, Func<Task<TResult>> callback)
    {
        ArgumentNullException.ThrowIfNull(generator); ArgumentNullException.ThrowIfNull(callback);
        var previous = SetUrlGeneratorResolver(() => generator);
        try { return await callback().ConfigureAwait(false); }
        finally { SetUrlGeneratorResolver(previous); }
    }
}
