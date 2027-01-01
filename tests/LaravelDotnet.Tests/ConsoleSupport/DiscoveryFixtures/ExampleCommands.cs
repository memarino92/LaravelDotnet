using LaravelDotnet.ConsoleSupport;
using LaravelDotnet.ConsoleSupport.Attributes;

namespace LaravelDotnet.Tests.ConsoleSupport.DiscoveryFixtures;

[Signature("example")]
public sealed class ExampleCommand : Command
{ protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) => ValueTask.FromResult(0); }
[Signature("example-test")]
public sealed class ExampleCommandTest : Command
{ protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) => ValueTask.FromResult(0); }
public sealed class ExampleCommandUnitTest { public bool TestCommand() => true; }
