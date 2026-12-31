namespace LaravelDotnet.Support;

/// <summary>Conditional fluent callbacks with Laravel truthiness and null-result fallback.</summary>
public static class Conditionable
{
    public static T When<T>(this T target, object? condition, Func<T, object?, T?> callback,
        Func<T, object?, T?>? otherwise = null) where T : class =>
        (T)Run(target, condition, Adapt(callback),
            otherwise is null ? null : (value, resolved) => otherwise(value, resolved), negate: false);

    public static T Unless<T>(this T target, object? condition, Func<T, object?, T?> callback,
        Func<T, object?, T?>? otherwise = null) where T : class =>
        (T)Run(target, condition, Adapt(callback),
            otherwise is null ? null : (value, resolved) => otherwise(value, resolved), negate: true);

    public static T When<T>(this T target, Func<T, object?> condition, Func<T, object?, T?> callback,
        Func<T, object?, T?>? otherwise = null) where T : class => When(target, (object)condition, callback, otherwise);

    public static T Unless<T>(this T target, Func<T, object?> condition, Func<T, object?, T?> callback,
        Func<T, object?, T?>? otherwise = null) where T : class => Unless(target, (object)condition, callback, otherwise);

    public static object WhenResult<T>(this T target, object? condition, Func<T, object?, object?> callback,
        Func<T, object?, object?>? otherwise = null) where T : class => Run(target, condition, callback, otherwise, negate: false);

    public static object UnlessResult<T>(this T target, object? condition, Func<T, object?, object?> callback,
        Func<T, object?, object?>? otherwise = null) where T : class => Run(target, condition, callback, otherwise, negate: true);

    public static object WhenResult<T>(this T target, Func<T, object?> condition, Func<T, object?, object?> callback,
        Func<T, object?, object?>? otherwise = null) where T : class => WhenResult(target, (object)condition, callback, otherwise);

    public static object UnlessResult<T>(this T target, Func<T, object?> condition, Func<T, object?, object?> callback,
        Func<T, object?, object?>? otherwise = null) where T : class => UnlessResult(target, (object)condition, callback, otherwise);

    public static HigherOrderWhenProxy<T> When<T>(this T target) where T : class => new(target);
    public static HigherOrderWhenProxy<T> Unless<T>(this T target) where T : class => new(target, negateOnCapture: true);
    public static HigherOrderWhenProxy<T> When<T>(this T target, object? condition) where T : class => new HigherOrderWhenProxy<T>(target).Condition(Resolve(target, condition));
    public static HigherOrderWhenProxy<T> Unless<T>(this T target, object? condition) where T : class => new HigherOrderWhenProxy<T>(target).Condition(!Arr.Truthy(Resolve(target, condition)));
    public static HigherOrderWhenProxy<T> When<T>(this T target, Func<T, object?> condition) where T : class => When(target, (object)condition);
    public static HigherOrderWhenProxy<T> Unless<T>(this T target, Func<T, object?> condition) where T : class => Unless(target, (object)condition);

    private static Func<T, object?, object?> Adapt<T>(Func<T, object?, T?> callback) where T : class
    {
        ArgumentNullException.ThrowIfNull(callback);
        return (value, resolved) => callback(value, resolved);
    }

    private static object? Resolve<T>(T target, object? condition)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (condition is not Delegate callback) return condition;
        try { return callback.DynamicInvoke(target); }
        catch (System.Reflection.TargetInvocationException error) when (error.InnerException is not null)
        { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
    }

    private static object Run<T>(T target, object? condition, Func<T, object?, object?> callback,
        Func<T, object?, object?>? otherwise, bool negate) where T : class
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(callback);
        var resolved = Resolve(target, condition);
        return (Arr.Truthy(resolved) != negate ? callback : otherwise)?.Invoke(target, resolved) ?? target;
    }
}

/// <summary>A typed adapter for capturing a condition and selecting a subsequent operation.</summary>
public sealed class HigherOrderWhenProxy<T> where T : class
{
    private readonly T target;
    private readonly bool negateOnCapture;
    private bool? condition;
    public HigherOrderWhenProxy(T target, bool negateOnCapture = false)
    {
        ArgumentNullException.ThrowIfNull(target);
        this.target = target;
        this.negateOnCapture = negateOnCapture;
    }
    public HigherOrderWhenProxy<T> Condition(object? value) { condition = Arr.Truthy(value); return this; }
    public HigherOrderWhenProxy<T> Capture(Func<T, object?> selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        if (condition.HasValue) throw new InvalidOperationException("The proxy already has a condition.");
        condition = Arr.Truthy(selector(target)) != negateOnCapture;
        return this;
    }
    public T Apply(Action<T> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        if (Matches()) callback(target);
        return target;
    }
    public object? Select(Func<T, object?> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return Matches() ? callback(target) : target;
    }
    private bool Matches() => condition ?? throw new InvalidOperationException("Capture or set a condition before applying an operation.");
}
