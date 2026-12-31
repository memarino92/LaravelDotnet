using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace LaravelDotnet.Support;

/// <summary>A macro that receives its invocation scope and positional arguments.</summary>
public delegate object? MacroCallback(MacroContext context, object?[] arguments);

/// <summary>The receiver and host type for a macro invocation.</summary>
public sealed class MacroContext
{
    private readonly MacroRegistry registry;
    internal MacroContext(MacroRegistry registry, object? receiver)
    { this.registry = registry; Receiver = receiver; HostType = receiver?.GetType() ?? registry.HostType; }
    public object? Receiver { get; }
    public Type HostType { get; }
    public T Target<T>() where T : class => Receiver as T ?? throw new InvalidOperationException($"Macro requires an instance of {typeof(T).FullName}.");
    public object? InvokeMacro(string name, params object?[]? arguments) => Receiver is null ? registry.InvokeStatic(name, arguments) : registry.Invoke(Receiver, name, arguments);
}

/// <summary>Stores per-host macros and imports public/protected mixin factories.</summary>
public sealed class MacroRegistry
{
    private sealed record Entry(object? Callback);
    private readonly ConcurrentDictionary<string, Entry> macros = new(StringComparer.Ordinal);
    public MacroRegistry(Type hostType) { ArgumentNullException.ThrowIfNull(hostType); HostType = hostType; }
    public Type HostType { get; }
    public void Register(string name, object? macro) { ArgumentNullException.ThrowIfNull(name); macros[name] = new(macro); }
    public void Register(string name, Delegate? macro) => Register(name, (object?)macro);
    public bool HasMacro(string name) { ArgumentNullException.ThrowIfNull(name); return macros.TryGetValue(name, out var macro) && macro.Callback is not null; }
    public void FlushMacros() => macros.Clear();

    public void Mixin(object mixin, bool replace = true)
    {
        ArgumentNullException.ThrowIfNull(mixin);
        var methods = mixin.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy)
            .Where(method => method.DeclaringType != typeof(object) && !method.IsSpecialName &&
                (method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly || method.IsFamilyAndAssembly));
        foreach (var method in methods)
        {
            if (!replace && HasMacro(method.Name)) continue;
            Register(method.Name, Unwrap(() => method.Invoke(mixin, BindArguments(method.GetParameters(), []))));
        }
    }

    public object? InvokeStatic(string name, params object?[]? arguments) => InvokeCore(new(this, null), name, arguments ?? [null]);
    public object? Invoke(object receiver, string name, params object?[]? arguments)
    {
        ArgumentNullException.ThrowIfNull(receiver);
        if (!HostType.IsInstanceOfType(receiver)) throw new ArgumentException($"Macro receiver must be an instance of {HostType.FullName}.", nameof(receiver));
        return InvokeCore(new(this, receiver), name, arguments ?? [null]);
    }
    private object? InvokeCore(MacroContext context, string name, object?[] arguments)
    {
        ArgumentNullException.ThrowIfNull(name); ArgumentNullException.ThrowIfNull(arguments);
        if (!macros.TryGetValue(name, out var entry) || entry.Callback is null)
            throw new MissingMethodException($"Method {context.HostType.FullName}::{name} does not exist.");
        arguments = (object?[])arguments.Clone();
        return entry.Callback switch
        {
            MacroCallback callback => callback(context, arguments),
            Delegate callback when IsArgumentArrayCallback(callback) => Unwrap(() => callback.DynamicInvoke(new object?[] { arguments })),
            Delegate callback => Unwrap(() => callback.DynamicInvoke(BindDelegateArguments(callback, arguments))),
            MethodInfo method when method.IsStatic => Unwrap(() => method.Invoke(null, BindArguments(method.GetParameters(), arguments))),
            _ => InvokeObject(entry.Callback, arguments)
        };
    }
    private static object? InvokeObject(object callback, object?[] arguments)
    {
        var method = callback.GetType().GetMethod("Invoke", BindingFlags.Public | BindingFlags.Instance)
            ?? throw new InvalidOperationException($"Macro value {callback.GetType().FullName} is not callable.");
        return Unwrap(() => method.Invoke(callback, BindArguments(method.GetParameters(), arguments)));
    }
    private static bool IsArgumentArrayCallback(Delegate callback)
    {
        var parameters = callback.GetType().GetMethod("Invoke")!.GetParameters();
        return parameters.Length == 1 && parameters[0].ParameterType == typeof(object[]);
    }
    private static object?[] BindDelegateArguments(Delegate callback, object?[] arguments)
    {
        var signature = callback.GetType().GetMethod("Invoke")!.GetParameters();
        var implementation = callback.Method.GetParameters();
        return BindArguments(signature.Length == implementation.Length ? implementation : signature, arguments);
    }
    private static object?[] BindArguments(ParameterInfo[] parameters, object?[] arguments)
    {
        var variadic = parameters.Length > 0 && parameters[^1].IsDefined(typeof(ParamArrayAttribute));
        if (arguments.Length > parameters.Length && !variadic) throw new TargetParameterCountException("Too many macro arguments.");
        var bound = new object?[parameters.Length];
        for (var index = 0; index < parameters.Length; index++)
        {
            var parameter = parameters[index];
            if (variadic && index == parameters.Length - 1)
            {
                if (arguments.Length == parameters.Length && (arguments[index] is null || parameter.ParameterType.IsInstanceOfType(arguments[index]))) { bound[index] = arguments[index]; break; }
                var elementType = parameter.ParameterType.GetElementType()!;
                var tail = Array.CreateInstance(elementType, Math.Max(0, arguments.Length - index));
                for (var offset = 0; offset < tail.Length; offset++) tail.SetValue(arguments[index + offset], offset);
                bound[index] = tail;
            }
            else if (index < arguments.Length) bound[index] = arguments[index];
            else if (parameter.HasDefaultValue) bound[index] = parameter.DefaultValue;
            else throw new TargetParameterCountException($"Missing macro argument {parameter.Name}.");
        }
        return bound;
    }
    private static object? Unwrap(Func<object?> invoke)
    {
        try { return invoke(); }
        catch (TargetInvocationException error) when (error.InnerException is not null)
        { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
    }
}
