using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LaravelDotnet.Encryption;

public static class EncryptionServiceExtensions
{
    public static IServiceCollection AddLaravelEncryption(this IServiceCollection services, Encrypter encrypter)
    {
        ArgumentNullException.ThrowIfNull(encrypter);
        services.TryAddSingleton<IEncrypter>(encrypter);
        services.TryAddSingleton<IStringEncrypter>(provider => provider.GetRequiredService<IEncrypter>() as IStringEncrypter ?? throw new InvalidOperationException("The registered encrypter does not implement string encryption."));
        return services;
    }
    public static IApplicationBuilder UseLaravelEncryption(this IApplicationBuilder application) => application.Use(async (context, next) =>
    {
        var previous = Crypt.SetEncrypter(context.RequestServices.GetRequiredService<IEncrypter>());
        try { await next(context).ConfigureAwait(false); }
        finally { Crypt.SetEncrypter(previous); }
    });
}
