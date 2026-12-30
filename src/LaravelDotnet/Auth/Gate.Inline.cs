using System.Security.Claims;

namespace LaravelDotnet.Auth;

public sealed partial class Gate
{
    public AuthorizationResponse AllowIf(bool condition, string? message = null, object? code = null) =>
        new AuthorizationResponse(condition, message, code).Authorize();

    public AuthorizationResponse DenyIf(bool condition, string? message = null, object? code = null) =>
        new AuthorizationResponse(!condition, message, code).Authorize();

    public AuthorizationResponse AllowIf(AuthorizationResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        return response.Authorize();
    }

    public AuthorizationResponse DenyIf(AuthorizationResponse response) => AllowIf(response);

    public AuthorizationResponse AllowIf(Func<ClaimsPrincipal?, bool> condition, string? message = null,
        object? code = null, bool allowGuests = false) =>
        AuthorizeInline(condition, allowWhen: true, message, code, allowGuests);

    public AuthorizationResponse DenyIf(Func<ClaimsPrincipal?, bool> condition, string? message = null,
        object? code = null, bool allowGuests = false) =>
        AuthorizeInline(condition, allowWhen: false, message, code, allowGuests);

    public AuthorizationResponse AllowIf(Func<ClaimsPrincipal?, AuthorizationResponse> condition,
        string? message = null, object? code = null, bool allowGuests = false) =>
        AuthorizeInlineResponse(condition, message, code, allowGuests);

    public AuthorizationResponse DenyIf(Func<ClaimsPrincipal?, AuthorizationResponse> condition,
        string? message = null, object? code = null, bool allowGuests = false) =>
        AuthorizeInlineResponse(condition, message, code, allowGuests);

    private AuthorizationResponse AuthorizeInline(Func<ClaimsPrincipal?, bool> condition, bool allowWhen,
        string? message, object? code, bool allowGuests)
    {
        ArgumentNullException.ThrowIfNull(condition);
        var principal = user();
        if (principal is null && !allowGuests) return AuthorizationResponse.Deny(message, code).Authorize();
        return new AuthorizationResponse(condition(principal) == allowWhen, message, code).Authorize();
    }

    private AuthorizationResponse AuthorizeInlineResponse(Func<ClaimsPrincipal?, AuthorizationResponse> condition,
        string? message, object? code, bool allowGuests)
    {
        ArgumentNullException.ThrowIfNull(condition);
        var principal = user();
        if (principal is null && !allowGuests) return AuthorizationResponse.Deny(message, code).Authorize();
        return condition(principal).Authorize();
    }
}
