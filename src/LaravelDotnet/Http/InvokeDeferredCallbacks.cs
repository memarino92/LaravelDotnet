using LaravelDotnet.Support;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Http;

/// <summary>Drains scoped deferred callbacks after ASP.NET Core completes the response.</summary>
public sealed class InvokeDeferredCallbacks(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        var completion = context.RequestServices.GetRequiredService<DeferredCallbackCompletion>();
        context.Response.OnCompleted(() => completion.AfterResponseAsync(context.Response.StatusCode).AsTask());
        return next(context);
    }
}

public static class DeferredCallbackApplicationExtensions
{
    public static IApplicationBuilder UseLaravelDeferredCallbacks(this IApplicationBuilder app) => app.UseMiddleware<InvokeDeferredCallbacks>();
}
