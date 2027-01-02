using System.Collections;

namespace LaravelDotnet.ConsoleSupport;

public partial class OutputStyle
{
    public ConsoleTree CreateTree(IEnumerable nodes, string root = "")
    {
        ArgumentNullException.ThrowIfNull(nodes); ArgumentNullException.ThrowIfNull(root);
        if (nodes is string) throw new ArgumentException("Tree values must be a collection.", nameof(nodes));
        return ConsoleTree.CreateTree(GetStyledHelperOutput(), root, nodes);
    }
    public void Tree(IEnumerable nodes, string root = "") { using var tree = CreateTree(nodes, root); tree.Render(); }
}
