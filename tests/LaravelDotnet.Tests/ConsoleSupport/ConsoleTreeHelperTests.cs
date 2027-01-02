using System.Collections;
using System.Text.Json;
using System.Text.Json.Nodes;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleTreeHelperTests
{
    [Fact]
    public void ChildFactoriesAreReenumeratedForCountAndEnumeration()
    {
        var calls = 0;
        IEnumerable<ConsoleTreeNode> Generate() { calls++; yield return new("Generated"); }
        var root = new ConsoleTreeNode("Root", new object[] { "First", (Func<IEnumerable<ConsoleTreeNode>>)Generate });
        Assert.Equal(0, calls); Assert.Equal(2, root.Count); Assert.Equal(1, calls);
        Assert.Equal(new[] { "First", "Generated" }, root.Select(node => node.Value)); Assert.Equal(2, calls);
        Assert.Equal("Root", root.ToString());
    }

    [Fact]
    public void FromValuesPreservesExistingNodesAndAppendsToTheSuppliedRoot()
    {
        var root = new ConsoleTreeNode("Root").AddChild("Existing"); var leaf = new ConsoleTreeNode("Leaf");
        Assert.Same(root, ConsoleTreeNode.FromValues(new Dictionary<string, object?> { ["branch"] = new object[] { leaf } }, root));
        var branch = root.Last(); Assert.Equal("branch", branch.Value); Assert.Same(leaf, Assert.Single(branch)); Assert.Equal(2, root.Count);
    }

    [Fact]
    public void DeepInputAndTraversalUseExplicitStacks()
    {
        object nested = "Leaf";
        for (var index = 0; index < 2000; index++) nested = new object[] { nested };
        var root = ConsoleTreeNode.FromValues((IEnumerable)nested);
        using var tree = ConsoleTree.CreateTree(TextWriter.Null, root); tree.Render();
        var depth = 0; var current = root;
        while (current.Count > 0) { depth++; current = current.First(); }
        Assert.Equal(2000, depth); Assert.Equal("Leaf", current.Value);
    }

    [Fact]
    public void CircularInputCollectionsAreRejectedBeforeUnboundedExpansion()
    {
        var values = new object[1]; values[0] = values;
        Assert.Throws<InvalidOperationException>(() => ConsoleTreeNode.FromValues(values));
    }

    [Fact]
    public void DisposingAPartiallyConsumedTreeClosesTheFactoryAndKeepsOutputOpen()
    {
        var closed = false;
        IEnumerable<ConsoleTreeNode> Generate() { try { yield return new("First"); yield return new("Second"); } finally { closed = true; } }
        using var buffer = new StringWriter(); var root = new ConsoleTreeNode().AddChild(Generate);
        var tree = ConsoleTree.CreateTree(buffer, root); Assert.False(closed); tree.Dispose(); Assert.True(closed);
        Assert.Throws<ObjectDisposedException>(tree.Render); buffer.Write("open"); Assert.Equal("open", buffer.ToString());
    }

    [Fact]
    public void InvalidArgumentsFailBeforeOutput()
    {
        using var buffer = new StringWriter(); using var output = new OutputStyle(buffer);
        Assert.Throws<ArgumentException>(() => output.CreateTree("text"));
        Assert.Throws<ArgumentException>(() => ConsoleTree.CreateTree(buffer, new object()));
        Assert.Throws<ArgumentNullException>(() => ConsoleTree.CreateTree(null!));
        Assert.Throws<ArgumentNullException>(() => new ConsoleTreeNode(null!)); Assert.Equal("", buffer.ToString());
    }
    public static IEnumerable<object[]> Cases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "console-helper-trees.json")));
        var index = 0; foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    private static object? Value(JsonElement value, Dictionary<string, ConsoleTreeNode> nodes) => value.ValueKind switch
    {
        JsonValueKind.Null => null, JsonValueKind.String => value.GetString(), JsonValueKind.True => true, JsonValueKind.False => false,
        JsonValueKind.Number => value.GetInt64(), JsonValueKind.Array => value.EnumerateArray().Select(item => Value(item, nodes)).ToArray(),
        JsonValueKind.Object when value.TryGetProperty("ref", out var id) => nodes[id.GetString()!],
        JsonValueKind.Object => value.GetProperty("map").EnumerateArray().ToDictionary(entry => entry[0].GetString()!, entry => Value(entry[1], nodes)),
        _ => throw new InvalidOperationException()
    };
    private static ConsoleTreeStyle Style(string name) => name switch
    {
        "box" => ConsoleTreeStyle.Box(), "boxDouble" => ConsoleTreeStyle.BoxDouble(), "compact" => ConsoleTreeStyle.Compact(), "light" => ConsoleTreeStyle.Light(),
        "minimal" => ConsoleTreeStyle.Minimal(), "rounded" => ConsoleTreeStyle.Rounded(), "custom" => new("END+ ", "END- ", "LEFT ", "MID+ ", "MID- ", "RIGHT "), _ => ConsoleTreeStyle.Default()
    };

    [Theory, MemberData(nameof(Cases))]
    public void ModelAndRenderingMatchPinnedTrees(int index, string reference)
    {
        _ = index; using var document = JsonDocument.Parse(reference); var row = document.RootElement; var description = row.GetProperty("description");
        var calls = new List<string>(); var nodes = new Dictionary<string, ConsoleTreeNode>();
        if (description.TryGetProperty("graph", out var graph))
        {
            foreach (var item in graph.EnumerateArray()) nodes[item.GetProperty("id").GetString()!] = new(item.GetProperty("value").GetString()!);
            foreach (var item in graph.EnumerateArray()) if (item.TryGetProperty("children", out var children)) foreach (var child in children.EnumerateArray())
            {
                var parent = nodes[item.GetProperty("id").GetString()!];
                if (child.ValueKind == JsonValueKind.String) parent.AddChild(child.GetString()!);
                else if (child.TryGetProperty("ref", out var id)) parent.AddChild(nodes[id.GetString()!]);
                else
                {
                    var captured = child; IEnumerable<ConsoleTreeNode> Generate()
                    {
                        var name = captured.GetProperty("name").GetString()!; calls.Add(name + ":start");
                        try
                        {
                            foreach (var entry in captured.GetProperty("factory").EnumerateArray())
                            {
                                var existing = entry.TryGetProperty("ref", out var key); var label = existing ? key.GetString()! : entry.GetProperty("value").GetString()!;
                                calls.Add(name + ":yield:" + label); yield return existing ? nodes[label] : new ConsoleTreeNode(label);
                            }
                            calls.Add(name + ":end");
                        }
                        finally { calls.Add(name + ":close"); }
                    }
                    parent.AddChild(Generate);
                }
            }
        }
        using var buffer = new StringWriter { NewLine = row.GetProperty("newline").GetString()! }; using var errors = new StringWriter();
        var verbosity = (ConsoleVerbosity)row.GetProperty("verbosity").GetInt32(); var decorated = row.GetProperty("decorated").GetBoolean();
        using var channel = new ConsoleOutput(buffer, errors, verbosity, decorated, new ConsoleFormatter(colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false), () => 80);
        using var raw = new OutputStyle(row.GetProperty("channel").GetBoolean() ? channel : buffer) { Formatter = new ConsoleFormatter(decorated, colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false), Verbosity = verbosity };
        using var output = new OutputStyle(row.GetProperty("channel").GetBoolean() ? channel : buffer)
        { Formatter = new ConsoleFormatter(decorated, colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false), Verbosity = verbosity };
        if (description.TryGetProperty("prefix", out var prefix)) output.Write(prefix.GetString());
        var root = description.TryGetProperty("root", out var rootSpec) ? Value(rootSpec, nodes) : null;
        var values = description.TryGetProperty("values", out var valueSpec) ? (IEnumerable)Value(valueSpec, nodes)! : Array.Empty<object>();
        var helper = row.GetProperty("operation").GetString() == "helper";
        using var tree = helper ? ConsoleTree.CreateTree(row.GetProperty("channel").GetBoolean() ? channel : raw, root, values, Style(row.GetProperty("styleName").GetString()!)) : output.CreateTree(values, root as string ?? "");
        foreach (var frame in row.GetProperty("frames").EnumerateArray())
        {
            string? error = null; object? result = null;
            try
            {
                switch (frame.GetProperty("action").GetString())
                {
                    case "render": tree.Render(); break;
                    case "count": result = tree.Root.Count; break;
                    case "children": result = tree.Root.GetChildren().Select(node => node.Value).ToArray(); break;
                    case "append": tree.Root.AddChild("Appended"); break;
                    case "after": output.Text("after"); break;
                    case "dispose": tree.Dispose(); break;
                }
            }
            catch (Exception failure) { error = failure.Message; }
            Assert.Equal(frame.GetProperty("error").GetString(), error);
            Assert.Equal(frame.GetProperty("output").GetString(), buffer.ToString()); buffer.GetStringBuilder().Clear();
            Assert.Equal(frame.GetProperty("calls").EnumerateArray().Select(value => value.GetString()), calls);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse(frame.GetProperty("value").GetRawText()), JsonSerializer.SerializeToNode(result)));
            if (!helper) { Assert.Equal(frame.GetProperty("count").GetInt32(), output.NewLinesWritten); Assert.Equal(frame.GetProperty("written").GetBoolean(), output.NewLineWritten); }
        }
    }
}
