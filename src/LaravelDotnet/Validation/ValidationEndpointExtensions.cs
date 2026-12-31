using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Validation;

public static partial class ValidationEndpointExtensions
{
    /// <summary>Validates a handler's bound JSON input and returns field errors before invoking the handler.</summary>
    public static RouteHandlerBuilder WithJsonValidation(this RouteHandlerBuilder route,
        IReadOnlyDictionary<string, string> rules)
        => WithJsonValidation(route, rules, null);

    /// <summary>Validates bound JSON with configured failure handling and after callbacks.</summary>
    public static RouteHandlerBuilder WithJsonValidation(this RouteHandlerBuilder route,
        IReadOnlyDictionary<string, string> rules, Action<JsonValidationOptions>? configure)
        => WithJsonValidator(route, new JsonValidator(rules, configure));

    /// <summary>Compiles mixed declarations and per-item factories independently for each JSON request.</summary>
    public static RouteHandlerBuilder WithJsonValidation(this RouteHandlerBuilder route,
        IReadOnlyDictionary<string, object?> rules, Action<JsonValidationOptions>? configure = null)
        => WithJsonValidator(route, new JsonValidator(rules, configure));

    private static RouteHandlerBuilder WithJsonValidator(RouteHandlerBuilder route, JsonValidator validator)
    {
        return route.Produces<ValidationErrorResponse>(StatusCodes.Status422UnprocessableEntity)
            .AddEndpointFilterFactory((context, next) =>
            {
                var parameters = context.MethodInfo.GetParameters().Where(p => p.ParameterType == typeof(JsonElement)).ToArray();
                if (parameters.Length != 1)
                    throw new InvalidOperationException("WithJsonValidation requires exactly one JsonElement handler parameter.");
                var position = parameters[0].Position;
                return async invocation =>
                {
                    var input = invocation.GetArgument<JsonElement>(position);
                    if (input.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object))
                        return Results.BadRequest("Expected a JSON object or array.");

                    var errors = await validator.ValidateAsync(input, () => invocation.HttpContext.RequestServices.GetService<IPresenceVerifier>(), invocation.HttpContext.RequestAborted, () => invocation.HttpContext.RequestServices.GetService<ICurrentPasswordVerifier>());
                    return errors.Count == 0 ? await next(invocation) :
                        Results.Json(ValidationErrorResponse.FromMessages(errors), statusCode: StatusCodes.Status422UnprocessableEntity);
                };
            });
    }
}
