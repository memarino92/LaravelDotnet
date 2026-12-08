using System.Numerics;

namespace LaravelDotnet.Support;

public static class Number
{
    public static T Clamp<T>(T number, T min, T max) where T : INumber<T> =>
        T.Min(T.Max(number, min), max);
}
