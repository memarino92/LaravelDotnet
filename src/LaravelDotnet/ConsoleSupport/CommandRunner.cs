using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using LaravelDotnet.Cache;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>Resolves commands within its host scope; supplied streams remain owned by the application.</summary>
public sealed class CommandRunner(IServiceProvider services)
{
    private readonly ConsoleApplication? application;
    private readonly CommandInput? caller;
    internal IServiceProvider Services => services;
    internal ConsoleApplication? Application => application;
    internal CommandRunner ForCaller(CommandInput input) => application is null ? this : new CommandRunner(services, application, input);
    internal CommandRunner(IServiceProvider services, ConsoleApplication application, CommandInput caller) : this(services) { this.application = application; this.caller = caller; }
    public ValueTask<int> RunAsync<T>(IEnumerable<string> tokens, TextWriter? output = null, TextReader? input = null, CancellationToken cancellationToken = default) where T : Command =>
        RunResolvedAsync<T>(command => RunAsync(command, tokens, output, input, cancellationToken));

    public ValueTask<int> RunValuesAsync<T>(IReadOnlyDictionary<string, object?> values, TextWriter? output = null, TextReader? input = null, CancellationToken cancellationToken = default) where T : Command =>
        RunResolvedAsync<T>(command => RunValuesAsync(command, values, output, input, cancellationToken));

    private async ValueTask<int> RunResolvedAsync<T>(Func<T, ValueTask<int>> invoke) where T : Command
    {
        var registered = services.GetService<T>();
        var command = registered ?? ActivatorUtilities.CreateInstance<T>(services);
        try { return await invoke(command).ConfigureAwait(false); }
        finally
        {
            if (registered is null)
            {
                if (command is IAsyncDisposable asynchronous) await asynchronous.DisposeAsync().ConfigureAwait(false);
                else if (command is IDisposable disposable) disposable.Dispose();
            }
        }
    }

    public ValueTask<int> RunAsync(Command command, IEnumerable<string> tokens, TextWriter? output = null, TextReader? input = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (application is not null) return application.RunResolvedAsync(command, tokens, output ?? TextWriter.Null, input ?? TextReader.Null, cancellationToken, caller);
        return command.ExecuteAsync(CommandInputBinder.Bind(command.Definition, tokens, command is not IPromptsForMissingInput), this, output ?? TextWriter.Null, input ?? TextReader.Null, cancellationToken);
    }

    public ValueTask<int> RunValuesAsync(Command command, IReadOnlyDictionary<string, object?> values, TextWriter? output = null, TextReader? input = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (application is not null) return application.RunResolvedValuesAsync(command, values, output ?? TextWriter.Null, input ?? TextReader.Null, cancellationToken, caller);
        return command.ExecuteAsync(CommandInputBinder.BindValues(command.Definition, values, command is not IPromptsForMissingInput), this, output ?? TextWriter.Null, input ?? TextReader.Null, cancellationToken);
    }
}

public static class ConsoleServiceCollectionExtensions
{
    public static IServiceCollection AddLaravelConsole(this IServiceCollection services)
    {
        services.TryAddScoped<CommandRunner>();
        services.TryAddScoped<LaravelDotnet.Events.EventDispatcher>();
        services.TryAddScoped<ConsoleApplication>();
        services.AddLaravelCache();
        services.TryAddScoped<ICommandMutex>(provider=>new CacheCommandMutex(provider.GetRequiredService<LaravelDotnet.Cache.CacheStoreRegistry>(),provider.GetService<TimeProvider>()));
        return services;
    }
    public static IServiceCollection AddLaravelCommand<T>(this IServiceCollection services) where T : Command
    {
        services.AddLaravelConsole();
        services.AddTransient<T>();
        return services;
    }
}
