using System.ComponentModel;
using System.Reflection;

namespace LaravelDotnet.Queue;

internal static class QueueConfiguration
{
    internal static string? Connection(object command) => QueueOption.Optional(Read<ConnectionAttribute>(command, "Connection", attribute => attribute.Connection));
    internal static string? Queue(object command) => QueueOption.Optional(Read<QueueAttribute>(command, "Queue", attribute => attribute.Queue));
    internal static object? DeleteWhenMissingModels(object command) => Read<DeleteWhenMissingModelsAttribute>(command, "DeleteWhenMissingModels", _ => true);
    internal static object? Delay(object command) => Read<DelayAttribute>(command, "Delay", attribute => attribute.Seconds);
    internal static object? UniqueFor(object command) => Read<UniqueForAttribute>(command, "UniqueFor", attribute => attribute.Seconds);
    internal static object? DebounceFor(object command) => Read<DebounceForAttribute>(command, "DebounceFor", attribute => attribute.Seconds);
    internal static object? Tries(object command) => command.GetType().GetMethod("Tries", Type.EmptyTypes) is { } method ? method.Invoke(command, null) : Read<TriesAttribute>(command, "Tries", attribute => attribute.Tries);
    internal static object? Timeout(object command) => Read<TimeoutAttribute>(command, "Timeout", attribute => attribute.Seconds);
    internal static object? MaxExceptions(object command) => Read<MaxExceptionsAttribute>(command, "MaxExceptions", attribute => attribute.Count);
    internal static object? FailOnTimeout(object command) => Read<FailOnTimeoutAttribute>(command, "FailOnTimeout", _ => true);
    internal static object? CountCrashesAsExceptions(object command) => Read<CountCrashesAsExceptionsAttribute>(command, "CountCrashesAsExceptions", _ => true);
    internal static object? Backoff(object command) => command.GetType().GetMethod("Backoff", Type.EmptyTypes) is { } method ? method.Invoke(command, null) : Read<BackoffAttribute>(command, "Backoff", attribute => attribute.Seconds);
    internal static object? Expiration(object command, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(command);
        var type = command.GetType(); var value = type.GetProperty("RetryUntil", BindingFlags.Public | BindingFlags.Instance)?.GetValue(command) ?? type.GetField("RetryUntil", BindingFlags.Public | BindingFlags.Instance)?.GetValue(command);
        var method = type.GetMethod("RetryUntil", Type.EmptyTypes);
        if (value is null && method is not null)
            try { value = method.Invoke(command, null); } catch (TargetInvocationException error) when (error.InnerException is not null) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        if (value is null && method is null && type.GetCustomAttribute<RetryForAttribute>(inherit: true) is { } window)
            return checked((clock ?? TimeProvider.System).GetUtcNow().ToUnixTimeSeconds() + window.Seconds);
        return value switch { DateTimeOffset instant => instant.ToUnixTimeSeconds(), DateTime instant => new DateTimeOffset(instant).ToUnixTimeSeconds(), _ => value };
    }
    private static object? Read<T>(object command, string name, Func<T, object?> value) where T : Attribute
    {
        var type = command.GetType();
        MemberInfo? member = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public) ?? (MemberInfo?)type.GetField(name, BindingFlags.Instance | BindingFlags.Public);
        var current = member switch { PropertyInfo property => property.GetValue(command), FieldInfo field => field.GetValue(command), _ => null };
        var defaultValue = member?.GetCustomAttribute<DefaultValueAttribute>();
        if (current is not null && (command is Queueable options && options.Overrides(name) || defaultValue is not null && !Equals(current, defaultValue.Value))) return current;
        for (var owner = type; owner is not null; owner = owner.BaseType)
        {
            if (owner.GetCustomAttribute<T>(inherit: false) is not { } attribute) continue;
            return current is not null && member?.DeclaringType?.IsSubclassOf(owner) == true ? current : value(attribute);
        }
        return current;
    }
}
