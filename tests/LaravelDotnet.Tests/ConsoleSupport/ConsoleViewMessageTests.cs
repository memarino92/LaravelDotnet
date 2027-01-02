using System.Text.Json;
using LaravelDotnet.ConsoleSupport;
using Xunit;
using LaravelDotnet.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class ConsoleViewMessageTests
{
    private static object? Value(JsonElement value)=>value.ValueKind switch {JsonValueKind.Null=>null,JsonValueKind.True=>true,JsonValueKind.False=>false,JsonValueKind.Number=>value.GetInt64(),JsonValueKind.Array=>value.EnumerateArray().Select(Value).ToArray(),_=>value.GetString()};
    public static IEnumerable<object[]> Cases()
    {
        using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures","console-view-messages.json")));
        var index=0; foreach(var item in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++,item.GetRawText()];
    }
    [Theory,MemberData(nameof(Cases))]
    public void FixedViewLayoutsMatchThePinnedFactory(int index,string reference)
    {
        _=index; using var document=JsonDocument.Parse(reference); var row=document.RootElement;
        using var buffer=new StringWriter {NewLine=row.GetProperty("newline").GetString()!};
        using var output=new OutputStyle(buffer) {Verbosity=(ConsoleVerbosity)row.GetProperty("verbosity").GetInt32(),Formatter=new ConsoleFormatter(row.GetProperty("decorated").GetBoolean(),colorMode:ConsoleColorMode.Ansi4,supportsHyperlinks:false)};
        var components=new ConsoleComponents(output,()=>row.GetProperty("width").GetInt32(),basePath:"/app",newLineAware:row.GetProperty("aware").GetBoolean());
        var prefix=row.GetProperty("prefix").GetString()!; if(prefix.Length>0) output.Write(prefix);
        var args=row.GetProperty("args").EnumerateArray().Select(Value).ToArray(); var verbosity=(ConsoleVerbosity)row.GetProperty("minimum").GetInt32();
        var collection=row.GetProperty("collection").GetBoolean()?new Collection(args[0]):null;
        string? error=null;
        try {switch(row.GetProperty("method").GetString()) {
            case "info":components.Info(args[0],verbosity);break;case "success":components.Success(args[0],verbosity);break;case "warn":components.Warn(args[0],verbosity);break;case "error":components.Error(args[0],verbosity);break;
            case "line":components.Line((string)args[0]!,args[1],verbosity);break;
            case "alert":components.Alert(args[0],verbosity);break;case "bulletList":components.BulletList((System.Collections.IEnumerable?)collection??(object?[])args[0]!,verbosity);break;case "twoColumnDetail":components.TwoColumnDetail(args[0],args[1],verbosity);break;
        }} catch(Exception failure) {error=failure.Message;}
        Assert.Equal(row.GetProperty("error").GetString(),error); Assert.Equal(row.GetProperty("output").GetString(),buffer.ToString());
        if(row.GetProperty("count").ValueKind!=JsonValueKind.Null) Assert.Equal(row.GetProperty("count").GetInt32(),output.NewLinesWritten);
        if(collection is not null) Assert.Equal((object?[])Value(row.GetProperty("collectionValues"))!,collection.All().Values);
    }
    [Fact]
    public void CommandComponentsCacheTracksStreamChangesAndLeavesWritersOpen()
    {
        using var first=new StringWriter(); using var second=new StringWriter(); var command=new Command(); command.SetOutput(first);
        var components=command.OutputComponents(); Assert.Same(components,command.OutputComponents()); components.Info("first");
        command.SetOutput(second); Assert.NotSame(components,command.OutputComponents()); command.OutputComponents().Success("second");
        Assert.Contains("INFO",first.ToString()); Assert.DoesNotContain("second",first.ToString()); Assert.Contains("SUCCESS",second.ToString()); first.Write("open"); second.Write("open");
    }
    private sealed class Environment : IHostEnvironment
    {
        public string ApplicationName {get;set;}="test"; public string EnvironmentName {get;set;}="Testing";
        public string ContentRootPath {get;set;}="/app";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider {get;set;}=new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
    private sealed class MessageCommand : Command
    {
        protected override string Signature=>"message";
        protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) {OutputComponents().Info("Read /app/file."); return ValueTask.FromResult(0);}
    }
    [Fact]
    public async Task CommandComponentsUseTheHostsContentRoot()
    {
        using var services=new ServiceCollection().AddSingleton<IHostEnvironment>(new Environment()).AddLaravelConsole().BuildServiceProvider(); using var buffer=new StringWriter();
        Assert.Equal(0,await services.GetRequiredService<CommandRunner>().RunAsync(new MessageCommand(),[],buffer)); Assert.Contains("Read file.",buffer.ToString()); Assert.DoesNotContain("/app/",buffer.ToString());
    }
    [Fact]
    public void FlexLeadersDoNotAllocateTheWholeReportedTerminalWidth()
    {
        using var buffer=new StringWriter {NewLine="\n"}; var components=new ConsoleComponents(buffer,()=>int.MaxValue);
        components.TwoColumnDetail("key","value"); Assert.Equal(151,buffer.ToString().Length);
    }
}
