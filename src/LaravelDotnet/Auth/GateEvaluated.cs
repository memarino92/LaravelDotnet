using System.Security.Claims;

namespace LaravelDotnet.Auth;

public sealed record GateEvaluated(ClaimsPrincipal? User, string Ability, object? Result,
    IReadOnlyList<object?> Arguments);
