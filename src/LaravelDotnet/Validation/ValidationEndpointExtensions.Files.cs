using LaravelDotnet.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Validation;

public static partial class ValidationEndpointExtensions
{
    /// <summary>Compiles mixed declarations and per-item factories independently for each request.</summary>
    public static RouteHandlerBuilder WithFileValidation(this RouteHandlerBuilder route,
        IReadOnlyDictionary<string, object?> rules, Action<FileValidationOptions>? configure = null) =>
        WithFileValidator(route, new FileValidator(rules, configure));
    public static RouteHandlerBuilder WithFileValidation(this RouteHandlerBuilder route,
        IReadOnlyDictionary<string, FileValidationRule> rules, Action<FileValidationOptions>? configure = null) =>
        WithFileValidator(route, new FileValidator(rules, configure));

    public static RouteHandlerBuilder WithFileValidation(this RouteHandlerBuilder route,
        IReadOnlyDictionary<string, string> rules, Action<FileValidationOptions>? configure = null) =>
        WithFileValidator(route, new FileValidator(rules, configure));

    public static RouteHandlerBuilder WithFileValidation(this RouteHandlerBuilder route,
        IReadOnlyDictionary<string, object[]> rules, Action<FileValidationOptions>? configure = null) =>
        WithFileValidator(route, new FileValidator(rules, configure));

    private static RouteHandlerBuilder WithFileValidator(RouteHandlerBuilder route, FileValidator validator) =>
        route.Produces(StatusCodes.Status400BadRequest).Produces<ValidationErrorResponse>(StatusCodes.Status422UnprocessableEntity).AddEndpointFilter(async (invocation, next) =>
        {
            RequestInput input;
            try { input = await invocation.HttpContext.Request.ReadLaravelInputAsync(invocation.HttpContext.RequestAborted); }
            catch (InvalidDataException) { return Results.BadRequest("Invalid form data."); }
            var errors = await validator.ValidateAsync(input.AllInput(), () => invocation.HttpContext.RequestServices.GetService<IPresenceVerifier>(), invocation.HttpContext.RequestAborted, () => invocation.HttpContext.RequestServices.GetService<ICurrentPasswordVerifier>());
            return errors.Count == 0 ? await next(invocation) : Results.Json(ValidationErrorResponse.FromMessages(errors), statusCode: StatusCodes.Status422UnprocessableEntity);
        });
}
