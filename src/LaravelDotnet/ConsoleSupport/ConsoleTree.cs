using System.Collections;
using System.Text;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>Renders a tree over caller-owned output with the pinned helper's iterator lifetime.</summary>
public sealed class ConsoleTree : IDisposable
{
    private readonly OutputStyle output;
    private readonly Cursor roots;
    private bool disposed;
    private ConsoleTree(TextWriter output, ConsoleTreeNode root, ConsoleTreeStyle style)
    {
        this.output = output as OutputStyle ?? new OutputStyle(output); Root = root; Style = style; roots = new(root);
    }
    public ConsoleTreeNode Root { get; }
    public ConsoleTreeStyle Style { get; }
    public static ConsoleTree CreateTree(TextWriter output, object? root = null, IEnumerable? values = null, ConsoleTreeStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        var node = root switch { null => new ConsoleTreeNode(), string text => new ConsoleTreeNode(text), ConsoleTreeNode existing => existing, _ => throw new ArgumentException("The root must be text or a tree node.", nameof(root)) };
        return new(output, ConsoleTreeNode.FromValues(values ?? Array.Empty<object>(), node), style ?? ConsoleTreeStyle.Default());
    }

    public void Render()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        output.WriteLine(Root.Value);
        if (roots.Advanced) throw new InvalidOperationException("Cannot rewind a generator that was already run");
        var visited = new HashSet<ConsoleTreeNode>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<Cursor>(); var ancestors = new List<bool>(); stack.Push(roots);
        try
        {
            while (stack.TryPeek(out var frame))
            {
                if (!frame.Valid) { stack.Pop(); if (!ReferenceEquals(frame, roots)) { frame.Dispose(); ancestors.RemoveAt(ancestors.Count - 1); } continue; }
                var node = frame.Current; Cursor? children = null;
                try
                {
                    bool hasChildren;
                    using (var probe = node.GetChildren().GetEnumerator()) hasChildren = probe.MoveNext();
                    if (hasChildren) children = new(node);
                    frame.Advance();
                    if (!visited.Add(node)) throw new InvalidOperationException($"Cycle detected at node: \"{node.Value}\".");
                    var prefix = new StringBuilder(Style.PrefixLeft);
                    foreach (var next in ancestors) prefix.Append(next ? Style.PrefixMidHasNext : Style.PrefixMidLast);
                    prefix.Append(frame.Valid ? Style.PrefixEndHasNext : Style.PrefixEndLast).Append(Style.PrefixRight);
                    output.WriteLine(prefix.Append(node.Value).ToString());
                    if (children is not null) { ancestors.Add(frame.Valid); stack.Push(children); children = null; }
                }
                finally { children?.Dispose(); }
            }
        }
        finally { while (stack.TryPop(out var frame)) if (!ReferenceEquals(frame, roots)) frame.Dispose(); }
    }
    public void Dispose() { if (disposed) return; disposed = true; roots.Dispose(); }

    private sealed class Cursor : IDisposable
    {
        private readonly IEnumerator<ConsoleTreeNode> values;
        internal Cursor(ConsoleTreeNode node)
        {
            values = node.GetChildren().GetEnumerator();
            try { Valid = values.MoveNext(); } catch { values.Dispose(); throw; }
        }
        internal bool Advanced { get; private set; }
        internal bool Valid { get; private set; }
        internal ConsoleTreeNode Current => values.Current;
        internal void Advance() { Advanced = true; Valid = values.MoveNext(); }
        public void Dispose() => values.Dispose();
    }
}
