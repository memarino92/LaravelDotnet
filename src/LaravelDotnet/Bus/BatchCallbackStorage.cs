using System.Collections;
using System.Text;
using LaravelDotnet.Encryption;
using LaravelDotnet.Support;

namespace LaravelDotnet.Bus;

internal static class BatchCallbackStorage
{
    private const string ClassName = "LaravelDotnet\\Bus\\NamedBatchCallback";
    private static readonly byte[] ClassBytes = Encoding.UTF8.GetBytes(ClassName);
    internal static object? Encode(object? value) => Transform(value, encode: true);
    internal static object? Decode(object? value) => Transform(value, encode: false);
    private static object? Transform(object? root, bool encode)
    {
        var copies = new Dictionary<object, object>(ReferenceEqualityComparer.Instance);
        var pending = new Queue<Action>();
        var result = Clone(root); while (pending.TryDequeue(out var action)) action(); return result;
        object? Clone(object? value)
        {
            if (value is null or string or byte[] || value.GetType().IsValueType) return value;
            if (copies.TryGetValue(value, out var prior)) return prior;
            if (encode && value is Delegate callback && callback.GetInvocationList().Length == 1 && callback.Target is NamedBatchCallback named && callback.Method.Name == nameof(NamedBatchCallback.Invoke))
            {
                var reference = new PhpObject(ClassName); reference.Properties["name"] = named.Name; copies[value] = reference; return reference;
            }
            if (!encode && value is PhpObject referenceObject && referenceObject.ClassNameBytes().AsSpan().SequenceEqual(ClassBytes))
            {
                if (referenceObject.Properties.Count != 1 || !referenceObject.Properties.TryGetValue("name", out var key) || key is not string { Length: > 0 } name)
                    throw new InvalidDataException("Stored named batch callback requires one nonempty string name.");
                var restored = BatchCallback.Named(name); copies[value] = restored; return restored;
            }
            if (value is PhpReference alias)
            {
                var restored = new PhpReference(null); copies[value] = restored; pending.Enqueue(() => restored.Value = Clone(alias.Value)); return restored;
            }
            if (value is PhpObject envelope)
            {
                var restored = new PhpObject(envelope.ClassNameBytes()); copies[value] = restored; copies[envelope.Properties] = restored.Properties;
                foreach (var pair in envelope.Properties) pending.Enqueue(() => restored.Properties[pair.Key] = Clone(pair.Value));
                return restored;
            }
            if (value is PhpValueArray array)
            {
                var restored = new PhpArray(array.NormalizesNumericKeys); copies[value] = restored;
                foreach (var pair in array) pending.Enqueue(() => restored[pair.Key] = Clone(pair.Value));
                return restored;
            }
            if (value is IReadOnlyDictionary<string, object?> map)
            {
                var restored = new Dictionary<string, object?>(StringComparer.Ordinal); copies[value] = restored;
                foreach (var pair in map) pending.Enqueue(() => restored[pair.Key] = Clone(pair.Value));
                return restored;
            }
            if (value is IEnumerable entries)
            {
                var restored = new PhpArray(); copies[value] = restored;
                foreach (var pair in Arr.IterableEntries(entries)) pending.Enqueue(() => restored[pair.Key] = Clone(pair.Value));
                return restored;
            }
            return value;
        }
    }
}
