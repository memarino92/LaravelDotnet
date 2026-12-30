using LaravelDotnet.Auth;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LaravelDotnet.Http;

public sealed class LaravelExceptionHandlingOptions
{
    public string? LoginRoute { get; set; } = "login";
    public List<string> DontFlash { get; } = ["current_password", "password", "password_confirmation"];
}

public sealed class LaravelExceptionHandler(IOptions<LaravelExceptionHandlingOptions> options) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (context.Response.HasStarted) return false;
        cancellationToken.ThrowIfCancellationRequested();
        if (exception is ValidationException validation)
        {
            await RenderValidation(context, validation, cancellationToken);
            return true;
        }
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

    private async Task RenderValidation(HttpContext context, ValidationException exception, CancellationToken cancellationToken)
    {
        if (exception.Response is { } response) { await response.ExecuteAsync(context); return; }
        if (context.Request.ExpectsJson() || context.Features.Get<ISessionFeature>()?.Session is null)
        {
            await Results.Json(exception.ToResponse(), statusCode: exception.Status).ExecuteAsync(context);
            return;
        }
        await context.Session.LoadAsync(cancellationToken);
        var input = await context.Request.ReadLaravelInputAsync(cancellationToken);
        var session = context.LaravelSession();
        session.FlashInput(Arr.Except(input.Input(), options.Value.DontFlash.ToArray()));
        session.FlashErrors(new MessageBag(exception.Errors), input.Input("_error_bag") as string ?? exception.ErrorBag);
        var destination = exception.RedirectTo ?? context.Request.Headers.Referer.FirstOrDefault() ?? session.Get<string>("_previous.url")
            ?? UriHelper.BuildAbsolute(context.Request.Scheme, context.Request.Host, context.Request.PathBase, "/");
        await Results.Redirect(destination).ExecuteAsync(context);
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
