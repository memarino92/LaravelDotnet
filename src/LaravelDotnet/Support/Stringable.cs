using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LaravelDotnet.Support;

[JsonConverter(typeof(StringableJsonConverter))]
public partial class Stringable : IJsonSerializable, IJsonable
{
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    private static readonly Encoding CaseEncoding = Encoding.GetEncoding(65001, new EncoderReplacementFallback("?"), new DecoderReplacementFallback("?"));
    private byte[] value;
    public Stringable(string? value = "") => this.value = Utf8.GetBytes(value ?? "");
    public Stringable(ReadOnlySpan<byte> value) => this.value = value.ToArray();
    public Stringable(object? value) => this.value = value switch
    {
        Stringable other => other.ToBytes(), byte[] bytes => (byte[])bytes.Clone(),
        _ => EncodeScalar(value)
    };
    private string Text => Utf8.GetString(value);
    private static byte[] EncodeScalar(object? value) => Utf8.GetBytes(value switch
    {
        double number => PhpNumber.FloatText(number), float number => PhpNumber.FloatText(number), _ => Str.StringValue(value)
    });
    protected virtual Stringable New(ReadOnlySpan<byte> bytes) => new(bytes);
    private Stringable New(string text) => New(Utf8.GetBytes(text));
    private Stringable NewEncoded(string text, Encoding? encoding) => New((encoding ?? Utf8).GetBytes(text));
    private string Decode(Encoding? encoding) => (encoding ?? CaseEncoding).GetString(value);
    public byte[] ToBytes() => (byte[])value.Clone();
    public int ByteLength => value.Length;
    public string Value() => ToString();
    public override string ToString() => Text;
    public object JsonSerialize() => Text;
    public string ToJson(JsonSerializerOptions? options = null) => JsonSerializer.Serialize(this, options);
    public static implicit operator string?(Stringable? value) => value?.ToString();
    public bool IsEmpty() => value.Length == 0;
    public bool IsNotEmpty() => !IsEmpty();
    public bool IsBlank() => value.All(character => character is 0 or 9 or 10 or 11 or 13 or 32);
    public bool IsNotBlank() => !IsBlank();
    public bool Exactly(object? other) => other switch
    {
        Stringable text => value.AsSpan().SequenceEqual(text.value),
        string text => value.AsSpan().SequenceEqual(Utf8.GetBytes(text)),
        byte[] bytes => value.AsSpan().SequenceEqual(bytes), _ => false
    };
    public Stringable Append(params object?[] values) => JoinValues(values, prepend: false);
    public Stringable Prepend(params object?[] values) => JoinValues(values, prepend: true);
    private Stringable JoinValues(object?[] values, bool prepend)
    {
        ArgumentNullException.ThrowIfNull(values);
        using var bytes = new MemoryStream();
        if (!prepend) bytes.Write(value);
        foreach (var item in values)
            bytes.Write(item switch { Stringable text => text.value, byte[] raw => raw, _ => EncodeScalar(item) });
        if (prepend) bytes.Write(value);
        return New(bytes.ToArray());
    }
    public Stringable NewLine(int count = 1) => Append(Str.Repeat(Environment.NewLine, count));
    public bool OffsetExists(int offset)
    {
        var index = (long)(offset < 0 ? value.Length : 0) + offset;
        return index >= 0 && index < value.Length;
    }
    public byte OffsetGet(int offset) => value[NormalizeOffset(offset)];
    public void OffsetSet(int offset, byte next)
    {
        var index = offset < 0 ? NormalizeOffset(offset) : offset;
        if (index >= value.Length)
        {
            var oldLength = value.Length;
            Array.Resize(ref value, checked(index + 1));
            Array.Fill(value, (byte)' ', oldLength, index - oldLength);
        }
        value[index] = next;
    }
    public void OffsetUnset(int offset) => throw new NotSupportedException("String offsets cannot be unset.");
    public byte this[int offset] { get => OffsetGet(offset); set => OffsetSet(offset, value); }
    private int NormalizeOffset(int offset)
    {
        var index = (long)(offset < 0 ? value.Length : 0) + offset;
        if (index < 0 || index >= value.Length) throw new ArgumentOutOfRangeException(nameof(offset));
        return (int)index;
    }
}

public sealed class StringableJsonConverter : JsonConverter<Stringable>
{
    public override bool CanConvert(Type typeToConvert) => typeof(Stringable).IsAssignableFrom(typeToConvert);
    public override Stringable? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (typeToConvert != typeof(Stringable)) throw new NotSupportedException("Derived Stringable types require their own JSON reader.");
        if (reader.TokenType != JsonTokenType.String) throw new JsonException("Stringable JSON must be a string.");
        return new Stringable(reader.GetString());
    }
    public override void Write(Utf8JsonWriter writer, Stringable value, JsonSerializerOptions options)
    {
        try { writer.WriteStringValue(value.ToString()); }
        catch (DecoderFallbackException error) { throw new JsonException("Stringable contains malformed UTF-8.", error); }
    }
}
