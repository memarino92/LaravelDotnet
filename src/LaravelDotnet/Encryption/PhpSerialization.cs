using System.Collections;
using System.Globalization;
using System.Text;
using LaravelDotnet.Support;

namespace LaravelDotnet.Encryption;

internal static class PhpSerialization
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    internal static object TextOrBytes(byte[] value)
    {
        try { return Utf8.GetString(value); }
        catch (DecoderFallbackException) { return value; }
    }
    private readonly record struct Work(object? Value, bool Key = false, bool ObjectKey = false, bool Close = false);
    private static bool Referencable(object? value) => value is PhpObject or PhpCustomObject or PhpEnum || value is IEnumerable and not string and not byte[];
    internal static byte[] Serialize(object? value)
    {
        using var output = new MemoryStream();
        var references = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        var jobs = new Stack<Work>(); jobs.Push(new(value));
        var counter = 0;
        void Text(string text) => output.Write(Encoding.ASCII.GetBytes(text));
        void Bytes(byte[] bytes) { Text("s:" + bytes.Length.ToString(CultureInfo.InvariantCulture) + ":\""); output.Write(bytes); Text("\";"); }
        void ClassName(byte[] bytes) { Text(bytes.Length.ToString(CultureInfo.InvariantCulture) + ":\""); output.Write(bytes); Text("\":"); }
        while (jobs.TryPop(out var job))
        {
            if (job.Close) { Text("}"); continue; }
            var item = job.Value;
            if (!job.Key)
            {
                if (item is PhpReference alias)
                {
                    if (references.TryGetValue(alias, out var existing)) { Text("R:" + existing.ToString(CultureInfo.InvariantCulture) + ";"); continue; }
                    item = alias.Value;
                    if (item is PhpReference) throw new ArgumentException("Nested PHP reference wrappers are not valid values.", nameof(value));
                    if (Referencable(item) && references.TryGetValue(item!, out existing))
                    {
                        references[alias] = existing; Text("R:" + existing.ToString(CultureInfo.InvariantCulture) + ";"); continue;
                    }
                    references[alias] = ++counter;
                    if (Referencable(item)) references[item!] = counter;
                }
                else if (Referencable(item) && references.TryGetValue(item!, out var existing))
                {
                    var objectReference = item is PhpObject or PhpCustomObject or PhpEnum;
                    if (objectReference) counter++;
                    Text((objectReference ? "r:" : "R:") + existing.ToString(CultureInfo.InvariantCulture) + ";"); continue;
                }
                else
                {
                    counter++;
                    if (Referencable(item)) references[item!] = counter;
                }
            }
            if (job.ObjectKey) { Bytes(item is byte[] rawKey ? rawKey : Utf8.GetBytes(Convert.ToString(item, CultureInfo.InvariantCulture)!)); continue; }
            switch (item)
            {
                case null: Text("N;"); break;
                case bool flag: Text(flag ? "b:1;" : "b:0;"); break;
                case string text: Bytes(Utf8.GetBytes(text)); break;
                case byte[] raw: Bytes(raw); break;
                case byte or sbyte or short or ushort or int or uint or long:
                    Text("i:" + Convert.ToInt64(item, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture) + ";"); break;
                case ulong unsigned when unsigned <= long.MaxValue:
                    Text("i:" + unsigned.ToString(CultureInfo.InvariantCulture) + ";"); break;
                case float or double or decimal or ulong:
                    var number = Convert.ToDouble(item, CultureInfo.InvariantCulture);
                    var rendered = double.IsNaN(number) ? "NAN" : double.IsPositiveInfinity(number) ? "INF" : double.IsNegativeInfinity(number) ? "-INF" : number.ToString("R", CultureInfo.InvariantCulture);
                    var exponentAt = rendered.IndexOf('E');
                    if (exponentAt >= 0)
                    {
                        var mantissa = rendered[..exponentAt];
                        rendered = (mantissa.Contains('.') ? mantissa : mantissa + ".0") + "E" + int.Parse(rendered.AsSpan(exponentAt + 1), CultureInfo.InvariantCulture).ToString("+0;-0;0", CultureInfo.InvariantCulture);
                    }
                    Text("d:" + rendered + ";"); break;
                case PhpObject obj:
                    Text("O:"); ClassName(obj.ClassNameBytes()); WriteEntries(obj.Properties.ToArray(), objectProperties: true); break;
                case PhpCustomObject custom:
                    Text("C:"); ClassName(custom.ClassNameBytes()); var data = custom.ToBytes(); Text(data.Length.ToString(CultureInfo.InvariantCulture) + ":{"); output.Write(data); Text("}"); break;
                case PhpEnum enumeration:
                    var enumName = Utf8.GetBytes(enumeration.ClassName + ":" + enumeration.CaseName);
                    Text("E:" + enumName.Length.ToString(CultureInfo.InvariantCulture) + ":\""); output.Write(enumName); Text("\";"); break;
                case PhpValueArray array: Text("a:"); WriteEntries(array.ToArray(), objectProperties: false); break;
                case IEnumerable entries:
                    Text("a:");
                    WriteEntries(Arr.IterableEntries(entries).Select(entry => new KeyValuePair<object, object?>(NormalizeKey(entry.Key), entry.Value)).ToArray(), objectProperties: false); break;
                default: throw new ArgumentException("PHP serialization requires scalar, array or PHP object envelope values.", nameof(value));
            }
        }
        return output.ToArray();
        void WriteEntries(KeyValuePair<object, object?>[] entries, bool objectProperties)
        {
            Text(entries.Length.ToString(CultureInfo.InvariantCulture) + ":{"); jobs.Push(new(null, Close: true));
            for (var index = entries.Length - 1; index >= 0; index--)
            {
                jobs.Push(new(entries[index].Value)); jobs.Push(new(entries[index].Key, Key: true, ObjectKey: objectProperties));
            }
        }
    }
    private static object NormalizeKey(string key) => long.TryParse(key, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) && value.ToString(CultureInfo.InvariantCulture) == key ? value : key;
    internal static object? Deserialize(ReadOnlySpan<byte> data)
    {
        try { return new Reader(data.ToArray()).Read(); }
        catch (Exception error) when (error is FormatException or OverflowException or ArgumentException) { return false; }
    }
    private sealed class Slot(object? value)
    {
        internal object? Value = value;
        private readonly List<Action<object?>> bindings = [];
        internal void Bind(Action<object?> assign) { bindings.Add(assign); assign(Value); }
        internal void Set(object? value) { Value = value; foreach (var assign in bindings) assign(value); }
    }
    private sealed class Frame(PhpArray target, int remaining, int depth)
    {
        internal readonly PhpArray Target = target;
        internal int Remaining = remaining;
        internal readonly int Depth = depth;
        internal object? Key;
    }
    private readonly record struct Token(object? Value, Slot? Slot, Frame? Frame = null);
    private sealed class Reader(byte[] data)
    {
        private int position;
        private readonly List<Slot> references = [];
        private void Expect(byte value) { if (position >= data.Length || data[position++] != value) throw new FormatException(); }
        private ReadOnlySpan<byte> Until(byte delimiter)
        {
            var index = data.AsSpan(position).IndexOf(delimiter);
            if (index < 0) throw new FormatException();
            var value = data.AsSpan(position, index); position += index + 1; return value;
        }
        private static int Hex(byte value) => value switch { >= (byte)'0' and <= (byte)'9' => value - '0', >= (byte)'a' and <= (byte)'f' => value - 'a' + 10, >= (byte)'A' and <= (byte)'F' => value - 'A' + 10, _ => throw new FormatException() };
        private byte[] SizedString(bool escaped = false)
        {
            var length = int.Parse(Until((byte)':'), CultureInfo.InvariantCulture); Expect((byte)'"');
            if (length < 0 || length > data.Length - position) throw new FormatException();
            byte[] bytes;
            if (escaped)
            {
                bytes = new byte[length];
                for (var index = 0; index < length; index++)
                {
                    if (position >= data.Length) throw new FormatException();
                    var value = data[position++];
                    if (value == '\\')
                    {
                        if (position + 1 >= data.Length) throw new FormatException();
                        value = (byte)(Hex(data[position]) * 16 + Hex(data[position + 1])); position += 2;
                    }
                    bytes[index] = value;
                }
            }
            else { bytes = data.AsSpan(position, length).ToArray(); position += length; }
            Expect((byte)'"'); return bytes;
        }
        private int Count()
        {
            var count = int.Parse(Until((byte)':'), CultureInfo.InvariantCulture);
            if (count < 0 || count > data.Length - position) throw new FormatException();
            Expect((byte)'{'); return count;
        }
        internal object? Read()
        {
            var root = Parse(0, key: false); object? result = root.Value; root.Slot?.Bind(value => result = value);
            var frames = new Stack<Frame>(); if (root.Frame is { } first) frames.Push(first);
            while (frames.TryPeek(out var frame))
            {
                if (frame.Remaining == 0) { Expect((byte)'}'); frames.Pop(); continue; }
                if (frame.Key is null)
                {
                    var key = Parse(frame.Depth + 1, key: true);
                    if (key.Value is not (long or string or byte[]) || key.Frame is not null) throw new FormatException();
                    frame.Key = key.Value;
                }
                else
                {
                    var token = Parse(frame.Depth + 1, key: false); var key = frame.Key; var target = frame.Target; frame.Key = null; frame.Remaining--;
                    if (token.Slot is { } slot) slot.Bind(value => target[key] = value);
                    else target[key] = token.Value;
                    if (token.Frame is { } child) frames.Push(child);
                }
            }
            return result;
        }
        private Token Parse(int depth, bool key)
        {
            if (depth > 4096 || position >= data.Length) throw new FormatException();
            var type = data[position++];
            if (type is (byte)'R' or (byte)'r')
            {
                if (key) throw new FormatException();
                Expect((byte)':'); var id = int.Parse(Until((byte)';'), CultureInfo.InvariantCulture);
                if (id < 1 || id > references.Count) throw new FormatException();
                var target = references[id - 1];
                if (type == 'R')
                {
                    if (target.Value is not PhpReference) target.Set(new PhpReference(target.Value));
                    return new(target.Value, null);
                }
                var value = target.Value is PhpReference alias ? alias.Value : target.Value;
                if (value is not (PhpObject or PhpCustomObject or PhpEnum)) throw new FormatException();
                var repeated = new Slot(value); references.Add(repeated); return new(value, repeated);
            }
            var slot = key ? null : new Slot(null); if (slot is not null) references.Add(slot);
            object? parsed; Frame? frame = null;
            if (type == 'N') { Expect((byte)';'); parsed = null; }
            else
            {
                Expect((byte)':');
                switch (type)
                {
                    case (byte)'b':
                        var flag = Until((byte)';');
                        parsed = flag.SequenceEqual("1"u8) ? true : flag.SequenceEqual("0"u8) ? false : throw new FormatException(); break;
                    case (byte)'i':
                        var integer = Until((byte)';');
                        var start = integer.Length > 0 && integer[0] is (byte)'+' or (byte)'-' ? 1 : 0;
                        if (start == integer.Length) throw new FormatException();
                        for (var index = start; index < integer.Length; index++) if (integer[index] is < (byte)'0' or > (byte)'9') throw new FormatException();
                        parsed = long.TryParse(integer, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var exact) ? exact : integer[0] == '-' ? long.MinValue : long.MaxValue; break;
                    case (byte)'d':
                        var number = Encoding.ASCII.GetString(Until((byte)';'));
                        if (number is not ("NAN" or "INF" or "-INF") && number.Any(character => character is not (>= '0' and <= '9' or '+' or '-' or '.' or 'e' or 'E'))) throw new FormatException();
                        parsed = number switch { "NAN" => BitConverter.Int64BitsToDouble(0x7ff8000000000000), "INF" => double.PositiveInfinity, "-INF" => double.NegativeInfinity, _ => double.Parse(number, NumberStyles.Float, CultureInfo.InvariantCulture) }; break;
                    case (byte)'s': case (byte)'S': parsed = TextOrBytes(SizedString(type == 'S')); Expect((byte)';'); break;
                    case (byte)'a':
                        var count = Count(); var array = new PhpArray(); parsed = array; frame = new(array, count, depth); break;
                    case (byte)'O':
                        var obj = new PhpObject(SizedString().AsSpan()); Expect((byte)':');
                        var properties = Count(); parsed = obj; frame = new(obj.Properties, properties, depth); break;
                    case (byte)'C':
                        var name = SizedString(); Expect((byte)':'); var size = Count();
                        if (size > data.Length - position) throw new FormatException();
                        parsed = new PhpCustomObject(name.AsSpan(), data.AsSpan(position, size)); position += size; Expect((byte)'}'); break;
                    case (byte)'E':
                        var enumName = Utf8.GetString(SizedString()); Expect((byte)';'); var separator = enumName.LastIndexOf(':');
                        if (separator < 1 || separator == enumName.Length - 1) throw new FormatException();
                        parsed = new PhpEnum(enumName[..separator], enumName[(separator + 1)..]); break;
                    default: throw new FormatException();
                }
            }
            slot?.Set(parsed); return new(parsed, slot, frame);
        }
    }
}
