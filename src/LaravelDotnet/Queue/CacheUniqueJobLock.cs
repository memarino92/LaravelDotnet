using System.Reflection;
using System.Runtime.ExceptionServices;
using LaravelDotnet.Cache;
using LaravelDotnet.Support;

namespace LaravelDotnet.Queue;

internal sealed class CacheUniqueJobLock(ArrayCacheStore store) : IUniqueJobLock
{
    public void Release(object command)
    {
        var selected = Value(command, "UniqueVia") switch { null => store, ArrayCacheStore cache => cache, CacheRepository repository => repository.Store, _ => throw new InvalidOperationException("UniqueVia must return a Laravel cache store or repository.") };
        var display = command.GetType().GetMethod("DisplayName", Type.EmptyTypes) is not null ? DataString.Read(Value(command, "DisplayName"), false) : null;
        var name = display is null ? command.GetType().FullName! : Str.Of(display).Hash("xxh128").Value();
        var key = "laravel_unique_job:" + name + ":" + DataString.Read(Value(command, "UniqueId"), false);
        if (command is Queueable { UniqueLockOwner: { Length: > 0 } owner }) selected.RestoreLock(key, owner).Release();
        else selected.Lock(key).ForceRelease();
    }
    private static object? Value(object command, string name)
    {
        try
        {
            return command.GetType().GetMethod(name, Type.EmptyTypes) is { } method ? method.Invoke(command, null) :
                command.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public)?.GetValue(command) ?? command.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public)?.GetValue(command);
        }
        catch (TargetInvocationException error) when (error.InnerException is not null) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
    }
}
