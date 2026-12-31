using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LaravelDotnet.Queue;

public interface IQueueCommandSnapshot
{
    Type CommandType { get; }
    string Body { get; }
    object Restore();
}
public interface IQueueCommandSerializer { IQueueCommandSnapshot Capture(object command); }

/// <summary>Captures managed command fields without calling constructors, preserving reference identity.</summary>
public sealed class QueueCommandSerializer : IQueueCommandSerializer
{
    public IQueueCommandSnapshot Capture(object command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var template = Copy(command);
        return new Snapshot(template, Describe(template));
    }
    private sealed class Snapshot(object template, string body) : IQueueCommandSnapshot
    {
        public Type CommandType => template.GetType();
        public string Body => body;
        public object Restore() => Copy(template);
    }
    private static bool Atomic(object value) => value.GetType().IsPrimitive || value.GetType().IsEnum || value is string or decimal or DateTime or DateTimeOffset or TimeSpan or DateOnly or TimeOnly or Guid or Type or MemberInfo or System.Uri or System.Numerics.BigInteger;
    private static IEnumerable<FieldInfo> Fields(Type type)
    {
        for (var current = type; current is not null; current = current.BaseType)
            foreach (var field in current.GetFields(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).OrderBy(field => field.MetadataToken))
                if (!field.IsDefined(typeof(NonSerializedAttribute), false) && !typeof(QueueJob).IsAssignableFrom(field.FieldType)) yield return field;
    }
    private static object Copy(object value)
    {
        var copies = new Dictionary<object, object>(ReferenceEqualityComparer.Instance);
        return Clone(value)!;
        object? Clone(object? source)
        {
            if (source is null) return null;
            if (source is IntPtr or UIntPtr or Task or Stream or WaitHandle or Thread or CancellationTokenSource or SafeHandle or IServiceProvider)
                throw new NotSupportedException($"Runtime resource {source.GetType().FullName} cannot be captured as a queue command.");
            if (Atomic(source)) return source;
            if (copies.TryGetValue(source, out var prior)) return prior;
            if (source is Delegate callback)
            {
                var entries = callback.GetInvocationList().Select(entry => (Method: entry.Method, Target: Clone(entry.Target))).ToArray();
                if (copies.TryGetValue(source, out prior)) return prior;
                var result = Delegate.Combine(entries.Select(entry => entry.Target is null ? entry.Method.CreateDelegate(callback.GetType()) : entry.Method.CreateDelegate(callback.GetType(), entry.Target)).ToArray())!;
                copies[source] = result; return result;
            }
            if (source is Array array)
            {
                var lengths = Enumerable.Range(0, array.Rank).Select(array.GetLength).ToArray();
                var lower = Enumerable.Range(0, array.Rank).Select(array.GetLowerBound).ToArray();
                var result = array.GetType().IsSZArray ? Array.CreateInstance(array.GetType().GetElementType()!, array.Length) : Array.CreateInstance(array.GetType().GetElementType()!, lengths, lower); copies[source] = result;
                var indices = lower.ToArray(); Visit(0); return result;
                void Visit(int dimension)
                {
                    for (var index = array.GetLowerBound(dimension); index <= array.GetUpperBound(dimension); index++)
                    { indices[dimension] = index; if (dimension + 1 == array.Rank) result.SetValue(Clone(array.GetValue(indices)), indices); else Visit(dimension + 1); }
                }
            }
            var clone = RuntimeHelpers.GetUninitializedObject(source.GetType()); copies[source] = clone;
            foreach (var field in Fields(source.GetType())) field.SetValue(clone, Clone(field.GetValue(source)));
            return clone;
        }
    }
    private static string Describe(object command)
    {
        var ids = new Dictionary<object, int>(ReferenceEqualityComparer.Instance);
        var nodes = new List<object?>();
        var root = DescribeValue(command);
        return JsonSerializer.Serialize(new { format = "laraveldotnet-managed-command-v1", root, nodes }, new JsonSerializerOptions { NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals });
        object? DescribeValue(object? value)
        {
            if (value is null) return null;
            if (value is string text) return new { type = typeof(string).AssemblyQualifiedName, utf16 = Convert.ToBase64String(MemoryMarshal.AsBytes(text.AsSpan())) };
            if (value is char character) return new { type = typeof(char).AssemblyQualifiedName, codeUnit = (int)character };
            if (value is System.Numerics.BigInteger integer) return new { type = typeof(System.Numerics.BigInteger).AssemblyQualifiedName, value = integer.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            if (value is Type type) return new { type = typeof(Type).FullName, value = type.AssemblyQualifiedName };
            if (value is MemberInfo member) return new { type = member.GetType().FullName, value = member.ToString() };
            if (Atomic(value)) return new { type = value.GetType().AssemblyQualifiedName, value };
            if (ids.TryGetValue(value, out var previous)) return new { reference = previous };
            var id = nodes.Count; ids[value] = id; nodes.Add(null);
            object data = value switch
            {
                Delegate callback => callback.GetInvocationList().Select(entry => new { method = entry.Method.ToString(), owner = entry.Method.DeclaringType?.AssemblyQualifiedName, target = DescribeValue(entry.Target) }).ToArray(),
                Array array => new { lengths = Enumerable.Range(0, array.Rank).Select(array.GetLength).ToArray(), lowerBounds = Enumerable.Range(0, array.Rank).Select(array.GetLowerBound).ToArray(), items = array.Cast<object?>().Select(DescribeValue).ToArray() },
                _ => Fields(value.GetType()).Select(field => new { owner = field.DeclaringType?.AssemblyQualifiedName, field.Name, value = DescribeValue(field.GetValue(value)) }).ToArray()
            };
            nodes[id] = new { id, type = value.GetType().AssemblyQualifiedName, data };
            return new { reference = id };
        }
    }
}
