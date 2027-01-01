using LaravelDotnet.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Http;

/// <summary>Completes deferred middleware and application termination after the HTTP response.</summary>
public sealed class InvokeDeferredCallbacks(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        var completion = context.RequestServices.GetRequiredService<HttpApplicationTermination>();
        context.Response.OnCompleted(() => completion.TerminateAsync(context.Response.StatusCode).AsTask());
        return next(context);
    }
}

public static class DeferredCallbackApplicationExtensions
{
    public static IApplicationBuilder UseLaravelDeferredCallbacks(this IApplicationBuilder app) => app.UseMiddleware<InvokeDeferredCallbacks>();
}
