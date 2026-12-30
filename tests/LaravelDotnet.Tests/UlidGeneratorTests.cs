using System.Security.Cryptography;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests;

// Symfony Uid UlidTest::testGenerate/testFromBinary, with deterministic clocks/randomness.
public sealed class UlidGeneratorTests
{
    private sealed class Clock(long milliseconds) : TimeProvider
    {
        public long Milliseconds { get; set; } = milliseconds;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeMilliseconds(Milliseconds);
    }
    private sealed class FixedRandom(byte[] value) : RandomNumberGenerator
    {
        public int Calls { get; private set; }
        public bool FailNext { get; set; }
        public override void GetBytes(byte[] data)
        {
            Calls++;
            if (FailNext) { FailNext = false; throw new InvalidOperationException("Random source failed"); }
            value.CopyTo(data, 0);
        }
        public override void GetNonZeroBytes(byte[] data) => throw new NotSupportedException();
    }

    [Theory]
    [InlineData(0, "00000000000000000000000000")]
    [InlineData(1, "00000000010000000000000000")]
    [InlineData(31, "000000000Z0000000000000000")]
    [InlineData(32, "00000000100000000000000000")]
    public void EncodesTimestampAndRandomnessInCanonicalBase32(long milliseconds, string expected)
    {
        using var random = new FixedRandom(new byte[10]);
        Assert.Equal(expected, new UlidGenerator(new Clock(milliseconds), random).Generate());
    }

    [Fact]
    public void MatchesPinnedSymfonyBinaryAndBase32Vector()
    {
        var clock = new Clock(Convert.ToInt64("0177058F4DAC", 16));
        using var random = new FixedRandom(Convert.FromHexString("D0B2A990A49AF02BC008"));
        Assert.Equal("01EW2RYKDCT2SAK454KBR2QG08", new UlidGenerator(clock, random).Generate());
    }

    [Fact]
    public void IncrementsWithCarryAndHoldsTimestampWhenClockMovesBackward()
    {
        var clock = new Clock(1000);
        using var random = new FixedRandom(Convert.FromHexString("000000000000000000FF"));
        var generator = new UlidGenerator(clock, random);
        var first = generator.Generate();
        clock.Milliseconds = 999;
        var second = generator.Generate();
        Assert.Equal(first[..10], second[..10]);
        Assert.EndsWith("7Z", first);
        Assert.EndsWith("80", second);
        Assert.True(string.CompareOrdinal(first, second) < 0);
        Assert.Equal(1, random.Calls);
        clock.Milliseconds = 1001;
        var third = generator.Generate();
        Assert.True(string.CompareOrdinal(second, third) < 0);
        Assert.EndsWith("7Z", third);
        Assert.Equal(2, random.Calls);
    }

    [Fact]
    public void ExplicitDifferentTimestampRestartsRandomnessEvenWhenEarlier()
    {
        using var random = new FixedRandom(new byte[10]);
        var generator = new UlidGenerator(new Clock(1000), random);
        var first = generator.Generate();
        var earlier = generator.Generate(DateTimeOffset.FromUnixTimeMilliseconds(999));
        var repeated = generator.Generate(DateTimeOffset.FromUnixTimeMilliseconds(999));
        Assert.True(string.CompareOrdinal(earlier, first) < 0);
        Assert.Equal(earlier[..25] + "1", repeated);
        Assert.Equal(2, random.Calls);
    }

    [Fact]
    public void OverflowAdvancesLogicalTimestampAndRandomFailureDoesNotCommitState()
    {
        using var random = new FixedRandom(Enumerable.Repeat(byte.MaxValue, 10).ToArray());
        var generator = new UlidGenerator(new Clock(0), random);
        Assert.Equal("0000000000ZZZZZZZZZZZZZZZZ", generator.Generate());
        random.FailNext = true;
        Assert.Throws<InvalidOperationException>(() => generator.Generate());
        Assert.Equal("0000000001ZZZZZZZZZZZZZZZZ", generator.Generate());
        Assert.Equal("0000000002ZZZZZZZZZZZZZZZZ", generator.Generate());
    }

    [Fact]
    public void RejectsPreEpochTimesWithoutDamagingGeneratorState()
    {
        using var random = new FixedRandom(new byte[10]);
        var clock = new Clock(-1);
        var generator = new UlidGenerator(clock, random);
        Assert.Throws<ArgumentOutOfRangeException>(() => generator.Generate());
        Assert.Equal(0, random.Calls);
        clock.Milliseconds = 0;
        Assert.Equal(new string('0', 26), generator.Generate());
        Assert.Throws<ArgumentOutOfRangeException>(() => generator.Generate(DateTimeOffset.UnixEpoch.AddTicks(-1)));
        Assert.Equal(new string('0', 25) + "1", generator.Generate());
    }

    [Fact]
    public void ConcurrentGenerationIsUniqueAndMaintainsOneContinuousSequence()
    {
        using var random = new FixedRandom(new byte[10]);
        var generator = new UlidGenerator(new Clock(0), random);
        var values = new string[1000];
        Parallel.For(0, values.Length, index => values[index] = generator.Generate());
        Assert.Equal(1000, values.Distinct(StringComparer.Ordinal).Count());
        Assert.All(values, value => Assert.True(Str.IsUlid(value)));
        Array.Sort(values, StringComparer.Ordinal);
        Assert.Equal(new string('0', 26), values[0]);
        Assert.Equal(new string('0', 24) + "Z7", values[^1]);
        Assert.Equal(1, random.Calls);
    }

    [Fact]
    public void StrHelperGeneratesUppercaseIdentifiersAtRequestedTime()
    {
        var value = Str.Ulid(DateTimeOffset.UnixEpoch);
        Assert.True(Str.IsUlid(value));
        Assert.Equal(value.ToUpperInvariant(), value);
        Assert.StartsWith(new string('0', 10), value);
    }
}
