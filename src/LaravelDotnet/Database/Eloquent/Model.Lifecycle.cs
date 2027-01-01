using System.Reflection;
using System.Runtime.ExceptionServices;

namespace LaravelDotnet.Database.Eloquent;

[AttributeUsage(AttributeTargets.Method)] public sealed class BootAttribute : Attribute { }
[AttributeUsage(AttributeTargets.Method)] public sealed class InitializeAttribute : Attribute { }

public abstract partial class Model
{
    private static readonly Lock lifecycleGate = new();
    private static readonly HashSet<Type> bootedModels = [];
    private static readonly Dictionary<Type, Dictionary<string, Action<object>>> globalScopes = [];
    public static T Create<T>() where T : Model, new()
    { var model = new T(); model.InitializeModelLifecycle(); return model; }
    public void InitializeModelLifecycle()
    {
        var type = GetType();
        lock (lifecycleGate)
        {
            if (bootedModels.Add(type))
                foreach (var method in LifecycleMethods(type, true)) InvokeLifecycle(method, null);
        }
        foreach (var method in LifecycleMethods(type, false)) InvokeLifecycle(method, this);
    }
    public static void AddGlobalScope<T>(string name, Action<ModelQuery<T>> scope) where T : Model, new()
    {
        ArgumentException.ThrowIfNullOrEmpty(name); ArgumentNullException.ThrowIfNull(scope);
        lock (lifecycleGate)
        {
            if (!globalScopes.TryGetValue(typeof(T), out var scopes)) globalScopes[typeof(T)] = scopes = new(StringComparer.Ordinal);
            scopes[name] = query => scope((ModelQuery<T>)query);
        }
    }
    public static bool HasGlobalScope<T>(string name) where T : Model
    { lock (lifecycleGate) return globalScopes.TryGetValue(typeof(T), out var scopes) && scopes.ContainsKey(name); }
    public static void ClearBootedModels()
    { lock (lifecycleGate) { bootedModels.Clear(); globalScopes.Clear(); } }
    internal static void ApplyRegisteredScopes<T>(ModelQuery<T> query) where T : Model, new()
    {
        Action<object>[] scopes;
        lock (lifecycleGate) scopes = globalScopes.TryGetValue(typeof(T), out var registrations) ? registrations.Values.ToArray() : [];
        foreach (var scope in scopes) scope(query);
    }
    private static IEnumerable<MethodInfo> LifecycleMethods(Type type, bool boot)
    {
        var flags = BindingFlags.Public | BindingFlags.NonPublic | (boot ? BindingFlags.Static | BindingFlags.FlattenHierarchy : BindingFlags.Instance);
        return type.GetMethods(flags).Where(method => boot ? method.Name == "Boot" || method.IsDefined(typeof(BootAttribute), true) : method.IsDefined(typeof(InitializeAttribute), true)).OrderBy(method => method.MetadataToken);
    }
    private static void InvokeLifecycle(MethodInfo method, object? target)
    {
        if (method.GetParameters().Length != 0) throw new InvalidOperationException("Model lifecycle hooks must be parameterless.");
        try { method.Invoke(target, null); }
        catch (TargetInvocationException error) when (error.InnerException is not null) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
    }
}
