using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class CommandIsolationTests
{
    private sealed class Mutex(bool allowed) : ICommandMutex
    {
        public List<string> Calls {get;}=[];
        public bool Create(Command command) {Calls.Add("create"); return allowed;}
        public bool Exists(Command command)=>!allowed;
        public bool? Forget(Command command) {Calls.Add("forget"); return true;}
    }
    private sealed class IsolatedCommand(object? initial,bool throws) : Command,IIsolatable
    {
        protected override string CommandName=>"isolated";
        protected override object? Isolated=>initial;
        protected override int IsolatedExitCode=>11;
        public int Ran {get;private set;}
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) {Ran++; if(throws) throw new InvalidOperationException("handler failed"); Line("ran"); return ValueTask.FromResult(7);}
    }
    private static object? Scalar(JsonElement value)=>value.ValueKind switch {JsonValueKind.Null=>null,JsonValueKind.Number=>value.TryGetInt64(out var integer)?(object)integer:value.GetDouble(),JsonValueKind.True=>true,JsonValueKind.False=>false,_=>value.GetString()};
    public static IEnumerable<object[]> Cases()
    {
        using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures","console-command-mutex.json")));
        foreach(var row in document.RootElement.GetProperty("executions").EnumerateArray()) yield return [row.GetRawText()];
    }
    [Theory,MemberData(nameof(Cases))]
    public async Task IsolationExecutionAndExitCodesMatchPinnedLaravel(string reference)
    {
        using var document=JsonDocument.Parse(reference); var row=document.RootElement;
        var mutex=new Mutex(row.GetProperty("allowed").GetBoolean()); using var services=new ServiceCollection().AddSingleton<ICommandMutex>(mutex).AddLaravelConsole().BuildServiceProvider();
        var command=new IsolatedCommand(Scalar(row.GetProperty("default")),row.GetProperty("throws").GetBoolean());
        using var buffer=new StringWriter {NewLine=row.GetProperty("newline").GetString()!};
        var value=Scalar(row.GetProperty("value")); var parameters=Equals(value,"absent")?new Dictionary<string,object?>():new Dictionary<string,object?> {["--isolated"]=value};
        int? exit=null; string? error=null;
        try {exit=await services.GetRequiredService<CommandRunner>().RunValuesAsync(command,parameters,buffer);} catch(Exception failure) {error=failure.Message;}
        Assert.Equal(row.GetProperty("exit").ValueKind==JsonValueKind.Null?null:(int?)row.GetProperty("exit").GetInt32(),exit);
        Assert.Equal(row.GetProperty("error").GetString(),error); Assert.Equal(row.GetProperty("ran").GetInt32(),command.Ran);
        Assert.Equal(row.GetProperty("calls").EnumerateArray().Select(item=>item.GetString()),mutex.Calls); Assert.Equal(row.GetProperty("output").GetString(),buffer.ToString());
        var option=Assert.Single(command.Definition.Options,item=>item.Name=="isolated"); var definition=row.GetProperty("definition");
        Assert.Equal(Scalar(definition.GetProperty("default")),option.DefaultValue); Assert.Equal(definition.GetProperty("description").GetString(),option.Description); Assert.Equal(definition.GetProperty("optional").GetBoolean(),option.IsValueOptional);
    }
    private sealed class Gate
    {
        public TaskCompletionSource Entered {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
    private sealed class ConcurrentCommand(Gate gate) : Command,IIsolatable
    {
        protected override string Signature=>"concurrent";
        protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken) {gate.Entered.TrySetResult(); await gate.Release.Task.WaitAsync(cancellationToken); return 7;}
    }
    [Fact]
    public async Task CacheMutexBlocksAnotherInstanceAndReleasesAfterCancellation()
    {
        using var services=new ServiceCollection().AddLaravelConsole().BuildServiceProvider(); var runner=services.GetRequiredService<CommandRunner>(); var gate=new Gate();
        using var cancellation=new CancellationTokenSource(); var first=runner.RunAsync(new ConcurrentCommand(gate),["--isolated"],cancellationToken:cancellation.Token).AsTask();
        await gate.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            using var output=new StringWriter(); Assert.Equal(5,await runner.RunAsync(new ConcurrentCommand(gate),["--isolated=5"],output));
            Assert.Contains("already running",output.ToString()); cancellation.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>first);
            gate.Release.TrySetResult(); Assert.Equal(7,await runner.RunAsync(new ConcurrentCommand(gate),["--isolated"]));
        }
        finally {gate.Release.TrySetResult(); cancellation.Cancel(); try {await first;} catch(OperationCanceledException) {}}
    }
    [Fact]
    public async Task OriginalMutexExecutionCasesRunThroughTheRealCache()
    {
        using var services=new ServiceCollection().AddLaravelConsole().BuildServiceProvider(); var runner=services.GetRequiredService<CommandRunner>(); var mutex=services.GetRequiredService<ICommandMutex>();
        var command=new IsolatedCommand(false,false);
        Assert.Equal(7,await runner.RunAsync(command,["--isolated"])); Assert.Equal(7,await runner.RunAsync(command,["--isolated"])); Assert.Equal(2,command.Ran);
        Assert.True(mutex.Create(command)); Assert.Equal(11,await runner.RunAsync(command,["--isolated"])); Assert.Equal(2,command.Ran);
        Assert.Equal(7,await runner.RunValuesAsync(command,new Dictionary<string,object?> {["--isolated"]=false})); Assert.Equal(3,command.Ran); mutex.Forget(command);
    }
}
