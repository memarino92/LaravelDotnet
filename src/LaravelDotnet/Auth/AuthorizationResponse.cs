namespace LaravelDotnet.Auth;

public sealed record AuthorizationResponse(bool Allowed, string? Message = null, object? Code = null, int? Status = null)
{
    public bool Denied => !Allowed;
    public static AuthorizationResponse Allow(string? message = null, object? code = null) => new(true, message, code);
    public static AuthorizationResponse Deny(string? message = null, object? code = null) => new(false, message, code);
    public static AuthorizationResponse DenyWithStatus(int status, string? message = null, object? code = null) => new(false, message, code, status);
    public static AuthorizationResponse DenyAsNotFound(string? message = null, object? code = null) => DenyWithStatus(404, message, code);
    public AuthorizationResponse Authorize() => Allowed ? this : throw new AuthorizationDeniedException(this);
}

public sealed class AuthorizationDeniedException(AuthorizationResponse response)
    : InvalidOperationException(response.Message ?? "This action is unauthorized.")
{
    public AuthorizationResponse Response { get; } = response;
    public int Status => Response.Status ?? 403;
}
