using System.Collections;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>A tree value with ordinary children and re-enumerable child factories.</summary>
public sealed class ConsoleTreeNode : IReadOnlyCollection<ConsoleTreeNode>
{
    private readonly List<object> children = [];
    public ConsoleTreeNode(string value = "", IEnumerable? children = null)
    {
        Value = value ?? throw new ArgumentNullException(nameof(value));
        if (children is not null) foreach (var child in children)
            {
                switch (child)
                {
                    case ConsoleTreeNode node: AddChild(node); break;
                    case string text: AddChild(text); break;
                    case Func<IEnumerable<ConsoleTreeNode>> factory: AddChild(factory); break;
                    default: throw new ArgumentException("Children must be tree nodes, strings or child factories.", nameof(children));
                }
            }
    }
    public string Value { get; }
    public int Count => GetChildren().Count();
    public ConsoleTreeNode AddChild(ConsoleTreeNode node) { ArgumentNullException.ThrowIfNull(node); children.Add(node); return this; }
    public ConsoleTreeNode AddChild(string value) => AddChild(new ConsoleTreeNode(value));
    public ConsoleTreeNode AddChild(Func<IEnumerable<ConsoleTreeNode>> factory) { ArgumentNullException.ThrowIfNull(factory); children.Add(factory); return this; }
    public IEnumerable<ConsoleTreeNode> GetChildren()
    {
        foreach (var child in children.ToArray())
        {
            if (child is ConsoleTreeNode node) yield return node;
            else foreach (var generated in ((Func<IEnumerable<ConsoleTreeNode>>)child)()) yield return generated;
        }
    }
    public IEnumerator<ConsoleTreeNode> GetEnumerator() => GetChildren().GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public override string ToString() => Value;

    public static ConsoleTreeNode FromValues(IEnumerable nodes, ConsoleTreeNode? node = null)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        if (nodes is string) throw new ArgumentException("Tree values must be a collection.", nameof(nodes));
        node ??= new();
        var path = new HashSet<object>(ReferenceEqualityComparer.Instance) { nodes };
        var stack = new Stack<(IEnumerator<KeyValuePair<string, object?>> Values, ConsoleTreeNode Target, IEnumerable Source, ConsoleTreeNode? Parent)>();
        stack.Push((Arr.IterableEntries(nodes).GetEnumerator(), node, nodes, null));
        try
        {
            while (stack.TryPeek(out var frame))
            {
                if (!frame.Values.MoveNext())
                {
                    stack.Pop(); frame.Values.Dispose(); path.Remove(frame.Source); frame.Parent?.AddChild(frame.Target); continue;
                }
                var pair = frame.Values.Current;
                if (pair.Value is ConsoleTreeNode child) frame.Target.AddChild(child);
                else if (pair.Value is IEnumerable nested and not string)
                {
                    if (!path.Add(nested)) throw new InvalidOperationException("Cycle detected while building tree values.");
                    stack.Push((Arr.IterableEntries(nested).GetEnumerator(), new ConsoleTreeNode(pair.Key), nested, frame.Target));
                }
                else frame.Target.AddChild(ConsoleTextValue.Read(pair.Value, "Tree values must be scalar or string-convertible.", nameof(nodes)) ?? throw new ArgumentException("Tree values cannot be null.", nameof(nodes)));
            }
        }
        finally { while (stack.TryPop(out var frame)) frame.Values.Dispose(); }
        return node;
    }
}
