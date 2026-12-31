using System.Text;
using LaravelDotnet.Encryption;
using Xunit;

namespace LaravelDotnet.Tests.Encryption;

public sealed class PhpSerializationTests
{
    [Fact]
    public void ScalarAliasesRemainSharedAndCanBeReserialized()
    {
        var wire = "a:4:{i:0;s:1:\"a\";i:1;R:2;i:2;s:1:\"b\";i:3;R:3;}"u8.ToArray();
        var array = Assert.IsType<PhpArray>(PhpSerialization.Deserialize(wire));
        var first = Assert.IsType<PhpReference>(array[0]); var second = Assert.IsType<PhpReference>(array[2]);
        Assert.Same(first, array[1]); Assert.Same(second, array[3]); Assert.NotSame(first, second);
        Assert.Equal(wire, PhpSerialization.Serialize(array));
        first.Value = "changed"; Assert.Equal("changed", Assert.IsType<PhpReference>(array[1]).Value);
    }
    [Fact]
    public void ObjectCyclesAndPrivatePropertyNamesAreDataEnvelopes()
    {
        var wire = "O:8:\"stdClass\":2:{s:4:\"self\";r:1;s:4:\"\0*\0x\";s:1:\"x\";}"u8.ToArray();
        var value = Assert.IsType<PhpObject>(PhpSerialization.Deserialize(wire));
        Assert.Equal("stdClass", value.ClassName); Assert.Same(value, value.Properties["self"]);
        Assert.Equal("x", value.Properties["\0*\0x"]); Assert.Equal(wire, PhpSerialization.Serialize(value));
    }
    [Fact]
    public void BinaryKeysAndClassNamesRetainEveryByte()
    {
        var array = new PhpArray { [new byte[] { 0xff }] = "raw", ["é"] = "unicode", ["0"] = "zero", ["01"] = "padded" };
        var wire = PhpSerialization.Serialize(array); var decoded = Assert.IsType<PhpArray>(PhpSerialization.Deserialize(wire));
        Assert.Equal("raw", decoded[new byte[] { 0xff }]); Assert.Equal("unicode", decoded["é"]);
        Assert.Equal("zero", decoded[0]); Assert.Equal("padded", decoded["01"]);
        var key = Assert.IsType<byte[]>(decoded.First().Key); key[0] = 0;
        Assert.Equal("raw", decoded[new byte[] { 0xff }]); Assert.Equal(wire, PhpSerialization.Serialize(decoded));
        var envelope = new PhpObject(new byte[] { 0xff }.AsSpan());
        var copied = Assert.IsType<PhpObject>(PhpSerialization.Deserialize(PhpSerialization.Serialize(envelope)));
        Assert.Equal(new byte[] { 0xff }, copied.ClassNameBytes()); Assert.Throws<DecoderFallbackException>(() => copied.ClassName);
    }
    [Fact]
    public void CustomObjectBytesAndEnumNamesAreOpaque()
    {
        var custom = new PhpCustomObject("Example", new byte[] { 0xff, 0, 0x7d });
        var wire = PhpSerialization.Serialize(custom); var decoded = Assert.IsType<PhpCustomObject>(PhpSerialization.Deserialize(wire));
        Assert.Equal("Example", decoded.ClassName); Assert.Equal(custom.ToBytes(), decoded.ToBytes()); Assert.Equal(wire, PhpSerialization.Serialize(decoded));
        var enumeration = new PhpEnum("App\\Status", "Ready");
        Assert.Equal(enumeration, PhpSerialization.Deserialize(PhpSerialization.Serialize(enumeration)));
    }
    [Fact]
    public void DeepValuesUseAnIterativeCodecAndInvalidSyntaxReturnsFalse()
    {
        var root = new PhpArray(); var current = root;
        for (var index = 0; index < 1000; index++) { var next = new PhpArray(); current[0] = next; current = next; }
        current[0] = true;
        var wire = PhpSerialization.Serialize(root); Assert.Equal(wire, PhpSerialization.Serialize(PhpSerialization.Deserialize(wire)));
        foreach (var invalid in new[] { "", "x:1;", "s:9:\"a\";", "a:999999999999:{", "R:1;", "a:1:{i:0;r:1;}" }) Assert.Equal(false, PhpSerialization.Deserialize(Encoding.ASCII.GetBytes(invalid)));
    }
}
