using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class NumberPairsTests
{
    [Fact]
    public void PairsSplitsRangesWithFractionalStepsOffsetsAndInclusiveBounds()
    {
        Assert.Equal(new (double, double)[] { (0, 10), (10, 20), (20, 25) }, Number.Pairs(25, 10, 0, 0));
        Assert.Equal(new (double, double)[] { (0, 9), (10, 19), (20, 25) }, Number.Pairs(25, 10, 0, 1));
        Assert.Equal(new (double, double)[] { (1, 11), (11, 21), (21, 25) }, Number.Pairs(25, 10, 1, 0));
        Assert.Equal(new (double, double)[] { (1, 10), (11, 20), (21, 25) }, Number.Pairs(25, 10, 1, 1));
        Assert.Equal(new (double, double)[] { (0, 1000), (1000, 2000), (2000, 2500) }, Number.Pairs(2500, 1000, 0, 0));
        Assert.Equal(new (double, double)[] { (0, 999), (1000, 1999), (2000, 2500) }, Number.Pairs(2500, 1000, 0, 1));
        Assert.Equal(new (double, double)[] { (1, 1001), (1001, 2001), (2001, 2500) }, Number.Pairs(2500, 1000, 1, 0));
        Assert.Equal(new (double, double)[] { (1, 1000), (1001, 2000), (2001, 2500) }, Number.Pairs(2500, 1000, 1, 1));
        Assert.Equal(new (double, double)[] { (0, 2.5), (2.5, 5), (5, 7.5), (7.5, 10) }, Number.Pairs(10, 2.5, 0, 0));
        Assert.Equal(new (double, double)[] { (0, 2), (2.5, 4.5), (5, 7), (7.5, 9.5), (10, 10) }, Number.Pairs(10, 2.5, 0, 0.5));
        Assert.Equal(new (double, double)[] { (0.5, 3), (3, 5.5), (5.5, 8), (8, 10) }, Number.Pairs(10, 2.5, 0.5, 0));
        Assert.Equal(new (double, double)[] { (0.5, 2.5), (3, 5), (5.5, 7.5), (8, 10) }, Number.Pairs(10, 2.5, 0.5, 0.5));
        Assert.Equal(new (double, double)[] { (0, 9), (10, 19), (20, 20) }, Number.Pairs(20, 10));
        Assert.Equal(new (double, double)[] { (0, 9), (10, 19), (20, 21) }, Number.Pairs(21, 10));
        Assert.Equal(new (double, double)[] { (1, 3), (4, 6), (7, 9), (10, 10) }, Number.Pairs(10, 3, 1));
        Assert.Equal(new (double, double)[] { (0, 10), (10, 20) }, Number.Pairs(20, 10, 0, 0));
        Assert.Empty(Number.Pairs(0, 10));
        Assert.Empty(Number.Pairs(5, 10, 10));
    }

    [Fact]
    public void PairsUsesTheMagnitudeOfTheStepAndRequiresProgress()
    {
        Assert.Equal(Number.Pairs(100, 10), Number.Pairs(100, -10));
        Assert.Throws<ArgumentOutOfRangeException>(() => Number.Pairs(100, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Number.Pairs(1e20, 1, 1e19));
    }
}
