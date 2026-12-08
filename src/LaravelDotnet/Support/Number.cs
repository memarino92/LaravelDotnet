using System.Numerics;

namespace LaravelDotnet.Support;

public static class Number
{
    public static IReadOnlyList<(double Lower, double Upper)> Pairs(double to, double by, double start = 0, double offset = 1)
    {
        if (!double.IsFinite(to)) throw new ArgumentOutOfRangeException(nameof(to));
        if (!double.IsFinite(start)) throw new ArgumentOutOfRangeException(nameof(start));
        if (!double.IsFinite(offset)) throw new ArgumentOutOfRangeException(nameof(offset));
        if (by == 0 || !double.IsFinite(by)) throw new ArgumentOutOfRangeException(nameof(by));

        var step = Math.Abs(by);
        var pairs = new List<(double Lower, double Upper)>();
        var lower = start;
        while (lower < to)
        {
            var next = lower + step;
            if (next == lower) throw new ArgumentOutOfRangeException(nameof(by), "The step is too small to advance the range.");
            pairs.Add((lower, Math.Min(next - offset, to)));
            lower = next;
        }
        if (pairs.Count > 0 && lower == to && pairs[^1].Upper < to) pairs.Add((to, to));
        return pairs;
    }

    public static T Clamp<T>(T number, T min, T max) where T : INumber<T> =>
        T.Min(T.Max(number, min), max);
}
