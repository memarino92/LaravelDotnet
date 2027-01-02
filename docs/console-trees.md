# Console trees

`ConsoleTreeNode`, `ConsoleTreeStyle` and `ConsoleTree` port Symfony's tree model and renderer used by Laravel's output style.

```csharp
var root = new ConsoleTreeNode("Application")
    .AddChild(new ConsoleTreeNode("Services").AddChild("Cache").AddChild("Queue"))
    .AddChild("Ready");
using var tree = ConsoleTree.CreateTree(writer, root, style: ConsoleTreeStyle.Rounded());
tree.Render();
```

Nodes keep their value and child order. `AddChild` accepts an existing node, text or `Func<IEnumerable<ConsoleTreeNode>>` and returns the parent. The constructor accepts an optional mixed child sequence. `GetChildren`, ordinary enumeration and `Count` rerun child factories; children are not memoized. Enumeration snapshots the registered child list when it starts, matching the reference's array iteration.

`ConsoleTreeNode.FromValues` converts nested dictionaries and sequences to nodes. An iterable value creates a branch named after its key; scalar values become leaves. Existing nodes retain identity, and an optional destination node receives the converted children. Null scalar values and non-collection root inputs are rejected. Circular input collections are rejected before unbounded expansion. Conversion and rendering use explicit stacks, including for deeply nested input.

Available styles are `Default`, `Box`, `BoxDouble`, `Compact`, `Light`, `Minimal` and `Rounded`. A `ConsoleTreeStyle` constructor accepts the six branch/continuation/left/right prefix strings for custom rendering. Labels and prefixes retain formatter markup and embedded line breaks. An empty root still writes its newline.

Rendering follows the pinned iterator's timing: creating a helper primes its first child; rendering probes descendants, obtains their iterator and looks ahead at siblings. Factories can therefore run more than once for a single displayed branch. They should provide a fresh enumerable on each call. Reusing a helper after its nonempty iterator has advanced reports `Cannot rewind a generator that was already run`, after writing the root line, matching the native helper. Empty helpers can render again. Create a fresh helper for another full render.

Repeated node identity is rejected globally during a render, including shared nodes in an otherwise acyclic graph. Distinct nodes with the same label are allowed. Cycle errors preserve the already-written output. Suppressed output still traverses nodes and validates identity.

`ConsoleTree` is disposable so a partially consumed factory's iterator can close promptly. Disposal leaves the writer and nodes caller-owned. `OutputStyle.Tree` handles that helper lifetime automatically; callers of either `CreateTree` factory should dispose the returned helper.

```csharp
output.Tree(new Dictionary<string, object?>
{
    ["Services"] = new[] { "Cache", "Queue" },
    ["Status"] = "Ready"
}, "Application");
```

`OutputStyle.CreateTree(nodes, root)` uses the default branch style and the underlying output, selecting a section for console channels. Tree rows bypass the style's own spacing history and do not add a trailing style newline. Stream writers share live formatting and verbosity through the same adapter as [style-guide tables](console-style-tables.md). Output-style newline delegation distinguishes actual nested Laravel styles from console channels, buffers and sections.

The native harness runs all original helper, node and style tests unchanged: 18, 5 and 8 tests respectively, with 42 assertions total. Fixtures import the original style-test graph and compare all styles, ANSI/verbosity, nested values, multiline labels, identity cycles, repeated rendering, lazy callback timing/finalization, mutations and style-guide output state. CLR checks additionally verify 2,000-level traversal, circular-input rejection and resource ownership.
