using LaravelDotnet.Bus;
using LaravelDotnet.Events;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Http;

public sealed record Terminating;

/// <summary>Completes request middleware before draining application termination registrations.</summary>
public sealed class HttpApplicationTermination(IServiceProvider services)
{
    public async ValueTask TerminateAsync(int statusCode)
    {
        services.GetRequiredService<EventDispatcher>().DispatchEvent(new Terminating());
        await services.GetRequiredService<DeferredCallbackCompletion>().AfterResponseAsync(statusCode).ConfigureAwait(false);
        services.GetService<BatchTermination>()?.Terminate();
    }
}
