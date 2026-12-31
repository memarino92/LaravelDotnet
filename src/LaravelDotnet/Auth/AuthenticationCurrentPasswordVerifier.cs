using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LaravelDotnet.Auth;

/// <summary>Uses the selected request guard and its keyed or default password provider.</summary>
public sealed class AuthenticationCurrentPasswordVerifier(AuthenticationManager authentication, IServiceProvider services) : ICurrentPasswordVerifier
{
    public async ValueTask<bool> VerifyAsync(object? value, string? guard, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var selected = authentication.Guard(guard);
        var principal = await selected.UserAsync().ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (principal is null) return false;
        var scheme = selected.Scheme;
        if (scheme is null && services.GetService<IAuthenticationSchemeProvider>() is { } schemes)
            scheme = (await schemes.GetDefaultAuthenticateSchemeAsync().ConfigureAwait(false))?.Name;
        cancellationToken.ThrowIfCancellationRequested();
        var verifier = (scheme is null ? null : services.GetKeyedService<IUserPasswordVerifier>(scheme))
            ?? services.GetService<IUserPasswordVerifier>()
            ?? throw new InvalidOperationException("Current-password validation requires an IUserPasswordVerifier for the selected authentication scheme.");
        if (value is System.Text.Json.JsonElement json) value = JsonData.ConvertJson(json);
        var password = value switch
        {
            null => "", string text => text, bool flag => flag ? "1" : "",
            byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal => NativeRuleDeclaration.ParameterText(value),
            _ => null
        };
        if (password is null) return false;
        var result = await verifier.VerifyPasswordAsync(principal, password, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }
}

public static class CurrentPasswordValidationServiceExtensions
{
    public static IServiceCollection AddLaravelCurrentPasswordValidation(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.TryAddScoped<AuthenticationManager>();
        services.TryAddScoped<ICurrentPasswordVerifier, AuthenticationCurrentPasswordVerifier>();
        return services;
    }
}
