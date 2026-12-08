using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayPartitionTests
{
    // SupportArrTest::testPartition.
    [Fact]
    public void KeepsOriginalIndexesWhenSplittingAList()
    {
        var (passed, failed) = Arr.Partition(new[] { "John", "Jane", "Greg" },
            (value, _) => ((string)value!).Contains('J'));
        Assert.Equal(new[] { "0", "1" }, passed.Keys);
        Assert.Equal(new object?[] { "John", "Jane" }, passed.Values);
        Assert.Equal(KeyValuePair.Create<string, object?>("2", "Greg"), Assert.Single(failed));
    }

    [Fact]
    public void PredicateCanSelectByKeyAndPreserveNull()
    {
        var (passed, failed) = Arr.Partition(new Dictionary<string, object?> { ["keep"] = null, ["skip"] = 1 },
            (_, key) => key == "keep");
        Assert.Null(passed["keep"]);
        Assert.Equal(1, failed["skip"]);
    }
}
