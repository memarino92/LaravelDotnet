using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

// Pinned upstream source: tests/Support/SupportMessageBagTest.php.
public class MessageBagTests
{
    [Fact]
    public void ConstructorAndAddDeduplicatePerFieldWhileMergeAppends()
    {
        var bag = new MessageBag(new Dictionary<string, string[]> { ["user"] = ["first", "first"] });
        bag.Add("user", "first").AddIf(false, "ignored", "x").AddIf(true, "other", "first");
        bag.Merge(new MessageBag().Add("user", "first").Add("user", "second"));
        Assert.Equal(4, bag.Count);
        Assert.Equal(["user", "other"], bag.Keys);
        Assert.Equal(["first", "first", "second"], bag.Get("user"));
        Assert.Equal(["first", "second"], bag.Unique());
        bag.Forget("user").Add("user", "last");
        Assert.Equal(["other", "user"], bag.Keys);
    }

    [Fact]
    public void WildcardsPreserveFieldsAndFormatUsesTheMatchedKey()
    {
        var bag = new MessageBag { Format = ":key :message" };
        bag.Add("name.first", "jon").Add("name.last", "snow").Add("else", "ignore");
        Assert.Equal("name.first jon", bag.First("name.*"));
        Assert.Equal(["jon", "snow"], bag.Get("name.*", ":message"));
        var matched = bag.Match("name.*");
        Assert.Equal(["name.first", "name.last"], matched.Keys);
        Assert.Equal(["name.last snow"], matched["name.last"]);
        Assert.Empty(bag.Get("name?*"));
        bag.Add("name.*", "exact");
        Assert.Equal("exact", bag.First("name.*", ":message"));
    }

    [Fact]
    public void HasAndMissingCheckAllOrAnyOfTheRequestedFields()
    {
        var bag = new MessageBag();
        Assert.False(bag.Has());
        Assert.Equal("", bag.First());
        bag.Add("foo", "bar").Add("bar", "foo");
        Assert.True(bag.Has(null));
        Assert.True(bag.Has("foo", "bar"));
        Assert.False(bag.Has("foo", "other"));
        Assert.True(bag.HasAny(null));
        Assert.False(bag.HasAny());
        Assert.False(bag.Missing("foo", "other"));
        Assert.True(bag.Missing("missing"));
    }

    [Fact]
    public void SerializesRawMessagesAndProtectsBagContentsFromSnapshotEdits()
    {
        var bag = new MessageBag { Format = "<p>:message</p>" };
        bag.Add("foo", "bar").Add("boom", "baz");
        Assert.Equal(["<p>bar</p>", "<p>baz</p>"], bag.All());
        bag.ToDictionary()["foo"][0] = "changed";
        Assert.Equal("""{"foo":["bar"],"boom":["baz"]}""", bag.ToString());
    }
}
