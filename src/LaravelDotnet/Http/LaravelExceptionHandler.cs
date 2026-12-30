using LaravelDotnet.Auth;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LaravelDotnet.Http;

public sealed class LaravelExceptionHandlingOptions
{
    public string? LoginRoute { get; set; } = "login";
}

public sealed class LaravelExceptionHandler(IOptions<LaravelExceptionHandlingOptions> options) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (context.Response.HasStarted) return false;
        cancellationToken.ThrowIfCancellationRequested();
        if (exception is AuthenticationRequiredException && !context.Request.ExpectsJson()
            && options.Value.LoginRoute is { } loginRoute
            && context.RequestServices.GetService<LinkGenerator>()?.GetPathByName(context, loginRoute, values: null) is { } path)
        {
            var response = context.Features.Get<ISessionFeature>()?.Session is not null
                ? context.RedirectGuest(path) : Results.Redirect(path);
            await response.ExecuteAsync(context);
            return true;
        }
        var status = exception switch
        {
            AuthenticationRequiredException => 401,
            AuthorizationDeniedException denied => denied.Status,
            ModelNotFoundException or RecordNotFoundException or RecordsNotFoundException => 404,
            BadHttpRequestException badRequest => badRequest.StatusCode,
            _ => (int?)null
        };
        if (status is null) return false;
        var detail = exception is RecordNotFoundException or RecordsNotFoundException ? "Not found." : exception.Message;
        await Results.Problem(statusCode: status, detail: detail).ExecuteAsync(context);
        return true;
    }
}

public static class LaravelExceptionHandlingExtensions
{
    public static IServiceCollection AddLaravelExceptionHandling(this IServiceCollection services,
        Action<LaravelExceptionHandlingOptions>? configure = null)
    {
        services.AddProblemDetails();
        services.AddExceptionHandler<LaravelExceptionHandler>();
        if (configure is not null) services.Configure(configure);
        return services;
    }
}
