using System.Security.Cryptography;

namespace LaravelDotnet.Support;

/// <summary>Thread-safe ULID generation with monotonic default-clock ordering.</summary>
public sealed class UlidGenerator(TimeProvider? timeProvider = null, RandomNumberGenerator? random = null)
{
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    private const long MaximumTimestamp = (1L << 48) - 1;
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly Lock gate = new();
    private long lastMilliseconds = -1;
    private byte[] randomness = new byte[10];

    public string Generate(DateTimeOffset? timestamp = null)
    {
        var milliseconds = (timestamp ?? clock.GetUtcNow()).ToUnixTimeMilliseconds();
        ArgumentOutOfRangeException.ThrowIfNegative(milliseconds, nameof(timestamp));
        lock (gate)
        {
            if (milliseconds > lastMilliseconds || (timestamp.HasValue && milliseconds != lastMilliseconds))
                Reset(milliseconds);
            else if (randomness.All(value => value == byte.MaxValue))
                Reset(checked(lastMilliseconds + 1));
            else
                IncrementRandomness();
            return Encode(lastMilliseconds, randomness);
        }
    }

    private void Reset(long milliseconds)
    {
        if (milliseconds > MaximumTimestamp) throw new OverflowException("The ULID timestamp exceeds 48 bits.");
        var next = new byte[10];
        if (random is null) RandomNumberGenerator.Fill(next);
        else random.GetBytes(next);
        randomness = next;
        lastMilliseconds = milliseconds;
    }

    private void IncrementRandomness()
    {
        for (var i = randomness.Length - 1; i >= 0; i--)
        {
            if (randomness[i] != byte.MaxValue) { randomness[i]++; break; }
            randomness[i] = 0;
        }
    }

    private static string Encode(long milliseconds, byte[] bytes)
    {
        Span<char> text = stackalloc char[26];
        var time = (ulong)milliseconds;
        for (var i = 9; i >= 0; i--)
        {
            text[i] = Alphabet[(int)(time & 31)];
            time >>= 5;
        }
        UInt128 value = 0;
        foreach (var item in bytes) value = (value << 8) | item;
        for (var i = 25; i >= 10; i--)
        {
            text[i] = Alphabet[(int)(value & 31)];
            value >>= 5;
        }
        return new string(text);
    }
}
