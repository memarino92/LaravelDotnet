namespace LaravelDotnet.Support;

/// <summary>Runs side effects while preserving the original fluent target.</summary>
public static class Tappable
{
    public static T Tap<T>(this T target, Action<T> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        callback(target);
        return target;
    }

    public static HigherOrderTapProxy<T> Tap<T>(this T target) => new(target);

    public static T Tap<T, TResult>(this T target, Func<T, TResult> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        callback(target);
        return target;
    }
}

/// <summary>Invokes a selected operation and returns the original target, ignoring its result.</summary>
public sealed class HigherOrderTapProxy<T>(T target)
{
    public T Apply(Action<T> callback) => Tappable.Tap(target, callback);

    public T Apply<TResult>(Func<T, TResult> callback) => Tappable.Tap(target, callback);
}
