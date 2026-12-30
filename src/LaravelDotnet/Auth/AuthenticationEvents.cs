using System.Security.Claims;

namespace LaravelDotnet.Auth;

public sealed record AuthenticationAttempting(string? Scheme, IReadOnlyDictionary<string, object?> Credentials, bool Remember);
public sealed record AuthenticationValidated(string? Scheme, ClaimsPrincipal User);
public sealed record AuthenticationFailed(string? Scheme, IReadOnlyDictionary<string, object?> Credentials);
public sealed record AuthenticationLogin(string? Scheme, ClaimsPrincipal User, bool Remember);
public sealed record AuthenticationLogout(string? Scheme, ClaimsPrincipal? User);

public sealed record AuthenticationAuthenticated(string? Scheme, ClaimsPrincipal User);
