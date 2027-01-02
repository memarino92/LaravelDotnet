using System.Reflection;
using System.Runtime.ExceptionServices;
using LaravelDotnet.Cache;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

public interface ICommandMutex
{
    bool Create(Command command);
    bool Exists(Command command);
    bool? Forget(Command command);
}

/// <summary>The cache capabilities used by the command mutex, including atomic-add stores.</summary>
public interface ICommandMutexCache
{
    bool UsesLocks { get; }
    ICommandMutexLock Lock(string name, TimeSpan duration = default);
    bool Add(string name, object? expiration);
    bool Has(string name);
    bool Forget(string name);
}

public interface ICommandMutexLock
{
    bool Acquire();
    bool Release();
    bool? ForceRelease();
}

/// <summary>Adapts the existing array cache repository to command mutex storage.</summary>
public sealed class ArrayCommandMutexCache(CacheRepository repository, bool useLocks = true) : ICommandMutexCache
{
    public bool UsesLocks => useLocks;
    public ICommandMutexLock Lock(string name, TimeSpan duration = default) => new Lease(repository.Store.Lock(name,duration));
    public bool Add(string name, object? expiration) => expiration switch
    {
        null => repository.Add(name,true),
        DateTimeOffset deadline => repository.AddUntil(name,true,deadline),
        DateTime deadline => repository.AddUntil(name,true,new DateTimeOffset(deadline)),
        TimeSpan duration => repository.Add(name,true,TimeSpan.FromSeconds(Math.Ceiling(duration.TotalSeconds))),
        _ => repository.Add(name,true,TimeSpan.FromSeconds(CacheCommandMutex.IntegerSeconds(expiration)))
    };
    public bool Has(string name) => repository.Has(name);
    public bool Forget(string name) => repository.Forget(name);
    private sealed class Lease(ArrayCacheStore.CacheLock lease) : ICommandMutexLock
    {
        public bool Acquire() => lease.Acquire();
        public bool Release() => lease.Release();
        public bool? ForceRelease() { lease.ForceRelease(); return null; }
    }
}

/// <summary>Laravel command mutex naming, expiration, lock-provider and atomic-add behavior.</summary>
public sealed class CacheCommandMutex : ICommandMutex
{
    private readonly Func<string?,ICommandMutexCache> resolve;
    private readonly TimeProvider clock;
    public CacheCommandMutex(CacheStoreRegistry stores, TimeProvider? timeProvider = null)
        : this(name=>new ArrayCommandMutexCache(stores.Store(name)),timeProvider) { }
    public CacheCommandMutex(Func<string?,ICommandMutexCache> resolve, TimeProvider? timeProvider = null)
    {
        this.resolve=resolve??throw new ArgumentNullException(nameof(resolve)); clock=timeProvider??TimeProvider.System;
    }
    public string? Store { get; private set; }
    public CacheCommandMutex UseStore(string? name) { Store=name; return this; }
    public static string GetName(Command command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var name="framework"+Path.DirectorySeparatorChar+"command-"+command.Name;
        return command.GetType().GetMethod("IsolatableId",Type.EmptyTypes) is not null
            ?name+"-"+DataString.Read(Invoke(command,"IsolatableId"),false):name;
    }
    public bool Create(Command command)
    {
        var store=resolve(Store);
        var expiration=command.GetType().GetMethod("IsolationLockExpiresAt",Type.EmptyTypes) is not null?Invoke(command,"IsolationLockExpiresAt"):TimeSpan.FromHours(1);
        if(!store.UsesLocks) return store.Add(GetName(command),expiration);
        var now=clock.GetUtcNow();
        var seconds=expiration switch {
            DateTimeOffset deadline=>Math.Max(0,deadline.ToUnixTimeSeconds()-now.ToUnixTimeSeconds()),
            DateTime deadline=>Math.Max(0,new DateTimeOffset(deadline).ToUnixTimeSeconds()-now.ToUnixTimeSeconds()),
            TimeSpan duration=>Math.Max(0,(now+duration).ToUnixTimeSeconds()-now.ToUnixTimeSeconds()),
            _=>IntegerSeconds(expiration)
        };
        return store.Lock(GetName(command),TimeSpan.FromSeconds(seconds)).Acquire();
    }
    public bool Exists(Command command)
    {
        var store=resolve(Store);
        if(!store.UsesLocks) return resolve(Store).Has(GetName(command));
        var lease=store.Lock(GetName(command)); var exists=!lease.Acquire();
        if(exists) lease.Release();
        return exists;
    }
    public bool? Forget(Command command)
    {
        var store=resolve(Store);
        return store.UsesLocks?store.Lock(GetName(command)).ForceRelease():resolve(Store).Forget(GetName(command));
    }
    internal static long IntegerSeconds(object? value)
    {
        var match=PhpNumber.NumericPrefix().Match(DataString.Read(value,false)??"");
        return match.Success?(long)double.Parse(match.Value,System.Globalization.CultureInfo.InvariantCulture):0;
    }
    private static object? Invoke(Command command,string method)
    {
        try {return command.GetType().GetMethod(method,Type.EmptyTypes)!.Invoke(command,null);}
        catch(TargetInvocationException error) when(error.InnerException is not null) {ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw;}
    }
}
