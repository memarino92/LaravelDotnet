using LaravelDotnet.Queue;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class QueueCommandSerializerTests
{
    [Fact]
    public void SnapshotsPreservePrivateReadonlyFieldsCyclesAndRepeatedReferencesWithoutConstructors()
    {
        var node = new Node(); node.Next = node;
        var command = new StateCommand(node); node.Items.Add(command);
        var constructors = StateCommand.Constructions;
        var snapshot = new QueueCommandSerializer().Capture(command);
        command.ChangeSecret(99); node.Items.Add("later");
        var restored = Assert.IsType<StateCommand>(snapshot.Restore());
        Assert.Equal(constructors, StateCommand.Constructions);
        Assert.Equal(7, restored.Secret); Assert.Same(restored.First, restored.Second);
        Assert.Same(restored.First, restored.First.Next); Assert.Same(restored, Assert.Single(restored.First.Items));
        restored.ChangeSecret(45);
        Assert.Equal(7, Assert.IsType<StateCommand>(snapshot.Restore()).Secret);
        Assert.Contains("laraveldotnet-managed-command-v1", snapshot.Body);
    }
    [Fact]
    public void CapturedDelegatesCopyCapturedStateAndPreserveRecursiveClosures()
    {
        var values = new List<int> { 1 };
        Func<int> next = () => ++values[0];
        var snapshot = new QueueCommandSerializer().Capture(next);
        Assert.Equal(2, next());
        Assert.Equal(2, Assert.IsType<Func<int>>(snapshot.Restore())());
        Assert.Equal(2, values[0]);
        Assert.Equal(2, Assert.IsType<Func<int>>(snapshot.Restore())());
        Func<int>? recursive = null; recursive = () => recursive is null ? 0 : 1;
        var restored = Assert.IsType<Func<int>>(new QueueCommandSerializer().Capture(recursive).Restore());
        Assert.Equal(1, restored());
        var captured = restored.Target!.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).Single(field => field.FieldType == typeof(Func<int>) && ReferenceEquals(field.GetValue(restored.Target), restored));
        Assert.Same(restored, captured.GetValue(restored.Target));
    }
    [Fact]
    public void ArraysAndDeclaredTransientFieldsRetainTheirManagedSemantics()
    {
        var array = Array.CreateInstance(typeof(object), [2, 1], [-2, 4]); array.SetValue(array, -2, 4); array.SetValue("value", -1, 4);
        var restored = Assert.IsAssignableFrom<Array>(new QueueCommandSerializer().Capture(array).Restore());
        Assert.Equal(-2, restored.GetLowerBound(0)); Assert.Same(restored, restored.GetValue(-2, 4)); Assert.Equal("value", restored.GetValue(-1, 4));
        var transient = Assert.IsType<TransientCommand>(new QueueCommandSerializer().Capture(new TransientCommand()).Restore());
        Assert.Null(transient.Resource); Assert.Equal(42, transient.Value);
        Assert.Throws<NotSupportedException>(() => new QueueCommandSerializer().Capture(new MemoryStream()));
    }
    [Fact]
    public void GraphDescriptionsRetainBigIntegersAndUnpairedUtf16CodeUnits()
    {
        var number = System.Numerics.BigInteger.Parse("1234567890123456789012345678901234567890", System.Globalization.CultureInfo.InvariantCulture);
        var numberSnapshot = new QueueCommandSerializer().Capture(number);
        Assert.Equal(number, Assert.IsType<System.Numerics.BigInteger>(numberSnapshot.Restore()));
        Assert.Contains(number.ToString(System.Globalization.CultureInfo.InvariantCulture), numberSnapshot.Body);
        const string text = "\ud800";
        var textSnapshot = new QueueCommandSerializer().Capture(text);
        Assert.Equal(text, textSnapshot.Restore()); Assert.Contains("utf16", textSnapshot.Body);
        var character = new QueueCommandSerializer().Capture(text[0]);
        Assert.Equal(text[0], character.Restore()); Assert.Contains("55296", character.Body);
    }
    private sealed class Node { public Node? Next; public List<object> Items { get; } = []; }
    private sealed class StateCommand
    {
        public static int Constructions;
        private readonly Node first, second;
        private int secret = 7;
        public StateCommand(Node node) { Constructions++; first = second = node; }
        public Node First => first; public Node Second => second; public int Secret => secret;
        public void ChangeSecret(int value) => secret = value;
    }
    private sealed class TransientCommand
    { [NonSerialized] public object? Resource = new object(); public readonly int Value = 42; }
}
