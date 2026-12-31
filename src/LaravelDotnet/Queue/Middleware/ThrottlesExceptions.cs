using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using LaravelDotnet.Cache;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Queue.Middleware;

public sealed class ThrottlesExceptions(long maxAttempts = 10, long decaySeconds = 600) : IQueueMiddlewareWithServices
{
    private Func<Exception, RateLimiter, bool>? when, report;
    private Func<Exception, long>? backoff;
    private Func<Exception, bool>[] deleteWhen = [], failWhen = [];
    public long MaxAttempts { get; set; } = maxAttempts;
    public long DecaySeconds { get; set; } = decaySeconds;
    public long RetryAfterMinutes { get; set; }
    public string Prefix { get; set; } = "laravel_throttles_exceptions:";
    public string? Key { get; set; }
    public bool UseJobUuid { get; set; }
    public ThrottlesExceptions When(Func<Exception, RateLimiter, bool> callback) { ArgumentNullException.ThrowIfNull(callback); when = callback; return this; }
    public ThrottlesExceptions Report(Func<Exception, RateLimiter, bool>? callback = null) { report = callback ?? (static (_, _) => true); return this; }
    public ThrottlesExceptions Backoff(long minutes) { RetryAfterMinutes = minutes; backoff = null; return this; }
    public ThrottlesExceptions Backoff(Func<Exception, long> callback) { ArgumentNullException.ThrowIfNull(callback); backoff = callback; return this; }
    public ThrottlesExceptions DeleteWhen(Func<Exception, bool> callback) { ArgumentNullException.ThrowIfNull(callback); deleteWhen = [..deleteWhen, callback]; return this; }
    public ThrottlesExceptions DeleteWhen(Type exceptionType) => DeleteWhen(TypePredicate(exceptionType));
    public ThrottlesExceptions FailWhen(Func<Exception, bool> callback) { ArgumentNullException.ThrowIfNull(callback); failWhen = [..failWhen, callback]; return this; }
    public ThrottlesExceptions FailWhen(Type exceptionType) => FailWhen(TypePredicate(exceptionType));
    public ThrottlesExceptions By(string? key) { Key = key; return this; }
    public ThrottlesExceptions ByJob() { UseJobUuid = true; return this; }
    public ThrottlesExceptions WithPrefix(string prefix) { ArgumentNullException.ThrowIfNull(prefix); Prefix = prefix; return this; }
    public string GetKey(object command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (Arr.Truthy(Key)) return Prefix + Key;
        if (UseJobUuid)
        {
            if (command is not IInteractsWithQueue { Job: { } job }) throw new InvalidOperationException("ByJob exception throttling requires an attached queue job.");
            return Prefix + job.Uuid;
        }
        var name = command.GetType().FullName ?? command.GetType().Name;
        if (command.GetType().GetMethod("DisplayName", BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes) is { } display)
            name = DataString.Read(Invoke(command, display, []), false)!;
        return Prefix + Str.Of(name).Hash("xxh128").Value();
    }
    public async ValueTask<object?> HandleAsync(object command, QueueNext next, IServiceProvider services)
    {
        var limiter = services.GetRequiredService<RateLimiter>(); var key = GetKey(command);
        if (limiter.TooManyAttempts(key, MaxAttempts)) return InvokeInteraction(command, "Release", [limiter.AvailableIn(key) + 3]);
        try { await next(command).ConfigureAwait(false); limiter.Clear(key); }
        catch (Exception error)
        {
            if (when is not null && !when(error, limiter)) throw;
            if (report is not null && report(error, limiter)) services.GetRequiredService<IQueueExceptionReporter>().Report(error);
            if (deleteWhen.Any(callback => callback(error))) return InvokeInteraction(command, "Delete", []);
            if (failWhen.Any(callback => callback(error))) return InvokeInteraction(command, "Fail", [error]);
            limiter.Hit(key, DecaySeconds);
            return InvokeInteraction(command, "Release", [checked((backoff?.Invoke(error) ?? RetryAfterMinutes) * 60)]);
        }
        return null;
    }
    private static Func<Exception, bool> TypePredicate(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (!typeof(Exception).IsAssignableFrom(type)) throw new ArgumentException("A failure rule requires an exception type.", nameof(type));
        return type.IsInstanceOfType;
    }
    private static object? InvokeInteraction(object command, string name, object?[] supplied)
    {
        if (command.GetType().GetMethod(name, BindingFlags.Public | BindingFlags.Instance) is { } method)
        {
            var parameters = method.GetParameters(); var arguments = new object?[parameters.Length];
            for (var index = 0; index < parameters.Length; index++)
            {
                var parameter = parameters[index];
                if (index >= supplied.Length) arguments[index] = parameter.HasDefaultValue ? parameter.DefaultValue : throw new InvalidOperationException("Not enough job interaction arguments.");
                else arguments[index] = supplied[index] is { } value && !parameter.ParameterType.IsInstanceOfType(value) ? Convert.ChangeType(value, Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType, CultureInfo.InvariantCulture) : supplied[index];
            }
            return Invoke(command, method, arguments);
        }
        if (command is not IInteractsWithQueue job) throw new InvalidOperationException("Exception throttling requires queue interactions or a public interaction method.");
        switch (name) { case "Release": job.Release(supplied[0]); break; case "Delete": job.Delete(); break; case "Fail": job.Fail(supplied[0]); break; }
        return null;
    }
    private static object? Invoke(object target, MethodInfo method, object?[] arguments)
    {
        try { return method.Invoke(target, arguments); }
        catch (TargetInvocationException error) when (error.InnerException is not null) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
    }
}
