using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class ArrayMappingTests
{
    [Fact]
    public void MapPreservesSourceKeysAndValues()
    {
        var data = new Dictionary<string, string> { ["first"] = "taylor", ["last"] = "otwell" };
        var mapped = Arr.Map(data, (value, key) => key + "-" + new string(((string)value!).Reverse().ToArray()));
        Assert.Equal(new Dictionary<string, string> { ["first"] = "first-rolyat", ["last"] = "last-llewto" }, mapped);
        Assert.Equal("taylor", data["first"]);
        Assert.Equal("otwell", data["last"]);
    }

    [Fact]
    public void MapsRecordsToNamesAndTypes()
    {
        var records = new[] { ("Blastoise", "Water"), ("Charmander", "Fire"), ("Dragonair", "Dragon") };
        var mapped = Arr.MapWithKeys(records, value =>
        {
            var (name, type) = ((string, string))value!;
            return new Dictionary<string, string> { [name] = type };
        });
        Assert.Equal(new Dictionary<string, string> { ["Blastoise"] = "Water", ["Charmander"] = "Fire", ["Dragonair"] = "Dragon" }, mapped);
    }

    [Fact]
    public void LaterEntriesOverwriteDuplicateKeys()
    {
        var mapped = Arr.MapWithKeys(new[] { 10, 20 }, (value, key) =>
            new Dictionary<string, object?> { [key] = value, ["latest"] = value });
        Assert.Equal(new[] { "0", "latest", "1" }, mapped.Keys);
        Assert.Equal(20, mapped["latest"]);
    }
}
