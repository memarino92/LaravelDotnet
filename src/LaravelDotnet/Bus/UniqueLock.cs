using System.Reflection;
using System.Runtime.ExceptionServices;
using LaravelDotnet.Cache;
using LaravelDotnet.Support;
using LaravelDotnet.Queue;

namespace LaravelDotnet.Bus;

/// <summary>Acquires and releases owner-aware unique command leases in an application cache.</summary>
public sealed class UniqueLock(ArrayCacheStore store) : IUniqueJobLock
{
    public void Release(object command)
    {
        var selected = SelectStore(command);
        var key = GetKey(command);
        if (command is Queueable { UniqueLockOwner: { Length: > 0 } owner }) selected.RestoreLock(key, owner).Release();
        else selected.Lock(key).ForceRelease();
    }
    public bool Acquire(object command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var duration = command.GetType().GetMethod("UniqueFor", Type.EmptyTypes) is not null ? Value(command, "UniqueFor") : QueueConfiguration.UniqueFor(command);
        var seconds = duration is null ? 0 : Convert.ToDouble(duration, System.Globalization.CultureInfo.InvariantCulture);
        var lease = SelectStore(command).Lock(GetKey(command), TimeSpan.FromSeconds(seconds));
        if (!lease.Acquire()) return false;
        if (command is Queueable options) options.UniqueLockOwner = lease.Owner;
        return true;
    }
    internal ArrayCacheStore SelectStore(object command) => Value(command, "UniqueVia") switch
    {
        null => store,
        ArrayCacheStore cache => cache,
        CacheRepository repository => repository.Store,
        _ => throw new InvalidOperationException("UniqueVia must return a Laravel cache store or repository."),
    };
    public static string GetKey(object command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var display = command.GetType().GetMethod("DisplayName", Type.EmptyTypes) is not null ? DataString.Read(Value(command, "DisplayName"), false) : null;
        var name = display is null ? command.GetType().FullName! : Str.Of(display).Hash("xxh128").Value();
        return "laravel_unique_job:" + name + ":" + DataString.Read(Value(command, "UniqueId"), false);
    }
    internal static object? Value(object command, string name)
    {
        try
        {
            return command.GetType().GetMethod(name, Type.EmptyTypes) is { } method ? method.Invoke(command, null) :
                command.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public)?.GetValue(command) ?? command.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public)?.GetValue(command);
        }
        catch (TargetInvocationException error) when (error.InnerException is not null) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
    }
}
