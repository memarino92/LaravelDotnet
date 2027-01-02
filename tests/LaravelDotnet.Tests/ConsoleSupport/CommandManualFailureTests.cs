using System.Runtime.CompilerServices;
using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class CommandManualFailureTests
{
    private sealed class SpecificFailure(string message):ManuallyFailedException(message);
    private class FailureCommand : Command
    {
        private readonly string kind,message;
        public Exception? Original {get;}
        public List<string> Trace {get;}=[];
        public FailureCommand(string kind,string message) {this.kind=kind;this.message=message;Original=kind switch {"runtime"=>new InvalidOperationException(message),"manual"=>new ManuallyFailedException(message),"subclass"=>new SpecificFailure(message),_=>null};}
        protected override string Signature=>"app:fail";
        protected override ValueTask InitializeAsync(CancellationToken cancellationToken) {if(kind=="initialize") {Trace.Add("initialize"); Fail(message);} return ValueTask.CompletedTask;}
        protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken)
        {
            Trace.Add("handle"); if(kind=="async") await Task.Yield(); Trace.Add("trigger");
            switch(kind) {case "default":Fail();break;case "null":Fail(null);break;case "runtime":case "manual":case "subclass":Fail(Original);break;default:Fail(message);break;}
            return 0;
        }
    }
    private sealed class IsolatedFailure(string kind,string message):FailureCommand(kind,message),IIsolatable;
    private sealed class Mutex:ICommandMutex
    {
        public List<string> Calls {get;}=[];
        public bool Create(Command command) {Calls.Add("create");return true;}
        public bool Exists(Command command)=>false;
        public bool? Forget(Command command) {Calls.Add("forget");return true;}
    }
    private sealed class Host : IHostEnvironment
    {
        public string ApplicationName {get;set;}="test"; public string EnvironmentName {get;set;}="Testing"; public string ContentRootPath {get;set;}="/app";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider {get;set;}=new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
    private static IEnumerable<object[]> Read(string property)
    {
        using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures","console-manual-failure.json")));
        foreach(var row in document.RootElement.GetProperty(property).EnumerateArray()) yield return [row.GetRawText()];
    }
    public static IEnumerable<object[]> Cases()=>Read("cases");
    public static IEnumerable<object[]> Coercions()=>Read("coercions");
    [Theory,MemberData(nameof(Cases))]
    public async Task FailureExecutionAndCleanupMatchPinnedLaravel(string reference)
    {
        using var document=JsonDocument.Parse(reference); var row=document.RootElement; var mutex=new Mutex();
        using var services=new ServiceCollection().AddSingleton<IHostEnvironment>(new Host()).AddSingleton<ICommandMutex>(mutex).AddLaravelConsole().BuildServiceProvider();
        var kind=row.GetProperty("kind").GetString()!; var message=row.GetProperty("message").GetString()!; var isolated=row.GetProperty("isolated").GetBoolean();
        FailureCommand command=isolated?new IsolatedFailure(kind,message):new FailureCommand(kind,message);
        using var buffer=new StringWriter {NewLine=row.GetProperty("newline").GetString()!};
        using var output=new OutputStyle(buffer) {Verbosity=(ConsoleVerbosity)row.GetProperty("verbosity").GetInt32(),Formatter=new ConsoleFormatter(row.GetProperty("decorated").GetBoolean(),colorMode:ConsoleColorMode.Ansi4,supportsHyperlinks:false)};
        int? exit=null; string? error=null,errorKind=null; bool? same=null;
        try {exit=await services.GetRequiredService<CommandRunner>().RunAsync(command,isolated?["--isolated"]:[],output);} catch(Exception failure) {error=failure.Message;errorKind=failure is ManuallyFailedException?"manual":"runtime";same=ReferenceEquals(failure,command.Original);}
        Assert.Equal(row.GetProperty("exit").ValueKind==JsonValueKind.Null?null:(int?)row.GetProperty("exit").GetInt32(),exit);
        Assert.Equal(row.GetProperty("error").GetString(),error); Assert.Equal(row.GetProperty("errorKind").GetString(),errorKind);
        Assert.Equal(row.GetProperty("same").ValueKind==JsonValueKind.Null?null:(bool?)row.GetProperty("same").GetBoolean(),same);
        Assert.Equal(row.GetProperty("output").GetString(),buffer.ToString()); Assert.Equal(row.GetProperty("trace").EnumerateArray().Select(item=>item.GetString()),command.Trace); Assert.Equal(row.GetProperty("mutex").EnumerateArray().Select(item=>item.GetString()),mutex.Calls);
    }
    [Theory,MemberData(nameof(Coercions))]
    public void WeakTextConversionsMatchTheReference(string reference)
    {
        using var document=JsonDocument.Parse(reference);var row=document.RootElement;var value=row.GetProperty("value");
        object? scalar=value.ValueKind switch {JsonValueKind.True=>true,JsonValueKind.False=>false,JsonValueKind.Number=>value.TryGetInt64(out var integer)?(object)integer:value.GetDouble(),_=>value.GetString()};
        Assert.Equal(row.GetProperty("error").GetString(),Assert.Throws<ManuallyFailedException>(()=>new Command().Fail(scalar)).Message);
    }
    [Fact]
    public void OriginalDirectFailureCasesPreserveExceptionIdentityAndMessages()
    {
        var command=new Command(); Assert.Equal("Whoops!",Assert.Throws<ManuallyFailedException>(()=>command.Fail("Whoops!")).Message);
        Assert.Equal("Command failed manually.",Assert.Throws<ManuallyFailedException>(()=>command.Fail()).Message);
        var original=new InvalidOperationException("Something went wrong."); Assert.Same(original,Assert.Throws<InvalidOperationException>(()=>command.Fail(original)));
        Assert.Equal("",new ManuallyFailedException().Message); Assert.Throws<ArgumentException>(()=>command.Fail(new object()));
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowAtOrigin()=>throw new InvalidOperationException("origin");
    [Fact]
    public void RethrowingAnExistingFailureKeepsItsOriginalStack()
    {
        Exception original;
        try {ThrowAtOrigin();throw new InvalidOperationException();} catch(InvalidOperationException error) {original=error;}
        var observed=Assert.Throws<InvalidOperationException>(()=>new Command().Fail(original)); Assert.Same(original,observed); Assert.Contains(nameof(ThrowAtOrigin),observed.StackTrace);
    }
    [Fact]
    public async Task OriginalArtisanFailureCaseReturnsFailureThroughTheApplication()
    {
        using var services=new ServiceCollection().AddLaravelConsole().BuildServiceProvider(); using var application=new ConsoleApplication(services) {ShellVerbosity=0}; application.Add(new FailureCommand("message","Whoops!"));
        Assert.Equal(1,await application.CallAsync("app:fail")); Assert.Contains("ERROR  Whoops!",application.Output()); Assert.Equal("",application.Output());
    }
    private sealed class BrokenOutput : StringWriter
    {
        public override void Write(string? value)=>throw new IOException("output failed");
    }
    [Fact]
    public async Task RenderingFailureStillReleasesTheIsolationMutex()
    {
        var mutex=new Mutex(); using var services=new ServiceCollection().AddSingleton<ICommandMutex>(mutex).AddLaravelConsole().BuildServiceProvider(); using var output=new BrokenOutput();
        var observed=await Assert.ThrowsAsync<IOException>(()=>services.GetRequiredService<CommandRunner>().RunAsync(new IsolatedFailure("message","Whoops!"),["--isolated"],output).AsTask());
        Assert.Equal("output failed",observed.Message); Assert.Equal(new[]{"create","forget"},mutex.Calls);
    }
    private sealed class ParentCommand : Command
    {
        protected override string Signature=>"parent";
        public bool Continued {get;private set;}
        protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken) {var code=await CallAsync("app:fail",cancellationToken:cancellationToken);Continued=true;return code;}
    }
    [Fact]
    public async Task NestedCallReturnsTheFailureStatusToItsCaller()
    {
        using var services=new ServiceCollection().AddLaravelConsole().BuildServiceProvider(); using var application=new ConsoleApplication(services) {ShellVerbosity=0};var parent=new ParentCommand();application.Add(parent);application.Add(new FailureCommand("default","unused"));
        Assert.Equal(1,await application.CallAsync("parent"));Assert.True(parent.Continued);Assert.Contains("ERROR  Command failed manually.",application.Output());
    }
}
