#requires -Version 7.3
param([Parameter(Mandatory)][string] $PackageDirectory, [Parameter(Mandatory)][string] $Version,
    [ValidateSet('Full', 'Windows', 'Beanstalkd', 'LinuxQueues')][string] $Profile = 'Full')
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$projectDirectory = Join-Path $PackageDirectory 'consumer'
[IO.Directory]::CreateDirectory($projectDirectory) | Out-Null
$project = Join-Path $projectDirectory 'Consumer.csproj'
$centralVersions = [xml](Get-Content (Join-Path $PSScriptRoot '../Directory.Packages.props') -Raw)
$sqliteVersion = ($centralVersions.Project.ItemGroup.PackageVersion | Where-Object Include -eq 'Microsoft.Data.Sqlite').Version
if (!$sqliteVersion) { throw 'The consumer SQLite provider must use the central package version.' }
$styleReference = [Text.Json.JsonDocument]::Parse([IO.File]::ReadAllText((Join-Path $PSScriptRoot '../tests/LaravelDotnet.Tests/Fixtures/console-format-styles.json')))
try { $styleEnvironmentFixture = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($styleReference.RootElement.GetProperty('environment').GetRawText())) }
finally { $styleReference.Dispose() }

@'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
    <PackageReference Include="LaravelDotnet" Version="@VERSION@" />
    <PackageReference Include="Microsoft.Data.Sqlite" Version="@SQLITE_VERSION@" />
  </ItemGroup>
</Project>
'@.Replace('@VERSION@', [Security.SecurityElement]::Escape($Version)).Replace('@SQLITE_VERSION@', [Security.SecurityElement]::Escape($sqliteVersion)) | Set-Content -LiteralPath $project
@'
<configuration>
  <packageSources>
    <clear />
    <add key="local-port" value="../" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
'@ | Set-Content -LiteralPath (Join-Path $projectDirectory 'NuGet.config')
@'
using LaravelDotnet.Validation;
using LaravelDotnet.Http;
using LaravelDotnet.Bus;
using LaravelDotnet.Queue;
using LaravelDotnet.Queue.Failed;
using LaravelDotnet.Encryption;
using LaravelDotnet.Events;
using LaravelDotnet.ConsoleSupport;
using Microsoft.Extensions.DependencyInjection;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;
static async Task RunPackagedSignalWorkerAsync(string mode)
{
    using var database = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"); database.Open();
    using var services = new ServiceCollection().AddLaravelDatabaseQueue(_ => database, _ => new RegisteredQueueCommandCodec().RegisterJson<PackagedSignalCommand>("signal-job")).BuildServiceProvider(); using var scope = services.CreateScope();
    var provider = scope.ServiceProvider; var worker = provider.GetRequiredService<Worker>(); var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository();
    var events = provider.GetRequiredService<EventDispatcher>();
    events.Listen<LaravelDotnet.Queue.Events.WorkerPausing>(_ => Console.WriteLine("paused:" + worker.Paused));
    events.Listen<LaravelDotnet.Queue.Events.WorkerResuming>(_ => Console.WriteLine("resumed:" + worker.Paused));
    events.Listen<LaravelDotnet.Queue.Events.WorkerInterrupted>(value => Console.WriteLine("interrupt:" + value.Signal));
    events.Listen<LaravelDotnet.Queue.Events.JobInterrupted>(value => Console.WriteLine("job:" + value.Signal));
    events.Listen<LaravelDotnet.Queue.Events.JobProcessed>(_ => Console.WriteLine("processed"));
    events.Listen<LaravelDotnet.Queue.Events.WorkerStopping>(value => Console.WriteLine("stop:" + value.Reason));
    if (mode == "job") queue.PushCommand(new PackagedSignalCommand());
    else events.Listen<LaravelDotnet.Queue.Events.WorkerIdle>(_ => Console.WriteLine("ready:idle"));
    var options = new QueueWorkCommandOptions { Connection = "database", Queue = "default", Sleep = 120, Timeout = 0, Memory = 0, Quiet = true, ListenForSignals = true };
    if (mode == "disposed") { using var signals = worker.ListenForSignals("database", "default", options); signals.Dispose(); Console.WriteLine("ready:disposed"); await Task.Delay(TimeSpan.FromSeconds(20)); throw new Exception("A disposed signal handler suppressed native termination."); }
    using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    if (await provider.GetRequiredService<QueueWorkCommand>().ExecuteAsync(options, cancellationToken: cancellation.Token) != 0 || worker.LastStopReason != WorkerStopReason.Interrupted || queue.Size() != 0)
        throw new Exception("The packaged signal worker lost graceful stopping or acknowledgement.");
}
static async Task VerifyPackagedWorkerSignalsAsync()
{
    if (!OperatingSystem.IsLinux()) return;
    foreach (var mode in new[] { "idle", "job", "disposed" }) foreach (var signal in mode == "disposed" ? new[] { "TERM" } : new[] { "QUIT", "TERM", "INT" })
    {
        var start = new System.Diagnostics.ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var value in new[] { System.Reflection.Assembly.GetExecutingAssembly().Location, "--worker-signal-child", mode }) start.ArgumentList.Add(value);
        using var child = System.Diagnostics.Process.Start(start) ?? throw new Exception("Could not start the packaged signal worker.");
        var errors = child.StandardError.ReadToEndAsync();
        async Task Expect(string expected)
        {
            var actual = await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
            if (actual != expected) throw new Exception($"Packaged signal worker expected [{expected}], received [{actual}].");
        }
        async Task Send(string name)
        {
            var command = new System.Diagnostics.ProcessStartInfo("/bin/kill") { UseShellExecute = false, CreateNoWindow = true };
            command.ArgumentList.Add("-" + name); command.ArgumentList.Add(child.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            using var sender = System.Diagnostics.Process.Start(command) ?? throw new Exception("Could not signal the owned worker.");
            await sender.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(3)); if (sender.ExitCode != 0) throw new Exception("Could not deliver the worker signal.");
        }
        try
        {
            await Expect("ready:" + mode);
            if (mode != "disposed") { await Send("USR2"); await Expect("paused:True"); await Send("CONT"); await Expect("resumed:False"); }
            await Send(signal);
            if (mode != "disposed")
            {
                var number = signal == "QUIT" ? 3 : signal == "TERM" ? 15 : 2;
                await Expect("interrupt:" + number);
                if (mode == "job") { await Expect("job:" + number); await Expect("processed"); }
                await Expect("stop:Interrupted");
            }
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            if (mode == "disposed" ? child.ExitCode == 0 : child.ExitCode != 0) throw new Exception("Packaged signal worker exit failed: " + await errors);
        }
        finally { if (!child.HasExited) { child.Kill(entireProcessTree: true); await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); } }
    }
    Console.WriteLine("Verified real Unix worker pause/resume, three graceful signals, active-job acknowledgement, idle wakeup and signal unregistration in isolated package consumers.");
}
if (args.Length == 2 && args[0] == "--worker-signal-child") { await RunPackagedSignalWorkerAsync(args[1]); return; }
static void VerifyPackagedConsoleSignatures()
{
    var signature = LaravelDotnet.ConsoleSupport.CommandSignatureParser.Parse("mail:send {users?* : Recipient names} {--Q|queue=default} {--tag=*first, second} {--force}");
    if (signature.Name != "mail:send" || signature.Arguments.Count != 1 || signature.Arguments[0].Name != "users" || signature.Arguments[0].IsRequired || !signature.Arguments[0].IsArray || signature.Arguments[0].Description != "Recipient names")
        throw new Exception("Packaged command signature lost argument metadata.");
    var queue = signature.Options[0]; var tags = signature.Options[1]; var force = signature.Options[2];
    if (queue.Name != "queue" || queue.Shortcut != "Q" || !queue.IsValueOptional || queue.IsValueRequired || !Equals(queue.DefaultValue, "default") ||
        tags.DefaultValue is not IReadOnlyList<string> values || !values.SequenceEqual(new[] { "first", "second" }) || force.AcceptsValue || !Equals(force.DefaultValue, false))
        throw new Exception("Packaged command signature lost option modes, shortcuts or defaults.");
    var empty = LaravelDotnet.ConsoleSupport.CommandSignatureParser.Parse("sample {argument= : Description} {--option=}");
    if (empty.Arguments[0].Name != "argument=" || !empty.Arguments[0].IsRequired || empty.Arguments[0].DefaultValue is not null || empty.Options[0].DefaultValue is not null)
        throw new Exception("Packaged command signature changed native empty-default behavior.");
    try { LaravelDotnet.ConsoleSupport.CommandSignatureParser.Parse(" \t\n\r\v\f"); throw new Exception("Packaged signature accepted a missing command name."); }
    catch (ArgumentException error) { if (error.Message != "Unable to determine command name from signature.") throw; }
    var input = LaravelDotnet.ConsoleSupport.CommandInputBinder.Bind(signature, new[] { "Taylor", "-Qbulk", "--tag=next", "--force" });
    if (input.String("queue").ToString() != "bulk" || input.Boolean("force") != true || !input.Array("tag").Values.SequenceEqual(new object?[] { "next" }) || !input.Array("users").Values.SequenceEqual(new object?[] { "Taylor" }))
        throw new Exception("Packaged console binding lost short options, array replacement or arguments.");
    var callbacks = 0;
    if (!ReferenceEquals(input.WhenMissing("absent", _ => { callbacks++; return null; }), input) || callbacks != 1)
        throw new Exception("Packaged command input lost callback ownership.");
    var work = LaravelDotnet.ConsoleSupport.CommandInputBinder.Bind(QueueWorkCommand.Signature, new[] { "database", "--once", "--memory", "--timeout=" });
    var options = QueueWorkCommandOptions.FromInput(work);
    if (options.Connection != "database" || !options.Once || options.Memory is not null || options.Timeout != 0)
        throw new Exception("Packaged work input lost explicit null/empty option values.");
    try { LaravelDotnet.ConsoleSupport.CommandInputBinder.Bind("sample {user}", Array.Empty<string>()); throw new Exception("Packaged binding accepted a missing argument."); }
    catch (LaravelDotnet.ConsoleSupport.CommandInputException error) { if (error.Error != LaravelDotnet.ConsoleSupport.CommandInputError.InvalidOption || error.Message != "Not enough arguments (missing: \"user\").") throw; }
}
static async Task VerifyPackagedConsoleCommandsAsync()
{
    var trace = new PackagedConsoleTrace();
    using var services = new ServiceCollection().AddSingleton(trace).AddScoped<PackagedConsoleMarker>()
        .AddLaravelCommand<PackagedConsoleParent>().AddLaravelCommand<PackagedConsoleChild>().BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    using var scope = services.CreateScope(); var runner = scope.ServiceProvider.GetRequiredService<CommandRunner>();
    var output = new StringWriter(); var input = new StringReader("no\n");
    var result = await runner.RunAsync<PackagedConsoleParent>(new[] { "Taylor", "--times=2" }, output, input);
    if (result != 4 || !trace.Calls.SequenceEqual(new[] { "parent:Taylor", "child:Taylor", "child:Taylor", "answer:no" }) ||
        trace.Markers.Count != 3 || trace.Markers.Any(marker => !ReferenceEquals(marker, scope.ServiceProvider.GetRequiredService<PackagedConsoleMarker>())) ||
        output.ToString().Split("hello Taylor", StringSplitOptions.None).Length - 1 != 1)
        throw new Exception("Packaged commands lost scoped injection, typed input, silent calls, status or interactive choices.");
    var isolatedPackageCommand = new PackagedIsolatedCommand();
    var isolatedPackageMutex = scope.ServiceProvider.GetRequiredService<ICommandMutex>();
    if (!isolatedPackageMutex.Create(isolatedPackageCommand) || await runner.RunAsync(isolatedPackageCommand, new[] { "--isolated=12" }) != 12 || isolatedPackageCommand.Ran != 0) throw new Exception("Packaged command isolation did not prevent contention.");
    isolatedPackageMutex.Forget(isolatedPackageCommand);
    if (await runner.RunAsync(isolatedPackageCommand, new[] { "--isolated" }) != 7 || await runner.RunAsync(isolatedPackageCommand, new[] { "--isolated" }) != 7 || isolatedPackageCommand.Ran != 2) throw new Exception("Packaged command isolation did not release the completed lease.");
    using (var manualFailureOutput = new StringWriter())
    {
        var manualFailureCommand = new PackagedManualFailureCommand();
        if (await runner.RunAsync(manualFailureCommand, new[] { "--isolated" }, manualFailureOutput) != 1 || await runner.RunAsync(manualFailureCommand, new[] { "--isolated" }, manualFailureOutput) != 1 || !manualFailureOutput.ToString().Contains("ERROR  Whoops!")) throw new Exception("Packaged manual failure lost status, rendering or mutex cleanup.");
        var manualOriginal = new InvalidOperationException("kept"); Exception? manualObserved = null;
        try { manualFailureCommand.Fail(manualOriginal); } catch (Exception failure) { manualObserved = failure; }
        if (!ReferenceEquals(manualOriginal, manualObserved)) throw new Exception("Packaged command failure replaced the original exception.");
    }
    var metadata = new PackagedConsoleParent(trace, scope.ServiceProvider.GetRequiredService<PackagedConsoleMarker>());
    if (metadata.Name != "greet" || !metadata.Aliases.SequenceEqual(new[] { "hello" })) throw new Exception("Packaged command metadata lost signature aliases.");
    var definition = new CommandSignatureDefinition("manual", new[] { new CommandArgumentDefinition("user", required: true) }, new[] { new CommandOptionDefinition("token", valueRequired: true) });
    try { CommandInputBinder.Bind(definition, new[] { "Taylor", "--token" }); throw new Exception("Packaged required-value option accepted a missing value."); }
    catch (CommandInputException error) { if (error.Message != "The \"--token\" option requires a value.") throw; }
    using (var styleBuffer = new StringWriter())
    {
        using (var inner = new OutputStyle(styleBuffer))
        using (var style = new OutputStyle(inner))
        {
            if (style.NewLineWritten || style.NewLinesWritten != 1 || !ReferenceEquals(style.GetOutput(), inner)) throw new Exception("Initial output style state changed.");
            style.WriteLine("hidden", ConsoleVerbosity.Debug);
            if (style.NewLineWritten || styleBuffer.ToString() != "") throw new Exception("Suppressed line changed output state.");
            style.Verbosity = ConsoleVerbosity.Debug;
            style.WriteLine("visible", ConsoleVerbosity.Debug);
            if (!inner.IsDebug || !style.NewLineWritten || style.NewLinesWritten != 1) throw new Exception("Nested output state changed.");
        }
        styleBuffer.Write("still open");
        if (styleBuffer.ToString() != "visible" + Environment.NewLine + "still open") throw new Exception("Output style ownership changed.");
    }
    var formatStyle = new ConsoleFormatStyle("#f57255", "#8993c0", new[] { "bold", "underscore" }, ConsoleColorMode.Ansi8, supportsHyperlinks: false);
    using (var markupBuffer = new StringWriter { NewLine = "\n" })
    {
        using var inner = new OutputStyle(markupBuffer); using var outer = new OutputStyle(inner);
        outer.Formatter = new ConsoleFormatter(true, colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false);
        outer.WriteLine("<info>x</info>"); await outer.AsRawWriter().WriteAsync("<info>raw</info>");
        outer.WriteMessage("<unknown>plain</unknown>", false, ConsoleOutputOptions.Plain);
        if (markupBuffer.ToString() != "\u001b[32mx\u001b[39m\n<info>raw</info>plain" || !ReferenceEquals(inner.Formatter, outer.Formatter)) throw new Exception("Packaged nested normal/raw/plain formatting changed.");
    }
    var formatter = new ConsoleFormatter(colorMode: ConsoleColorMode.Ansi4, supportsHyperlinks: false);
    using (var viewBuffer = new StringWriter { NewLine = "\n" })
    {
        var viewComponents = new ConsoleComponents(viewBuffer, () => 40, basePath: "/app");
        viewComponents.Info("Read [/app/file]"); viewComponents.BulletList(new[] { "one.", "two!" }); viewComponents.TwoColumnDetail("Status", "Ready!");
        if (!viewBuffer.ToString().Contains("INFO  Read [file].") || !viewBuffer.ToString().Contains("⇂ one") || !viewBuffer.ToString().Contains("Ready!")) throw new Exception("Packaged view messages or layout changed.");
        var viewCommand = new Command(); viewCommand.SetOutput(viewBuffer); var viewFactory = viewCommand.OutputComponents();
        if (!ReferenceEquals(viewFactory, viewCommand.OutputComponents())) throw new Exception("Packaged command component factory was not retained.");
        viewFactory.Success("Complete"); if (!viewBuffer.ToString().Contains("SUCCESS")) throw new Exception("Packaged command components lost their output.");
        await viewComponents.TaskAsync("Async view task", _ => ValueTask.FromResult(ConsoleTaskResult.Success));
        if (!viewBuffer.ToString().Contains("DONE")) throw new Exception("Packaged view tasks lost async forwarding.");
    }
    if (ConsoleOutputWrapper.Wrap("one two", 3, "$1") != "one$1two" || ConsoleOutputWrapper.Wrap("日本語", 4) != "日本\n語") throw new Exception("Packaged output wrapping lost custom breaks or wide columns.");
    if (ConsoleOutputWrapper.Wrap("https://example.com/", 3) != "https://example.com/" || ConsoleOutputWrapper.Wrap(new byte[] { 0x61, 0xff, 0x62 }, 2) != "a�\nb") throw new Exception("Packaged output wrapping lost URL preservation or malformed UTF-8 replacement.");
    using (var packagedErrorStdout = new StringWriter())
    using (var packagedErrorStderr = new StringWriter())
    using (var packagedErrorChannels = new ConsoleOutput(packagedErrorStdout, packagedErrorStderr, decorated: false))
    using (var packagedErrorParent = new OutputStyle(packagedErrorChannels))
    {
        using var packagedDiagnostic = packagedErrorParent.GetErrorStyle();
        packagedDiagnostic.Write("diagnostic"); packagedErrorParent.Write("result");
        if (packagedErrorStdout.ToString() != "result" || packagedErrorStderr.ToString() != "diagnostic") throw new Exception("Packaged error styles lost channel selection.");
    }
    using (var packagedSimpleDb = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"))
    {
        packagedSimpleDb.Open(); using var packagedSimpleSetup = packagedSimpleDb.CreateCommand();
        packagedSimpleSetup.CommandText = "create table items (id integer, created_at text); insert into items values (1, '2000-01-01 00:01:00'), (2, '2000-01-01 00:02:00'), (3, '2000-01-01 00:03:00')"; packagedSimpleSetup.ExecuteNonQuery();
        var packagedQueryPage = new LaravelDotnet.Database.SqliteQueryBuilder("items").OrderBy("id").SimplePaginate(packagedSimpleDb, 2);
        if (packagedQueryPage.Count != 2 || !packagedQueryPage.HasMorePages) throw new Exception("Packaged simple query pagination lost look-ahead delivery.");
        var packagedModelCursor = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).CursorPaginate(2, cursorName: "after");
        if (packagedModelCursor.Count != 2 || !Equals(packagedModelCursor.NextCursor!.Parameter("items.id"), 2L) || !packagedModelCursor.NextPageUrl!.StartsWith("/?after=")) throw new Exception("Packaged model cursor pagination lost qualified default ordering.");
        var packagedNewest = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).Latest().First();
        var packagedOldest = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).Oldest().First();
        if (!Equals(packagedNewest!["id"], 3L) || !Equals(packagedOldest!["id"], 1L)) throw new Exception("Packaged model timestamp ordering lost newest/oldest selection.");
        var packagedUnion = new LaravelDotnet.Database.SqliteQueryBuilder("items").Select("id").Where("id", "<=", 1)
            .UnionAll(new LaravelDotnet.Database.SqliteQueryBuilder("items").Select("id").Where("id", ">", 1)).OrderBy("id");
        var packagedUnionPage = packagedUnion.Clone().CursorPaginate(packagedSimpleDb, 2);
        var packagedUnionNext = packagedUnion.Clone().CursorPaginate(packagedSimpleDb, 2, packagedUnionPage.NextCursor);
        if (packagedUnion.Count(packagedSimpleDb) != 3 || packagedUnionPage.Count != 2 || !Equals(packagedUnionNext.Items.Single()["id"], 3L)) throw new Exception("Packaged union queries lost bindings or cursor propagation.");
        var packagedModelUnion = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).Where("id", "<=", 1)
            .UnionAll(LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).Where("id", ">", 1)).OrderBy("id");
        if (packagedModelUnion.ToBase().Count(packagedSimpleDb) != 3 || packagedModelUnion.CursorPaginate(2).Count != 2) throw new Exception("Packaged typed unions lost scoped base conversion or model hydration.");
        var packagedDerived = new LaravelDotnet.Database.SqliteQueryBuilder("items").FromSub(packagedUnion, "derived").Where("derived.id", ">", 1);
        var packagedModelSource = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb)
            .FromSub(LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).Where("id", ">", 1), "items").Oldest().Get();
        if (packagedDerived.Count(packagedSimpleDb) != 2 || packagedModelSource.Count != 2 || !Equals(packagedModelSource[0]["id"], 2L)) throw new Exception("Packaged subquery sources lost bindings or model timestamp ordering.");
        var packagedChunks = new List<long>();
        var packagedChunkQuery = new LaravelDotnet.Database.SqliteQueryBuilder("items").OrderBy("id");
        if (!packagedChunkQuery.Chunk(packagedSimpleDb, 2, (rows, _) => { packagedChunks.AddRange(rows.Select(row => (long)row["id"]!)); return true; }) || !packagedChunks.SequenceEqual(new long[] { 1, 2, 3 })) throw new Exception("Packaged query chunking lost batch traversal.");
        var packagedLazy = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).Offset(1).Limit(2).Lazy(1).Select(item => (long)item["id"]!).ToArray();
        if (!packagedLazy.SequenceEqual(new long[] { 2, 3 })) throw new Exception("Packaged model lazy reads lost bounded enumeration.");
        var packagedKeyIds = new List<long>();
        var packagedKeyQuery = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb);
        packagedKeyQuery.ChunkById(2, (items, _) => { packagedKeyIds.AddRange(items.Select(item => (long)item.GetRawOriginal("id")!)); return true; });
        var packagedDescendingKeys = new LaravelDotnet.Database.SqliteQueryBuilder("items").LazyByIdDesc(packagedSimpleDb, 2).Select(item => (long)item["id"]!).ToArray();
        if (!packagedKeyIds.SequenceEqual(new long[] { 1, 2, 3 }) || !packagedDescendingKeys.SequenceEqual(new long[] { 3, 2, 1 })) throw new Exception("Packaged key batches lost raw original keys or descending traversal.");
        var packagedStreaming = new LaravelDotnet.Database.SqliteQueryBuilder("items").OrderBy("id").Cursor(packagedSimpleDb).Take(1).ToArray();
        var packagedStreamModels = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).OrderBy("id").Cursor().Take(2).ToArray();
        if (!Equals(packagedStreaming.Single()["id"], 1L) || packagedStreamModels.Length != 2 || !packagedStreamModels.All(item => item.Exists)) throw new Exception("Packaged streaming cursors lost row delivery or model hydration.");
        var packagedCallbackQuery = new LaravelDotnet.Database.SqliteQueryBuilder("items").Tap(query => query.Where("id", ">", 1));
        if (!Equals(packagedCallbackQuery.Pipe(query => query.Count(packagedSimpleDb)), 2L) || !ReferenceEquals(packagedCallbackQuery, packagedCallbackQuery.Pipe(_ => (object?)null))) throw new Exception("Packaged query callbacks lost return values or null fallback.");
        var packagedCallbackModels = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).Pipe(query => { query.Where("id", 1); });
        if (!Equals(packagedCallbackModels.First()!["id"], 1L)) throw new Exception("Packaged void query pipelines lost the typed builder.");
        var packagedRelativeClock = new PackagedRetryClock { Now = new DateTimeOffset(2000, 1, 1, 0, 2, 0, TimeSpan.Zero) };
        var packagedPast = new LaravelDotnet.Database.SqliteQueryBuilder("items").WherePast("created_at", packagedRelativeClock).Count(packagedSimpleDb);
        var packagedThroughNow = new LaravelDotnet.Database.SqliteQueryBuilder("items").WhereNowOrPast(new[] { "created_at" }, packagedRelativeClock).Count(packagedSimpleDb);
        var packagedToday = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).WhereToday("created_at", packagedRelativeClock).Count();
        if (packagedPast != 1 || packagedThroughNow != 2 || packagedToday != 3) throw new Exception("Packaged relative-date predicates lost fixed clock boundaries or generated model wrappers.");
        packagedSimpleSetup.CommandText = """alter table items add column options text; update items set options = '{"languages":["en","fr"]}' where id = 1; update items set options = '{"languages":["fr"]}' where id = 2; update items set options = '{"languages":null}' where id = 3"""; packagedSimpleSetup.ExecuteNonQuery();
        var packagedJsonContains = new LaravelDotnet.Database.SqliteQueryBuilder("items").WhereJsonContains("options->languages", "en").Count(packagedSimpleDb);
        var packagedJsonLength = new LaravelDotnet.Database.SqliteQueryBuilder("items").WhereJsonLength("options->languages", ">", 1).Count(packagedSimpleDb);
        var packagedJsonKeys = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).WhereJsonContainsKey("options->languages").Count();
        var packagedJsonSelected = new LaravelDotnet.Database.SqliteQueryBuilder("items").Select("options->languages[0] as language").Where("id", 1).First(packagedSimpleDb);
        if (packagedJsonContains != 1 || packagedJsonLength != 1 || packagedJsonKeys != 3 || !Equals(packagedJsonSelected!["language"], "en")) throw new Exception("Packaged JSON predicates lost scalar containment, null key presence or arrow projections.");
        var packagedJsonUpdated = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).Where("id", 1)
            .Update(new Dictionary<string, object?> { ["options->languages"] = new[] { "de" }, ["options->enabled"] = true });
        var packagedJsonAfter = new LaravelDotnet.Database.SqliteQueryBuilder("items").Select("options->languages[0] as language").Where("id", 1).First(packagedSimpleDb);
        new LaravelDotnet.Database.SqliteQueryBuilder("items").Where("id", 1).Update(packagedSimpleDb, new Dictionary<string, object?> { ["options->enabled"] = null });
        if (packagedJsonUpdated != 1 || !Equals(packagedJsonAfter!["language"], "de") || new LaravelDotnet.Database.SqliteQueryBuilder("items").WhereJsonContainsKey("options->enabled").Count(packagedSimpleDb) != 0) throw new Exception("Packaged JSON updates lost grouped patches, array replacement or null removal.");
        var packagedScalar = new LaravelDotnet.Database.SqliteQueryBuilder().SelectRaw("?", 1);
        var packagedScalarRows = new LaravelDotnet.Database.SqliteQueryBuilder("items").Where("id", packagedScalar).Get(packagedSimpleDb);
        var packagedScalarModels = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).WhereSubquery("id", q => q.SelectRaw("?", 1)).Get();
        if (packagedScalarRows.Count != 1 || packagedScalarModels.Count != 1) throw new Exception("Packaged scalar subquery comparisons lost tableless sources or bindings.");
        var packagedMembership = new LaravelDotnet.Database.SqliteQueryBuilder("items").WhereIn("id", q => q.From("items", "source").Select("source.id").Where("source.id", 1)).Get(packagedSimpleDb);
        var packagedMembershipModels = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).WhereNotIn("id", new LaravelDotnet.Database.SqliteQueryBuilder().SelectRaw("?", 1)).Get();
        if (packagedMembership.Count != 1 || packagedMembershipModels.Count != 2) throw new Exception("Packaged subquery membership lost callback sources or model forwarding.");
        var packagedSubqueryOrder = new LaravelDotnet.Database.SqliteQueryBuilder("items")
            .OrderBy(q => q.SelectRaw("case when items.id = ? then ? else ? end", 2, 0, 1)).OrderBy("id").Get(packagedSimpleDb);
        var packagedModelOrder = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb)
            .OrderByDesc(new LaravelDotnet.Database.SqliteQueryBuilder().SelectRaw("case when items.id = ? then ? else ? end", 3, 1, 0)).Get();
        if (!Equals(packagedSubqueryOrder[0]["id"], 2L) || !Equals(packagedModelOrder[0]["id"], 3L)) throw new Exception("Packaged scalar ordering lost callback or model bindings.");
        var packagedProjection = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).Select("id")
            .SelectSub(q => q.SelectRaw("?", "packaged"), "label").SelectExpression("1 + 1", "expr").OrderBy("id").Get();
        if (!Equals(packagedProjection[0]["label"], "packaged") || !Equals(packagedProjection[0]["expr"], 2L) || packagedProjection[0].ToDictionary().Count != 3) throw new Exception("Packaged projections lost model selection, callback bindings or expressions.");
        var packagedExists = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb)
            .WhereExists(q => q.From("items", "source").WhereColumn("source.id", "items.id").Where("source.id", 1)).Get();
        var packagedNotExists = new LaravelDotnet.Database.SqliteQueryBuilder("items")
            .WhereNotExists(q => q.SelectRaw("1").WhereRaw("1 = ?", 0)).Get(packagedSimpleDb);
        if (packagedExists.Count != 1 || packagedNotExists.Count != 3) throw new Exception("Packaged existence callbacks lost correlated or tableless sources.");
        var packagedPredicates = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb)
            .WhereBetween("id", 1, 3).Where(q => q.Where("id", 1).OrWhere("id", 2)).WhereColumn("id", "id").WhereNot("id", 2).Get();
        if (packagedPredicates.Count != 1 || !Equals(packagedPredicates[0]["id"], 1L)) throw new Exception("Packaged model predicates lost fluent ranges, nesting, columns or negation.");
        var packagedCalendar = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb)
            .WhereDate("created_at", new DateOnly(2000, 1, 1)).WhereDay("created_at", 1).WhereMonth("created_at", 1)
            .WhereYear("created_at", new LaravelDotnet.Database.SqlExpression("2000")).WhereTime("created_at", new TimeOnly(0, 2)).Get();
        var packagedDateExpression = new LaravelDotnet.Database.SqliteQueryBuilder("items").WhereDate("created_at", new LaravelDotnet.Database.SqlExpression("'2000-01-01'")).Get(packagedSimpleDb);
        if (packagedCalendar.Count != 1 || !Equals(packagedCalendar[0]["id"], 2L) || packagedDateExpression.Count != 3) throw new Exception("Packaged calendar predicates lost typed dates, times or trusted SQL expressions.");
        var packagedGrouped = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb)
            .SelectRaw("substr(created_at, 1, 4) as year").SelectRaw("count(*) as total").GroupByRaw("substr(created_at, 1, ?)", 4)
            .Having("total", ">", 2).OrderByRaw("year || ? desc", "discard").Reorder("year").Get();
        if (packagedGrouped.Count != 1 || !Equals(packagedGrouped[0]["total"], 3L)) throw new Exception("Packaged model clauses lost grouped bindings, HAVING or reordering.");
        var packagedJoin = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).Select("items.*")
            .Join("items as other", "items.id", "other.id").Where("other.id", 2).Get();
        var packagedJoinSource = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).Where("id", 1);
        var packagedJoinSub = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).Select("items.*")
            .JoinSub(packagedJoinSource, "other", j => j.On("items.id", "other.id")).Get();
        if (packagedJoin.Count != 1 || !Equals(packagedJoin[0]["id"], 2L) || packagedJoinSub.Count != 1 || !Equals(packagedJoinSub[0]["id"], 1L)) throw new Exception("Packaged model joins lost table conditions, scoped sources or ON callbacks.");
        var packagedIntegerMembers = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb)
            .WhereIntegerInRaw("id", new object?[] { "1a", new Dictionary<string, object?> { ["id"] = 2 } }).Get();
        var packagedIntegerExcluded = new LaravelDotnet.Database.SqliteQueryBuilder("items").WhereIntegerNotInRaw("id", new[] { 1, 2 }).Get(packagedSimpleDb);
        if (packagedIntegerMembers.Count != 2 || packagedIntegerExcluded.Count != 1 || !Equals(packagedIntegerExcluded[0]["id"], 3L)) throw new Exception("Packaged integer membership lost nested flattening, coercion or negation.");
        var packagedRanges = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb)
            .WhereBetweenColumns("id", new LaravelDotnet.Database.SqlExpression("1"), new LaravelDotnet.Database.SqlExpression("3"))
            .WhereValueBetween(2, new LaravelDotnet.Database.SqlExpression("1"), new LaravelDotnet.Database.SqlExpression("3")).Get();
        var packagedRangeSubquery = new LaravelDotnet.Database.SqliteQueryBuilder("items").WhereBetweenColumnsSubquery(q => q.SelectRaw("?", 2), "id", "id").Get(packagedSimpleDb);
        if (packagedRanges.Count != 3 || packagedRangeSubquery.Count != 1 || !Equals(packagedRangeSubquery[0]["id"], 2L)) throw new Exception("Packaged range predicates lost expression bounds, value comparisons or scalar callback bindings.");
        var packagedCondition = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb)
            .Where(new LaravelDotnet.Database.SqlConditionExpression("id = 2")).Get();
        var packagedHavingCondition = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb)
            .SelectRaw("substr(created_at, 1, 4) as year").SelectRaw("count(*) as total").GroupByRaw("substr(created_at, 1, 4)")
            .Having(new LaravelDotnet.Database.SqlConditionExpression("count(*) = 3")).Get();
        if (packagedCondition.Count != 1 || !Equals(packagedCondition[0]["id"], 2L) || packagedHavingCondition.Count != 1) throw new Exception("Packaged condition expressions lost WHERE or aggregate HAVING behavior.");
        var packagedCustomExpression = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb)
            .Where("id", new PackagedSqlValue("2")).Select("id").SelectExpression(new PackagedSqlValue("id + 1"), "next").Get();
        var packagedExpressionInsert = new LaravelDotnet.Database.SqliteQueryBuilder("items").Insert(packagedSimpleDb,
            new Dictionary<string, object?> { ["created_at"] = new PackagedSqlValue("'2000-01-01 00:04:00'"), ["id"] = new PackagedSqlValue("4") });
        if (packagedCustomExpression.Count != 1 || !Equals(packagedCustomExpression[0]["next"], 3L) || !packagedExpressionInsert || new LaravelDotnet.Database.SqliteQueryBuilder("items").Where("id", 4).Count(packagedSimpleDb) != 1) throw new Exception("Packaged custom expressions lost scalar, projection or INSERT handling.");
        var packagedExpressionColumns = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb)
            .WhereNull(new PackagedSqlValue("nullif(id, 2)")).WhereColumn(new PackagedSqlValue("id + 1"), ">", "id")
            .WhereBetween(new PackagedSqlValue("id + 1"), 1, 3).Get();
        var packagedExpressionGroups = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb)
            .SelectRaw("substr(created_at, 1, 4) as year").SelectRaw("count(*) as total").GroupBy(new PackagedSqlValue("substr(created_at, 1, 4)"))
            .Having(new PackagedSqlValue("count(*)"), ">", 3).Get();
        if (packagedExpressionColumns.Count != 1 || !Equals(packagedExpressionColumns[0]["id"], 2L) || packagedExpressionGroups.Count != 1) throw new Exception("Packaged expression columns lost null, column, range, grouping or HAVING handling.");
        var packagedBitwise = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).Where("id", "&", 1).Get();
        var packagedBitwiseGroup = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb)
            .SelectRaw("max(id) as flags").GroupByRaw("substr(created_at, 1, 4)").Having("flags", "&", 4).Get();
        if (packagedBitwise.Count != 2 || packagedBitwiseGroup.Count != 1) throw new Exception("Packaged bitwise predicates lost WHERE or grouped HAVING behavior.");
        var packagedBeforeCalls = 0;
        var packagedBefore = new LaravelDotnet.Database.SqliteQueryBuilder().BeforeQuery(q => { packagedBeforeCalls++; q.From("items").Where("id", 2); });
        if (packagedBefore.Count(packagedSimpleDb) != 1 || packagedBeforeCalls != 1 || packagedBefore.BeforeQueryCallbacks.Count != 1 || packagedBefore.Get(packagedSimpleDb).Count != 1 || packagedBeforeCalls != 2 || packagedBefore.BeforeQueryCallbacks.Count != 0) throw new Exception("Packaged before-query callbacks lost clone or clearing behavior.");
        if (LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).BeforeQuery(q => q.Where("id", 2)).Get().Count != 1) throw new Exception("Packaged model before-query forwarding failed.");
        using (var packagedTruncateCommand = packagedSimpleDb.CreateCommand())
        {
            packagedTruncateCommand.CommandText = "create table truncate_items (id integer primary key autoincrement, name text); insert into truncate_items values (10, 'old')";
            packagedTruncateCommand.ExecuteNonQuery();
        }
        new LaravelDotnet.Database.SqliteQueryBuilder().BeforeQuery(q => q.From("truncate_items")).Where("id", 999).Truncate(packagedSimpleDb);
        if (new LaravelDotnet.Database.SqliteQueryBuilder("truncate_items").InsertGetId(packagedSimpleDb, new Dictionary<string, object?> { ["name"] = "new" }) != 1) throw new Exception("Packaged truncate failed to reset identity.");
        if (new LaravelDotnet.Database.SqliteQueryBuilder("items").Where("id", 2).ToRawSql() != "select * from \"items\" where \"id\" = 2") throw new Exception("Packaged raw SQL inspection lost bindings.");
        if (LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).WhereAny(new object[] { "id", new PackagedSqlValue("id + 1") }, 2).Get().Count != 2) throw new Exception("Packaged mixed column predicates lost model forwarding or expressions.");
        if (LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).WhereRowValues(new object[] { "id", new PackagedSqlValue("id + 1") }, "=", new object?[] { 2, new PackagedSqlValue("3") }).Get().Count != 1) throw new Exception("Packaged row tuple expressions lost columns, values or model forwarding.");
        if (LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).WhereIn(new PackagedSqlValue("id + 1"), new[] { 2, 4 }).Get().Count != 2) throw new Exception("Packaged membership expression columns lost model forwarding.");
        if (new LaravelDotnet.Database.SqliteQueryBuilder("items").WhereIntegerInRaw(new PackagedSqlValue("id + 1"), new[] { "2", "4" }).Count(packagedSimpleDb) != 2) throw new Exception("Packaged integer membership expression columns failed.");
        var packagedAggregates = LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb);
        if (!Equals(packagedAggregates.Sum(new PackagedSqlValue("id + 1")), 14L) || packagedAggregates.Avg("id") != 2.5 || packagedAggregates.Count("id") != 4 || !Equals(packagedAggregates.Max("id"), 4L)) throw new Exception("Packaged direct model aggregates or expression operands failed.");
        if (LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).WhereNot(new PackagedSqlValue("id + 1"), 3).Get().Count != 3) throw new Exception("Packaged negated expression forwarding failed.");
        if (new LaravelDotnet.Database.SqliteQueryBuilder("items").WhereNot(q => q.SelectRaw("1"), 2).Count(packagedSimpleDb) != 4) throw new Exception("Packaged negated scalar callbacks failed.");
        if (LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).WhereLike(new PackagedSqlValue("cast(id as text)"), "2", caseSensitive: true).Get().Count != 1) throw new Exception("Packaged expression pattern predicates lost model forwarding or case handling.");
        if (LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).WhereYear(new PackagedSqlValue("substr(created_at, 1, 19)"), 2000).Get().Count != 4) throw new Exception("Packaged calendar expression columns lost model forwarding or normalization.");
        if (new LaravelDotnet.Database.SqliteQueryBuilder("items as first_item").Join("items as second_item", join => join.On(new PackagedSqlValue("first_item.id + 1"), "second_item.id").Where("second_item.id", new PackagedSqlValue("first_item.id + 1"))).Get(packagedSimpleDb).Count != 3) throw new Exception("Packaged join expression columns or values failed.");
        if (new LaravelDotnet.Database.SqliteQueryBuilder("items as first_item").Join("items as second_item", join => join.On("first_item.id", "second_item.id").WhereIn(new PackagedSqlValue("second_item.id"), LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).Select("id").Where("id", 2))).Get(packagedSimpleDb).Count != 1) throw new Exception("Packaged join model subquery membership failed.");
        if (new LaravelDotnet.Database.SqliteQueryBuilder("items as first_item").Join("items as second_item", join => join.On("first_item.id", "second_item.id").WhereExists(q => q.From("items as allowed").SelectRaw("1").WhereColumn("allowed.id", "second_item.id").Where("allowed.id", 2))).Get(packagedSimpleDb).Count != 1) throw new Exception("Packaged join existence callbacks lost correlation or bindings.");
        if (new LaravelDotnet.Database.SqliteQueryBuilder("items as first_item").Join("items as second_item", join => join.On("first_item.id", "second_item.id").Where("second_item.id", 2).Join("items as third_item", "second_item.id", "third_item.id")).Get(packagedSimpleDb).Count != 1) throw new Exception("Packaged nested joined tables lost grouping or parent conditions.");
        if (new LaravelDotnet.Database.SqliteQueryBuilder("items as first_item").Join("items as second_item", join => join.On("first_item.id", "second_item.id").Where("second_item.id", 2).JoinSub(q => q.From("items").Select("id").Where("id", 2), "picked", "second_item.id", "picked.id")).Get(packagedSimpleDb).Count != 1) throw new Exception("Packaged nested derived joins lost source callbacks or bindings.");
        if (LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).WhereRaw(new PackagedSqlValue("id = ? /* ? */"), 2).Get().Count != 1) throw new Exception("Packaged expression raw predicates lost forwarding or comment handling.");
        if (new LaravelDotnet.Database.SqliteQueryBuilder("items as first_item").Join("items as second_item", join => join.On("first_item.id", "second_item.id").WhereRaw(new PackagedSqlValue("second_item.id = ?"), 2)).Get(packagedSimpleDb).Count != 1) throw new Exception("Packaged raw join predicates lost bindings.");
        if (LaravelDotnet.Database.Eloquent.Model.Query<PackagedCursorModel>(packagedSimpleDb).Where("id", 2).ToRawSql() != "select * from \"items\" where \"id\" = 2") throw new Exception("Packaged model raw SQL inspection failed.");
    }
    var packagedCursorPage = new LaravelDotnet.Pagination.CursorPaginator<int>(new[] { 1, 2, 3 }, 2, id => new Dictionary<string, object?> { ["id"] = id }, null, new Dictionary<string, object?> { ["path"] = "/items/", ["cursorName"] = "after" });
    if (packagedCursorPage.NextPageUrl != "/items?after=" + packagedCursorPage.NextCursor!.Encode() || packagedCursorPage.ToDictionary()["prev_cursor"] is not null) throw new Exception("Packaged cursor paginator lost URL metadata.");
    var packagedUnicodeCursor = new LaravelDotnet.Pagination.Cursor(new Dictionary<string, object?> { ["name"] = "日本/" });
    var packagedUnicodeToken = packagedUnicodeCursor.Encode();
    if (!Equals(LaravelDotnet.Pagination.Cursor.FromEncoded("!" + packagedUnicodeToken + "?")?.Parameter("name"), "日本/")) throw new Exception("Packaged cursor codec lost Unicode or native base64 decoding.");
    var packagedOptionPage = new LaravelDotnet.Pagination.LengthAwarePaginator<int>(new[] { 1, 2 }, 5, 1, null, new Dictionary<string, object?> { ["path"] = "/items/", ["pageName"] = "comments" }, _ => 2);
    packagedOptionPage.Appends(new Dictionary<string, object?> { ["filter"] = new[] { "a b" } });
    if (packagedOptionPage.CurrentPage != 2 || packagedOptionPage.Count != 2 || packagedOptionPage.Url(2) != "/items?filter%5B0%5D=a%20b&comments=2") throw new Exception("Packaged paginator options lost URL or item contracts.");
    var packagedCountLinks = new LaravelDotnet.Pagination.LengthAwarePaginator<int>(new[] { 2 }, 3, 1, 2).LinkCollection();
    if (!Equals(packagedCountLinks[0]["page"], 1L) || !Equals(packagedCountLinks[^1]["page"], 3L)) throw new Exception("Packaged count-aware links lost page metadata.");
    var packagedSimplePage = new LaravelDotnet.Pagination.Paginator<int>(new[] { 3, 4, 5 }, 2, 2);
    if (!packagedSimplePage.HasMorePages || packagedSimplePage.Count != 2 || packagedSimplePage.NextPageUrl != "/?page=3" || packagedSimplePage.FirstItem != 3) throw new Exception("Packaged simple paginator lost look-ahead metadata.");
    var packagedProcessResult = await new ConsoleProcessHelper().MustRunAsync(TextWriter.Null, new ConsoleProcess("dotnet", new[] { "--version" }, timeout: TimeSpan.FromSeconds(20)));
    if (!packagedProcessResult.IsSuccessful || string.IsNullOrWhiteSpace(packagedProcessResult.StandardOutput)) throw new Exception("Packaged console process lost owned execution or captured output.");
    var packagedDebugFormatter = new ConsoleDebugFormatter();
    if (!packagedDebugFormatter.Start("import", "command").Contains(" RUN ") || !packagedDebugFormatter.Progress("import", "chunk").Contains(" OUT ") || !packagedDebugFormatter.Stop("import", "done", true).Contains(" RES ")) throw new Exception("Packaged debug formatter lost session markers.");
    if (ConsoleFormatterHelper.FormatSection("cli", "ready") != "<info>[cli]</info> ready" || ConsoleFormatterHelper.FormatBlock("done", "info") != "<info> done </info>" || ConsoleFormatterHelper.Truncate("日本語", 4) != "日本...") throw new Exception("Packaged formatter helper lost markup or wide truncation.");
    using (var packagedCursorBuffer = new StringWriter())
    {
        var packagedCursor = new ConsoleCursor(packagedCursorBuffer, () => (6, 17));
        packagedCursor.SavePosition().MoveToPosition(6, 16).ClearLineAfter().RestorePosition();
        if (packagedCursorBuffer.ToString() != "\u001b7\u001b[17;6H\u001b[K\u001b8" || packagedCursor.GetCurrentPosition() != (6, 17)) throw new Exception("Packaged cursor controls lost sequences or host coordinates.");
    }
    using (var packagedIndicatorBuffer = new StringWriter { NewLine = "\n" })
    {
        var packagedIndicator = new ConsoleProgressIndicator(packagedIndicatorBuffer);
        packagedIndicator.Start("Working"); packagedIndicator.Advance(); packagedIndicator.Finish("Done");
        if (packagedIndicatorBuffer.ToString() != " Working\n Done\n\n" || packagedIndicator.IsStarted || !packagedIndicator.IsFinished) throw new Exception("Packaged indeterminate progress lost plain output or final state.");
    }
    using (var packagedStyleProgressBuffer = new StringWriter { NewLine = "\n" })
    {
        using var packagedStyleProgress = new OutputStyle(packagedStyleProgressBuffer) { UseShadedProgressCharacters = false };
        packagedStyleProgress.ProgressStart(2, "%current%/%max%"); packagedStyleProgress.ProgressAdvance(2); packagedStyleProgress.ProgressFinish();
        if (!packagedStyleProgressBuffer.ToString().Contains("2/2\n\n")) throw new Exception("Packaged retained style progress lost completion spacing.");
        if (!packagedStyleProgress.ProgressIterate(new[] { "one", "two" }, format: "%current%/%max%").SequenceEqual(new[] { "one", "two" })) throw new Exception("Packaged style progress iteration lost values.");
    }
    using (var packagedTreeBuffer = new StringWriter { NewLine = "\n" })
    {
        var packagedTreeRoot = new ConsoleTreeNode("Root").AddChild("Child");
        using var packagedConsoleTree = ConsoleTree.CreateTree(packagedTreeBuffer, packagedTreeRoot, style: ConsoleTreeStyle.BoxDouble());
        packagedConsoleTree.Render();
        if (packagedTreeBuffer.ToString() != "Root\n╚═ Child\n" || packagedTreeRoot.Count != 1) throw new Exception("Packaged tree models or branch styles changed.");
        using var packagedTreeStyle = new OutputStyle(packagedTreeBuffer);
        packagedTreeStyle.Tree(new Dictionary<string, object?> { ["Branch"] = new[] { "Leaf" } }, "Application");
        if (!packagedTreeBuffer.ToString().Contains("Application\n└── Branch\n    └── Leaf\n")) throw new Exception("Packaged style-guide trees lost nested values.");
    }
    using (var styleTableBuffer = new StringWriter { NewLine = "\n" })
    {
        using var styleTables = new OutputStyle(styleTableBuffer);
        styleTables.Table(new[] { "Name" }, new[] { new[] { "Ada" } });
        styleTables.DefinitionList("Application", new Dictionary<string, object?> { ["Version"] = "1.0" });
        var configuredStyleTable = styleTables.CreateTable().SetHeaders(new[] { "Live" }).SetRows(new[] { new[] { "value" } });
        configuredStyleTable.Render();
        if (!styleTableBuffer.ToString().Contains("Ada") || !styleTableBuffer.ToString().Contains("Application") || !styleTableBuffer.ToString().Contains("Version") || configuredStyleTable.Style.CellHeaderFormat != "<info>%s</info>") throw new Exception("Packaged style-guide table helpers changed.");
    }
    using (var styledMessageBuffer = new StringWriter { NewLine = "\n" })
    {
        using var styledMessages = new OutputStyle(styledMessageBuffer, () => 40, windowsPlatform: false);
        styledMessages.Title("Import"); styledMessages.Listing(new[] { "one", "two" }); styledMessages.Success("Done"); styledMessages.OutlineError("Retry");
        var styledMessageText = styledMessageBuffer.ToString();
        if (!styledMessageText.Contains("Import\n======\n") || !styledMessageText.Contains(" * one\n * two\n") || !styledMessageText.Contains("[OK] Done") || !styledMessageText.Contains("┌─ ❌ Error")) throw new Exception("Packaged styled messages lost headings, lists, background blocks or outlines.");
    }
    using (var terminalQuestionBuffer = new StringWriter { NewLine = "\n" })
    using (var terminalQuestionKeys = new StringReader("ap\t\nF\t,A\t\nprivate\n"))
    {
        var terminalQuestions = new ConsoleComponents(terminalQuestionBuffer) { QuestionInput = new ConsoleTerminalQuestionInput(terminalQuestionKeys, terminalQuestionBuffer) };
        if (await terminalQuestions.AskWithCompletionAsync("Fruit", new[] { "apple", "apricot" }) != "apple") throw new Exception("Packaged terminal completion did not accept the suggestion.");
        var selectedTerminalQuestions = (object?[])(await terminalQuestions.ChoiceAsync("Services", new[] { "Acme", "Foo" }, multiple: true))!;
        if (!selectedTerminalQuestions.SequenceEqual(new object?[] { "Foo", "Acme" })) throw new Exception("Packaged terminal multiselect lost context.");
        if (await terminalQuestions.SecretAsync("Password", fallback: false) != "private" || terminalQuestionBuffer.ToString().Contains("private")) throw new Exception("Packaged terminal secret echoed its answer.");
    }
    using (var questionBuffer = new StringWriter { NewLine = "\n" })
    using (var questionReader = new StringReader("Ada\nyes\nsecond\nprivate\n"))
    {
        var questions = new ConsoleComponents(questionBuffer) { Input = questionReader };
        if (await questions.AskAsync("Name") != "Ada" || !await questions.ConfirmAsync("Proceed")) throw new Exception("Packaged component text/confirmation questions changed.");
        var choices = new Dictionary<string, object?> { ["first"] = "First", ["second"] = "Second" };
        if (!Equals(await questions.ChoiceAsync("Choose", choices), "second")) throw new Exception("Packaged associative component choices lost keys.");
        if (await questions.SecretAsync("Password", fallback: false) != "private" || questionBuffer.ToString().Contains("private")) throw new Exception("Packaged component secrets changed.");
        questions.InputState.IsInteractive = false;
        if (await questions.AskWithCompletionAsync("Fruit", new[] { "apple" }, "apple") != "apple") throw new Exception("Packaged component completion defaults changed.");
        questionBuffer.Write("still open");
    }
    using (var taskComponentBuffer = new StringWriter { NewLine = "\n" })
    {
        var taskComponent = new ConsoleTaskComponent(taskComponentBuffer, () => 40, basePath: "/app");
        taskComponent.Render("Import [/app/users].", () => ConsoleTaskResult.Skipped);
        if (!taskComponentBuffer.ToString().StartsWith("  Import [users] ", StringComparison.Ordinal) || !taskComponentBuffer.ToString().EndsWith(" SKIPPED\n", StringComparison.Ordinal)) throw new Exception("Packaged task rendering or mutators changed.");
        taskComponentBuffer.GetStringBuilder().Clear();
        await taskComponent.RenderAsync("Async", _ => ValueTask.FromResult(ConsoleTaskResult.Success));
        if (!taskComponentBuffer.ToString().EndsWith(" DONE\n", StringComparison.Ordinal) || ConsoleTaskComponent.FormatRunTime(TimeSpan.FromSeconds(61)) != "1m 1s") throw new Exception("Packaged async task or runtime formatting changed.");
        if (!Equals(ConsoleComponentMutators.EnsureNoPunctuation(42), 42) || !Equals(ConsoleComponentMutators.EnsurePunctuation("done!"), "done!")) throw new Exception("Packaged component scalar transformations changed.");
    }
    using (var tableRenderBuffer = new StringWriter { NewLine = "\n" })
    {
        var tableCommand = new Command(); tableCommand.SetOutput(tableRenderBuffer);
        tableCommand.Table(new[] { "Name" }, new[] { new[] { "Ada" } }, "box");
        if (tableRenderBuffer.ToString() != "┌──────┐\n│ Name │\n├──────┤\n│ Ada  │\n└──────┘\n") throw new Exception("Packaged command table rendering changed.");
        tableRenderBuffer.GetStringBuilder().Clear();
        var tableArrayableRows = new Collection(new Dictionary<string,object?> { ["person"] = new Collection(new Dictionary<string,object?> { ["name"] = "Ada" }) });
        tableCommand.Table(new[] { "Name" }, tableArrayableRows, ConsoleTable.GetStyleDefinition("box").Clone(), new Dictionary<int,string>());
        if (tableRenderBuffer.ToString() != "┌──────┐\n│ Name │\n├──────┤\n│ Ada  │\n└──────┘\n") throw new Exception("Packaged command table array conversion changed.");
        tableRenderBuffer.GetStringBuilder().Clear();
        using var tableRenderOutput = new OutputStyle(tableRenderBuffer) { Decorated = true };
        var tableSections = new ConsoleSections(tableRenderOutput, () => 80); using var tableSection = tableSections.CreateSection();
        var renderedTable = new ConsoleTable(tableSection).SetHeaders(new[] { "A" }).SetRows(new[] { new[] { "one" } });
        renderedTable.Render(); renderedTable.AppendRow(new[] { "two" });
        if (!tableSection.Content.Contains("two") || !tableRenderBuffer.ToString().Contains("\u001b[")) throw new Exception("Packaged section table appends changed.");
    }
    using (var channelOut = new StringWriter { NewLine = "\n" })
    using (var channelError = new StringWriter { NewLine = "\n" })
    using (var channels = new BufferedConsoleOutput(channelOut, channelError, decorated: false))
    {
        if (ReferenceEquals(channels.Formatter, channels.ErrorOutput.Formatter)) throw new Exception("Packaged error formatter was not cloned.");
        channels.WriteLine("<info>stdout</info>"); channels.ErrorOutput.WriteLine("stderr"); channels.Section().WriteLine("section");
        if (channels.Fetch() != "stdout\n" || channels.Fetch() != "" || channelOut.ToString() != "stdout\nsection\n" || channelError.ToString() != "stderr\n") throw new Exception("Packaged buffered console channels changed.");
        var channelFormatter = new ConsoleFormatter(); channels.Formatter = channelFormatter;
        if (!ReferenceEquals(channelFormatter, channels.ErrorOutput.Formatter)) throw new Exception("Packaged channel formatter setter lost identity.");
        using var memoryOutput = new BufferedOutput(); memoryOutput.NewLine = "\n"; memoryOutput.WriteLine("<info>memory</info>");
        if (memoryOutput.Fetch() != "memory\n" || memoryOutput.Fetch() != "") throw new Exception("Packaged memory output fetch changed.");
    }
    var tableModelCellStyle = new ConsoleTableCellStyle(foreground: "red", alignment: ConsoleTableAlignment.Center, cellFormat: "[%s]");
    var tableModelCell = new ConsoleTableCell(12.5, rowSpan: 2, columnSpan: 3, style: tableModelCellStyle);
    if (tableModelCell.ToString() != "12.5" || tableModelCell.RowSpan != 2 || tableModelCell.ColumnSpan != 3 || !ReferenceEquals(tableModelCell.Style, tableModelCellStyle) || tableModelCellStyle.Padding != ConsoleTablePadding.Both) throw new Exception("Packaged table cell value, spans or alignment changed.");
    var tableModelSnapshot = tableModelCellStyle.GetOptions(); tableModelSnapshot["fg"] = "changed";
    if (tableModelCellStyle.Foreground != "red" || tableModelCellStyle.GetTagOptions().ContainsKey("align") || new ConsoleTableSeparator().ToString() != "") throw new Exception("Packaged cell option snapshots, tag filtering or separator values changed.");
    var tableModelStyle = new ConsoleTableStyle().SetPaddingCharacter("0").SetHorizontalBorderCharacters("═").SetVerticalBorderCharacters("║", "│");
    var tableModelClone = tableModelStyle.Clone().SetDefaultCrossingCharacter("*");
    if (tableModelStyle.CrossingCharacter != "+" || tableModelClone.CrossingCharacter != "*" || !tableModelStyle.BorderCharacters.SequenceEqual(new[] { "═", "║", "═", "│" })) throw new Exception("Packaged table style clone or border ordering changed.");
    if (formatter.Format(tableModelCell) != "12.5" || formatter.Format(new PackagedIterableTableCell()) != "green") throw new Exception("Packaged formatter lost string-convertible cells or iterable string values.");
    using (var progressBuffer = new StringWriter { NewLine = "\n" })
    {
        var command = new Command(); command.SetOutput(progressBuffer);
        IReadOnlyDictionary<string, string> rows = new Dictionary<string, string> { ["first"] = "a", ["second"] = "b" }; var observed = new List<string>();
        if (!ReferenceEquals(rows, command.WithProgressBar(rows, (value, bar, key) => observed.Add(key + ":" + value + ":" + bar.Progress))) || !observed.SequenceEqual(new[] { "first:a:0", "second:b:1" }) || !progressBuffer.ToString().Contains("2/2")) throw new Exception("Packaged progress callbacks lost collection identity, keys or completion.");
        progressBuffer.GetStringBuilder().Clear();
        using var progressOutput = new OutputStyle(progressBuffer) { Decorated = true }; var sections = new ConsoleSections(progressOutput, () => 80);
        using var left = sections.CreateSection(); using var right = sections.CreateSection(); left.MaxHeight = 1;
        using var firstBar = new ConsoleProgressBar(left, 2, 0, terminalWidth: () => 80); using var secondBar = new ConsoleProgressBar(right, 1, 0, terminalWidth: () => 80);
        firstBar.SetFormat("%current%/%max%"); secondBar.SetFormat("%current%/%max%"); firstBar.Start(); secondBar.Start();
        ConsoleProgressBar.PauseAll(); try { firstBar.Advance(); } finally { ConsoleProgressBar.ResumeAll(); }
        secondBar.Finish(); firstBar.Finish();
        if (left.Content.Contains("\u001b]9;") || right.Content.Contains("\u001b]9;") || !progressBuffer.ToString().Contains("\u001b]9;4;0;0\u001b\\")) throw new Exception("Packaged progress taskbar sequences corrupted retained section content or lost reset.");
        left.Overwrite("done"); if (left.Content != "done\n" || left.VisibleContent != "done\n") throw new Exception("Packaged section overwrite or viewport changed.");
    }
    if (ConsoleHelper.Length("e\u0301") != 1 || ConsoleHelper.Width("日本") != 4 || ConsoleHelper.Substring("a\r\nb", 1, 1) != "\r\n" || ConsoleHelper.SubstringToWidth("日本語", 3) != "日" || ConsoleHelper.FormatTime(61, 2) != "1 min, 1 s" || ConsoleHelper.FormatMemory(-1536) != "-1 KiB") throw new Exception("Packaged display measurements or progress values changed.");
    var legacyBytes = new byte[] { 0x82, 0xa0, 0x82, 0xa2 }; var legacyEncoding = System.Text.CodePagesEncodingProvider.Instance.GetEncoding(932);
    if (ConsoleHelper.Length(legacyBytes, legacyEncoding) != 2 || !ConsoleHelper.Substring(legacyBytes, 1, 1, legacyEncoding).SequenceEqual(new byte[] { 0x82, 0xa2 })) throw new Exception("Packaged local legacy-encoding slices changed.");
    if (ConsoleHelper.RemoveDecoration(formatter, "\u001b[32m<info>plain</info>\u001b[39m") != "plain") throw new Exception("Packaged decoration removal changed.");
    using (var thresholdBuffer = new StringWriter { NewLine = "\n" })
    {
        var messages = new PackagedMessageVerbosityCommand(); messages.SetOutput(thresholdBuffer);
        messages.Info("hidden"); messages.Info("visible", "quiet"); messages.Restore("normal"); messages.Line("restored", "info");
        if (thresholdBuffer.ToString() != "visible\nrestored\n" || messages.GetOutput().Verbosity != ConsoleVerbosity.Normal) throw new Exception("Packaged command message defaults changed writer verbosity or ignored aliases.");
    }
    using (var helperBuffer = new StringWriter { NewLine = "\n" })
    {
        var messages = new Command(); messages.SetOutput(helperBuffer);
        messages.Comment("comment"); messages.Question("question"); messages.Error("error"); messages.Warn("warning"); messages.Alert("日本");
        if (!ReferenceEquals(messages.NewLine(0), messages) || !messages.GetOutput().Formatter.HasStyle("warning") || helperBuffer.ToString() != "comment\nquestion\nerror\nwarning\n**************\n*     日本     *\n**************\n\n") throw new Exception("Packaged message styles, alert length or fluent blank lines changed.");
    }
    if (formatter.Format("<info>green</info> \\<literal\\>") != "green <literal>" || formatter.FormatAndWrap("日本語", 4) != "日本\n語") throw new Exception("Packaged markup or embedded Unicode width tables changed.");
    formatter.Decorated = true;
    if (formatter.Format("<info>green</info>") != "\u001b[32mgreen\u001b[39m") throw new Exception("Packaged formatter decoration changed.");
    formatter.SetStyle("custom", new ConsoleFormatStyle("red", colorMode: ConsoleColorMode.Ansi4));
    var formatterCopy = formatter.Clone();
    ((ConsoleFormatStyle)formatter.GetStyle("custom")).SetForeground("blue");
    if (formatterCopy.Format("<custom>x</custom>") == formatter.Format("<custom>x</custom>")) throw new Exception("Packaged formatter clone shared named styles.");
    if (formatStyle.Apply("text") != "\u001b[38;5;210;48;5;146;1;4mtext\u001b[39;49;22;24m") throw new Exception("Packaged RGB quantization or ordered style codes changed.");
    var copyStyle = formatStyle.Clone(); copyStyle.SetForeground("red");
    try { formatStyle.SetOption("bad"); throw new Exception("Packaged invalid style option was accepted."); }
    catch (ArgumentException) { }
    if (formatStyle.Apply("text") == copyStyle.Apply("text")) throw new Exception("Packaged clone shared style mutation.");
    var styleVariables = new[] { "COLORTERM", "TERM", "TERMINAL_EMULATOR", "KONSOLE_VERSION", "IDEA_INITIAL_DIRECTORY" };
    var previousStyleEnvironment = styleVariables.ToDictionary(name => name, Environment.GetEnvironmentVariable);
    try
    {
        using var styleEnvironment = System.Text.Json.JsonDocument.Parse(Convert.FromBase64String("@STYLE_ENVIRONMENT_FIXTURE@"));
        foreach (var row in styleEnvironment.RootElement.EnumerateArray())
        {
            foreach (var name in styleVariables) Environment.SetEnvironmentVariable(name, null);
            var variables = row.GetProperty("variables");
            if (variables.ValueKind == System.Text.Json.JsonValueKind.Object)
                foreach (var variable in variables.EnumerateObject()) Environment.SetEnvironmentVariable(variable.Name, variable.Value.GetString());
            var autoStyle = new ConsoleFormatStyle("#123").SetHref("url");
            if (autoStyle.ColorMode.ToString() != row.GetProperty("mode").GetString() || autoStyle.Apply("X") != row.GetProperty("output").GetString()) throw new Exception("Packaged default color mode or hyperlink detection changed.");
            Environment.SetEnvironmentVariable("TERMINAL_EMULATOR", "JetBrains-JediTerm");
            if (autoStyle.Apply("X") != row.GetProperty("sticky").GetString()) throw new Exception("Packaged style did not retain its first hyperlink capability result.");
        }
    }
    finally { foreach (var previous in previousStyleEnvironment) Environment.SetEnvironmentVariable(previous.Key, previous.Value); }
    Console.WriteLine("Verified packaged command metadata, scoped class calls, silent output, typed input, real pre-fed choices, output state and ANSI styles.");
    await VerifyPackagedConsoleApplicationAsync();
}
static async Task VerifyPackagedConsoleApplicationAsync()
{
    using var services = new ServiceCollection().AddScoped<PackagedConsoleMarker>().AddLaravelCommand<PackagedApplicationCommand>().AddLaravelCommand<PackagedNamedCaller>().AddLaravelCommand<PackagedTreeRoot>().AddLaravelCommand<PackagedTreeLeaf>().BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    await using var scope = services.CreateAsyncScope(); var application = scope.ServiceProvider.GetRequiredService<ConsoleApplication>();
    application.Invocation = "packaged-app"; application.Shell = ""; application.Resolve<PackagedApplicationCommand>(); application.Resolve<PackagedNamedCaller>();
    if (!ReferenceEquals(application.Get("package:echo"), application.Get("pkg:echo"))) throw new Exception("Packaged aliases resolved different commands.");
    if (await application.CallAsync("pkg:echo \"hello world\"") != 9 || application.Output() != "hello world" + Environment.NewLine || application.Output() != "") throw new Exception("Packaged application lost tokenization, status or destructive output fetch.");
    using (var suppliedCapture = new BufferedOutput())
    {
        if (await application.CallAsync("pkg:echo supplied", output: suppliedCapture) != 9 || application.Output() != "supplied" + Environment.NewLine || application.Output() != "") throw new Exception("Packaged application did not fetch a supplied output buffer.");
    }
    if (await application.CallAsync<PackagedApplicationCommand>(new Dictionary<string, object?> { ["word"] = "typed" }) != 9 || application.Output() != "typed" + Environment.NewLine) throw new Exception("Packaged typed application call failed.");
    if (await application.CallAsync("package:call") != 9 || application.Output() != "nested" + Environment.NewLine) throw new Exception("Packaged nested named call failed.");
    if (await application.CallAsync("pkg:echo --version") != 0 || application.Output() != "Laravel Framework 1.0.0" + Environment.NewLine) throw new Exception("Packaged application version dispatch failed.");
    if (await application.CallValuesAsync("package:echo", new Dictionary<string, object?> { ["--version"] = false }) != 0 || application.Output() != "Laravel Framework 1.0.0" + Environment.NewLine) throw new Exception("Packaged structured version presence differs from native input.");
    if (await application.CallValuesAsync("package:echo", new Dictionary<string, object?> { ["--version"] = true, ["--quiet"] = false }) != 0 || application.Output() != "") throw new Exception("Packaged raw quiet presence lost precedence.");
    if (await application.CallTokensAsync("package:echo", new[] { "--help" }) != 0 || !application.Output().Contains("Usage:", StringComparison.Ordinal)) throw new Exception("Packaged token help dispatch executed the handler.");
    foreach (var format in new[] { "txt", "json", "xml", "md", "rst" })
    {
        if (await application.CallAsync("help package:echo --format=" + format) != 0) throw new Exception("Packaged help failed: " + format);
        var help = application.Output();
        if (!help.Contains("package:echo", StringComparison.Ordinal)) throw new Exception("Packaged descriptor omitted the command: " + format);
        if (format == "json") { using var document = System.Text.Json.JsonDocument.Parse(help); if (document.RootElement.GetProperty("name").GetString() != "package:echo") throw new Exception("Packaged JSON help is invalid."); }
        if (format == "xml" && System.Xml.Linq.XDocument.Parse(help).Root?.Attribute("name")?.Value != "package:echo") throw new Exception("Packaged XML help is invalid.");
        if (format == "rst" && !help.Contains("cafe ri ben yu (C)", StringComparison.Ordinal)) throw new Exception("Packaged RST lost the Symfony ASCII tables or native ICU assets.");
    }
    if (await application.CallAsync("list package --format=json --short") != 0) throw new Exception("Packaged command listing failed.");
    using (var list = System.Text.Json.JsonDocument.Parse(application.Output()))
        if (!list.RootElement.GetProperty("commands").EnumerateArray().Select(command => command.GetProperty("name").GetString()).SequenceEqual(new[] { "package:call", "package:echo" })) throw new Exception("Packaged namespace listing is incorrect.");
    var parameters = new Dictionary<string, object?> { ["--shell"] = "fish", ["--input"] = new[] { "packaged-app", "pkg:echo", "r" }, ["--current"] = "2", ["--api-version"] = "2" };
    if (await application.CallValuesAsync("_complete", parameters) != 0 || application.Output() != ":directories\nready\tdescription") throw new Exception("Packaged completion lost callbacks, paths or Fish framing.");
    parameters["--shell"] = "zsh"; parameters["--input"] = new[] { "packaged-app", "package:echo", "--mode=" };
    if (await application.CallValuesAsync("_complete", parameters) != 0 || application.Output() != "fast\nsafe\n") throw new Exception("Packaged option completion failed.");
    if (await application.CallAsync("completion bash") != 0 || !application.Output().Contains("_sf_packaged-app()", StringComparison.Ordinal)) throw new Exception("Packaged completion script is missing.");
    application.Resolve<PackagedTreeRoot>(); application.Resolve<PackagedTreeLeaf>();
    if (await application.CallAsync("package:tree --scope=parent leaf child") != 23 || application.Output() != "child" + Environment.NewLine || application.CommandChain is not null) throw new Exception("Packaged runtime tree dispatch or chain cleanup failed.");
    if (await application.CallValuesAsync("package:tree", new Dictionary<string, object?> { ["--scope"] = "parent", ["0"] = "leaf", ["1"] = "structured" }) != 23 || application.Output() != "structured" + Environment.NewLine || application.CommandChain is not null) throw new Exception("Packaged structured tree dispatch failed.");
    application.Add(new PackagedVerbosityCommand());
    if (await application.CallAsync("package:verbosity --quiet") != 0 || application.Output() != "quiet" + Environment.NewLine) throw new Exception("Packaged quiet threshold failed.");
    if (await application.CallAsync("package:verbosity -vvv") != 0 || application.Output() != "quiet" + Environment.NewLine + "debug" + Environment.NewLine) throw new Exception("Packaged debug threshold failed.");
    if (await application.CallAsync("package:verbosity --silent") != 0 || application.Output() != "") throw new Exception("Packaged silent threshold failed.");
    var priorShellVerbosity = Environment.GetEnvironmentVariable("SHELL_VERBOSITY");
    try
    {
        Environment.SetEnvironmentVariable("SHELL_VERBOSITY", " 3.9suffix");
        if (await application.CallAsync("package:verbosity") != 0 || application.Output() != "quiet" + Environment.NewLine + "debug" + Environment.NewLine || Environment.GetEnvironmentVariable("SHELL_VERBOSITY") != " 3.9suffix") throw new Exception("Packaged shell verbosity parsing or environment isolation failed.");
    }
    finally { Environment.SetEnvironmentVariable("SHELL_VERBOSITY", priorShellVerbosity); }
    application.Add(new PackagedOptionDefaultsCommand());
    if (await application.CallValuesAsync("package:defaults", new Dictionary<string, object?> { ["--name"] = "default-name", ["--force"] = false }) != 0 || application.Output() != "defaults" + Environment.NewLine) throw new Exception("Packaged explicitly supplied default options counted as changes.");
    if (await application.CallAsync("package:defaults --force") != 1 || application.Output() != "changed" + Environment.NewLine) throw new Exception("Packaged changed option was not detected.");
    application.Add(new PackagedNoninteractivePrompt()); application.Add(new PackagedRequiredPrompt());
    using (var untouched = new StringReader("yes\nunused\n"))
    {
        if (await application.CallValuesAsync("package:prompt", new Dictionary<string, object?> { ["--no-interaction"] = false }, input: untouched) != 0 || application.Output() != "fallback|<null>" + Environment.NewLine || untouched.ReadToEnd() != "yes\nunused\n") throw new Exception("Packaged noninteractive defaults consumed input or ignored raw flag presence.");
    }
    try { await application.CallAsync("package:required --quiet"); throw new Exception("Packaged quiet missing argument was accepted."); }
    catch (CommandInputException error) when (error.Message == "Not enough arguments (missing: \"name\").") { }
    if (application.Output() != "") throw new Exception("Packaged quiet missing-input validation emitted output.");
    application.Add(new PackagedSelectPrompt());
    using (var selectionInput = new StringReader("2\nNone,A\nuntouched\n"))
    {
        if (await application.CallAsync("package:select", input: selectionInput) != 0 || !application.Output().EndsWith("2|a|1" + Environment.NewLine, StringComparison.Ordinal) || selectionInput.ReadToEnd() != "untouched\n") throw new Exception("Packaged typed selections, optional None or original answer positions changed.");
    }
    application.Add(new PackagedSelectDefault());
    using (var selectionInput = new StringReader("untouched\n"))
    {
        if (await application.CallAsync("package:select-default --no-interaction", input: selectionInput) != 0 || application.Output() != "2" + Environment.NewLine || selectionInput.ReadToEnd() != "untouched\n") throw new Exception("Packaged noninteractive keyed selection default changed.");
    }
    application.Add(new PackagedConfirmationPrompt());
    using (var confirmationInput = new StringReader("YeS\nuntouched\n"))
    {
        if (await application.CallAsync("package:confirm", input: confirmationInput) != 0 || !application.Output().EndsWith("yes" + Environment.NewLine, StringComparison.Ordinal) || confirmationInput.ReadToEnd() != "untouched\n") throw new Exception("Packaged confirmation normalization or reader ownership changed.");
    }
    using (var confirmationInput = new StringReader("untouched\n"))
    {
        if (await application.CallAsync("package:confirm --no-interaction", input: confirmationInput) != 0 || application.Output() != "no" + Environment.NewLine || confirmationInput.ReadToEnd() != "untouched\n") throw new Exception("Packaged disabled confirmation did not preserve the false default.");
    }
    Console.WriteLine("Verified packaged application aliases, typed/string/named calls, five descriptors, Unicode ASCII assets, namespaces, verbosity, option defaults, prompts, typed selections, confirmations and real completion protocols.");
}
static void VerifyPackagedDatabaseUnitContracts()
{
    using var database = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"); database.Open();
    var queue = new PackagedDatabaseUnitQueue(database); queue.CreateRepository();
    if (queue.Record().Keys.Last() != "payload") throw new Exception("Packaged database record lost payload-last ordering.");
    try { queue.PushCommand(new PackagedSqsCommand { Value = "\uD800" }, "encoding"); throw new Exception("Packaged JSON command silently replaced malformed text."); }
    catch (InvalidPayloadException error) { if (error.Value is null || error.InnerException is null || !error.Message.Contains("encoding") || queue.Size("encoding") != 0) throw new Exception("Packaged encoding failure lost context or published a row."); }
    if (queue.Pop() is not null) throw new Exception("Packaged empty reservation returned a job.");
    queue.Push("handler", new[] { "日本語 😀" }); var job = queue.Pop() ?? throw new Exception("Packaged reservation lost the valid job.");
    if (((object?[])job.Payload["data"]!)[0]?.ToString() != "日本語 😀") throw new Exception("Packaged Unicode payload did not round-trip.");
    job.Delete();
    if (queue.Pop() is not null || queue.MetadataReads != 2) throw new Exception("Packaged reservations failed to cache provider metadata.");
}
static void VerifyPackagedQueueExceptions()
{
    var job = new PackagedExceptionJob(); var attempts = MaxAttemptsExceededException.ForJob(job); var timeout = TimeoutExceededException.ForJob(job);
    if (attempts.Message != "packaged-job has been attempted too many times." || timeout.Message != "packaged-job has timed out." || !ReferenceEquals(attempts.Job, job) || !ReferenceEquals(timeout.Job, job))
        throw new Exception("Packaged queue exception factories lost their message or job identity.");
    if (timeout is not MaxAttemptsExceededException || MaxAttemptsExceededException.ForJob<PackagedCustomAttemptsException>(job).GetType() != typeof(PackagedCustomAttemptsException) ||
        TimeoutExceededException.ForJob<PackagedCustomTimeoutException>(job).GetType() != typeof(PackagedCustomTimeoutException)) throw new Exception("Packaged queue exception families or typed factories changed.");
    using var services = new ServiceCollection().AddLaravelQueues().BuildServiceProvider(); using var scope = services.CreateScope();
    var worker = scope.ServiceProvider.GetRequiredService<Worker>(); worker.KillOnTimeout = false;
    try { worker.HandleJobTimeout("sync", "default", job, new() { Timeout = 0 }); throw new Exception("A non-killing packaged timeout was not thrown."); }
    catch (TimeoutExceededException error) { if (error is not MaxAttemptsExceededException || !ReferenceEquals(job, error.Job) || !job.HasFailed) throw new Exception("The packaged timeout lost worker failure/family behavior."); }
}
static async Task VerifyPackagedQueueCommitPolicyAsync()
{
    VerifyPackagedQueueExceptions();
    VerifyPackagedConsoleSignatures();
    await VerifyPackagedConsoleCommandsAsync();
    await VerifyPackagedWorkerSignalsAsync();
    await VerifyPackagedQueueWorkCommandAsync();
    VerifyPackagedDatabaseUnitContracts();
    using var database = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"); database.Open(); var trace = new List<string>();
    using var services = new ServiceCollection().AddSingleton(trace).AddLaravelDatabaseQueue(_ => database,
        _ => new RegisteredQueueCommandCodec().RegisterJson<PackagedCommitContractCommand>("commit-contract"), afterCommit: true).BuildServiceProvider(validateScopes: true);
    using var scope = services.CreateScope(); var provider = scope.ServiceProvider;
    var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository();
    using (var transaction = new System.Transactions.TransactionScope(System.Transactions.TransactionScopeAsyncFlowOption.Enabled))
    {
        queue.PushCommand(new PackagedCommitContractCommand { Message = "before", AfterCommit = false });
        queue.PushCommand(new PackagedCommitContractCommand { Message = "after" });
        if (queue.Size() != 1) throw new Exception("The packaged marker contract lost its explicit before-commit override.");
        transaction.Complete();
    }
    await provider.GetRequiredService<QueueTransactions>().Completion;
    if (queue.Size() != 2) throw new Exception("The packaged marker contract did not defer until commit.");
    var worker = provider.GetRequiredService<Worker>();
    await worker.RunNextJobAsync("database", "default", new() { Sleep = 0 });
    await worker.RunNextJobAsync("database", "default", new() { Sleep = 0 });
    if (queue.Size() != 0 || !trace.SequenceEqual(new[] { "before", "after" })) throw new Exception("Packaged commit-policy jobs failed durable worker delivery.");
}
static ServiceProvider PackagedProcessListenerServices(Microsoft.Data.Sqlite.SqliteConnection connection)
    => new ServiceCollection().AddLaravelDatabaseQueue(_ => connection,
        _ => new RegisteredQueueCommandCodec().RegisterJson<PackagedProcessListenerCommand>("process-listener")).BuildServiceProvider(validateScopes: true);
static ServiceProvider PackagedWorkCommandServices(Microsoft.Data.Sqlite.SqliteConnection connection)
    => new ServiceCollection().AddLaravelDatabaseQueue(_ => connection,
        _ => new RegisteredQueueCommandCodec().RegisterJson<PackagedWorkCommandItem>("work-command")).BuildServiceProvider(validateScopes: true);
if (args.Length == 3 && args[0] == "--queue-work-child")
{
    using var database = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + args[1] + ";Pooling=False"); database.Open();
    using var services = PackagedWorkCommandServices(database); using var scope = services.CreateScope(); var provider = scope.ServiceProvider;
    var worker = provider.GetRequiredService<Worker>(); worker.FlushStickyConnections = args[2] == "daemon";
    var options = QueueWorkCommandOptions.FromOptions(new Dictionary<string, object?> {
        ["connection"] = "database", ["--queue"] = "command queue", ["--name"] = "packaged-work-command", ["--once"] = args[2] == "once",
        ["--stop-when-empty"] = true, ["--sleep"] = "0", ["--timeout"] = "0", ["--memory"] = "0", ["--json"] = true });
    if (await provider.GetRequiredService<QueueWorkCommand>().ExecuteAsync(options) != 0 || worker.Name != "packaged-work-command") throw new Exception("Packaged command dispatch lost its exit status or worker name.");
    if (LaravelDotnet.Database.DatabaseConnectionState.HasModifiedRecords(database) != (args[2] == "once")) throw new Exception("Packaged command lost opt-in scoped modification-state reset.");
    return;
}
static async Task VerifyPackagedQueueWorkCommandAsync()
{
    var databasePath = Path.GetTempFileName(); var tracePath = Path.GetTempFileName();
    try
    {
        using var database = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + databasePath + ";Pooling=False"); database.Open();
        using var services = PackagedWorkCommandServices(database); using var scope = services.CreateScope(); var provider = scope.ServiceProvider;
        var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository();
        queue.PushCommand(new PackagedWorkCommandItem { TracePath = tracePath, Message = "first" }, "command queue");
        queue.PushCommand(new PackagedWorkCommandItem { TracePath = tracePath, Message = "second" }, "command queue");
        foreach (var mode in new[] { "once", "daemon" })
        {
            var stdout = new System.Text.StringBuilder(); var stderr = new System.Text.StringBuilder();
            var process = new QueueListenerProcess("dotnet", [System.Reflection.Assembly.GetExecutingAssembly().Location, "--queue-work-child", databasePath, mode], AppContext.BaseDirectory, TimeSpan.FromSeconds(15));
            var status = await process.RunAsync(value => (value.Stream == QueueListenerOutputStream.StandardOutput ? stdout : stderr).Append(value.Data));
            if (status != 0) throw new Exception("Fresh packaged queue work command failed: " + stderr);
            var logs = stdout.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(value => System.Text.Json.JsonDocument.Parse(value)).ToArray();
            try
            {
                if (!logs.Select(value => value.RootElement.GetProperty("status").GetString()).SequenceEqual(mode == "once" ? new[] { "starting", "success" } : new[] { "starting", "success", "stopped" }))
                    throw new Exception("Packaged command output lost one-job/daemon lifecycle states.");
                if (logs.Any(value => value.RootElement.GetProperty("connection").GetString() != "database" || value.RootElement.GetProperty("queue").GetString() != "command queue" || !value.RootElement.GetProperty("timestamp").TryGetDateTimeOffset(out _)))
                    throw new Exception("Packaged command output lost connection, queue or timestamp fields.");
                if (mode == "daemon" && (logs[^1].RootElement.GetProperty("reason").GetString() != "empty" || logs[^1].RootElement.GetProperty("exit_code").GetInt32() != 0))
                    throw new Exception("Packaged command output lost its stop reason or exit code.");
            }
            finally { foreach (var log in logs) log.Dispose(); }
            if (queue.Size("command queue") != (mode == "once" ? 1 : 0)) throw new Exception("Packaged one-job/daemon dispatch acknowledged the wrong number of jobs.");
        }
        var trace = File.ReadAllLines(tracePath).Select(value => value.Split('|')).ToArray();
        if (!trace.Select(value => value[1]).SequenceEqual(new[] { "first", "second" }) || trace.Any(value => int.Parse(value[0], System.Globalization.CultureInfo.InvariantCulture) == Environment.ProcessId || value[2] != "packaged-work-command"))
            throw new Exception("Packaged command lost fresh-process restoration, ordered delivery or worker naming.");
        Console.WriteLine("Verified fresh packaged queue work commands for one-job/daemon delivery, JSON output, naming, scoped state reset and acknowledgement.");
    }
    finally { File.Delete(databasePath); File.Delete(tracePath); }
}
if (args.Length > 2 && args[0] == "--listener-worker")
{
    Console.OutputEncoding = new System.Text.UTF8Encoding(false);
    var expected = new[] { "queue:work", "database", "--once", "--name=packaged-listener", "--queue=listener queue", "--backoff=0", "--memory=0", "--sleep=0", "--tries=1", "--force", "--env=packaged" };
    if (!args.Skip(2).SequenceEqual(expected)) throw new Exception("The packaged listener lost its worker argument vector.");
    using var database = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + args[1] + ";Pooling=False"); database.Open();
    using var services = PackagedProcessListenerServices(database); using var scope = services.CreateScope();
    var job = await scope.ServiceProvider.GetRequiredService<Worker>().RunNextJobAsync("database", "listener queue", new() { Sleep = 0 });
    if (job is null || !job.IsDeleted) throw new Exception("The packaged listener worker did not acknowledge its durable job.");
    Console.Write("worker output 日本語"); Console.Error.Write("worker error channel"); return;
}
static async Task VerifyPackagedProcessListenerAsync()
{
    var databasePath = Path.GetTempFileName(); var tracePath = Path.GetTempFileName();
    try
    {
        using var database = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + databasePath + ";Pooling=False"); database.Open();
        using var services = PackagedProcessListenerServices(database); using var scope = services.CreateScope();
        var queue = (DatabaseQueue)scope.ServiceProvider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository();
        queue.PushCommand(new PackagedProcessListenerCommand { TracePath = tracePath, Message = "restored" }, "listener queue");
        var output = new List<QueueListenerOutput>();
        var listener = new QueueListener(AppContext.BaseDirectory, "dotnet", [System.Reflection.Assembly.GetExecutingAssembly().Location, "--listener-worker", databasePath], memoryUsageMiB: () => 1)
        { OutputHandler = output.Add };
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await listener.ListenAsync("database", "listener queue", new() { Name = "packaged-listener", Environment = "packaged", Force = true, Memory = 0, Sleep = 0, Timeout = 10 }, cancellation.Token);
        var trace = File.ReadAllText(tracePath).Split('|');
        if (!listener.IsStopped || queue.Size("listener queue") != 0 || trace.Length != 2 || trace[1] != "restored" || int.Parse(trace[0], System.Globalization.CultureInfo.InvariantCulture) == Environment.ProcessId)
            throw new Exception("The packaged listener lost fresh-process restoration, acknowledgement or parent-memory stopping.");
        if (string.Concat(output.Where(value => value.Stream == QueueListenerOutputStream.StandardOutput).Select(value => value.Data)) != "worker output 日本語" ||
            string.Concat(output.Where(value => value.Stream == QueueListenerOutputStream.StandardError).Select(value => value.Data)) != "worker error channel")
            throw new Exception("The packaged listener lost stream selection or UTF-8 output.");
    }
    finally { File.Delete(databasePath); File.Delete(tracePath); }
}
static BeanstalkdClient PackagedBeanstalkdClient()
{
    var endpoint = Environment.GetEnvironmentVariable("LARAVELDOTNET_BEANSTALKD_ENDPOINT") ?? throw new Exception("Package verification requires its owned Beanstalkd server.");
    var separator = endpoint.LastIndexOf(':'); return new(endpoint[..separator], int.Parse(endpoint[(separator + 1)..], System.Globalization.CultureInfo.InvariantCulture));
}
static ServiceProvider PackagedBeanstalkdServices(IBeanstalkdClient client, string tube, byte[] key)
    => new ServiceCollection().AddLaravelEncryption(new Encrypter(key, "aes-256-gcm"))
        .AddLaravelBeanstalkdQueue(_ => client, _ => new RegisteredQueueCommandCodec().RegisterJson<PackagedRedisCommand>("packaged-beanstalkd"),
            configuration: new() { DefaultQueue = tube, BlockFor = 5 }).BuildServiceProvider(validateScopes: true);
if (args.Length == 3 && args[0] is "--read-beanstalkd-command" or "--write-beanstalkd-command")
{
    var key = Convert.FromBase64String(Environment.GetEnvironmentVariable("LARAVELDOTNET_PACKAGE_BEANSTALKD_KEY") ?? throw new Exception("Missing package test encryption key."));
    using var client = PackagedBeanstalkdClient(); using var services = PackagedBeanstalkdServices(client, args[1], key); using var scope = services.CreateScope(); var provider = scope.ServiceProvider;
    var queue = (BeanstalkdQueue)provider.GetRequiredService<QueueManager>().Connection();
    if (args[0] == "--write-beanstalkd-command") queue.PushCommand(new PackagedRedisCommand { Message = "child-created", TracePath = args[2] });
    else
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var job = await queue.PopAsync(cancellationToken: cancellation.Token) ?? throw new Exception("A fresh Beanstalkd consumer lost its command.");
        await provider.GetRequiredService<Worker>().ProcessAsync("beanstalkd", job, new WorkerOptions { MaxTries = 2 });
        if (!job.IsDeleted) throw new Exception("The packaged Beanstalkd consumer did not acknowledge delivery.");
    }
    return;
}
static async Task VerifyPackagedBeanstalkdAsync()
{
    var tube = "packaged-" + Guid.NewGuid().ToString("N"); var trace = Path.GetTempFileName(); var key = Encrypter.GenerateKey("aes-256-gcm");
    using var publisher = PackagedBeanstalkdClient(); using var consumer = PackagedBeanstalkdClient();
    using var services = PackagedBeanstalkdServices(consumer, tube, key); using var scope = services.CreateScope(); var provider = scope.ServiceProvider;
    var queue = (BeanstalkdQueue)provider.GetRequiredService<QueueManager>().Connection();
    using var publisherServices = PackagedBeanstalkdServices(publisher, tube, key); using var publisherScope = publisherServices.CreateScope();
    var writer = (BeanstalkdQueue)publisherScope.ServiceProvider.GetRequiredService<QueueManager>().Connection();
    string? id = null;
    var childOutput = new Dictionary<int, (Task<string> Output, Task<string> Error)>();
    System.Diagnostics.Process StartChild(string mode)
    {
        var info = new System.Diagnostics.ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        info.ArgumentList.Add(System.Reflection.Assembly.GetExecutingAssembly().Location); info.ArgumentList.Add(mode); info.ArgumentList.Add(tube); info.ArgumentList.Add(trace);
        info.Environment["LARAVELDOTNET_PACKAGE_BEANSTALKD_KEY"] = Convert.ToBase64String(key);
        var process = System.Diagnostics.Process.Start(info) ?? throw new Exception("Could not start the packaged Beanstalkd child.");
        childOutput[process.Id] = (process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync()); return process;
    }
    async Task FinishChild(System.Diagnostics.Process child)
    {
        try { await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)); }
        finally { if (!child.HasExited) { child.Kill(true); await child.WaitForExitAsync(); } }
        var output = childOutput[child.Id];
        if (child.ExitCode != 0) throw new Exception("Packaged Beanstalkd child failed (" + child.ExitCode + "): " + await output.Error + await output.Output);
    }
    try
    {
        id = writer.PushCommand(new PackagedRedisCommand { Message = "stored-secret", TracePath = trace });
        var stored = await queue.PopAsync() ?? throw new Exception("Missing stored Beanstalkd command.");
        if (stored.RawBody.Contains("stored-secret", StringComparison.Ordinal)) throw new Exception("The packaged Beanstalkd command was not encrypted.");
        stored.Release(0);
        using (var reader = StartChild("--read-beanstalkd-command")) await FinishChild(reader);
        if (!File.ReadAllLines(trace).SequenceEqual(new[] { "stored-secret" }) || queue.Size() != 0) throw new Exception("Fresh-process Beanstalkd restoration or acknowledgement failed.");
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15)); var waiting = queue.PopAsync(cancellationToken: cancellation.Token);
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(3); var blocked = false;
            while (DateTime.UtcNow < deadline)
            {
                if (publisher.StatsTube(new(tube)).Waiting > 0) { blocked = true; break; }
                await Task.Delay(25);
            }
            if (!blocked || waiting.IsCompleted) throw new Exception("Packaged Beanstalkd consumer did not enter a real server wait.");
            using (var childWriter = StartChild("--write-beanstalkd-command")) await FinishChild(childWriter);
            var job = await waiting.WaitAsync(TimeSpan.FromSeconds(10)) ?? throw new Exception("A separate producer did not wake the Beanstalkd consumer.");
            await provider.GetRequiredService<Worker>().ProcessAsync("beanstalkd", job);
            if (!File.ReadAllLines(trace).SequenceEqual(new[] { "stored-secret", "child-created" }) || queue.Size() != 0) throw new Exception("Cross-process Beanstalkd wake-up or acknowledgement failed.");
        }
        finally { cancellation.Cancel(); try { await waiting; } catch (OperationCanceledException) { } }
    }
    finally
    {
        if (id is not null) try { publisher.Delete(new(id, "")); } catch (BeanstalkdException error) when (error.Response == "NOT_FOUND") { }
        File.Delete(trace);
    }
}
static ServiceProvider PackagedRedisServices(StackExchange.Redis.IConnectionMultiplexer connection, string endpoint, string prefix, byte[] key)
    => new ServiceCollection().AddLaravelEncryption(new Encrypter(key, "aes-256-gcm"))
        .AddLaravelRedisQueue(_ => connection, _ => new RegisteredQueueCommandCodec().RegisterJson<PackagedRedisCommand>("packaged-redis"), configuration: new RedisQueueOptions
        {
            Prefix = prefix, BlockFor = 5,
            BlockingConnectionFactory = async () => await StackExchange.Redis.ConnectionMultiplexer.ConnectAsync(endpoint + ",abortConnect=true,connectTimeout=2000,asyncTimeout=10000")
        }).BuildServiceProvider(validateScopes: true);
if (args.Length == 1 && args[0] == "--beanstalkd-only") { await VerifyPackagedBeanstalkdAsync(); return; }
if (args.Length == 1 && args[0] == "--linux-queues") { await VerifyPackagedQueueCommitPolicyAsync(); await VerifyPackagedProcessListenerAsync(); await VerifyPackagedBeanstalkdAsync(); return; }
var verifyBeanstalkd = true;
if (args.Length == 1 && args[0] == "--windows-partition") { verifyBeanstalkd = false; args = []; }
if (args.Length == 3 && args[0] is "--read-redis-command" or "--write-redis-command")
{
    var endpoint = Environment.GetEnvironmentVariable("LARAVELDOTNET_REDIS_ENDPOINT") ?? throw new Exception("The package Redis child needs the owned server endpoint.");
    var key = Convert.FromBase64String(Environment.GetEnvironmentVariable("LARAVELDOTNET_PACKAGE_REDIS_KEY") ?? throw new Exception("The package Redis child needs its test encryption key."));
    using var connection = await StackExchange.Redis.ConnectionMultiplexer.ConnectAsync(endpoint + ",abortConnect=true,connectTimeout=2000,asyncTimeout=10000");
    using var services = PackagedRedisServices(connection, endpoint, args[1], key); using var scope = services.CreateScope(); var provider = scope.ServiceProvider;
    var queue = (RedisQueue)provider.GetRequiredService<QueueManager>().Connection();
    if (args[0] == "--write-redis-command") { await Task.Delay(250); queue.PushCommand(new PackagedRedisCommand { Message = "child-created", TracePath = args[2] }); }
    else
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var job = await queue.PopAsync(cancellationToken: cancellation.Token) ?? throw new Exception("A fresh Redis consumer did not receive its stored command.");
        await provider.GetRequiredService<Worker>().ProcessAsync("redis", job);
        if (!job.IsDeleted) throw new Exception("A packaged Redis worker did not acknowledge its command.");
    }
    return;
}
if (args.Length == 2 && args[0] == "--read-file-failures")
{
    var fileFailures = new FileFailedJobProvider(args[1]); var failure = fileFailures.Find("parent-file") ?? throw new Exception("A fresh process lost file-backed failures.");
    if (failure.Payload != "{\"uuid\":\"parent-file\"}" || !failure.Exception.Contains("parent-file-error")) throw new Exception("File-backed failure data changed across processes.");
    fileFailures.Log("file", "q", "{\"uuid\":\"child-file\"}", new Exception("child-file-error")); if (!fileFailures.Forget("parent-file")) throw new Exception("Could not remove a persisted failure."); return;
}
IFailedJobProvider disabledFailures = new NullFailedJobProvider();
if (args.Length == 0)
{
    await VerifyPackagedQueueCommitPolicyAsync();
    await VerifyPackagedProcessListenerAsync();
    if (verifyBeanstalkd) await VerifyPackagedBeanstalkdAsync();
    var redisEndpoint = Environment.GetEnvironmentVariable("LARAVELDOTNET_REDIS_ENDPOINT") ?? throw new Exception("Package verification requires the owned Redis server harness.");
    var redisPrefix = "packaged:" + Guid.NewGuid().ToString("N") + ":"; var redisTracePath = Path.GetTempFileName(); var redisKey = Encrypter.GenerateKey("aes-256-gcm");
    using var redisConnection = await StackExchange.Redis.ConnectionMultiplexer.ConnectAsync(redisEndpoint + ",abortConnect=true,connectTimeout=2000,asyncTimeout=10000,allowAdmin=true");
    using var redisServices = PackagedRedisServices(redisConnection, redisEndpoint, redisPrefix, redisKey); using var redisScope = redisServices.CreateScope(); var redisProvider = redisScope.ServiceProvider;
    var redisQueue = (RedisQueue)redisProvider.GetRequiredService<QueueManager>().Connection();
    System.Diagnostics.Process StartRedisChild(string mode)
    {
        var info = new System.Diagnostics.ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true };
        info.ArgumentList.Add(System.Reflection.Assembly.GetExecutingAssembly().Location); info.ArgumentList.Add(mode); info.ArgumentList.Add(redisPrefix); info.ArgumentList.Add(redisTracePath);
        info.Environment["LARAVELDOTNET_PACKAGE_REDIS_KEY"] = Convert.ToBase64String(redisKey);
        return System.Diagnostics.Process.Start(info) ?? throw new Exception("Could not start the packaged Redis child.");
    }
    async Task FinishRedisChild(System.Diagnostics.Process child)
    {
        try { await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30)); }
        catch (TimeoutException) { child.Kill(entireProcessTree: true); await child.WaitForExitAsync(); throw; }
        if (child.ExitCode != 0) throw new Exception("The packaged Redis child failed.");
    }
    try
    {
        redisQueue.PushCommand(new PackagedRedisCommand { Message = "stored-secret", TracePath = redisTracePath });
        if (redisQueue.PendingJobs().Single().Payload.GetRawText().Contains("stored-secret", StringComparison.Ordinal)) throw new Exception("The packaged Redis command was not encrypted.");
        using (var redisReaderChild = StartRedisChild("--read-redis-command")) await FinishRedisChild(redisReaderChild);
        if (!File.ReadAllLines(redisTracePath).SequenceEqual(new[] { "stored-secret" }) || redisQueue.Size() != 0) throw new Exception("Fresh-process Redis restoration or acknowledgement failed.");
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15)); var waiting = redisQueue.PopAsync(cancellationToken: cancellation.Token);
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(3); var blocked = false;
            while (DateTime.UtcNow < deadline)
            {
                if ((await redisConnection.GetDatabase().ExecuteAsync("CLIENT", "LIST")).ToString().Contains("cmd=blpop", StringComparison.Ordinal)) { blocked = true; break; }
                await Task.Delay(25);
            }
            if (!blocked || waiting.IsCompleted) throw new Exception("The packaged Redis consumer did not enter its blocking wait.");
            using (var redisWriterChild = StartRedisChild("--write-redis-command")) await FinishRedisChild(redisWriterChild);
            var job = await waiting.WaitAsync(TimeSpan.FromSeconds(10)) ?? throw new Exception("A separate producer did not wake the blocked Redis consumer.");
            await redisProvider.GetRequiredService<Worker>().ProcessAsync("redis", job);
            if (!File.ReadAllLines(redisTracePath).SequenceEqual(new[] { "stored-secret", "child-created" }) || redisQueue.Size() != 0) throw new Exception("Cross-process Redis wake-up, delivery or acknowledgement failed.");
        }
        finally { cancellation.Cancel(); try { await waiting; } catch (OperationCanceledException) { } }
    }
    finally { redisQueue.Clear(); if (File.Exists(redisTracePath)) File.Delete(redisTracePath); }
    var deferredTrace = new List<string>();
    using var deferredServices = new ServiceCollection().AddSingleton(deferredTrace).AddLaravelQueues(options => options.DefaultConnection = "deferred").BuildServiceProvider(validateScopes: true);
    using var deferredScope = deferredServices.CreateScope();
    var deferred = deferredScope.ServiceProvider.GetRequiredService<DeferredCallbackCollection>();
    deferred.Defer(() => deferredTrace.Add("discarded"));
    deferred.Defer(async () => { await Task.Yield(); deferredTrace.Add("parent"); deferred.Defer(() => deferredTrace.Add("nested"), always: true); }, always: true);
    await deferredScope.ServiceProvider.GetRequiredService<DeferredCallbackCompletion>().AfterResponseAsync(500);
    if (!deferredTrace.SequenceEqual(new[] { "parent", "nested" }) || deferred.Count != 0) throw new Exception("Packaged deferred callbacks lost async completion, filtering or nested draining.");
    if (deferredScope.ServiceProvider.GetRequiredService<BusDispatcher>().Dispatch(new PackagedDeferredCommand()) is not DeferredCallback || deferredTrace.Contains("queued")) throw new Exception("The packaged deferred queue executed before completion or lost callback controls.");
    await deferredScope.ServiceProvider.GetRequiredService<DeferredCallbackCompletion>().AfterResponseAsync(200);
    if (!deferredTrace.SequenceEqual(new[] { "parent", "nested", "queued" })) throw new Exception("The packaged deferred queue lost completion execution.");
    deferredScope.ServiceProvider.GetRequiredService<EventDispatcher>().Listen<Terminating>(_ => deferredTrace.Add("terminating"));
    deferred.Defer(() => deferredTrace.Add("request-deferred"));
    deferredScope.ServiceProvider.GetRequiredService<BusDispatcher>().Pending(new PackagedAfterResponseCommand()).AfterResponse().Dispatch();
    deferredScope.ServiceProvider.GetRequiredService<BatchTermination>().Register(() => deferredTrace.Add("application"));
    await deferredScope.ServiceProvider.GetRequiredService<HttpApplicationTermination>().TerminateAsync(200);
    if (!deferredTrace.SequenceEqual(new[] { "parent", "nested", "queued", "terminating", "request-deferred", "after-response", "application" })) throw new Exception("Packaged HTTP termination lost event, deferred callback or after-response dispatch order.");
    using var retryDatabase = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"); retryDatabase.Open(); var retryTrace = new List<string>();
    using var retryServices = new ServiceCollection().AddSingleton(retryTrace).AddLaravelBatches().AddScoped<IBatchRepository>(provider => new SqliteBatchRepository(retryDatabase, services: provider))
        .AddLaravelDatabaseQueue(_ => retryDatabase, _ => new RegisteredQueueCommandCodec().RegisterJson<PackagedRetriedCommand>("packaged-retried-v1").RegisterJson<PackagedBatchRetriedCommand>("packaged-batch-retried-v1"))
        .AddLaravelFailedJobs(_ => new DatabaseUuidFailedJobProvider(retryDatabase)).BuildServiceProvider(validateScopes: true);
    using var retryScope = retryServices.CreateScope(); var retryProvider = retryScope.ServiceProvider;
    var retryQueue = (DatabaseQueue)retryProvider.GetRequiredService<QueueManager>().Connection(); retryQueue.CreateRepository();
    var retryFailures = (DatabaseFailedJobProvider)retryProvider.GetRequiredService<IFailedJobProvider>(); retryFailures.CreateRepository();
    retryQueue.PushCommand(new PackagedRetriedCommand()); var originalRetryJob = retryQueue.Pop() ?? throw new Exception("A packaged retry input was not queued.");
    var retryPayload = System.Text.Json.Nodes.JsonNode.Parse(originalRetryJob.RawBody)!; originalRetryJob.Delete(); retryPayload["attempts"] = 4; retryPayload["retryUntil"] = 0;
    var retryFailureId = retryFailures.Log("database", "default", retryPayload.ToJsonString(), new Exception("packaged failure"));
    if (retryProvider.GetRequiredService<FailedJobRetrier>().Retry(new FailedJobRetryOptions { Ids = [retryFailureId] }).Retried != 1 || retryFailures.Find(retryFailureId) is not null) throw new Exception("Packaged failed-job retry did not push and acknowledge its stored failure.");
    var retryDelivery = retryQueue.Pop() ?? throw new Exception("A packaged retry was not delivered.");
    if (retryDelivery.RetryUntil is not { } retryDeadline || retryDeadline <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() || System.Text.Json.Nodes.JsonNode.Parse(retryDelivery.RawBody)!["attempts"]!.GetValue<int>() != 0) throw new Exception("Packaged retry metadata was not refreshed.");
    await retryProvider.GetRequiredService<Worker>().ProcessAsync("database", retryDelivery);
    if (!retryTrace.SequenceEqual(new[] { "retried" })) throw new Exception("The packaged retried command did not execute.");
    var retryBatches = (SqliteBatchRepository)retryProvider.GetRequiredService<IBatchRepository>(); retryBatches.CreateRepository();
    var retryBatch = retryProvider.GetRequiredService<BusDispatcher>().Batch([new PackagedBatchRetriedCommand()]).Dispatch();
    var failedBatchDelivery = retryQueue.Pop() ?? throw new Exception("A packaged batch retry input was not queued."); var batchRetryUuid = failedBatchDelivery.Uuid!;
    var failedBatchPayload = failedBatchDelivery.RawBody; failedBatchDelivery.Delete(); retryBatches.IncrementFailedJobs(retryBatch.Id, batchRetryUuid);
    retryFailures.Log("database", "default", failedBatchPayload, new Exception("packaged batch failure"));
    if (retryProvider.GetRequiredService<BatchFailedJobRetrier>().Retry(new BatchFailedJobRetryOptions { Ids = [retryBatch.Id], Isolated = true }) != 0 || retryFailures.Find(batchRetryUuid) is not null) throw new Exception("Packaged batch retry did not requeue its stored failure.");
    await retryProvider.GetRequiredService<Worker>().ProcessAsync("database", retryQueue.Pop() ?? throw new Exception("A packaged batch retry was not delivered."));
    if (!retryTrace.SequenceEqual(new[] { "retried", "batch-retried" }) || retryBatches.Find(retryBatch.Id)!.FailedJobIds.Length != 0) throw new Exception("Packaged batch retry lost successful delivery accounting.");
    var failureMaintenance = retryProvider.GetRequiredService<FailedJobMaintenance>();
    var maintenanceForgetId = retryFailures.Log("database", "maintenance", "{\"uuid\":\"packaged-maintenance-forget\"}", new Exception("maintenance"));
    var maintenanceFlushId = retryFailures.Log("database", "maintenance", "{\"uuid\":\"packaged-maintenance-flush\"}", new Exception("maintenance"));
    var listedFailures = retryProvider.GetRequiredService<FailedJobListing>().Get("maintenance");
    if (listedFailures.Count != 2 || !Equals(listedFailures[0].Id, maintenanceFlushId) || listedFailures.Any(row => row.ClassName != "")) throw new Exception("Packaged failed-job listing lost order, filtering or empty-name projection.");
    if (failureMaintenance.Forget(new[] { maintenanceForgetId }) != 0 || retryFailures.Find(maintenanceForgetId) is not null) throw new Exception("Packaged failed-job forgetting did not remove the selected record.");
    if (failureMaintenance.Flush(new FailedJobFlushOptions { Prohibited = true }) != 0 || retryFailures.Find(maintenanceFlushId) is null) throw new Exception("Packaged flush prohibition did not preserve stored failures.");
    if (failureMaintenance.Prune(24) != 0 || retryFailures.Find(maintenanceFlushId) is null) throw new Exception("Packaged pruning did not retain a fresh failure.");
    if (failureMaintenance.Flush(new FailedJobFlushOptions { Hours = 0, Queue = "maintenance" }) != 0 || retryFailures.Find(maintenanceFlushId) is not null) throw new Exception("Packaged failed-job flushing did not apply the queue filter.");
    retryQueue.PushRaw("{}", "package-clear"); retryQueue.PushRaw("{}", "package-keep");
    var packagedControls = retryProvider.GetRequiredService<QueueProcessingControls>(); var packagedQueueManager = retryProvider.GetRequiredService<QueueManager>();
    if (packagedControls.Pause("database:package-clear") != 0 || !packagedQueueManager.IsPaused("database", "package-clear") || packagedControls.Resume(all: true) != 0 || !packagedQueueManager.IsPaused("database", "package-clear") || packagedControls.Resume("database:package-clear") != 0 || packagedQueueManager.IsPaused("database", "package-clear")) throw new Exception("Packaged queue processing controls lost signal or global-resume isolation.");
    var packagedMonitor = retryProvider.GetRequiredService<QueueMonitor>(); LaravelDotnet.Queue.Events.QueueBusy? packagedBusy = null;
    retryProvider.GetRequiredService<LaravelDotnet.Events.EventDispatcher>().Listen<LaravelDotnet.Queue.Events.QueueBusy>(value => packagedBusy = value);
    var monitoredQueue = packagedMonitor.Inspect("database:package-clear", 1).Single();
    if (monitoredQueue.Size != 1 || monitoredQueue.Pending != 1 || monitoredQueue.Status != "ALERT" || packagedMonitor.Run("database:package-clear", 1, json: true) != 0 || packagedBusy?.Size != 1) throw new Exception("Packaged queue monitoring lost real metrics or busy events.");
    if (retryProvider.GetRequiredService<QueueClearer>().Clear(new QueueClearOptions { Connection = "database", Queues = "package-clear,package-clear" }) != 0 || retryQueue.Size("package-clear") != 0 || retryQueue.Size("package-keep") != 1) throw new Exception("Packaged queue clearing did not preserve the unselected queue.");
    retryQueue.Clear("package-keep");
    if (retryProvider.GetRequiredService<QueueWorkerRestarter>().Restart() != 0 || retryProvider.GetRequiredService<LaravelDotnet.Cache.CacheRepository>().Get(QueueWorkerRestarter.CacheKey) is not long) throw new Exception("Packaged worker restart did not publish a timestamp.");
    using (var ageBatchHistory = retryDatabase.CreateCommand())
    {
        ageBatchHistory.CommandText = "UPDATE job_batches SET created_at=created_at-172800, finished_at=finished_at-172800 WHERE id=@id";
        ageBatchHistory.Parameters.AddWithValue("@id", retryBatch.Id); ageBatchHistory.ExecuteNonQuery();
    }
    if (retryProvider.GetRequiredService<BatchHistoryPruner>().Prune(new BatchPruningOptions { Hours = 24 }) != 0 || retryBatches.Find(retryBatch.Id) is not null) throw new Exception("Packaged batch-history pruning did not remove old finished metadata.");
    var credentialStore = new LaravelDotnet.Cache.CacheRepository(new LaravelDotnet.Cache.ArrayCacheStore()); var credentialSource = new PackagedCredentialProvider();
    var credentialConnector = SqsConnector.ForRepositories(_ => credentialStore, (_, _) => Task.FromResult<Amazon.Runtime.AWSCredentials>(credentialSource));
    var credentialSelection = credentialConnector.ResolveCredentials(new SqsCredentialOptions { CacheEnabled = true, Region = "us-east-1" }) ?? throw new Exception("A packaged cached provider was not selected.");
    if ((await credentialSelection.GetCredentialsAsync()).AccessKey != "packaged-key" || (await credentialSelection.GetCredentialsAsync()).AccessKey != "packaged-key" || credentialSource.Calls != 1 || credentialSelection.Expiration is null) throw new Exception("Packaged AWS credentials lost caching or fetched expiration metadata.");
    using var sqsClient = new PackagedSqsClient();
    using var sqsServices = new ServiceCollection().AddSingleton<PackagedSqsTrace>().AddLaravelSqsQueue(_ => sqsClient, _ => new RegisteredQueueCommandCodec().RegisterJson<PackagedSqsCommand>("packaged-sqs-v1"), prefix: "https://sqs.us-east-1.amazonaws.com/123").BuildServiceProvider(validateScopes: true);
    sqsServices.GetRequiredService<QueueDeduplicatorRegistry>().Register("packaged-sqs-key", (_, state, payload, queue) => state.GetProperty("Value").GetString() + ":" + queue);
    using var sqsScope = sqsServices.CreateScope(); var sqsProvider = sqsScope.ServiceProvider; var sqsManager = sqsProvider.GetRequiredService<QueueManager>();
    sqsManager.Route<PackagedSqsCommand>("source", "sqs"); sqsManager.Forward("source", "orders.fifo", "sqs");
    var sqsCommand = new PackagedSqsCommand { Value = "sdk-command" }; sqsCommand.WithDeduplicator(QueueDeduplicators.Named("packaged-sqs-key", new { sqsCommand.Value }));
    var sqsId = sqsProvider.GetRequiredService<BusDispatcher>().Dispatch(sqsCommand); var sqsSent = sqsClient.Sent ?? throw new Exception("A packaged SQS command was not sent.");
    if (!Equals(sqsId, "sqs-id") || sqsSent.QueueUrl != "https://sqs.us-east-1.amazonaws.com/123/orders.fifo" || sqsSent.MessageGroupId != "orders.fifo" || sqsSent.MessageDeduplicationId != "sdk-command:orders.fifo") throw new Exception("Packaged SQS submission lost routing, FIFO options or named callback state.");
    var sqsReleased = await ((SqsQueue)sqsManager.Connection()).PopAsync("source") ?? throw new Exception("A packaged SQS message was not received.");
    await sqsReleased.ReleaseAsync(17);
    if (!sqsReleased.IsReleased || sqsClient.Visibility != 17) throw new Exception("Packaged SQS receipt release lost its visibility timeout.");
    var sqsJob = await sqsProvider.GetRequiredService<Worker>().RunNextJobAsync("sqs", "source", new WorkerOptions { Sleep = 0, MaxTries = 2 });
    if (sqsJob is not SqsJob || !sqsJob.IsDeleted || sqsJob.HasFailed || sqsJob.Attempts != 2 || sqsClient.Deleted != 1 || sqsProvider.GetRequiredService<PackagedSqsTrace>().Value != "sdk-command") throw new Exception("Packaged SQS worker execution failed.");
}
{
    using var nullTransportServices = new ServiceCollection().AddLaravelQueues(options => options.DefaultConnection = "null").BuildServiceProvider(validateScopes: true);
    using var nullTransportScope = nullTransportServices.CreateScope(); var nullTransportProvider = nullTransportScope.ServiceProvider; var nullTransportManager = nullTransportProvider.GetRequiredService<QueueManager>();
    using var nullTransportStream = new MemoryStream(); var discardedCommand = new PackagedDiscardedCommand(nullTransportStream);
    if (nullTransportProvider.GetRequiredService<BusDispatcher>().Dispatch(discardedCommand) is not null) throw new Exception("A discarded dispatch returned an execution result.");
    var nullTransport = (NullQueue)nullTransportManager.Connection(); nullTransportManager.CreatePayloadUsing((_, _, _) => throw new Exception("The null transport created a payload."));
    try
    {
        nullTransport.Push(discardedCommand); nullTransport.Later(new object(), discardedCommand); nullTransport.PushRaw("{invalid"); nullTransport.Bulk(new object[] { discardedCommand });
        if (!nullTransportStream.CanRead || nullTransport.TotalSize() != 0 || nullTransport.AllPendingJobs().Count != 0 || nullTransport.Pop() is not null || nullTransport.CreationTimeOfOldestPendingJob() is not null) throw new Exception("The null transport captured resources or exposed stored work.");
        if (await nullTransportProvider.GetRequiredService<Worker>().RunNextJobAsync("null", "default", new WorkerOptions { Sleep = 0 }) is not null) throw new Exception("A null worker found discarded work.");
        if (!Equals(new NullQueue(new PackagedRetryClock()).GetJobExpiration(new PackagedRetryCommand()), 1767225690L)) throw new Exception("The null transport lost native retry-window inspection.");
    }
    finally { nullTransportManager.CreatePayloadUsing(null); }
}
{
    using var failoverDb = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"); failoverDb.Open();
    var target = new DatabaseQueue(failoverDb); target.CreateRepository();
    using var failoverServices = new ServiceCollection().AddLaravelQueues(options => options
        .AddConnection("durable", _ => target).AddFailoverConnection("failover", "unconfigured", "durable")).BuildServiceProvider(validateScopes: true);
    using var failoverScope = failoverServices.CreateScope(); var provider = failoverScope.ServiceProvider;
    var transitions = 0; provider.GetRequiredService<LaravelDotnet.Events.EventDispatcher>().Listen<LaravelDotnet.Queue.Events.QueueFailedOver>(_ => { transitions++; });
    var failover = (FailoverQueue)provider.GetRequiredService<QueueManager>().Connection("failover");
    if (failover.PushRaw("{\"uuid\":\"packaged-failover\",\"job\":\"handler\"}", "emails") is null || target.Size("emails") != 1 || transitions != 0) throw new Exception("Packaged raw failover lost its payload or emitted a command event.");
    // Named handlers use the existing object-command IQueue boundary.
    failover.Push("handler", "emails"); failover.Push("handler", "emails");
    if (target.Size("emails") != 3 || transitions != 0) throw new Exception("Packaged raw failure state did not suppress repeated connection failures.");
    var freshFailover = new FailoverQueue(provider.GetRequiredService<QueueManager>(), provider.GetRequiredService<LaravelDotnet.Events.EventDispatcher>(), ["unconfigured", "durable"]);
    freshFailover.Push("handler", "emails"); freshFailover.Push("handler", "emails");
    if (transitions != 1) throw new Exception("Packaged failover transition suppression changed.");
    var failoverReader = new FailoverQueue(provider.GetRequiredService<QueueManager>(), provider.GetRequiredService<LaravelDotnet.Events.EventDispatcher>(), ["durable"]);
    if (failoverReader.PendingSize("emails") != 5 || failoverReader.PendingJobs("emails").Count != 5 || failoverReader.CreationTimeOfOldestPendingJob("emails") is null || failoverReader.Pop("emails") is null || failoverReader.ReservedSize("emails") != 1) throw new Exception("Packaged failover read delegation changed.");
}
if (disabledFailures.Log("db", "q", "invalid-json", new Exception("ignored")) != null || disabledFailures.Count() != 0 || disabledFailures.All().Count != 0 || !disabledFailures.Forget("missing") || disabledFailures is not ICountableFailedJobProvider || disabledFailures is IPrunableFailedJobProvider) throw new Exception("The packaged null provider changed its no-op behavior or capabilities.");
{
    using var dynamoClient = new PackagedDynamoClient(); var dynamoFailures = new DynamoDbFailedJobProvider(dynamoClient, "packaged", "failures");
    if (!Equals(await dynamoFailures.LogAsync("database", "emails", "{\"uuid\":\"packaged-dynamo\"}", new Exception("packaged DynamoDB")), "packaged-dynamo") || dynamoFailures.Find("packaged-dynamo")?.Queue != "emails" || !((await dynamoFailures.IdsAsync("emails")).SequenceEqual(new object?[] { "packaged-dynamo" })) || !await dynamoFailures.ForgetAsync("packaged-dynamo")) throw new Exception("Packaged DynamoDB failure operations lost SDK interoperability.");
    var item = dynamoClient.LastPut!.Item; if (long.Parse(item["expires_at"].N) - long.Parse(item["failed_at"].N) != 604800 || item["application"].S != "packaged") throw new Exception("Packaged DynamoDB failure TTL or partition changed.");
    IFailedJobProvider dynamoCapabilities = dynamoFailures; if (dynamoCapabilities is ICountableFailedJobProvider || dynamoCapabilities is IPrunableFailedJobProvider) throw new Exception("The DynamoDB provider advertised unsupported capabilities.");
}
static RegisteredQueueCommandCodec PackagedCodec() => new RegisteredQueueCommandCodec().RegisterJson<PackagedDurableCommand>("packaged-v1").RegisterJson<PackagedFailingChainCommand>("packaged-fail-v1").RegisterJson<PackagedBatchedCommand>("packaged-batched-v1");
static RegisteredQueueCommandCodec PackagedListenerCodec() => new RegisteredQueueCommandCodec().RegisterQueuedListener<PackagedListenerEvent, PackagedQueuedListener>("packaged-listener-v1");
{
    using var debounceListenerDb = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"); debounceListenerDb.Open(); var debounceListenerClock = new PackagedDebounceClock();
    using var debounceListenerServices = new ServiceCollection().AddSingleton<TimeProvider>(debounceListenerClock).AddSingleton(new LaravelDotnet.Cache.ArrayCacheStore(debounceListenerClock)).AddSingleton<PackagedDebounceTrace>().AddScoped<PackagedDebouncedListener>()
        .AddLaravelDatabaseQueue(_ => debounceListenerDb, _ => new RegisteredQueueCommandCodec().RegisterQueuedListener<PackagedDebouncedEvent, PackagedDebouncedListener>("packaged-debounced-listener-v1"))
        .AddLaravelEvents(events => events.Listen<PackagedDebouncedEvent, PackagedDebouncedListener>()).BuildServiceProvider(validateScopes: true);
    using (var debounceListenerProducer = debounceListenerServices.CreateScope())
    {
        var debounceListenerProvider = debounceListenerProducer.ServiceProvider; var debounceListenerQueue = (DatabaseQueue)debounceListenerProvider.GetRequiredService<QueueManager>().Connection(); debounceListenerQueue.CreateRepository();
        var debounceListenerEvents = debounceListenerProvider.GetRequiredService<EventDispatcher>(); debounceListenerEvents.DispatchEvent(new PackagedDebouncedEvent { Id = "one", Value = 1 }); debounceListenerClock.Now = debounceListenerClock.Now.AddSeconds(10); debounceListenerEvents.DispatchEvent(new PackagedDebouncedEvent { Id = "one", Value = 2 });
        if (debounceListenerQueue.DelayedSize() != 2) throw new Exception("Packaged debounced listeners lost their scheduling delay.");
    }
    debounceListenerClock.Now = debounceListenerClock.Now.AddSeconds(30); using var debounceListenerConsumer = debounceListenerServices.CreateScope(); var debounceListenerWorker = debounceListenerConsumer.ServiceProvider.GetRequiredService<Worker>();
    for (var debounceListenerIndex = 0; debounceListenerIndex < 2; debounceListenerIndex++)
    {
        var debounceListenerJob = await debounceListenerWorker.RunNextJobAsync("database", "default", new WorkerOptions { Sleep = 0 });
        if (debounceListenerJob is null || !debounceListenerJob.IsDeleted || debounceListenerJob.HasFailed) throw new Exception("A packaged debounced listener failed to consume.");
    }
    if (!debounceListenerServices.GetRequiredService<PackagedDebounceTrace>().Values.SequenceEqual(new[] { 2 })) throw new Exception("A superseded packaged listener executed or the latest event was lost.");
}
if (args.Length == 2 && args[0] == "--read-queued-listener")
{
    using var listenerConsumerDb = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + args[1] + ";Pooling=False"); listenerConsumerDb.Open();
    using var listenerConsumerServices = new ServiceCollection().AddScoped<PackagedListenerScope>().AddScoped<PackagedQueuedListener>().AddSingleton<TimeProvider>(new PackagedRetryClock()).AddLaravelDatabaseQueue(_ => listenerConsumerDb, _ => PackagedListenerCodec()).BuildServiceProvider(validateScopes: true);
    using var listenerConsumerScope = listenerConsumerServices.CreateScope(); var listenerConsumerProvider = listenerConsumerScope.ServiceProvider;
    listenerConsumerProvider.GetRequiredService<QueueDeduplicatorRegistry>().Register("packaged-listener-key", (services, state, payload, queue) =>
    {
        if (state.GetProperty("ProducerPid").GetInt32() == Environment.ProcessId) throw new Exception("Listener callback state was recomputed in its consumer.");
        return services.GetRequiredService<PackagedListenerScope>().Id + ":" + state.GetProperty("Value").GetString() + ":" + payload + ":" + queue;
    });
    using (var listenerStored = listenerConsumerDb.CreateCommand())
    {
        listenerStored.CommandText = "SELECT payload FROM jobs LIMIT 1";
        using var listenerPayload = System.Text.Json.JsonDocument.Parse((string)listenerStored.ExecuteScalar()!);
        var listenerRestored = (QueuedEventListener<PackagedListenerEvent, PackagedQueuedListener>)PackagedListenerCodec().Decode(listenerPayload.RootElement.GetProperty("data").GetProperty("command").GetString()!).Restore();
        if (!Equals(listenerRestored.GetDeduplicator(listenerConsumerProvider)!.DynamicInvoke("raw-payload", "orders"), listenerConsumerProvider.GetRequiredService<PackagedListenerScope>().Id + ":stored-event:raw-payload:orders")) throw new Exception("A packaged listener lost its named callback, producer state or consuming scope.");
    }
    var listenerReplacementKey = UniqueLock.GetKey(new QueuedEventListener<PackagedListenerEvent, PackagedQueuedListener> { UniqueId = "stored-event" });
    var listenerReplacement = listenerConsumerProvider.GetRequiredService<LaravelDotnet.Cache.ArrayCacheStore>().Lock(listenerReplacementKey); if (!listenerReplacement.Acquire()) throw new Exception("Could not establish a replacement listener lease.");
    var listenerLifecycle = new List<string>(); var listenerManager = listenerConsumerProvider.GetRequiredService<QueueManager>();
    listenerManager.Forward("listener-source", "listener-destination", "database");
    listenerManager.Before((Action<LaravelDotnet.Queue.Events.JobProcessing>)(_ => listenerLifecycle.Add("before"))); listenerManager.After((Action<LaravelDotnet.Queue.Events.JobProcessed>)(_ => listenerLifecycle.Add("after")));
    var listenerJob = await listenerConsumerProvider.GetRequiredService<Worker>().RunNextJobAsync("database", "listener-source", new WorkerOptions { Sleep = 0 });
    if (listenerJob?.Queue != "listener-destination") throw new Exception("A packaged database consumer lost queue-name forwarding.");
    if (!listenerLifecycle.SequenceEqual(new[] { "before", "after" })) throw new Exception("Packaged queue-manager lifecycle callbacks lost their worker events.");
    if (listenerJob is null || !listenerJob.IsDeleted || listenerJob.HasFailed || listenerJob.RetryUntil != 1767225690L || PackagedQueuedListener.Observed != listenerConsumerProvider.GetRequiredService<PackagedListenerScope>().Id + ":stored-event" || !listenerReplacement.IsOwnedByCurrentProcess()) throw new Exception("A queued listener lost its event, retry deadline, consuming scope or owner fencing across processes.");
    listenerReplacement.Release();
    return;
}
if (args.Length == 0)
{
    var listenerPath = Path.Combine(Path.GetTempPath(), "laravel-package-listener-" + Guid.NewGuid().ToString("N") + ".sqlite");
    try
    {
        using (var listenerProducerDb = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + listenerPath + ";Pooling=False"))
        {
            listenerProducerDb.Open(); using var listenerProducerServices = new ServiceCollection().AddScoped<PackagedListenerScope>().AddScoped<PackagedQueuedListener>().AddSingleton<TimeProvider>(new PackagedRetryClock()).AddLaravelDatabaseQueue(_ => listenerProducerDb, _ => PackagedListenerCodec()).AddLaravelEvents(events => events.Listen<PackagedListenerEvent, PackagedQueuedListener>()).BuildServiceProvider(validateScopes: true);
            using var listenerProducerScope = listenerProducerServices.CreateScope(); var listenerProducerProvider = listenerProducerScope.ServiceProvider;
            var listenerProducerManager = listenerProducerProvider.GetRequiredService<QueueManager>(); listenerProducerManager.Route<PackagedQueuedListener>("listener-source", "database"); listenerProducerManager.Forward("listener-source", "listener-destination", "database");
            var listenerProducerQueue = (DatabaseQueue)listenerProducerManager.Connection(); listenerProducerQueue.CreateRepository();
            var listenerEvent = new PackagedListenerEvent { Value = "stored-event" }; listenerProducerProvider.GetRequiredService<EventDispatcher>().DispatchEvent(listenerEvent); listenerProducerProvider.GetRequiredService<EventDispatcher>().DispatchEvent(listenerEvent); listenerEvent.Value = "changed-event";
            if (listenerProducerQueue.Size("listener-source") != 1 || listenerProducerQueue.AllPendingJobs().Single().Queue != "listener-destination") throw new Exception("A duplicate unique listener was queued or manager routing/forwarding was lost.");
            if (PackagedQueuedListener.Observed is not null) throw new Exception("A durable listener ran in its producer.");
        }
        var listenerInfo = new System.Diagnostics.ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true }; listenerInfo.ArgumentList.Add(System.Reflection.Assembly.GetExecutingAssembly().Location); listenerInfo.ArgumentList.Add("--read-queued-listener"); listenerInfo.ArgumentList.Add(listenerPath);
        using var listenerChild = System.Diagnostics.Process.Start(listenerInfo) ?? throw new Exception("Could not start queued listener consumer.");
        if (!listenerChild.WaitForExit(30000)) { listenerChild.Kill(entireProcessTree: true); listenerChild.WaitForExit(); throw new Exception("Queued listener consumer timed out."); }
        if (listenerChild.ExitCode != 0) throw new Exception("Queued listener consumer failed.");
    }
    finally { if (File.Exists(listenerPath)) File.Delete(listenerPath); }
}
{
    using var retryWindowDb = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"); retryWindowDb.Open(); var retryWindowClock = new PackagedRetryClock();
    using var retryWindowServices = new ServiceCollection().AddSingleton<TimeProvider>(retryWindowClock).AddLaravelDatabaseQueue(_ => retryWindowDb, _ => new RegisteredQueueCommandCodec().RegisterJson<PackagedRetryCommand>("retry-v1")).BuildServiceProvider(validateScopes: true);
    using var retryWindowScope = retryWindowServices.CreateScope(); var retryWindowProvider = retryWindowScope.ServiceProvider; var retryWindowQueue = (DatabaseQueue)retryWindowProvider.GetRequiredService<QueueManager>().Connection(); retryWindowQueue.CreateRepository();
    if (!Equals(retryWindowQueue.GetJobExpiration(new PackagedRetryCommand()), 1767225690L) || new RetryForAttribute(minutes: 2).Seconds != 120) throw new Exception("Packaged retry-window calculation changed.");
    retryWindowQueue.PushCommand(new PackagedRetryCommand()); retryWindowClock.Now = retryWindowClock.Now.AddSeconds(91);
    var retryWindowJob = await retryWindowProvider.GetRequiredService<Worker>().RunNextJobAsync("database", "default", new WorkerOptions { Sleep = 0 });
    if (retryWindowJob is null || retryWindowJob.RetryUntil != 1767225690L || !retryWindowJob.HasFailed || !retryWindowJob.IsDeleted || PackagedRetryCommand.Ran) throw new Exception("A packaged expired retry window was refreshed or executed.");
}
if (args.Length == 2 && args[0] == "--read-encrypted-command")
{
    var originalKey = Convert.FromBase64String(Environment.GetEnvironmentVariable("LARAVELDOTNET_PACKAGE_QUEUE_KEY") ?? throw new Exception("Missing isolated queue key."));
    var rotatedEncrypter = new LaravelDotnet.Encryption.Encrypter(LaravelDotnet.Encryption.Encrypter.GenerateKey("aes-256-gcm"), "aes-256-gcm").PreviousKeys([originalKey]);
    using var encryptedDb = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + args[1] + ";Pooling=False"); encryptedDb.Open();
    using var encryptedServices = new ServiceCollection().AddLaravelEncryption(rotatedEncrypter).AddLaravelDatabaseQueue(_ => encryptedDb, _ => new RegisteredQueueCommandCodec().RegisterJson<PackagedSecretCommand>("secret-v1")).BuildServiceProvider(validateScopes: true);
    using var encryptedScope = encryptedServices.CreateScope(); var encryptedQueue = (DatabaseQueue)encryptedScope.ServiceProvider.GetRequiredService<QueueManager>().Connection();
    var encryptedJob = encryptedQueue.Pop() ?? throw new Exception("Missing encrypted command in a fresh process.");
    if (encryptedJob.RawBody.Contains("private-packaged-value", StringComparison.Ordinal)) throw new Exception("A command secret leaked into the stored payload.");
    await encryptedJob.FireAsync(encryptedScope.ServiceProvider);
    if (PackagedSecretCommand.Observed != "private-packaged-value" || !encryptedJob.IsDeleted || encryptedQueue.Size() != 0) throw new Exception("Encrypted command restoration with rotated keys failed across processes.");
    return;
}
if (args.Length == 0)
{
    var encryptedPath = Path.Combine(Path.GetTempPath(), "laravel-package-encrypted-" + Guid.NewGuid().ToString("N") + ".sqlite");
    try
    {
        var queueKey = LaravelDotnet.Encryption.Encrypter.GenerateKey("aes-256-gcm");
        using (var encryptedProducerDb = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + encryptedPath + ";Pooling=False"))
        {
            encryptedProducerDb.Open(); var encryptedProducer = new DatabaseQueue(encryptedProducerDb, codec: new RegisteredQueueCommandCodec().RegisterJson<PackagedSecretCommand>("secret-v1"), encrypter: new LaravelDotnet.Encryption.Encrypter(queueKey, "aes-256-gcm")); encryptedProducer.CreateRepository(); encryptedProducer.PushCommand(new PackagedSecretCommand { Secret = "private-packaged-value" });
        }
        var encryptedInfo = new System.Diagnostics.ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true }; encryptedInfo.ArgumentList.Add(System.Reflection.Assembly.GetExecutingAssembly().Location); encryptedInfo.ArgumentList.Add("--read-encrypted-command"); encryptedInfo.ArgumentList.Add(encryptedPath); encryptedInfo.Environment["LARAVELDOTNET_PACKAGE_QUEUE_KEY"] = Convert.ToBase64String(queueKey);
        using var encryptedChild = System.Diagnostics.Process.Start(encryptedInfo) ?? throw new Exception("Could not start encrypted command consumer.");
        if (!encryptedChild.WaitForExit(30000)) { encryptedChild.Kill(entireProcessTree: true); encryptedChild.WaitForExit(); throw new Exception("Encrypted command consumer timed out."); }
        if (encryptedChild.ExitCode != 0) throw new Exception("The encrypted command consumer failed.");
    }
    finally { if (File.Exists(encryptedPath)) File.Delete(encryptedPath); }
}
if (args.Length == 2 && (args[0] == "--prepare-durable-batch" || args[0] == "--finish-durable-batch"))
{
    using var batchDb = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + args[1] + ";Pooling=False"); batchDb.Open();
    using var batchServices = new ServiceCollection().AddLaravelBatches().AddLaravelDatabaseQueue(_ => batchDb, _ => PackagedCodec()).AddScoped<IBatchRepository>(provider => new SqliteBatchRepository(batchDb, services: provider)).BuildServiceProvider(validateScopes: true); using var batchScope = batchServices.CreateScope(); var batchProvider = batchScope.ServiceProvider;
    batchProvider.GetRequiredService<BatchCallbackRegistry>().Register("packaged-batch-done", (Action<Batch>)(_ => PackagedDurableCommand.Trace.Add("batch-done")));
    var batchWorker = batchProvider.GetRequiredService<Worker>(); var batchQueue = (DatabaseQueue)batchProvider.GetRequiredService<QueueManager>().Connection();
    if (args[0] == "--prepare-durable-batch")
    {
        await batchWorker.RunNextJobAsync("database", "batch-root", new WorkerOptions { Sleep = 0 });
        using var optionsQuery = batchDb.CreateCommand(); optionsQuery.CommandText = "SELECT options FROM job_batches"; var storedOptions = System.Text.Encoding.UTF8.GetString((byte[])optionsQuery.ExecuteScalar()!);
        if (batchQueue.TotalSize() != 2 || !storedOptions.Contains("laraveldotnet.chain.resume.v1") || storedOptions.Contains("managed-batch:") || PackagedDurableCommand.Trace.Count != 0) throw new Exception("Durable batch preparation lost persisted continuation state.");
    }
    else
    {
        await batchWorker.DaemonAsync("database", "batch-work", new WorkerOptions { StopWhenEmpty = true, Sleep = 0, Memory = 0, Timeout = 0, MaxJobs = 10 });
        if (batchWorker.JobsProcessed != 3 || batchQueue.TotalSize() != 0 || !PackagedDurableCommand.Trace.SequenceEqual(new[] { "batch-one", "batch-two", "batch-done", "after-batch" }) || !batchProvider.GetRequiredService<IBatchRepository>().Get().Single().Finished()) throw new Exception("A fresh process could not resume the persisted batch chain.");
    }
    return;
}
if (args.Length == 1 && args[0] == "--worker-kill")
{
    using var killServices = new ServiceCollection().AddLaravelQueues().BuildServiceProvider(validateScopes: true); using var killScope = killServices.CreateScope();
    killScope.ServiceProvider.GetRequiredService<LaravelDotnet.Events.EventDispatcher>().Listen<LaravelDotnet.Queue.Events.WorkerStopping>(value => { Console.WriteLine($"worker-stop:{value.Status}:{value.Reason}"); Console.Out.Flush(); });
    killScope.ServiceProvider.GetRequiredService<Worker>().Kill(124, new WorkerOptions(), WorkerStopReason.TimedOut);
}
if (args.Length == 1 && args[0] == "--worker-timeout")
{
    using var timeoutDb = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"); timeoutDb.Open();
    using var timeoutServices = new ServiceCollection().AddLaravelDatabaseQueue(_ => timeoutDb, _ => new RegisteredQueueCommandCodec().RegisterJson<PackagedBlockingCommand>("blocking")).BuildServiceProvider(validateScopes: true); using var timeoutScope = timeoutServices.CreateScope();
    var timeoutEvents = timeoutScope.ServiceProvider.GetRequiredService<LaravelDotnet.Events.EventDispatcher>();
    timeoutEvents.Listen<LaravelDotnet.Queue.Events.JobTimedOut>(_ => { Console.WriteLine("job-timeout"); Console.Out.Flush(); });
    timeoutEvents.Listen<LaravelDotnet.Queue.Events.WorkerStopping>(value => { Console.WriteLine($"worker-stop:{value.Status}:{value.Reason}"); Console.Out.Flush(); });
    var timeoutQueue = (DatabaseQueue)timeoutScope.ServiceProvider.GetRequiredService<QueueManager>().Connection(); timeoutQueue.CreateRepository(); timeoutQueue.PushCommand(new PackagedBlockingCommand());
    var timeoutWorker = timeoutScope.ServiceProvider.GetRequiredService<Worker>(); timeoutWorker.TimedOutExitCode = 125;
    await timeoutWorker.DaemonAsync("database", "default", new WorkerOptions { Timeout = 1, MaxTries = 0, Memory = 0 });
    throw new Exception("A blocking job escaped automatic timeout.");
}
if (args.Length == 2 && args[0] == "--restore-durable-command")
{
    using var durableDb = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + args[1] + ";Pooling=False"); durableDb.Open();
    var durableQueue = new DatabaseQueue(durableDb, codec: PackagedCodec());
    var durableJob = durableQueue.Pop() ?? throw new Exception("A fresh process could not reserve the durable command.");
    if (durableJob.Payload["job"] as string != "LaravelDotnet.Queue.CallQueuedHandler@CallAsync") throw new Exception("The packaged durable command lost its handler marker.");
    using var durableServices = new ServiceCollection().AddLaravelDatabaseQueue(_ => durableDb, _ => PackagedCodec()).BuildServiceProvider(validateScopes: true); using var durableScope = durableServices.CreateScope();
    var durableWorker = durableScope.ServiceProvider.GetRequiredService<Worker>(); await durableWorker.ProcessAsync("database", durableJob);
    await durableWorker.DaemonAsync("database", "follow", new WorkerOptions { StopWhenEmpty = true, Sleep = 0, Memory = 0, Timeout = 0, MaxJobs = 5 });
    if (!PackagedDurableCommand.Trace.SequenceEqual(new[] { "persisted", "second", "third" }) || durableWorker.JobsProcessed != 2 || durableQueue.TotalSize() != 1) throw new Exception("A fresh process could not restore/advance/delete the durable chain.");
    durableScope.ServiceProvider.GetRequiredService<ChainCatchCallbackRegistry>().Register("package-chain-failure", (Action<Exception?>)(error => { if (error?.Message != "chain-failure") throw new Exception("Wrong durable chain failure."); PackagedFailingChainCommand.Caught = true; }));
    await durableWorker.DaemonAsync("database", "failures", new WorkerOptions { StopWhenEmpty = true, Sleep = 0, Memory = 0, Timeout = 0, MaxJobs = 5 });
    if (!PackagedFailingChainCommand.Caught || !PackagedFailingChainCommand.FailedCalled || durableWorker.JobsProcessed != 2 || durableQueue.TotalSize() != 0 || !PackagedDurableCommand.Trace.SequenceEqual(new[] { "persisted", "second", "third", "failure-first" })) throw new Exception("A fresh process lost named chain failure callbacks or continued a failed chain.");
    return;
}
{
    var durablePath = Path.Combine(Path.GetTempPath(), "laravel-package-command-" + Guid.NewGuid().ToString("N") + ".db");
    try
    {
        using (var durableDb = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + durablePath + ";Pooling=False"))
        {
            durableDb.Open(); var durableQueue = new DatabaseQueue(durableDb, codec: PackagedCodec()); durableQueue.CreateRepository();
            var durableHead = new PackagedDurableCommand { Message = "persisted" }; durableHead.AllOnConnection("database").AllOnQueue("follow").Chain(new object[] { new PackagedDurableCommand { Message = "second" }, new PackagedDurableCommand { Message = "third" } });
            durableQueue.PushCommand(durableHead);
            var failureHead = new PackagedDurableCommand { Message = "failure-first", ChainCatchCallbacks = new Delegate[] { ChainCatchCallback.Named("package-chain-failure") } };
            failureHead.AllOnConnection("database").AllOnQueue("failures").Chain(new object[] { new PackagedFailingChainCommand(), new PackagedDurableCommand { Message = "should-not-run" } }); durableQueue.PushCommand(failureHead, "failures");
        }
        var childInfo = new System.Diagnostics.ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true };
        childInfo.ArgumentList.Add(System.Reflection.Assembly.GetExecutingAssembly().Location); childInfo.ArgumentList.Add("--restore-durable-command"); childInfo.ArgumentList.Add(durablePath);
        using var child = System.Diagnostics.Process.Start(childInfo) ?? throw new Exception("Could not start durable command consumer.");
        if (!child.WaitForExit(30000)) { child.Kill(entireProcessTree: true); child.WaitForExit(); throw new Exception("Durable command consumer timed out."); }
        if (child.ExitCode != 0) throw new Exception("Durable command consumer failed in a fresh process.");
        using (var batchDb = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + durablePath + ";Pooling=False"))
        {
            batchDb.Open(); new SqliteBatchRepository(batchDb).CreateRepository(); using var producerServices = new ServiceCollection().BuildServiceProvider();
            var pending = new PendingBatch(producerServices, new object[] { new PackagedBatchedCommand { Message = "batch-one" }, new PackagedBatchedCommand { Message = "batch-two" } }).WithName("persisted batch").Then(BatchCallback.Named("packaged-batch-done"));
            var wrapper = new ChainedBatch(pending); wrapper.AllOnConnection("database").AllOnQueue("batch-work").Chain(new object[] { new PackagedDurableCommand { Message = "after-batch" } });
            new DatabaseQueue(batchDb, codec: PackagedCodec()).PushCommand(wrapper, "batch-root");
        }
        foreach (var batchPhase in new[] { "--prepare-durable-batch", "--finish-durable-batch" })
        {
            var batchInfo = new System.Diagnostics.ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true }; batchInfo.ArgumentList.Add(System.Reflection.Assembly.GetExecutingAssembly().Location); batchInfo.ArgumentList.Add(batchPhase); batchInfo.ArgumentList.Add(durablePath);
            using var batchChild = System.Diagnostics.Process.Start(batchInfo) ?? throw new Exception("Could not start durable batch consumer.");
            if (!batchChild.WaitForExit(30000)) { batchChild.Kill(entireProcessTree: true); batchChild.WaitForExit(); throw new Exception("Durable batch consumer timed out."); }
            if (batchChild.ExitCode != 0) throw new Exception("Durable batch consumer failed in a fresh process.");
        }
    }
    finally { if (File.Exists(durablePath)) File.Delete(durablePath); }
}
{
    var failurePath = Path.Combine(Path.GetTempPath(), "laravel-package-failures-" + Guid.NewGuid().ToString("N") + ".json");
    try
    {
        var fileFailures = new FileFailedJobProvider(failurePath); fileFailures.Log("file", "q", "{\"uuid\":\"parent-file\"}", new Exception("parent-file-error"));
        var failureInfo = new System.Diagnostics.ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true }; failureInfo.ArgumentList.Add(System.Reflection.Assembly.GetExecutingAssembly().Location); failureInfo.ArgumentList.Add("--read-file-failures"); failureInfo.ArgumentList.Add(failurePath);
        using var failureChild = System.Diagnostics.Process.Start(failureInfo) ?? throw new Exception("Could not start the file failure consumer.");
        if (!failureChild.WaitForExit(30000)) { failureChild.Kill(entireProcessTree: true); failureChild.WaitForExit(); throw new Exception("File failure consumer timed out."); }
        if (failureChild.ExitCode != 0 || !new FileFailedJobProvider(failurePath).Ids().SequenceEqual(new object?[] { "child-file" })) throw new Exception("File-backed failures did not survive separate-process read/update.");
    }
    finally { if (File.Exists(failurePath)) File.Delete(failurePath); }
}
if (Str.Markdown("# Hello") != "<h1>Hello</h1>\n" || Str.Of("**Hello**").InlineMarkdown().Value() != "<strong>Hello</strong>\n" || !Str.Markdown("www.example.com").Contains("href=\"http://www.example.com\"")) throw new Exception("Packaged Markdown lost rendering, extensions or embedded URL patterns.");
foreach (var childMode in new[] { "--worker-kill", "--worker-timeout" })
{
    var killInfo = new System.Diagnostics.ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
    killInfo.ArgumentList.Add(System.Reflection.Assembly.GetExecutingAssembly().Location); killInfo.ArgumentList.Add(childMode);
    using var killProcess = System.Diagnostics.Process.Start(killInfo) ?? throw new Exception("Could not start isolated worker termination test."); var killOutput = killProcess.StandardOutput.ReadToEndAsync(); var killError = killProcess.StandardError.ReadToEndAsync();
    if (!killProcess.WaitForExit(30000)) { killProcess.Kill(entireProcessTree: true); killProcess.WaitForExit(); throw new Exception("Isolated worker termination timed out."); }
    var killOutputText = await killOutput; var killErrorText = await killError;
    if (killProcess.ExitCode != (childMode == "--worker-kill" ? 124 : 125) || !killOutputText.Contains(childMode == "--worker-kill" ? "worker-stop:124:TimedOut" : "worker-stop:125:TimedOut") || (childMode == "--worker-timeout" && (killOutputText.IndexOf("signal:14", StringComparison.Ordinal) < 0 || killOutputText.IndexOf("job-timeout", StringComparison.Ordinal) < killOutputText.IndexOf("signal:14", StringComparison.Ordinal) || killOutputText.IndexOf("worker-stop:", StringComparison.Ordinal) < killOutputText.IndexOf("job-timeout", StringComparison.Ordinal)))) throw new Exception("Packaged worker termination lost exit status or event ordering: " + killErrorText);
}
if (Str.Of("foo").Hash("xxh3").Value() != "ab6e5f64077e7d8a" || Str.Of("foobarbaz").Hash("sha256").Value() != Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("foobarbaz"u8))) throw new Exception("Packaged string hashing lost algorithms or digest representation.");
var dumpValues = new List<object?>();
var oldDumpHandler = VarDumper.SetHandler((value, label) => { dumpValues.Add(value); dumpValues.Add(label); return null; });
try { var inspected = Str.Of("inspect"); if (!ReferenceEquals(inspected, inspected.Dump("extra")) || !dumpValues.SequenceEqual(new object?[] { "inspect", "1", "extra", "2" })) throw new Exception("Packaged fluent dumping lost order, labels or receiver identity."); }
finally { VarDumper.SetHandler(oldDumpHandler); }
{
    var packagedEncrypter = new LaravelDotnet.Encryption.Encrypter(LaravelDotnet.Encryption.Encrypter.GenerateKey("aes-256-gcm"), "aes-256-gcm");
    var packagedCiphertext = packagedEncrypter.EncryptBytes(new byte[] { 0xff, 0, 0x80 });
    if (!packagedEncrypter.DecryptBytes(packagedCiphertext).SequenceEqual(new byte[] { 0xff, 0, 0x80 }) || !LaravelDotnet.Encryption.Encrypter.AppearsEncrypted(packagedCiphertext)) throw new Exception("Packaged encryption lost raw bytes or Laravel payloads.");
    if (LaravelDotnet.Encryption.Crypt.WithEncrypter(packagedEncrypter, () => Str.Of("secret").Encrypt().Decrypt().Value()) != "secret") throw new Exception("Packaged fluent encryption lost its scope.");
    var packagedValues = new LaravelDotnet.Encryption.PhpArray { [new byte[] { 0xff }] = "binary key" };
    var packagedDecoded = (LaravelDotnet.Encryption.PhpArray)packagedEncrypter.Decrypt(packagedEncrypter.Encrypt(packagedValues))!;
    if (!Equals(packagedDecoded[new byte[] { 0xff }], "binary key")) throw new Exception("Packaged encryption lost PHP serialized binary keys.");
}
{
    var packagedUri = Str.Of("https://EXAMPLE.com:443/a?x=1#f").ToUri();
    if (packagedUri.Origin() != "https://example.com" || packagedUri.WithPath("b").WithoutFragment().Value() != "https://example.com/b?x=1" || packagedUri.Path() != "a") throw new Exception("Packaged URI values lost schemes, normalization or immutable component changes.");
    if (UriValue.WithUrlGenerator(new PackagedUriGenerator(), () => UriValue.To("factory").Value()) != "https://example.com/factory") throw new Exception("Packaged URI factory resolver failed.");
    var uriResponse = packagedUri.ToResponse();
    if (uriResponse.StatusCode != 302 || uriResponse.TargetUrl != packagedUri.Value() || !uriResponse.Content.Contains("Redirecting to")) throw new Exception("Packaged URI redirect response failed.");
    UriValue.Macro("packagedPath", (MacroCallback)((context, _) => context.Target<UriValue>().WithPath("macro")));
    try { if (((UriValue)packagedUri.InvokeMacro("packagedPath")!).Path() != "macro") throw new Exception("Packaged URI macros failed."); }
    finally { UriValue.FlushMacros(); }
    var queryUri = packagedUri.WithQuery(new Dictionary<string, object?> { ["tags"] = new[] { "first" }, ["filter.role"] = "developer" }).PushOntoQuery("tags", new[] { "first", "second" }).WithoutQuery("x");
    if (queryUri.Query().Get("filter.role") is not "developer" || queryUri.Query().Array("tags").Count != 2 || packagedUri.Query().Integer("x") != 1) throw new Exception("Packaged URI query access or immutable nested updates failed.");
    var identifierQuery = new UriValue("/?id=a0a2a2d2-0b87-4a18-83f2-2529882be2de&ulid=01ARZ3NDEKTSV4RRFFQ69G5FAV&day=0&days[work]=1&days[rest]=0&state=pending").Query();
    if (identifierQuery.Uuid("id") != Guid.Parse("a0a2a2d2-0b87-4a18-83f2-2529882be2de") || identifierQuery.Ulid("ulid")?.ToString() != "01ARZ3NDEKTSV4RRFFQ69G5FAV" || identifierQuery.Enum<DayOfWeek>("day") != DayOfWeek.Sunday || identifierQuery.Enums<DayOfWeek>("days")["work"] != DayOfWeek.Monday || identifierQuery.Enum<PackagedStatus>("state") != PackagedStatus.Pending) throw new Exception("Packaged query identifiers or enums failed.");
    var binaryQuery = queryUri.ReplaceQuery(new PhpValueArray { [new byte[] { 0xff }] = new byte[] { 0xfe } });
    if (binaryQuery.RawQuery != "%FF=%FE" || !((byte[])binaryQuery.Query().ToArrayUtf8()[new byte[] { 0xff }]!).SequenceEqual(new byte[] { 0xfe })) throw new Exception("Packaged URI query binary keys or values were lost.");
    if (System.Text.Json.JsonSerializer.Deserialize<UriValue>(System.Text.Json.JsonSerializer.Serialize(packagedUri))!.Value() != packagedUri.Value()) throw new Exception("Packaged URI JSON conversion failed.");
}
var packagedDate = Str.Of("1970-01-01 12:00:00").ToDate(timezone: "Asia/Kathmandu");
if (packagedDate.Offset != TimeSpan.FromHours(5.5) || packagedDate.Hour != 12 || Str.Of("2020-01-01").ToDate("!Y-m-d").Hour != 0 || new UriValue("/?date=2020-01-01").Query().Date("date")?.Year != 2020) throw new Exception("Packaged date parsing or pinned timezone history failed.");
var packagedEnumData = new Fluent(new Dictionary<string, object?> { ["day"] = 0, ["days"] = new object?[] { null, false, 1 }, ["invalid"] = "wrong" });
if (packagedEnumData.Enum<DayOfWeek>("day") != DayOfWeek.Sunday || !Equals(packagedEnumData.Enum("day", typeof(DayOfWeek)), DayOfWeek.Sunday) || packagedEnumData.Enums<DayOfWeek>("days").Count != 3 || !Equals(packagedEnumData.WhenEnum("day", typeof(DayOfWeek), value => value.ToString()), "Sunday")) throw new Exception("Packaged Fluent native enum accessors failed.");
try { packagedEnumData.Enum<DayOfWeek>("invalid"); throw new Exception("Packaged invalid enum input was silently ignored."); } catch (ArgumentException) { }
var routeOptions = new QueueRoutes().Set(new Dictionary<Type, object?> { [typeof(PackagedSyncCommand)] = new QueueRoute("redis", "reports") });
routeOptions.Forward(new Dictionary<string, object?> { ["reports"] = "audit" }, connection: "redis");
if (routeOptions.GetQueue(new PackagedSyncCommand()) != "reports" || routeOptions.ForwardedQueue("reports", "redis") != "audit") throw new Exception("Packaged bulk queue routing failed.");
var queueableOptions = new PackagedQueuedCommand();
queueableOptions.AllOnQueue("imports").AllOnConnection("redis").OnGroup("group").Through(new object?[] { "middleware" }).WithoutDelay()
    .WithDeduplicator((Func<string, string>)(value => "dedupe:" + value));
if (queueableOptions.ChainQueue != "imports" || queueableOptions.ChainConnection != "redis" || queueableOptions.MessageGroup != "group" || !Equals(queueableOptions.Deduplicator!.DynamicInvoke("job"), "dedupe:job")) throw new Exception("Packaged queueable options failed.");
var interactionCommand = new PackagedInteractionCommand().WithFakeQueueInteractions();
interactionCommand.Release(30);
interactionCommand.AssertReleased(30).AssertNotDeleted().AssertNotFailed();
interactionCommand.Fail("package failure"); interactionCommand.AssertFailedWith("package failure");
var syncTrace = new PackagedSyncTrace();
var packagedQueueReports = new PackagedQueueReports();
using var syncServices = new ServiceCollection().AddSingleton(syncTrace).AddSingleton<IQueueExceptionReporter>(packagedQueueReports).AddLaravelSyncQueue().BuildServiceProvider(validateScopes: true);
using var syncScope = syncServices.CreateScope();
var syncDriver = syncScope.ServiceProvider.GetRequiredService<SyncQueue>();
var syncCommand = new PackagedSyncCommand { Value = 42 };
syncCommand.Through(typeof(PackagedSyncMiddleware));
if (!Equals(syncDriver.Push(syncCommand), 0) || syncTrace.Value != 42 || syncCommand.Value != 42 || syncDriver.Size() != 0 || !syncTrace.Steps.SequenceEqual(new[] { "before", "handled", "after" })) throw new Exception("Packaged synchronous command execution failed.");
var packagedControl = new PackagedInteractionCommand().WithFakeQueueInteractions();
if (!Equals(await LaravelDotnet.Queue.Middleware.Skip.When(true).HandleAsync(packagedControl, _ => throw new Exception("skip next")), false)) throw new Exception("Packaged skip middleware failed.");
await LaravelDotnet.Queue.Middleware.Release.When(true, 7).HandleAsync(packagedControl, _ => throw new Exception("release next")); packagedControl.AssertReleased(7);
var controlError = new InvalidOperationException("control");
try { await new LaravelDotnet.Queue.Middleware.FailOnException(typeof(InvalidOperationException)).HandleAsync(packagedControl, _ => throw controlError); throw new Exception("Missing filter rethrow."); }
catch (InvalidOperationException error) when (ReferenceEquals(error, controlError)) { packagedControl.AssertFailedWith(controlError); }
var namedLimiter = syncScope.ServiceProvider.GetRequiredService<LaravelDotnet.Cache.RateLimiter>();
namedLimiter.For<string>("package-policy", value => new[] { LaravelDotnet.Cache.RateLimiting.Limit.PerSecond(3).By(value), LaravelDotnet.Cache.RateLimiting.Limit.PerMinute(5).By(value) });
var namedLimits = (LaravelDotnet.Cache.RateLimiting.Limit[])namedLimiter.Limiter("package-policy")!("user")!;
if (!Equals(namedLimits[0].Key, "user:attempts:3:decay:1") || !Equals(namedLimits[1].Key, "user:attempts:5:decay:60")) throw new Exception("Packaged named policies failed.");
LaravelDotnet.Cache.RateLimiter.Macro("package-macro", (Func<string>)(() => "macro"));
try { if (!Equals(namedLimiter.InvokeMacro("package-macro"), "macro")) throw new Exception("Packaged limiter macro failed."); }
finally { LaravelDotnet.Cache.RateLimiter.FlushMacros(); }
namedLimiter.For("package-queue-rate", () => LaravelDotnet.Cache.RateLimiting.Limit.PerHour(1));
var rateJobs = new List<QueueJob>(); syncScope.ServiceProvider.GetRequiredService<LaravelDotnet.Events.EventDispatcher>().Listen<LaravelDotnet.Queue.Events.JobProcessed>(value => rateJobs.Add(value.Job));
var admittedCommand = new PackagedSyncCommand { Value = 43 }; admittedCommand.Through(new LaravelDotnet.Queue.Middleware.RateLimited("package-queue-rate").ReleaseAfter(13));
var limitedCommand = new PackagedSyncCommand { Value = 99 }; limitedCommand.Through(new LaravelDotnet.Queue.Middleware.RateLimited("package-queue-rate").ReleaseAfter(13));
syncDriver.Push(admittedCommand); syncDriver.Push(limitedCommand);
if (syncTrace.Value != 43 || rateJobs.Count != 2 || !rateJobs[1].IsReleased || rateJobs[1].IsDeleted) throw new Exception("Packaged queued rate limiting failed.");
var throttledCommand = new PackagedThrottledCommand();
throttledCommand.Through(new LaravelDotnet.Queue.Middleware.ThrottlesExceptions(1, 60).By("package-throttle").Backoff(1).Report());
syncDriver.Push(throttledCommand); syncDriver.Push(throttledCommand);
if (packagedQueueReports.Count != 1 || !rateJobs[^1].IsReleased || rateJobs[^1].HasFailed) throw new Exception("Packaged exception throttling failed.");
var batchCommand = new PackagedBatchCommand().WithBatchId("real-batch");
var (batchSelf, packagedBatch) = batchCommand.WithFakeBatch(id: "package-batch", totalJobs: 3, pendingJobs: 3);
packagedBatch.Add(new[] { "one", "two" });
if (!ReferenceEquals(batchSelf, batchCommand) || !ReferenceEquals(packagedBatch, batchCommand.Batch()) || !batchCommand.Batching() || packagedBatch.TotalJobs != 5 || packagedBatch.PendingJobs != 3 || batchCommand.BatchId != "real-batch") throw new Exception("Packaged batch references or fake accounting failed.");
var batchCopy = (PackagedBatchCommand)new QueueCommandSerializer().Capture(batchCommand).Restore();
packagedBatch.Cancel();
if (batchCommand.Batching() || !batchCopy.Batching() || batchCopy.FakeBatch!.Added.Count != 2) throw new Exception("Packaged batch capture lost independent fake state.");
using (var batchDatabase = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"))
{
    batchDatabase.Open(); var batchRepository = new SqliteBatchRepository(batchDatabase, createId: () => "package-persisted"); batchRepository.CreateRepository();
    var storedBatch = batchRepository.Store("package", new Dictionary<string, object?> { ["allowFailures"] = true }); batchRepository.IncrementTotalJobs(storedBatch.Id, 2);
    batchRepository.IncrementFailedJobs(storedBatch.Id, "job"); var storedCounts = batchRepository.DecrementPendingJobs(storedBatch.Id, "job");
    if (storedCounts.PendingJobs != 1 || storedCounts.FailedJobs != 1 || storedBatch.Fresh()!.FailedJobIds.Length != 0 || !storedBatch.Fresh()!.AllowsFailures()) throw new Exception("Packaged batch repository lost atomic counters or options.");
    storedBatch.Cancel(); if (!storedBatch.Fresh()!.Cancelled()) throw new Exception("Packaged batch repository cancellation failed.");
    storedBatch.Delete(); if (storedBatch.Fresh() is not null) throw new Exception("Packaged batch repository deletion failed.");
    using var batchCodec = new ManagedBatchOptionsSerializer();
    using var batchServices = new ServiceCollection().AddLaravelBatches().AddLaravelSyncQueue()
        .AddScoped<IBatchRepository>(provider => new SqliteBatchRepository(batchDatabase, serializer: batchCodec, services: provider)).BuildServiceProvider(validateScopes: true);
    using (var queuedModelsDb = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:"))
    {
        queuedModelsDb.Open();
        using (var setupModels = queuedModelsDb.CreateCommand()) { setupModels.CommandText = "CREATE TABLE packaged_models (id INTEGER PRIMARY KEY, name TEXT); INSERT INTO packaged_models VALUES (1,'current')"; setupModels.ExecuteNonQuery(); }
        var queuedMorphMap = new LaravelDotnet.Database.Eloquent.MorphMap().Register<PackagedQueuedModel>("packaged-model");
        using var modelServices = new ServiceCollection().AddLaravelSyncQueue().AddLaravelQueuedModels((_, _) => queuedModelsDb, queuedMorphMap).BuildServiceProvider(validateScopes: true);
        using var modelScope = modelServices.CreateScope();
        var lifecycleModel = LaravelDotnet.Database.Eloquent.Model.Create<PackagedLifecycleModel>();
        if (!lifecycleModel.Initialized || !LaravelDotnet.Database.Eloquent.Model.HasGlobalScope<PackagedLifecycleModel>("package")) throw new Exception("Packaged model lifecycle hooks were not invoked.");
        using (var pivotSetup = queuedModelsDb.CreateCommand()) { pivotSetup.CommandText = "CREATE TABLE packaged_pivots(project_id INTEGER,user_id INTEGER); INSERT INTO packaged_pivots VALUES(1,2)"; pivotSetup.ExecuteNonQuery(); }
        var packagedPivot = new PackagedQueuedPivot(); packagedPivot.SetAttribute("project_id", 1); packagedPivot.SetAttribute("user_id", 2);
        var pivotSnapshot = modelScope.ServiceProvider.GetRequiredService<IQueueCommandSerializer>().Capture(new PackagedPivotCommand { Pivot = packagedPivot });
        var restoredPivot = ((PackagedPivotCommand)pivotSnapshot.Restore()).Pivot;
        if (restoredPivot.GetQueueableId()?.ToString() != "project_id:1:user_id:2" || !restoredPivot.Save(queuedModelsDb)) throw new Exception("Packaged composite pivot restoration failed.");
        var failedJobs = new LaravelDotnet.Queue.Failed.DatabaseUuidFailedJobProvider(queuedModelsDb); failedJobs.CreateRepository();
        var databaseQueue = new LaravelDotnet.Queue.DatabaseQueue(queuedModelsDb); databaseQueue.CreateRepository();
        databaseQueue.GetTable().Insert(queuedModelsDb, new Dictionary<string, object?> { ["queue"] = "default", ["payload"] = "{\"uuid\":\"package-job\",\"displayName\":\"PackageJob\"}", ["attempts"] = 0, ["reserved_at"] = null, ["available_at"] = 0, ["created_at"] = 0 });
        if (databaseQueue.PendingSize() != 1 || databaseQueue.TotalSize() != 1 || databaseQueue.PendingJobs().Single().Uuid != "package-job") throw new Exception("Packaged database queue inspection failed.");
        var reservedDatabaseJob = databaseQueue.Pop() ?? throw new Exception("Packaged database queue reservation failed.");
        if (reservedDatabaseJob.Attempts != 1 || reservedDatabaseJob.Uuid != "package-job" || databaseQueue.Pop() != null) throw new Exception("Packaged database queue reservation metadata failed.");
        reservedDatabaseJob.Release(); var releasedDatabaseJob = databaseQueue.Pop() ?? throw new Exception("Packaged database queue release failed.");
        if (releasedDatabaseJob.Attempts != 2 || releasedDatabaseJob.RawBody != reservedDatabaseJob.RawBody) throw new Exception("Packaged database queue release lost metadata."); releasedDatabaseJob.Delete();
        databaseQueue.Push("PackagedHandler@Send", new { value = 42 }, "emails"); var namedDatabaseJob = databaseQueue.Pop("emails") ?? throw new Exception("Packaged named handler submission failed.");
        if (namedDatabaseJob.Payload["job"] as string != "PackagedHandler@Send") throw new Exception("Packaged named handler payload failed."); namedDatabaseJob.Delete();
        var deferredDatabaseQueue = new DatabaseQueue(queuedModelsDb, dispatchAfterCommit: true); var databaseTransactionManager = new LaravelDotnet.Database.DatabaseTransactions(queuedModelsDb);
        databaseTransactionManager.Transaction(_ => { if (deferredDatabaseQueue.Push("AfterCommitHandler") != null || deferredDatabaseQueue.TotalSize() != 0) throw new Exception("Packaged database queue inserted before commit."); return 0; });
        var committedDatabaseJob = deferredDatabaseQueue.Pop() ?? throw new Exception("Packaged database queue lost its committed submission."); committedDatabaseJob.Delete();
        using var registeredQueues = new ServiceCollection().AddLaravelDatabaseQueue(_ => queuedModelsDb, _ => PackagedCodec().RegisterJson<PackagedInterruptibleCommand>("interruptible"), table: "registered_jobs").BuildServiceProvider(validateScopes: true);
        using var registeredQueueScope = registeredQueues.CreateScope(); var registeredQueueManager = registeredQueueScope.ServiceProvider.GetRequiredService<QueueManager>();
        var registeredDatabaseQueue = (DatabaseQueue)registeredQueueManager.Connection(); registeredDatabaseQueue.CreateRepository();
        registeredQueueManager.Pause("database", "emails"); registeredQueueManager.PauseAll(); registeredQueueManager.ResumeAll();
        if (!registeredQueueManager.IsPaused("database", "emails") || registeredQueueManager.IsPaused("database", "default") || !registeredQueueManager.GetPausedQueues("database", new[] { "default", "emails" }).SequenceEqual(new[] { "emails" })) throw new Exception("Packaged queue pause state lost global/individual isolation.");
        registeredQueueManager.Resume("database", "emails"); if (registeredQueueManager.IsPaused("database", "emails") || registeredQueueManager.ParseQueue("database:foo:bar") != ("database", "foo:bar")) throw new Exception("Packaged queue resume or parsing failed.");
        registeredQueueScope.ServiceProvider.GetRequiredService<BusDispatcher>().Dispatch(new PackagedDurableCommand { Message = "registered" });
        var registeredJob = await registeredQueueScope.ServiceProvider.GetRequiredService<Worker>().RunNextJobAsync("database", "default", new WorkerOptions { Sleep = 0 }) ?? throw new Exception("Packaged worker did not receive bus dispatch.");
        if (PackagedDurableCommand.Observed != "registered" || registeredDatabaseQueue.TotalSize() != 0 || !ReferenceEquals(registeredDatabaseQueue, registeredQueueManager.Connection())) throw new Exception("Packaged queue registration lost handling or connection caching.");
        registeredQueueScope.ServiceProvider.GetRequiredService<QueueHandlerRegistry>().Register<PackagedNamedWorkerHandler>("packaged-mail"); registeredDatabaseQueue.Push("packaged-mail", new { value = "named" });
        await registeredQueueScope.ServiceProvider.GetRequiredService<Worker>().RunNextJobAsync("database", "default", new WorkerOptions { Sleep = 0 });
        if (PackagedNamedWorkerHandler.Observed != "named" || registeredDatabaseQueue.TotalSize() != 0) throw new Exception("Packaged named worker handler failed.");
        registeredDatabaseQueue.BulkCommands(new object[] { new PackagedDurableCommand { Message = "daemon-first" }, new PackagedDurableCommand { Message = "daemon-second" } });
        var packagedDaemon = registeredQueueScope.ServiceProvider.GetRequiredService<Worker>();
        if (await packagedDaemon.DaemonAsync("database", "default", new WorkerOptions { StopWhenEmpty = true, Sleep = 0, Memory = 0 }) != 0 || packagedDaemon.LastStopReason != WorkerStopReason.QueueEmpty || packagedDaemon.JobsProcessed != 2 || PackagedDurableCommand.Observed != "daemon-second" || registeredDatabaseQueue.TotalSize() != 0) throw new Exception("Packaged bounded worker lifecycle failed.");
        packagedDaemon.SetName("packaged-custom"); registeredDatabaseQueue.PushCommand(new PackagedDurableCommand { Message = "callback" }, "custom"); Worker.PopUsing("packaged-custom", (pop, _) => ValueTask.FromResult(pop("custom")));
        try { await packagedDaemon.RunNextJobAsync("database", "default", new WorkerOptions { Sleep = 0 }); if (PackagedDurableCommand.Observed != "callback" || registeredDatabaseQueue.TotalSize() != 0) throw new Exception("Packaged custom pop callback failed."); }
        finally { Worker.PopUsing("packaged-custom", null); packagedDaemon.SetName(null); }
        registeredDatabaseQueue.PushCommand(new PackagedInterruptibleCommand());
        var interruptedJob = await packagedDaemon.RunNextJobAsync("database", "default", new WorkerOptions { Sleep = 0 });
        if (PackagedInterruptibleCommand.Signal != 15 || interruptedJob?.GetRunningCommand() != null || packagedDaemon.CurrentJob != null || registeredDatabaseQueue.TotalSize() != 0) throw new Exception("Packaged worker interruption lost notification or active-command cleanup.");
        var failedId = failedJobs.Log("sync", "sync", "{\"uuid\":\"packaged-failure\"}", new InvalidOperationException("package failure"));
        if (!Equals(failedId, "packaged-failure") || failedJobs.Find(failedId)?.Queue != "sync" || failedJobs.Count() != 1 || !failedJobs.Forget(failedId) || failedJobs.Count() != 0) throw new Exception("Packaged failed-job storage lost UUID persistence or deletion.");
        var queuedModel = new PackagedQueuedModel(); queuedModel.SetAttribute("id", 1); queuedModel.SetAttribute("name", "stale");
        var queuedIdentifier = (LaravelDotnet.Database.Eloquent.ModelIdentifier)modelScope.ServiceProvider.GetRequiredService<ModelIdentifierSerializer>().Serialize(queuedModel)!;
        if (queuedIdentifier.MorphAlias != "packaged-model" || queuedIdentifier.GetClass(queuedMorphMap) != typeof(PackagedQueuedModel)) throw new Exception("Packaged model aliases were not configured.");
        var typedModelIds = new LaravelDotnet.Database.Eloquent.ModelIdentifier(typeof(PackagedQueuedModel), new int[] { 1, 999, 1 }, Array.Empty<string>(), null);
        var typedModels = (LaravelDotnet.Database.Eloquent.ModelCollection)modelScope.ServiceProvider.GetRequiredService<ModelIdentifierRestorer>().Restore(typedModelIds)!;
        if (typedModels.Count != 2 || !ReferenceEquals(typedModels[0], typedModels[1]) || !typedModels.RestoredKeys!.SequenceEqual(new[] { 0, 2 })) throw new Exception("Packaged typed model IDs lost collection restoration or original keys.");
        var modelProperties = new ModelIdentifierSerializer().SerializeProperties(new PackagedModelCommand { Model = queuedModel });
        if (modelProperties["Model"] is not LaravelDotnet.Database.Eloquent.ModelIdentifier) throw new Exception("Packaged model property view lost auto-property identity.");
        modelScope.ServiceProvider.GetRequiredService<BusDispatcher>().Dispatch(new PackagedModelCommand { Model = queuedModel });
        if (PackagedModelCommand.Seen != "current") throw new Exception("Packaged model queue did not reload current database values.");
    }
    using var batchScope = batchServices.CreateScope();
    var dispatchedBatch = new PendingBatch(batchScope.ServiceProvider, new object[] {
        new object[] { new PackagedBatchRuntimeCommand { Label = "first" }, new PackagedBatchRuntimeCommand { Label = "second" } },
        (Action)(() => PackagedBatchRuntimeTrace.Handled.Add("closure")),
    }).Then((Action<Batch>)(_ => PackagedBatchRuntimeTrace.Callbacks++)).Dispatch();
    if (!PackagedBatchRuntimeTrace.Handled.SequenceEqual(new[] { "first", "second", "closure" }) || PackagedBatchRuntimeTrace.Callbacks != 1 || dispatchedBatch.TotalJobs != 3 || dispatchedBatch.PendingJobs != 0 || !dispatchedBatch.Finished()) throw new Exception("Packaged pending batches lost chain/delegate execution, callbacks or accounting.");
    PackagedBatchRuntimeTrace.Handled.Clear();
    var chainBus = batchScope.ServiceProvider.GetRequiredService<BusDispatcher>();
    var uniqueLocks = batchScope.ServiceProvider.GetRequiredService<UniqueLock>();
    var uniqueJob = new PackagedUniqueCommand();
    if (!uniqueLocks.Acquire(uniqueJob) || uniqueLocks.Acquire(new PackagedUniqueCommand()) || string.IsNullOrEmpty(uniqueJob.UniqueLockOwner)) throw new Exception("Packaged unique acquisition lost duplicate or owner semantics.");
    chainBus.Dispatch(uniqueJob);
    var uniqueReplacement = new PackagedUniqueCommand();
    if (!uniqueLocks.Acquire(uniqueReplacement)) throw new Exception("Packaged queue did not release the unique lease.");
    uniqueLocks.Release(uniqueJob);
    if (uniqueLocks.Acquire(new PackagedUniqueCommand())) throw new Exception("Packaged stale owner removed a replacement lease.");
    uniqueLocks.Release(uniqueReplacement);
    using (var packagedPending = chainBus.Pending(new PackagedUniqueCommand()).AfterResponse()) packagedPending.Dispatch();
    if (uniqueLocks.Acquire(new PackagedUniqueCommand())) throw new Exception("Packaged after-response pending dispatch did not hold the unique lease.");
    if (batchScope.ServiceProvider.GetRequiredService<QueueDispatchContext>().GetHidden("laravel_unique_job_key") is not null) throw new Exception("Packaged pending context leaked.");
    batchScope.ServiceProvider.GetRequiredService<BatchTermination>().Terminate();
    var afterPending = new PackagedUniqueCommand();
    if (!uniqueLocks.Acquire(afterPending)) throw new Exception("Packaged after-response execution did not release uniqueness.");
    uniqueLocks.Release(afterPending);


    var pendingChain = chainBus.Chain(new object[] { new PackagedBatchRuntimeCommand { Label = "chain-first" } }).Append(new PackagedBatchRuntimeCommand { Label = "chain-second" });
    if (pendingChain.DispatchIf(false) is not null || PackagedBatchRuntimeTrace.Handled.Count != 0) throw new Exception("Packaged conditional chain dispatched early.");
    pendingChain.Dispatch();
    chainBus.DispatchChain(new PackagedBatchRuntimeCommand { Label = "chain-third" }, new PackagedBatchRuntimeCommand { Label = "chain-fourth" });
    if (!PackagedBatchRuntimeTrace.Handled.SequenceEqual(new[] { "chain-first", "chain-second", "chain-third", "chain-fourth" })) throw new Exception("Packaged pending chain lost ordering or immediate dispatch.");
    var missingBatchRepository = batchScope.ServiceProvider.GetRequiredService<IBatchRepository>(); var missingBatch = missingBatchRepository.Store(); missingBatchRepository.IncrementTotalJobs(missingBatch.Id, 1);
    var missingBatchJob = new PackagedMissingBatchJob(missingBatch.Id); await new CallQueuedHandler(batchScope.ServiceProvider).CallAsync(missingBatchJob, new PackagedMissingBatchSnapshot());
    if (!missingBatchJob.IsDeleted || missingBatchJob.HasFailed || missingBatch.Fresh()!.PendingJobs != 0 || !missingBatch.Fresh()!.Finished()) throw new Exception("Packaged missing-model batch success accounting failed.");
    var namedCallbacks = new BatchCallbackRegistry().Register("package-done", (Action<Batch>)(_ => PackagedBatchRuntimeTrace.NamedCallbacks++));
    using var namedServices = new ServiceCollection().AddSingleton(namedCallbacks).AddLaravelBatches()
        .AddScoped<IBatchRepository>(provider => new SqliteBatchRepository(batchDatabase, "named_job_batches", services: provider)).BuildServiceProvider(validateScopes: true);
    string namedBatchId;
    using (var namedScope = namedServices.CreateScope())
    {
        var namedRepository = (SqliteBatchRepository)namedScope.ServiceProvider.GetRequiredService<IBatchRepository>(); namedRepository.CreateRepository();
        var namedBatch = namedRepository.Store(options: new PendingBatch(namedScope.ServiceProvider, []).Then(BatchCallback.Named("package-done")).Options); namedBatchId = namedBatch.Id; namedRepository.IncrementTotalJobs(namedBatchId, 1);
    }
    Batch namedJsonBatch;
    using (var nextNamedScope = namedServices.CreateScope())
    {
        var namedBatch = nextNamedScope.ServiceProvider.GetRequiredService<IBatchRepository>().Find(namedBatchId)!; namedBatch.RecordSuccessfulJob("job"); namedJsonBatch = namedBatch.Fresh()!;
    }
    using var namedBatchDocument = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(namedJsonBatch));
    if (namedBatchDocument.RootElement.GetProperty("options").GetProperty("then")[0].GetString() != "package-done" || namedBatchDocument.RootElement.TryGetProperty("failedJobIds", out _)) throw new Exception("Packaged batch JSON lost callback keys or exposed internal metadata.");
    if (PackagedBatchRuntimeTrace.NamedCallbacks != 1) throw new Exception("Packaged durable callback references failed after reopening the scope.");



}
var batchStage = new LaravelDotnet.Queue.Middleware.SkipIfBatchCancelled(); var batchStageRan = false;
await batchStage.HandleAsync(batchCommand, _ => throw new Exception("Cancelled packaged batch ran."), syncScope.ServiceProvider);
var batchStageResult = await batchStage.HandleAsync(batchCopy, _ => { batchStageRan = true; return ValueTask.FromResult<object?>(42); }, syncScope.ServiceProvider);
if (!batchStageRan || batchStageResult is not null) throw new Exception("Packaged batch cancellation stage failed.");
var overlapStore = syncScope.ServiceProvider.GetRequiredService<LaravelDotnet.Cache.ArrayCacheStore>();
var overlapMiddleware = new LaravelDotnet.Queue.Middleware.WithoutOverlapping("package").Shared().ReleaseAfter(9);
var overlapCommand = new PackagedInteractionCommand().WithFakeQueueInteractions(); var overlapLease = overlapStore.Lock(overlapMiddleware.GetLockKey(overlapCommand));
if (!overlapLease.Acquire()) throw new Exception("Packaged overlap setup failed.");
await overlapMiddleware.HandleAsync(overlapCommand, _ => throw new Exception("contender ran"), syncScope.ServiceProvider); overlapCommand.AssertReleased(9);
overlapLease.Release(); var overlapRan = false;
await overlapMiddleware.HandleAsync(overlapCommand, _ => { overlapRan = true; return ValueTask.FromResult<object?>(42); }, syncScope.ServiceProvider);
if (!overlapRan || !overlapStore.Lock(overlapMiddleware.GetLockKey(overlapCommand)).Acquire()) throw new Exception("Packaged overlap cleanup failed.");
var missingModelJob = new PackagedMissingModelJob();
await new CallQueuedHandler(syncScope.ServiceProvider).CallAsync(missingModelJob, new PackagedMissingModelSnapshot());
if (!missingModelJob.IsDeleted || missingModelJob.HasFailed) throw new Exception("Packaged missing-model restoration policy failed.");
var packagedBusQueue = new PackagedBusQueue();
using var packagedBusServices = new ServiceCollection().AddSingleton(new PackagedBusDependency()).AddLaravelBus(options =>
{
    options.Map<PackagedBusCommand, PackagedBusHandler>();
    options.QueueResolver = (_, _) => packagedBusQueue;
}).BuildServiceProvider(validateScopes: true);
using var packagedBusScope = packagedBusServices.CreateScope();
var packagedBus = packagedBusScope.ServiceProvider.GetRequiredService<BusDispatcher>();
if (!Equals(packagedBus.Dispatch(new PackagedBusCommand()), "handled") || !Equals(packagedBus.Dispatch(new PackagedQueuedCommand()), "queued") || packagedBusQueue.Queue != "mail" || !Equals(packagedBusQueue.Delay, 10d)) throw new Exception("Packaged command bus dispatch failed.");
var fingerprintContext = new DefaultHttpContext();
fingerprintContext.Connection.RemoteIpAddress = System.Net.IPAddress.Loopback;
fingerprintContext.SetEndpoint(new Microsoft.AspNetCore.Routing.RouteEndpoint(_ => Task.CompletedTask, Microsoft.AspNetCore.Routing.Patterns.RoutePatternFactory.Parse("foo/bar/{id}"), 0, new EndpointMetadataCollection(new Microsoft.AspNetCore.Routing.HttpMethodMetadata(new[] { "GET", "HEAD" })), "fingerprint"));
if (fingerprintContext.Request.Fingerprint() != "74596aca6e1044e0d3a066f5bbc4e04bb1d7f89f") throw new Exception("Packaged request fingerprint failed.");
var uriRequest = new DefaultHttpContext().Request;
uriRequest.Scheme = "https"; uriRequest.Host = new HostString("example.com"); uriRequest.Path = "/";
uriRequest.QueryString = new QueryString("?a=%FF&z=last");
if (uriRequest.FullUrlWithQuery(new Dictionary<string, object?> { ["page"] = 2 }) != "https://example.com/?a=%FF&z=last&page=2" || uriRequest.FullUrlWithoutQuery("z") != "https://example.com/?a=%FF") throw new Exception("Packaged request query mutations lost binary values.");
if (uriRequest.FullUrl() != "https://example.com/?a=%FF&z=last" || !((byte[])uriRequest.Uri().Query().GetUtf8("a")!).SequenceEqual(new byte[] { 0xff })) throw new Exception("Packaged request URI normalization failed.");
var temporalRequest = new DefaultHttpContext().Request;
temporalRequest.Method = "POST"; temporalRequest.ContentType = "application/json";
temporalRequest.Body = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("{\"date\":-1.5,\"duration\":\"P1Y2M\"}"));
var temporalInput = await temporalRequest.ReadLaravelInputAsync();
temporalInput.Merge(new Dictionary<string, object?> { ["day"] = false, ["days"] = new object?[] { null, 1 } });
if (temporalInput.Enum<DayOfWeek>("day") != DayOfWeek.Sunday || !Equals(temporalInput.Enum("day", typeof(DayOfWeek)), DayOfWeek.Sunday) || temporalInput.Enums<DayOfWeek>("days").Count != 2 || !Equals(temporalInput.WhenEnum("day", typeof(DayOfWeek), day => day.ToString()), "Sunday")) throw new Exception("Packaged HTTP native enums failed.");
if (temporalInput.Date("date") != DateTimeOffset.UnixEpoch.AddSeconds(-1.5) || temporalInput.Interval("duration")?.Months != 2) throw new Exception("Packaged HTTP temporal accessors failed.");
var packagedTemporal = new Fluent(new Dictionary<string, object?> { ["created"] = -1.5, ["duration"] = "P1Y2M", ["minutes"] = 90 });
if (packagedTemporal.Date("created") != DateTimeOffset.UnixEpoch.AddSeconds(-1.5) || packagedTemporal.Interval("duration")?.Years != 1 || packagedTemporal.Interval("minutes", IntervalUnit.Minute)?.Minutes != 90) throw new Exception("Packaged Fluent temporal accessors failed.");
var packagedInterval = new UriValue("/?duration=P1Y2M3DT4H5M6S&minutes=90").Query();
if (packagedInterval.Interval("duration")?.Months != 2 || packagedInterval.Interval("minutes", IntervalUnit.Minute)?.Minutes != 90 || CalendarInterval.Make("1.5 hours")?.ToTimeSpan() != TimeSpan.FromMinutes(90)) throw new Exception("Packaged interval parsing, units or duration conversion failed.");
var fluentOriginal = Str.Of(" LaravelPhpFramework ");
if (Str.Of("SN/123456").Scan("SN/%d").First() is not long scanned || scanned != 123456 || !((byte[])new LaravelDotnet.Support.Stringable(new byte[] { 0xff }.AsSpan()).ScanUtf8("%c"u8)[0]!).SequenceEqual(new byte[] { 0xff })) throw new Exception("Packaged scanning lost typed numbers or raw fields.");
if (Str.Ascii("ä ö ü", "de") != "ae oe ue" || Str.Of("ü").Ascii().Value() != "u" || !Str.AsciiUtf8(new byte[] { 0xff, 0xc3, 0xbc }, "en").SequenceEqual(Array.Empty<byte>())) throw new Exception("Packaged ASCII conversion lost maps, embedded data or malformed-byte behavior.");
if (Str.Transliterate("中文", strict: true) != "zhong wen" || Str.Of("🎂🚧🏆").Transliterate("H").Value() != "HHH" || !Str.TransliterateUtf8("🎂"u8, new byte[] { 0xff }).SequenceEqual(new byte[] { 0xff }) || AppContext.GetData("System.Globalization.AppLocalIcu") is not null) throw new Exception("Packaged transliteration lost native ICU, raw fallback bytes or isolated globalization configuration.");
if (Str.Slug("user@host") != "user-at-host" || Str.Of("ä ö ü").Slug(language: "de").Value() != "ae-oe-ue" || Str.Slug("سلام دنیا", language: null) != "سلام-دنیا" || Str.Slug("a b", "..") != "a..b" || !Str.Of("üéx").Slug("é"u8, null).ToBytes().SequenceEqual(new byte[] { 0xbc, 0xc3, 0xa9, 0x78 })) throw new Exception("Packaged slugs lost locale conversion, dictionaries, trim continuation or raw results.");
var htmlValue = Str.Of("<b>x&y</b>").ToHtmlString();
using var htmlWriter = new StringWriter();
new Microsoft.AspNetCore.Html.HtmlContentBuilder().Append("<tag>").AppendHtml(htmlValue).WriteTo(htmlWriter, System.Text.Encodings.Web.HtmlEncoder.Default);
if (htmlWriter.ToString() != "&lt;tag&gt;<b>x&y</b>" || htmlValue.IsEmpty() || new LaravelDotnet.Support.HtmlString(null).ToHtml() is not null || Str.Of("<b>a</b><i>b</i>").StripTags(new[] { "b" }).Value() != "<b>a</b>b" || !new LaravelDotnet.Support.Stringable(new byte[] { 0xff, 0x3c, 0x62, 0x3e, 0xfe, 0x3c, 0x2f, 0x62, 0x3e }.AsSpan()).StripTags().ToBytes().SequenceEqual(new byte[] { 0xff, 0xfe })) throw new Exception("Packaged HTML values lost rendering, null semantics, allowed tags or raw bytes.");
if (Str.Of("C:foo/bar.php").Basename(".php", StringPathStyle.Windows).Value() != "bar" || Str.Of("C:foo").Dirname(style: StringPathStyle.Windows).Value() != "C:." || Str.Of("/a/b").Dirname(style: StringPathStyle.Unix).Value() != "/a" || Str.Of("Vendor\\Thing").ClassBasename().Value() != "Thing" || Str.Of("Class@method").ParseCallback() != ("Class", "method") || !new LaravelDotnet.Support.Stringable(new byte[] { 0xff, 0x40, 0xfe }.AsSpan()).ParseCallbackUtf8().Target.SequenceEqual(new byte[] { 0xff })) throw new Exception("Packaged path helpers lost platform styles, metadata, suffixes or raw callback parsing.");
var replacedRaw = Str.ReplaceMatchesManyUtf8("/./u", "x", new Dictionary<string, byte[]> { ["valid"] = "a"u8.ToArray(), ["invalid"] = new byte[] { 0xff } });
if (Str.ReplaceMatches("/ba(.)/", captures => "ba" + captures["1"].ToUpperInvariant(), "foo baz bar") != "foo baZ baR" || Str.Of("Hello world!").ReplaceMatches("/world/", captures => captures["0"].ToUpperInvariant()).Value() != "Hello WORLD!" || Str.ReplaceMatches(new[] { "/bar/", "/baz/" }, new[] { "XXX", "YYY" }, "foo bar baz") != "foo XXX YYY" || replacedRaw.Count != 1 || !replacedRaw["valid"].SequenceEqual("x"u8.ToArray())) throw new Exception("Packaged regex replacement lost callbacks, pattern arrays or failed-entry omission.");
if (Str.Match("/a(b)?/", "a") != "a" || Str.MatchAll("/a(b)?/", "a").All().Values.Single() is not "" || Str.Of("foo bar").Match("/foo (.*)/").Upper().Value() != "BAR" || !Str.IsMatch(new[] { "/missing/", "/bar/" }, "foo bar") || !Str.MatchUtf8("/(.)/", new byte[] { 0xff }).SequenceEqual(new byte[] { 0xff }) || Str.MatchAll("/(*LIMIT_MATCH=10)a|((b+)+c)/", "a" + new string('b', 100) + "X").Count != 1) throw new Exception("Packaged regex extraction lost capture fallback, predicates, raw bytes or partial results.");
var splitPieces = Str.Of("é,x").Split("/(,)/", flags: StringSplitFlags.DelimiterCapture | StringSplitFlags.OffsetCapture).All().Values.Cast<StringSplitSegment>().ToArray();
if (!Str.Of("Foo Bar Baz").Explode(" ", 2).All().Values.SequenceEqual(new[] { "Foo", "Bar Baz" }) || !Str.Of("é😀x").Split(2).All().Values.SequenceEqual(new[] { "é😀", "x" }) || !splitPieces.Select(piece => piece.Offset).SequenceEqual(new[] { 0, 2, 3 }) || !new LaravelDotnet.Support.Stringable(new byte[] { 0xff, 0x2c, 0x61 }.AsSpan()).ExplodeUtf8(","u8)[0].SequenceEqual(new byte[] { 0xff }) || Str.Of("a\r\nb").Split("//").Count != 6) throw new Exception("Packaged splitting lost literal limits, Unicode chunks, byte offsets or PHP newline settings.");
if (Str.Of("1.9e2 trailing").ToInteger() != 190 || Str.Of("0xff").ToInteger(0) != 255 || Str.Of("999999999999999999999").ToInteger() != long.MaxValue || Str.Of(".6 tail").ToFloat() != .6 || BitConverter.DoubleToInt64Bits(Str.Of("-0").ToFloat()) != long.MinValue || !Str.Of(" YeS ").ToBoolean() || Str.Of("\ftrue").ToBoolean() || new LaravelDotnet.Support.Stringable(new byte[] { 0x31, 0xff }.AsSpan()).ToInteger() != 1) throw new Exception("Packaged string conversions lost numeric prefixes, boundaries, signed zero or PHP boolean filtering.");
if (Str.Of("tony stark").WhenEndsWith("ark", (text, matched) => text.Title()).Append("!").Value() != "Tony Stark!" || !Equals(Str.Of("foo").WhenExactlyResult("foo", (_, _) => 0), 0) || Str.Of("foo").Pipe(text => text.Upper()).Value() != "FOO" || !Str.Of("é").Test("/^\\p{L}$/u")) throw new Exception("Packaged fluent callbacks lost branch selection, arbitrary results or PCRE behavior.");
if (fluentOriginal.Trim().Kebab().Value() != "laravel-php-framework" || fluentOriginal.Value() != " LaravelPhpFramework " || System.Text.Json.JsonSerializer.Serialize(new { title = Str.Of("foo") }) != "{\"title\":\"foo\"}" || !Str.Of(new byte[] { 0xff }).ToBase64().FromBase64(true).ToBytes().SequenceEqual(new byte[] { 0xff })) throw new Exception("Packaged fluent strings lost copying, JSON or raw bytes.");
var tapTarget = new List<string>();
var tapReturned = tapTarget.Tap().Apply(value => { value.Add("side effect"); return 42; });
if (!ReferenceEquals(tapTarget, tapReturned) || tapTarget.Single() != "side effect") throw new Exception("Packaged tap proxy lost its target.");
var conditionCalls = 0;
var conditionReturned = tapTarget.When(value => { conditionCalls++; return value.Count > 0; }).Apply(value => value.Add("selected"));
if (!ReferenceEquals(tapTarget, conditionReturned) || conditionCalls != 1 || tapTarget.Count != 2 || !Equals(tapTarget.UnlessResult(false, (_, _) => 0), 0)) throw new Exception("Packaged conditional callbacks lost selection or falsy results.");
if (Str.Upper("Straße") != "STRASSE" || Str.Lower("ΟΣ") != "ος" || Str.Ucfirst("ßeta") != "Sseta" || Str.Lcfirst("İTAIL") != "i\u0307TAIL") throw new Exception("Packaged Unicode casing lost expansions or contextual behavior.");
if (Str.Studly("laravel_php") != "LaravelPhp" || Str.Pascal("ALL_CAPS", normalize: true) != "AllCaps" || Str.Camel("Laravel_php") != "laravelPhp" || Str.Snake("LaravelPhp", "__") != "laravel__php" || Str.Kebab("LaravelPhp") != "laravel-php") throw new Exception("Packaged string naming conversions changed their boundaries or normalization.");
if (!Str.Contains("Taylor Otwell", new Collection(new[] { "missing", "otwell" }), ignoreCase: true) || !Str.ContainsAll("Taylor Otwell", new[] { "taylor", "otwell" }, ignoreCase: true) || Str.ContainsAll("value", Array.Empty<string>()) || !Str.DoesntContain("value", "missing")) throw new Exception("Packaged string containment lost iterable or empty-set behavior.");
if (Str.Initials("ßeta ﬃrst", capitalize: true) != "SSFFI" || Str.Ucwords("ßeta-word", "-") != "SSeta-Word" || Str.Ucwords("aaa", "a") != "AaA") throw new Exception("Packaged word initials lost Unicode expansions or separator matching.");
if (Str.Apa("back to the future") != "Back to the Future" || Str.Apa("first: the end") != "First: The End" || Str.Apa("ßeta ﬃrst") != "SSeta FFIrst") throw new Exception("Packaged APA titles lost minor words, punctuation or Unicode expansions.");
if (Str.Title("FOO1BAR CAN'T ΟΣ") != "Foo1Bar Can't Ος" || Str.Headline("fooBar_baz") != "Foo Bar Baz" || Str.Headline("foo_0_bar") != "Foo Bar") throw new Exception("Packaged titles lost word state, sigma context or headline boundaries.");
if (Str.Replace("ž", "X", "Žltý", caseSensitive: false) != "Xltý" || Str.Remove(new[] { "o", "a" }, "Foobar") != "Fbr" || !Str.ReplaceUtf8("ž"u8, "X"u8, new byte[] { 0xc3, 0x20, 0xc5, 0xbe }, caseSensitive: false).SequenceEqual(new byte[] { 0xc3, 0x20, 0x58 })) throw new Exception("Packaged replacements lost Unicode matching or raw UTF-8 preservation.");
if (Str.Deduplicate("a😀😀😀b", "😀") != "a😀b" || Str.Deduplicate("abbb", "ab") != "ab" || Str.Deduplicate("$111", "$1") != "") throw new Exception("Packaged deduplication lost scalar runs or replacement references.");
var substringRows = Str.SubstrReplace(new Collection(new[] { "abc", "def" }), new[] { "X" }, new[] { 1 }, new[] { 1 });
if (Str.SubstrReplace("A😀Б", "!", 1, 1) != "A!Б" || substringRows is not string[] substringResults || substringResults.Length != 2 || substringResults[0] != "aXc" || substringResults[1] != "") throw new Exception("Packaged substring replacements lost scalar offsets or missing-array defaults.");
var base64Bytes = Str.FromBase64("AP8=", strict: true);
if (Str.ToBase64("foo") != "Zm9v" || base64Bytes is null || !base64Bytes.SequenceEqual(new byte[] { 0, 255 }) || Str.FromBase64("A", strict: true) is not null || Str.FromBase64("Zg", strict: true) is not [0x66]) throw new Exception("Packaged Base64 helpers lost raw bytes or strict decoding semantics.");
if (Str.Limit("这是一段中文", 6) != "这是一..." || Str.Limit("<b>foo</b> bar baz", 7, preserveWords: true) != "foo bar..." || Str.Limit("abc", -1) != "ab...") throw new Exception("Packaged width limits lost wide characters, markup cleanup or negative budgets.");
if (Str.Excerpt("This is a beautiful morning", "beautiful", radius: 5) != "...is a beautiful morn..." || Str.Excerpt("prefix[/]suffix", "[/]", radius: 0) != "...[/]..." || Str.Excerpt("value", "missing") is not null || Str.Excerpt(null) != "") throw new Exception("Packaged excerpts lost literal matching, Unicode context or null behavior.");
if (Str.WordWrap("Hello World", 3, "<br />") != "Hello<br />World" || Str.WordWrap("😀😀😀😀", 2, cutLongWords: true) != "😀😀\n😀😀" || Str.WordWrap("é é", 1, "A\u001aB") != "éA\u001aBé") throw new Exception("Packaged word wrapping lost scalar widths or literal break markers.");
if (Str.Counted("order", 1000) != "1,000 orders" || Str.Counted("child", new Collection(new[] { 1, 2, 3 })) != "3 children") throw new Exception("Packaged counted labels lost inflection or collection counts.");
if (Str.WordCount("Hello, world!") != 2 || Str.WordCount("a1b2c", "0..9") != 1 || Str.WordCount("мама", "абвгдеёжзийклмнопрстуфхцчшщъыьэюя") != 1 || Str.WordCount(new byte[] { 0x61, 0xff, 0x62 }, new byte[] { 0xff }) != 1) throw new Exception("Packaged word counts lost character ranges or raw byte masks.");
if (Str.Trim("\u200b foo \ufeff") != "foo" || Str.Ltrim(" foo ") != "foo " || Str.Rtrim(" foo ") != " foo" || Str.Trim("abc123abc", "a..z") != "123" || !Str.TrimUtf8(new byte[] { 0x20, 0xe9, 0x20 }).SequenceEqual(new byte[] { 0xe9 }) || !Str.TrimUtf8("é"u8, "©"u8).SequenceEqual(new byte[] { 0xc3 })) throw new Exception("Packaged trimming lost Unicode defaults, ranges or malformed bytes.");
var caseLatin1 = System.Text.Encoding.GetEncoding(28591, new System.Text.EncoderReplacementFallback("?"), new System.Text.DecoderReplacementFallback("?"));
if (Str.ConvertCase("Straße") != "strasse" || Str.ConvertCase("Straße", StringCaseMode.UpperSimple) != "STRAßE" || !Str.ConvertCase(new byte[] { 0xb5 }, StringCaseMode.Upper, caseLatin1).SequenceEqual(new byte[] { 0x3f })) throw new Exception("Packaged case conversion lost full/simple mappings or encoding fallback.");
Rule.Macro("packageLength", (Func<int, StringValidationRule>)(minimum => Rule.String().Min(minimum)));
try
{
    var macroPolicy = new FileValidator(new Dictionary<string, object[]> { ["value"] = [Rule.InvokeMacro("packageLength", 3)!] });
    if (!Rule.HasMacro("packageLength") || macroPolicy.Validate(new Dictionary<string, object?> { ["value"] = "x" }).Count != 1 || macroPolicy.Validate(new Dictionary<string, object?> { ["value"] = "long" }).Count != 0) throw new Exception("Packaged rule macros did not create their policy.");
}
finally { Rule.FlushMacros(); }
var factoryPlan = Rule.Compile("rows.*", new[] { "distinct", "string" }, new Dictionary<string, object?> { ["rows.0"] = "a", ["rows.1"] = "b" });
if (factoryPlan.Rules.Count != 2 || factoryPlan.ImplicitAttributes["rows.*"].Count != 2) throw new Exception("Packaged rule compilation lost wildcard associations.");
var contentFactories = new FileValidator(new Dictionary<string, object[]> { ["roles"] = [Rule.Array(), Rule.Contains("editor"), Rule.DoesntContain("banned")] });
if (contentFactories.Validate(new Dictionary<string, object?> { ["roles"] = new[] { "editor" } }).Count != 0 || contentFactories.Validate(new Dictionary<string, object?> { ["roles"] = new[] { "banned" } }).Count != 2) throw new Exception("Packaged collection-content factories lost their choices.");
var scalarFactories = new FileValidator(new Dictionary<string, object[]> { ["link"] = [Rule.Url().Protocols("https")], ["zone"] = [Rule.Timezone(new[] { "per_country", "US" })], ["code"] = [Rule.Regex("/^(foo|bar)$/")], ["flag"] = [Rule.Boolean(strict: true)] });
if (scalarFactories.Validate(new Dictionary<string, object?> { ["link"] = "https://example.com", ["zone"] = "America/New_York", ["code"] = "bar", ["flag"] = true }).Count != 0 || scalarFactories.Validate(new Dictionary<string, object?> { ["link"] = "http://example.com", ["zone"] = "Europe/London", ["code"] = "baz", ["flag"] = 1 }).Count != 4) throw new Exception("Packaged scalar factories lost protocol, timezone, regex or boolean options.");
var escapedConditional = new FileValidator(new Dictionary<string, object[]> { ["terms"] = [new AcceptedIfValidationRule("mode", "foo\\\",bar")] });
if (escapedConditional.Validate(new Dictionary<string, object?> { ["mode"] = "foo\\\",bar", ["terms"] = false }).Count != 1 || escapedConditional.Validate(new Dictionary<string, object?> { ["mode"] = "different", ["terms"] = false }).Count != 0) throw new Exception("Packaged conditional parameters lost their literal values.");
using var stream = new MemoryStream("Hello World!"u8.ToArray());
var file = new FormFile(stream, 0, stream.Length, "x", "misleading.png") { Headers = new HeaderDictionary(), ContentType = "image/png" };
var currentPassword = new FileValidator(new Dictionary<string, object[]> { ["password"] = [Rule.CurrentPassword().Guard("api")] }, options => options.CurrentPasswordVerifier = new PackagedCurrentPasswordVerifier());
if ((await currentPassword.ValidateAsync(new Dictionary<string, object?> { ["password"] = "correct" })).Count != 0 || (await currentPassword.ValidateAsync(new Dictionary<string, object?> { ["password"] = "wrong" })).Count != 1) throw new Exception("Packaged current-password validation lost its verifier or guard.");
var asyncCalls = 0;
var asyncPolicy = new FileValidator(new Dictionary<string, object[]> { ["document"] = ["required", "file", JsonValidationRule.Async(async (context, token) => { await Task.Yield(); token.ThrowIfCancellationRequested(); asyncCalls++; if (!ReferenceEquals(file, context.NativeValue)) throw new Exception("Async validation lost its upload."); })] });
if (!ReferenceEquals((await asyncPolicy.SafeAsync(new Dictionary<string, object?> { ["document"] = file })).Input("document"), file) || asyncCalls != 1 || !stream.CanRead || stream.Position != 0) throw new Exception("Packaged async rules did not finish or preserve stream ownership.");
var forEachCalls = 0;
var forEachPolicy = new FileValidator(new Dictionary<string, object?> { ["documents.*"] = new ForEachValidationRule(context => { forEachCalls++; if (!ReferenceEquals(context.Value, file)) throw new Exception("Packaged per-item callback lost its upload."); return new FileValidationRule().Types("text/plain"); }) });
if (!ReferenceEquals(forEachPolicy.Safe(new Dictionary<string, object?> { ["documents"] = new[] { file } }).Input("documents.0"), file) || forEachCalls != 1) throw new Exception("Packaged per-item rules did not compile and retain the original upload.");
var directFilePolicy = new FileValidator(new Dictionary<string, object[]> { ["document"] = [new FileValidationRule().Required().Types("text/plain").Encoding("UTF-8").Max(1)] });
if (!ReferenceEquals(directFilePolicy.Safe(new Dictionary<string, object?> { ["document"] = file }).Input("document"), file)) throw new Exception("Packaged file policy object did not preserve its upload.");
var nestedFilePolicy = new FileValidator(new Dictionary<string, object[]> { ["document"] = [new AnyOfValidationRule("integer").Or(new FileValidationRule().Types("text/plain"))] });
if (nestedFilePolicy.Validate(new Dictionary<string, object?> { ["document"] = "invalid" }).Count != 1 || !ReferenceEquals(nestedFilePolicy.Safe(new Dictionary<string, object?> { ["document"] = file }).Input("document"), file)) throw new Exception("Packaged nested file policy did not enforce its alternatives.");
if (!new FileValidationRule().Types("txt", "text/plain").Passes(file)) throw new Exception("Packaged content detection failed.");
if (new FileValidationRule().Types("png").Passes(file)) throw new Exception("Packaged content detection trusted the filename or header.");
if (!new FileValidationRule().Encoding("UTF-8").Passes(file)) throw new Exception("Packaged encoding validation rejected UTF-8 text.");
if (!new FileValidationRule().Rules("present", "filled").Passes(file) || new FileValidationRule().Rules("prohibited").Passes(file)) throw new Exception("Packaged file presence rules failed.");
var dependent = new FileValidator(new Dictionary<string, string> { ["copy"] = "required_with:original|file" });
var conditional = new FileValidator(new Dictionary<string, string> { ["enabled"] = "boolean", ["copy"] = "required_if:enabled,true|file" });
var consent = new FileValidator(new Dictionary<string, string> { ["copy"] = "required_if_accepted:consent|file" });
var acceptance = new FileValidator(new Dictionary<string, string> { ["consent"] = "accepted_if:mode,publish", ["copy"] = "required_if_accepted:consent|file" });
var scalar = new FileValidator(new Dictionary<string, string> { ["amount"] = "decimal:2|min:10", ["copy"] = "file" });
var digits = new FileValidator(new Dictionary<string, string> { ["code"] = "digits:4", ["copy"] = "file" });
var multiples = new FileValidator(new Dictionary<string, string> { ["quantity"] = "multiple_of:0.3", ["copy"] = "file" });
var arrays = new FileValidator(new Dictionary<string, string> { ["files"] = "list|min:1", ["files.*"] = "array_keys:copy|required_array_keys:copy", ["files.*.copy"] = "file" });
var json = new FileValidator(new Dictionary<string, string> { ["metadata"] = "json", ["copy"] = "file" });
var unicode = new FileValidator(new Dictionary<string, string> { ["lower"] = "lowercase", ["letters"] = "alpha" });
var identifiers = new FileValidator(new Dictionary<string, string> { ["address"] = "ipv4", ["id"] = "uuid:4", ["copy"] = "file" });
var regex = new FileValidator(new Dictionary<string, object[]> { ["code"] = ["regex:/^(foo|bar)$/i", "not_regex:/bad/"], ["copy"] = ["file"] }, options => options.Messages["not_regex"] = "The :attribute field matches a forbidden pattern.");
if (regex.Validate(new Dictionary<string, object?> { ["code"] = "FOO", ["copy"] = file }).Count != 0 || regex.Validate(new Dictionary<string, object?> { ["code"] = "bad", ["copy"] = file }).Count != 2) throw new Exception("Packaged PCRE2 regex validation failed.");
var regexBytes = new FileValidator(new Dictionary<string, object[]> { ["code"] = ["not_regex:/foo/u"] });
if (regexBytes.Validate(new Dictionary<string, object?> { ["code"] = "foo\udcff" }).Count != 1) throw new Exception("Packaged PCRE2 UTF-8 error handling failed.");
var exclusionInput = new Dictionary<string, object?> { ["profile"] = new Dictionary<string, object?> { ["photo"] = file, ["secret"] = file } };
var membershipObjects = new FileValidator(new Dictionary<string, object[]> { ["choice"] = [new InRule("red|blue", "green"), new NotInRule("green")], ["copy"] = ["file"] });
var scalarObjects = new FileValidator(new Dictionary<string, object[]> { ["count"] = [new NumericValidationRule().Between(2, 10)], ["label"] = [new StringValidationRule().Uppercase()], ["date"] = [new DateValidationRule("d/m/Y").After("start")], ["copy"] = ["file"] });
var scalarInput = new Dictionary<string, object?> { ["count"] = "9", ["label"] = "OK", ["date"] = "15/01/2024", ["start"] = "01/01/2024", ["copy"] = file };
var arrayObject = new FileValidator(new Dictionary<string, object[]> { ["group"] = [new ArrayValidationRule("photo").Exactly(1)], ["group.photo"] = ["file"] });
var arrayInput = new Dictionary<string, object?> { ["group"] = new Dictionary<string, object?> { ["photo"] = file } };
var arrayKeyObject = new FileValidator(new Dictionary<string, object[]> { ["group"] = [new ArrayKeysValidationRule("photo")], ["group.photo"] = ["file"] });
if (!ReferenceEquals(arrayKeyObject.Safe(arrayInput, excludeUnvalidatedArrayKeys: true).Input("group.photo"), file)) throw new Exception("Packaged array-key builder lost the original upload.");
var arrayKeyInvalid = new Dictionary<string, object?> { ["group"] = new Dictionary<string, object?> { ["photo"] = file, ["extra"] = true } };
if (arrayKeyObject.Validate(arrayKeyInvalid).Count != 1) throw new Exception("Packaged array-key builder did not restrict the key set.");
var canAllowed = false; var canGate = new LaravelDotnet.Auth.Gate(() => new System.Security.Claims.ClaimsPrincipal()).Define("select", (_, arguments) => { if (!ReferenceEquals(arguments.Single(), file)) throw new Exception("Packaged can rule lost its native subject."); return canAllowed; });
var canObject = new FileValidator(new Dictionary<string, object[]> { ["photo"] = [new CanValidationRule(canGate, "select")] }); var canInput = new Dictionary<string, object?> { ["photo"] = file };
var fluentEmailObject = new FileValidator(new Dictionary<string, object[]> { ["address"] = [new EmailValidationRule().RfcCompliant().Rules("ends_with:@example.com")], ["photo"] = ["file"] });
var fluentEmailInput = new Dictionary<string, object?> { ["address"] = "a@example.com", ["photo"] = file };
var passwordObject = new FileValidator(new Dictionary<string, object[]> { ["secret"] = [PasswordValidationRule.Required(PasswordValidationRule.Min(4).MixedCase().Numbers().Symbols())], ["photo"] = ["file"] });
var passwordInput = new Dictionary<string, object?> { ["secret"] = "Ab1!", ["photo"] = file };
var anyOfObject = new FileValidator(new Dictionary<string, object[]> { ["choice"] = [new AnyOfValidationRule("integer").Or("file", "min:0")], ["photo"] = ["file"] });
if (!ReferenceEquals(anyOfObject.Safe(new Dictionary<string, object?> { ["choice"] = file, ["photo"] = file }).Input("choice"), file)) throw new Exception("Packaged AnyOf did not preserve its native upload.");
if (anyOfObject.Validate(new Dictionary<string, object?> { ["choice"] = "invalid", ["photo"] = file }).Count != 1) throw new Exception("Packaged AnyOf did not enforce its alternatives.");
if (!ReferenceEquals(passwordObject.Safe(passwordInput).Input("photo"), file)) throw new Exception("Packaged password policy lost its companion upload.");
passwordInput["secret"] = "abcd"; if (passwordObject.Validate(passwordInput).Get("secret").Length != 3) throw new Exception("Packaged password character checks failed.");
if (!ReferenceEquals(fluentEmailObject.Safe(fluentEmailInput).Input("photo"), file)) throw new Exception("Packaged fluent email did not retain its companion upload."); fluentEmailInput["address"] = "a@other.com";
if (fluentEmailObject.Validate(fluentEmailInput).Count != 1) throw new Exception("Packaged fluent email did not apply its additional rule.");
var uploadEmail = new FileValidator(new Dictionary<string, object[]> { ["photo"] = [new EmailValidationRule().PreventSpoofing().Rules("file", "min:0")] }, options => options.EmailFileStringValue = _ => "server:/storage/file.txt");
if (!ReferenceEquals(uploadEmail.Safe(canInput).Input("photo"), file)) throw new Exception("Packaged fluent email did not inherit trusted upload text.");
if (canObject.Validate(canInput).Count != 1) throw new Exception("Packaged can rule did not enforce a denial."); canAllowed = true;
if (!ReferenceEquals(canObject.Safe(canInput).Input("photo"), file)) throw new Exception("Packaged can rule did not refresh authorization.");
if (!ReferenceEquals(arrayObject.Safe(arrayInput, excludeUnvalidatedArrayKeys: true).Input("group.photo"), file)) throw new Exception("Packaged array builder lost its upload.");
((Dictionary<string, object?>)arrayInput["group"]!)["extra"] = true; if (arrayObject.Validate(arrayInput).Get("group").Length != 2) throw new Exception("Packaged array builder did not enforce keys and size.");
if (!ReferenceEquals(scalarObjects.Safe(scalarInput).Input("copy"), file)) throw new Exception("Packaged scalar builder objects lost the original upload.");
scalarInput["count"] = "11"; if (scalarObjects.Validate(scalarInput).Count != 1) throw new Exception("Packaged scalar builder numeric sizing failed.");
if (membershipObjects.Validate(new Dictionary<string, object?> { ["choice"] = "green", ["copy"] = file }).Count != 1 || !ReferenceEquals(membershipObjects.Safe(new Dictionary<string, object?> { ["choice"] = "red|blue", ["copy"] = file }).Input("copy"), file)) throw new Exception("Packaged membership rule objects failed.");
var requiredByObject = false; var conditionalCalls = 0;
var conditionalObjects = new FileValidator(new Dictionary<string, object[]> { ["photo"] = [new RequiredIfRule(() => { conditionalCalls++; return requiredByObject; }), "file"] });
if (conditionalCalls != 0 || conditionalObjects.Validate(new Dictionary<string, object?>()).Count != 0) throw new Exception("Packaged conditional preparation was premature.");
requiredByObject = true;
if (conditionalObjects.Validate(new Dictionary<string, object?>()).Count != 1 || !ReferenceEquals(conditionalObjects.Safe(new Dictionary<string, object?> { ["photo"] = file }).Input("photo"), file) || conditionalCalls != 3) throw new Exception("Packaged conditional rule objects failed.");
var nativeEnums = new FileValidator(new Dictionary<string, object[]> { ["status"] = [new EnumValidationRule<PackagedStatus>().Only(PackagedStatus.Done)], ["copy"] = ["file"] });
var enumInput = new Dictionary<string, object?> { ["status"] = PackagedStatus.Done, ["copy"] = file };
if (!Equals(nativeEnums.Safe(enumInput).Input("status"), PackagedStatus.Done) || nativeEnums.Validate(new Dictionary<string, object?> { ["status"] = PackagedStatus.Pending, ["copy"] = file }).Count != 1) throw new Exception("Packaged native enum validation failed.");
var nativeDatabase = new FileValidator(new Dictionary<string, object[]> { ["email"] = [new UniqueRule("users", "email")], ["copy"] = ["file"] }, options => options.PresenceVerifier = new PackagedPresenceVerifier());
if (nativeDatabase.Validate(new Dictionary<string, object?> { ["email"] = "taken", ["copy"] = file }).Count != 1 || !ReferenceEquals(nativeDatabase.Safe(new Dictionary<string, object?> { ["email"] = "new", ["copy"] = file }).Input("copy"), file)) throw new Exception("Packaged native database validation failed.");
var exclusions = new FileValidator(new Dictionary<string, object[]> { ["profile"] = ["array"], ["profile.secret"] = ["exclude"], ["profile.photo"] = ["file"] });
var excludedOutput = exclusions.Safe(exclusionInput);
if (excludedOutput.Has("profile.secret") || !ReferenceEquals(excludedOutput.Input("profile.photo"), file) || !((Dictionary<string, object?>)exclusionInput["profile"]!).ContainsKey("secret")) throw new Exception("Packaged native exclusion failed.");
var validatedNative = new FileValidator(new Dictionary<string, object[]> { ["profile"] = ["array"], ["profile.photo"] = ["file"] });
var selectedNative = validatedNative.Safe(new Dictionary<string, object?> { ["profile"] = new Dictionary<string, object?> { ["photo"] = file, ["secret"] = "private" }, ["unvalidated"] = "private" }, excludeUnvalidatedArrayKeys: true);
if (!ReferenceEquals(selectedNative.Input("profile.photo"), file) || selectedNative.Has("profile.secret") || selectedNative.Has("unvalidated")) throw new Exception("Packaged native validated output failed.");
var nativeDistinct = new FileValidator(new Dictionary<string, string> { ["codes.*"] = "distinct", ["copy"] = "file" });
if (nativeDistinct.Validate(new Dictionary<string, object?> { ["codes"] = new[] { "01", "2" }, ["copy"] = file }).Count != 0 || nativeDistinct.Validate(new Dictionary<string, object?> { ["codes"] = new[] { "01", "1" }, ["copy"] = file }).Count != 2) throw new Exception("Packaged native distinct validation failed.");
var distinctUnicode = new JsonValidator(new Dictionary<string, string> { ["items.*"] = "distinct:ignore_case" });
if (distinctUnicode.Validate(System.Text.Json.JsonSerializer.SerializeToElement(new { items = new[] { "K", "K" } })).Count != 2 || distinctUnicode.Validate(System.Text.Json.JsonSerializer.SerializeToElement(new { items = new[] { "Ꟛ", "ꟛ" } })).Count != 0) throw new Exception("Packaged pinned distinct case folding failed.");
var dateComparisons = new FileValidator(new Dictionary<string, string> { ["from"] = "date_format:d/m/Y|before:until", ["until"] = "date_format:Y-m-d", ["copy"] = "file" });
if (dateComparisons.Validate(new Dictionary<string, object?> { ["from"] = "05/08/2020", ["until"] = "2020-08-06", ["copy"] = file }).Count != 0 || dateComparisons.Validate(new Dictionary<string, object?> { ["from"] = "07/08/2020", ["until"] = "2020-08-06", ["copy"] = file }).Count != 1) throw new Exception("Packaged native date comparison failed.");
var dates = new FileValidator(new Dictionary<string, string> { ["day"] = "date|date_format:Y-m-d", ["created"] = "date", ["copy"] = "file" });
if (dates.Validate(new Dictionary<string, object?> { ["day"] = "2024-02-29", ["created"] = new DateOnly(2024, 2, 29), ["copy"] = file }).Count != 0 || dates.Validate(new Dictionary<string, object?> { ["day"] = "2023-02-29", ["copy"] = file }).Count != 2) throw new Exception("Packaged native date validation failed.");
var timezones = new FileValidator(new Dictionary<string, string> { ["zone"] = "timezone:per_country,ua", ["copy"] = "file" });
if (timezones.Validate(new Dictionary<string, object?> { ["zone"] = "Europe/Kyiv", ["copy"] = file }).Count != 0 || timezones.Validate(new Dictionary<string, object?> { ["zone"] = "Europe/London", ["copy"] = file }).Count != 1) throw new Exception("Packaged native timezone validation failed.");
var affixes = new FileValidator(new Dictionary<string, string> { ["label"] = "starts_with:INV-|ends_with:.txt|doesnt_start_with:TMP-|doesnt_end_with:.exe", ["copy"] = "file" });
if (affixes.Validate(new Dictionary<string, object?> { ["label"] = "INV-2026.txt", ["copy"] = file }).Count != 0 || affixes.Validate(new Dictionary<string, object?> { ["label"] = "TMP-2026.exe", ["copy"] = file }).Count != 4) throw new Exception("Packaged native prefix/suffix validation failed.");
var content = new FileValidator(new Dictionary<string, string> { ["roles"] = "contains:reader|doesnt_contain:admin", ["copy"] = "file" });
if (content.Validate(new Dictionary<string, object?> { ["roles"] = new[] { "reader", "writer" }, ["copy"] = file }).Count != 0 || content.Validate(new Dictionary<string, object?> { ["roles"] = new[] { "admin" }, ["copy"] = file }).Count != 2) throw new Exception("Packaged native array content validation failed.");
var references = new FileValidator(new Dictionary<string, string> { ["selection"] = "in_array:allowed.*", ["copy"] = "file" });
if (references.Validate(new Dictionary<string, object?> { ["selection"] = "open", ["allowed"] = new[] { "open", "pending" }, ["copy"] = file }).Count != 0 || references.Validate(new Dictionary<string, object?> { ["selection"] = "blocked", ["allowed"] = new[] { "open" }, ["copy"] = file }).Count != 1) throw new Exception("Packaged native reference membership failed.");
var equality = new FileValidator(new Dictionary<string, string> { ["value"] = "confirmed|same:copyValue|different:previous", ["copy"] = "file" });
if (equality.Validate(new Dictionary<string, object?> { ["value"] = "new", ["value_confirmation"] = "new", ["copyValue"] = "new", ["previous"] = "old", ["copy"] = file }).Count != 0 || equality.Validate(new Dictionary<string, object?> { ["value"] = "new", ["value_confirmation"] = "wrong", ["copyValue"] = "new", ["copy"] = file }).Count != 1) throw new Exception("Packaged native field equality failed.");
var choices = new FileValidator(new Dictionary<string, string> { ["status"] = "in:open,pending|not_in:blocked", ["copy"] = "file" });
if (choices.Validate(new Dictionary<string, object?> { ["status"] = "open", ["copy"] = file }).Count != 0 || choices.Validate(new Dictionary<string, object?> { ["status"] = "blocked", ["copy"] = file }).Count != 1) throw new Exception("Packaged native membership validation failed.");
var emails = new FileValidator(new Dictionary<string, string> { ["contact"] = "email:rfc,dns", ["copy"] = "file" }, options => options.EmailDnsResolver = (_, _) => new([new("MX", "mail.example.net")]));
if (emails.Validate(new Dictionary<string, object?> { ["contact"] = "person@example.net", ["copy"] = file }).Count != 0 || emails.Validate(new Dictionary<string, object?> { ["contact"] = "invalid", ["copy"] = file }).Count != 1) throw new Exception("Packaged native email validation failed.");
var activeUrls = new FileValidator(new Dictionary<string, string> { ["link"] = "active_url", ["copy"] = "file" }, options => options.ActiveUrlResolver = host => host == "Example.COM.");
if (activeUrls.Validate(new Dictionary<string, object?> { ["link"] = "//Example.COM/path", ["copy"] = file }).Count != 0 || activeUrls.Validate(new Dictionary<string, object?> { ["link"] = "//other.test", ["copy"] = file }).Count != 1) throw new Exception("Packaged native active URL validation failed.");
var urls = new FileValidator(new Dictionary<string, string> { ["link"] = "url:f.*", ["copy"] = "file" });
if (urls.Validate(new Dictionary<string, object?> { ["link"] = "foo://bar", ["copy"] = file }).Count != 0 || urls.Validate(new Dictionary<string, object?> { ["link"] = "https://example.com", ["copy"] = file }).Count != 1) throw new Exception("Packaged native URL validation failed.");
if (identifiers.Validate(new Dictionary<string, object?> { ["address"] = System.Net.IPAddress.Loopback, ["id"] = "a0a2a2d2-0b87-4a18-83f2-2529882be2de", ["copy"] = file }).Count != 0 || identifiers.Validate(new Dictionary<string, object?> { ["address"] = "127.1", ["id"] = "a0a2a2d2-0b87-4a18-83f2-2529882be2de", ["copy"] = file }).Count != 1) throw new Exception("Packaged native identifier validation failed.");
if (unicode.Validate(new Dictionary<string, object?> { ["lower"] = "\u1c89", ["letters"] = "\u1c89" }).Count != 2) throw new Exception("Packaged Unicode text predicates do not match the pinned runtime.");
if (json.Validate(new Dictionary<string, object?> { ["metadata"] = "[]", ["copy"] = file }).Count != 0 || json.Validate(new Dictionary<string, object?> { ["metadata"] = double.NaN, ["copy"] = file }).Count != 1) throw new Exception("Packaged native JSON validation failed.");
if (arrays.Validate(new Dictionary<string, object?> { ["files"] = new[] { new Dictionary<string, object?> { ["copy"] = file } } }).Count != 0 || arrays.Validate(new Dictionary<string, object?> { ["files"] = new[] { new Dictionary<string, object?> { ["copy"] = file, ["admin"] = true } } }).Count != 1) throw new Exception("Packaged native array validation failed.");
if (multiples.Validate(new Dictionary<string, object?> { ["quantity"] = "0.9", ["copy"] = file }).Count != 0 || multiples.Validate(new Dictionary<string, object?> { ["quantity"] = "1", ["copy"] = file }).Count != 1) throw new Exception("Packaged native multiple validation failed.");
if (digits.Validate(new Dictionary<string, object?> { ["code"] = "0012", ["copy"] = file }).Count != 0 || digits.Validate(new Dictionary<string, object?> { ["code"] = "12a4", ["copy"] = file }).Count != 1) throw new Exception("Packaged native digit validation failed.");
if (scalar.Validate(new Dictionary<string, object?> { ["amount"] = "9.99", ["copy"] = file }).Count != 1 || scalar.Validate(new Dictionary<string, object?> { ["amount"] = "12.30", ["copy"] = file }).Count != 0) throw new Exception("Packaged scalar and file validation failed.");
if (acceptance.Validate(new Dictionary<string, object?> { ["mode"] = "publish", ["copy"] = file }).Count != 1 || acceptance.Validate(new Dictionary<string, object?> { ["mode"] = "publish", ["consent"] = "yes", ["copy"] = file }).Count != 0) throw new Exception("Packaged mixed consent and file validation failed.");
if (consent.Validate(new Dictionary<string, object?> { ["consent"] = "yes" }).Count != 1 || consent.Validate(new Dictionary<string, object?> { ["consent"] = 1.0 }).Count != 0 || consent.Validate(new Dictionary<string, object?> { ["consent"] = "on", ["copy"] = file }).Count != 0) throw new Exception("Packaged consent-conditioned upload validation failed.");
if (conditional.Validate(new Dictionary<string, object?> { ["enabled"] = "1" }).Count != 1 || conditional.Validate(new Dictionary<string, object?> { ["enabled"] = "0" }).Count != 0 || conditional.Validate(new Dictionary<string, object?> { ["enabled"] = true, ["copy"] = file }).Count != 0) throw new Exception("Packaged value-conditioned upload validation failed.");
if (dependent.Validate(new Dictionary<string, object?> { ["original"] = file }).Count != 1 || dependent.Validate(new Dictionary<string, object?> { ["original"] = file, ["copy"] = file }).Count != 0) throw new Exception("Packaged dependent upload validation failed.");
using var invalidText = new MemoryStream(new byte[] { 0xf0, 0x28, 0x8c, 0x28 });
var invalidFile = new FormFile(invalidText, 0, invalidText.Length, "x", "invalid.txt");
if (new FileValidationRule().Encoding("UTF-8").Passes(invalidFile)) throw new Exception("Packaged encoding validation accepted invalid UTF-8.");
if (!new FileValidationRule().Encoding("ISO-8859-1").Passes(invalidFile)) throw new Exception("Packaged encoding tables are unavailable.");
using var jis = new MemoryStream(new byte[] { 0x1b, 0x24, 0x42, 0x24, 0x22, 0x1b, 0x28, 0x42 });
if (!new FileValidationRule().Encoding("ISO-2022-JP").Passes(new FormFile(jis, 0, jis.Length, "x", "jis.txt"))) throw new Exception("Packaged stateful encoding validation failed.");
using var reader = new StreamReader(file.OpenReadStream());
using var header = new MemoryStream("GIF89a"u8.ToArray().Concat(new byte[] { 31, 0, 17, 0, 0 }).ToArray());
if (ImageHeaderDimensionsReader.Instance.ReadDimensions(header) != new ImageDimensions(31, 17)) throw new Exception("Packaged image dimensions reader failed.");
using var icon = new MemoryStream(new byte[] { 0, 0, 1, 0, 1, 0, 31, 17, 0, 0, 1, 0, 32, 0, 100, 0, 0, 0, 22, 0, 0, 0 });
if (ImageHeaderDimensionsReader.Instance.ReadDimensions(icon) != new ImageDimensions(31, 17)) throw new Exception("Packaged icon dimensions failed.");
using var wbmp = new MemoryStream(new byte[] { 0, 0, 31, 17 });
if (ImageHeaderDimensionsReader.Instance.ReadDimensions(wbmp) != new ImageDimensions(31, 17)) throw new Exception("Packaged wireless bitmap dimensions failed.");
var flashBytes = new byte[40]; "FWS"u8.CopyTo(flashBytes);
new byte[] { 0x58, 0, 0x4d, 0x80, 0, 0xaa, 0 }.CopyTo(flashBytes, 8);
using var flash = new MemoryStream(flashBytes);
if (ImageHeaderDimensionsReader.Instance.ReadDimensions(flash) != new ImageDimensions(31, 17)) throw new Exception("Packaged Flash dimensions failed.");
using var avif = new MemoryStream(Convert.FromBase64String("AAAAFGZ0eXBhdmlmAAAAAG1pZjEAAABsbWV0YQAAAAAAAAAOcGl0bQAAAAAAAQAAAA5paW5mAAAAAAAAAAAARGlwcnAAAAAnaXBjbwAAABRpc3BlAAAAAAAAAB8AAAARAAAAC2F2MUOBAAAAAAAVaXBtYQAAAAAAAAABAAECAQI="));
if (!new FileValidationRule().Image().Dimensions(new DimensionsValidationRule().Width(31).Height(17)).Passes(new FormFile(avif, 0, avif.Length, "x", "image.avif"))) throw new Exception("Packaged AVIF metadata validation failed.");
var nativeDimension = new DimensionsValidationRule().Width(32).Height(17); var dimensionFile = new FormFile(avif, 0, avif.Length, "x", "image.avif");
var dimensionObjects = new FileValidator(new Dictionary<string, object[]> { ["x"] = ["image", nativeDimension] }); var dimensionInput = new Dictionary<string, object?> { ["x"] = dimensionFile };
if (dimensionObjects.Validate(dimensionInput).Count != 1) throw new Exception("Packaged native dimensions did not enforce the width."); nativeDimension.Width(31);
if (!ReferenceEquals(dimensionObjects.Safe(dimensionInput).Input("x"), dimensionFile) || !avif.CanRead || avif.Position != 0) throw new Exception("Packaged native dimensions did not refresh or preserve the upload.");
if (new DimensionsValidationRule().RatioBetween(0.5, 1.5).ToString() != "dimensions:min_ratio=0.5,max_ratio=1.5") throw new Exception("Packaged dimensions builder failed.");
var callbackRan = false;
if (!new FileValidationRule().Rules(new JsonValidationRule(context =>
{
    callbackRan = ReferenceEquals(context.NativeValue, file) && context.NativeInput is not null;
})).Passes(file) || !callbackRan) throw new Exception("Packaged native file callback failed.");
FileValidationRule.Defaults(() => new FileValidationRule().Max(0));
try { if (FileValidationRule.Default().Passes(file)) throw new Exception("Packaged file defaults failed."); }
finally { FileValidationRule.ResetDefaults(); }
if (reader.ReadToEnd() != "Hello World!") throw new Exception("Packaged validation consumed the file.");
Console.WriteLine("Verified file policies, image dimensions, encoding tables, native/database assets and stream ownership through the NuGet package.");
sealed class PackagedMessageVerbosityCommand : Command
{
    public PackagedMessageVerbosityCommand() => SetVerbosity("v");
    public void Restore(string level) => SetVerbosity(level);
}
sealed class PackagedIterableTableCell : ConsoleTableCell, IEnumerable<int>
{
    public PackagedIterableTableCell() : base("<info>green</info>") { }
    public IEnumerator<int> GetEnumerator() { yield return 1; }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}
sealed class PackagedConsoleMarker { }
sealed class PackagedConsoleTrace
{
    public List<string> Calls { get; } = new();
    public List<PackagedConsoleMarker> Markers { get; } = new();
}
sealed class PackagedManualFailureCommand : Command, IIsolatable
{
    protected override string Signature => "package:manual-failure";
    protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) { Fail("Whoops!"); return ValueTask.FromResult(0); }
}
sealed class PackagedIsolatedCommand : Command, IIsolatable
{
    protected override string Signature => "package:isolated";
    public int Ran { get; private set; }
    protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) { Ran++; return ValueTask.FromResult(7); }
}
[LaravelDotnet.ConsoleSupport.Attributes.Signature("greet {user} {--times=1}", Aliases = new[] { "hello" })]
sealed class PackagedConsoleParent(PackagedConsoleTrace trace, PackagedConsoleMarker marker) : Command
{
    protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken)
    {
        if (Input().Integer("times") != 2) throw new Exception("Packaged command lost typed options.");
        var user = (string)Argument("user")!; trace.Calls.Add("parent:" + user); trace.Markers.Add(marker);
        var silent = await CallValuesAsync<PackagedConsoleChild>(new Dictionary<string, object?> { ["user"] = user }, silent: true, cancellationToken: cancellationToken);
        var visible = await CallAsync<PackagedConsoleChild>(new[] { user }, cancellationToken);
        trace.Calls.Add("answer:" + await ChoiceAsync("Proceed?", new[] { "yes", "no" }, cancellationToken: cancellationToken));
        return silent + visible;
    }
}
[LaravelDotnet.ConsoleSupport.Attributes.Signature("child {user}")]
sealed class PackagedConsoleChild(PackagedConsoleTrace trace, PackagedConsoleMarker marker) : Command
{
    protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken)
    {
        var user = (string)Argument("user")!; trace.Calls.Add("child:" + user); trace.Markers.Add(marker); Info("hello " + user);
        return ValueTask.FromResult(2);
    }
}
[LaravelDotnet.ConsoleSupport.Attributes.Signature("package:echo {word=default} {--mode=fast : café 日本語 ©}", Aliases = new[] { "pkg:echo" })]
sealed class PackagedApplicationCommand(PackagedConsoleMarker marker) : Command
{
    protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken)
    {
        if (!ReferenceEquals(marker, Services?.GetRequiredService<PackagedConsoleMarker>())) throw new Exception("Packaged application lost scoped services.");
        Info((string)Argument("word")!); return ValueTask.FromResult(9);
    }
    public override void Complete(CompletionInput input, CompletionSuggestions suggestions)
    {
        if (input.MustSuggestArgumentValuesFor("word")) suggestions.SuggestDirectories().SuggestValue("ready", "description");
        else if (input.MustSuggestOptionValuesFor("mode")) suggestions.SuggestValues(new[] { "fast", "safe" });
    }
}
[LaravelDotnet.ConsoleSupport.Attributes.Signature("package:call")]
sealed class PackagedNamedCaller : Command
{
    protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) => CallAsync("pkg:echo", new Dictionary<string, object?> { ["word"] = "nested" }, cancellationToken: cancellationToken);
}
sealed class PackagedVerbosityCommand : Command
{
    protected override string Signature => "package:verbosity";
    protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken)
    {
        Line("quiet", ConsoleVerbosity.Quiet); Info("debug", ConsoleVerbosity.Debug); return ValueTask.FromResult(0);
    }
}
sealed class PackagedConfirmationPrompt : Command
{
    protected override string Signature => "package:confirm";
    protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken) { Info(await ConfirmAsync("Confirm") ? "yes" : "no"); return 0; }
}
sealed class PackagedSelectPrompt : Command
{
    protected override string Signature => "package:select";
    protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken)
    {
        var selected = await SelectAsync("Pick", new Dictionary<int, string> { [1] = "A", [2] = "B" });
        var multiple = await MultiSelectAsync("Many", new Dictionary<string, string> { ["a"] = "A", ["b"] = "B" });
        if (selected.Key != 2 || selected.Label != "B" || multiple.Count != 1 || multiple[0].Key != "a" || multiple[0].Label != "A" || multiple[0].SelectionIndex != 1) throw new Exception("Packaged generic selection lost CLR keys, labels or positions.");
        Line(selected.Key + "|" + multiple[0].Key + "|" + multiple[0].SelectionIndex); return 0;
    }
}
sealed class PackagedSelectDefault : Command
{
    protected override string Signature => "package:select-default";
    protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken)
    {
        var selected = await SelectAsync("Pick", new Dictionary<int, string> { [1] = "A", [2] = "B" }, fallback: 2);
        Line(selected.Key.ToString(System.Globalization.CultureInfo.InvariantCulture)); return 0;
    }
}
sealed class PackagedNoninteractivePrompt : Command
{
    private bool initialized;
    protected override string Signature => "package:prompt";
    protected override ValueTask InitializeAsync(CancellationToken cancellationToken) { initialized = true; return ValueTask.CompletedTask; }
    protected override async ValueTask<int> HandleAsync(CancellationToken cancellationToken)
    {
        if (!initialized || Input().IsInteractive) throw new Exception("Packaged initialization or input interactivity was lost.");
        var answer = await AskAsync("Question", "fallback"); var choice = await ChoiceAsync("Choose", new[] { "yes", "no" });
        Line(answer + "|" + (choice ?? "<null>")); return 0;
    }
}
sealed class PackagedRequiredPrompt : Command, IPromptsForMissingInput
{
    protected override string Signature => "package:required {name}";
    protected override ValueTask<object?> PromptForMissingArgumentAsync(CommandArgumentDefinition argument, CancellationToken cancellationToken) => throw new Exception("Quiet command must not prompt.");
}
sealed class PackagedOptionDefaultsCommand : Command
{
    protected override string Signature => "package:defaults {--force} {--name=default-name}";
    protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken)
    {
        var changed = DidReceiveOptions(); Action<string> print = Info; print(changed ? "changed" : "defaults");
        return ValueTask.FromResult(changed ? 1 : 0);
    }
}
[LaravelDotnet.ConsoleSupport.Attributes.Signature("package:tree {--scope=}")]
sealed class PackagedTreeRoot : Command
{
    protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken) => throw new Exception("Packaged ancestor handler must not run.");
}
[LaravelDotnet.ConsoleSupport.Attributes.Signature("package:tree:leaf {value}")]
sealed class PackagedTreeLeaf : Command
{
    protected override ValueTask<int> HandleAsync(CancellationToken cancellationToken)
    {
        var chain = Application?.CommandChain ?? throw new Exception("Packaged leaf has no live command chain.");
        if (!chain.Commands.Select(command => command.Definition.Name).SequenceEqual(new[] { "package:tree", "package:tree:leaf" }) ||
            chain.GetInput<PackagedTreeRoot>()?.String("scope").ToString() != "parent" || !ReferenceEquals(chain.GetInput<PackagedTreeLeaf>(), Input()) || !ReferenceEquals(chain.GetCommand<PackagedTreeLeaf>(), this))
            throw new Exception("Packaged ancestor input or class-based chain lookup failed.");
        Info((string)Argument("value")!); return ValueTask.FromResult(23);
    }
}
sealed class PackagedSignalCommand : IInterruptible
{
    private static readonly TaskCompletionSource Finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task Handle() { Console.WriteLine("ready:job"); return Finished.Task; }
    public void Interrupted(int signal) => Finished.TrySetResult();
}
sealed class PackagedDatabaseUnitQueue(Microsoft.Data.Sqlite.SqliteConnection database) : DatabaseQueue(database, codec: new RegisteredQueueCommandCodec().RegisterJson<PackagedSqsCommand>("encoding"))
{
    public int MetadataReads;
    public IReadOnlyDictionary<string, object?> Record() => BuildDatabaseRecord("default", "body", 0);
    protected override string GetDatabaseDriver() { MetadataReads++; return "sqlite"; }
    protected override string GetDatabaseVersion() { MetadataReads++; return base.GetDatabaseVersion(); }
}
sealed class PackagedSecretCommand : IShouldQueue, IShouldBeEncrypted { public string Secret { get; set; } = ""; public static string? Observed; public void Handle() => Observed = Secret; }
sealed class PackagedListenerEvent { public string Value { get; set; } = ""; }
sealed class PackagedDebouncedEvent { public string Id { get; set; } = ""; public int Value { get; set; } }
sealed class PackagedDebounceTrace { public List<int> Values { get; } = []; }
sealed class PackagedDebounceClock : TimeProvider { public DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
[DebounceFor(30, maxWait: 60)] sealed class PackagedDebouncedListener(PackagedDebounceTrace trace) : IShouldQueue, IEventListener<PackagedDebouncedEvent>
{
    public string DebounceId(PackagedDebouncedEvent message) => message.Id;
    public object? Handle(PackagedDebouncedEvent message) { trace.Values.Add(message.Value); return null; }
}
sealed class PackagedListenerScope { public string Id { get; } = Guid.NewGuid().ToString("N"); }
[RetryFor(90)] sealed class PackagedQueuedListener(PackagedListenerScope scope) : IShouldQueue, IShouldBeUnique, IEventListener<PackagedListenerEvent>, IInteractsWithQueue
{
    public string UniqueId(PackagedListenerEvent message) => message.Value;
    public QueueDeduplicator Deduplicator(PackagedListenerEvent message) => QueueDeduplicators.Named("packaged-listener-key", new { message.Value, ProducerPid = Environment.ProcessId });
    public QueueJob? Job { get; set; }
    public static string? Observed;
    public object? Handle(PackagedListenerEvent message) => HandleAsync(message);
    private async Task HandleAsync(PackagedListenerEvent message) { await Task.Yield(); if (Job is null) throw new Exception("Queued listener lost its job context."); Observed = scope.Id + ":" + message.Value; }
}
sealed class PackagedDiscardedCommand(Stream resource) : IShouldQueue { public Stream Resource { get; } = resource; public bool ShouldBeEncrypted => throw new Exception("A discarded command option was read."); public void Handle() => throw new Exception("A discarded command executed."); }
sealed class PackagedSqsTrace { public string? Value; }
sealed class PackagedDeferredCommand : IShouldQueue { public void Handle(List<string> trace) => trace.Add("queued"); }
sealed class PackagedAfterResponseCommand : Queueable, IShouldQueue { public void Handle(List<string> trace) => trace.Add("after-response"); }
sealed class PackagedRedisCommand : IShouldQueue, IShouldBeEncrypted
{
    public string Message { get; set; } = "";
    public string TracePath { get; set; } = "";
    public void Handle() => File.AppendAllText(TracePath, Message + Environment.NewLine);
}
sealed class PackagedProcessListenerCommand : IShouldQueue
{
    public string TracePath { get; set; } = "";
    public string Message { get; set; } = "";
    public void Handle() => File.WriteAllText(TracePath, Environment.ProcessId + "|" + Message);
}
sealed class PackagedWorkCommandItem
{
    public string TracePath { get; set; } = "";
    public string Message { get; set; } = "";
    public void Handle(Worker worker) => File.AppendAllText(TracePath, Environment.ProcessId + "|" + Message + "|" + worker.Name + Environment.NewLine);
}
sealed class PackagedCommitContractCommand : Queueable, IShouldQueueAfterCommit
{
    public string Message { get; set; } = "";
    public void Handle(List<string> trace) => trace.Add(Message);
}
sealed class PackagedExceptionJob : QueueJob { public override string ResolveName() => "packaged-job"; public override bool ShouldFailOnTimeout => true; }
sealed class PackagedCustomAttemptsException(QueueJob job) : MaxAttemptsExceededException(job);
sealed class PackagedCustomTimeoutException(QueueJob job) : TimeoutExceededException(job);
[RetryFor(minutes: 10)] sealed class PackagedRetriedCommand : Queueable, IShouldQueue { public void Handle(List<string> trace) => trace.Add("retried"); }
sealed class PackagedBatchRetriedCommand : Queueable, IShouldQueue, IBatchable, IInteractsWithQueue
{
    public string? BatchId { get; set; } public BatchFake? FakeBatch { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public QueueJob? Job { get; set; }
    public void Handle(List<string> trace) => trace.Add("batch-retried");
}
sealed class PackagedCredentialProvider : Amazon.Runtime.AWSCredentials
{
    public int Calls;
    public override Amazon.Runtime.ImmutableCredentials GetCredentials() => throw new Exception("The packaged async credential provider was expected.");
    public override Task<Amazon.Runtime.ImmutableCredentials> GetCredentialsAsync() { Calls++; Expiration = DateTime.UtcNow.AddHours(1); return Task.FromResult(new Amazon.Runtime.ImmutableCredentials("packaged-key", "packaged-secret", "packaged-token")); }
}
sealed class PackagedSqsCommand : Queueable, IShouldQueue { public string Value { get; set; } = ""; public void Handle(PackagedSqsTrace trace) => trace.Value = Value; }
sealed class PackagedSqsClient() : Amazon.SQS.AmazonSQSClient("foo", "bar", new Amazon.SQS.AmazonSQSConfig { ServiceURL = "http://sqs.invalid", AuthenticationRegion = "us-east-1" })
{
    public Amazon.SQS.Model.SendMessageRequest? Sent; public int Deleted; public int Receives; public int? Visibility;
    public override Task<Amazon.SQS.Model.SendMessageResponse> SendMessageAsync(Amazon.SQS.Model.SendMessageRequest request, CancellationToken cancellationToken = default) { Sent = request; return Task.FromResult(new Amazon.SQS.Model.SendMessageResponse { MessageId = "sqs-id" }); }
    public override Task<Amazon.SQS.Model.ReceiveMessageResponse> ReceiveMessageAsync(Amazon.SQS.Model.ReceiveMessageRequest request, CancellationToken cancellationToken = default) { Receives++; return Task.FromResult(new Amazon.SQS.Model.ReceiveMessageResponse { Messages = [new Amazon.SQS.Model.Message { Body = Sent!.MessageBody, MessageId = "sqs-id", ReceiptHandle = "receipt-" + Receives, Attributes = new Dictionary<string, string> { ["ApproximateReceiveCount"] = Receives.ToString(System.Globalization.CultureInfo.InvariantCulture) } }] }); }
    public override Task<Amazon.SQS.Model.ChangeMessageVisibilityResponse> ChangeMessageVisibilityAsync(Amazon.SQS.Model.ChangeMessageVisibilityRequest request, CancellationToken cancellationToken = default) { if (request.ReceiptHandle != "receipt-1") throw new Exception("SQS release receipt changed."); Visibility = request.VisibilityTimeout; return Task.FromResult(new Amazon.SQS.Model.ChangeMessageVisibilityResponse()); }
    public override Task<Amazon.SQS.Model.DeleteMessageResponse> DeleteMessageAsync(Amazon.SQS.Model.DeleteMessageRequest request, CancellationToken cancellationToken = default) { if (request.ReceiptHandle != "receipt-2") throw new Exception("SQS delete receipt changed."); Deleted++; return Task.FromResult(new Amazon.SQS.Model.DeleteMessageResponse()); }
}
[RetryFor(seconds: 30, minutes: 1)] sealed class PackagedRetryCommand { public static bool Ran; public void Handle() => Ran = true; }
sealed class PackagedRetryClock : TimeProvider { public DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }
sealed class PackagedInteractionCommand : IInteractsWithQueue { public QueueJob? Job { get; set; } }
sealed class PackagedQueueReports : IQueueExceptionReporter { public int Count; public void Report(Exception error) => Count++; }
static class PackagedBatchRuntimeTrace { public static List<string> Handled { get; } = []; public static int Callbacks, NamedCallbacks; }
sealed class PackagedQueuedPivot : LaravelDotnet.Database.Eloquent.Pivot
{
    public PackagedQueuedPivot() => SetPivotKeys("project_id", "user_id");
    public override string Table => "packaged_pivots";
}
sealed class PackagedPivotCommand : Queueable { public PackagedQueuedPivot Pivot { get; set; } = null!; }
sealed class PackagedLifecycleModel : LaravelDotnet.Database.Eloquent.Model
{
    public bool Initialized;
    [LaravelDotnet.Database.Eloquent.Initialize] public void InitializePackage() => Initialized = true;
    [LaravelDotnet.Database.Eloquent.Boot] public static void BootPackage() => AddGlobalScope<PackagedLifecycleModel>("package", _ => { });
}
sealed class PackagedQueuedModel : LaravelDotnet.Database.Eloquent.Model { public override string Table => "packaged_models"; }
sealed class PackagedCursorModel : LaravelDotnet.Database.Eloquent.Model { public override string Table => "items"; public override bool Timestamps => false; }
sealed class PackagedSqlValue(string sql) : LaravelDotnet.Database.ISqlExpression { public string Sql => sql; }
sealed class PackagedModelCommand : Queueable, IShouldQueue
{
    public static string? Seen; public PackagedQueuedModel Model { get; set; } = null!;
    public void Handle() => Seen = Model.GetAttribute("name")?.ToString();
}
[UniqueFor(30)]
sealed class PackagedUniqueCommand : Queueable, IShouldQueue, IShouldBeUnique { public string UniqueId => "package"; public void Handle() { } }
sealed class PackagedBatchRuntimeCommand : Queueable, IBatchable, IInteractsWithQueue, IShouldQueue
{
    public string Label { get; set; } = "job"; public string? BatchId { get; set; } public BatchFake? FakeBatch { get; set; } public QueueJob? Job { get; set; }
    public void Handle() => PackagedBatchRuntimeTrace.Handled.Add(Label);
}
sealed class PackagedBatchCommand : IBatchable { public string? BatchId { get; set; } public BatchFake? FakeBatch { get; set; } }
sealed class PackagedThrottledCommand : Queueable, IShouldQueue, IInteractsWithQueue { public QueueJob? Job { get; set; } public void Handle() => throw new InvalidOperationException("throttled"); }
sealed class PackagedSyncTrace { public int Value; public List<string> Steps = []; }
sealed class PackagedSyncCommand : Queueable, IShouldQueue, IInteractsWithQueue
{
    public QueueJob? Job { get; set; }
    public int Value { get; set; }
    public async Task Handle(PackagedSyncTrace trace) { await Task.Yield(); trace.Value = Value; trace.Steps.Add("handled"); Value = 99; }
}
sealed class PackagedSyncMiddleware(PackagedSyncTrace trace) : IQueueMiddleware
{
    public async ValueTask<object?> HandleAsync(object command, QueueNext next) { trace.Steps.Add("before"); var result = await next(command); trace.Steps.Add("after"); return result; }
}
sealed class PackagedMissingBatchCommand : IBatchable { public string? BatchId { get; set; } public BatchFake? FakeBatch { get; set; } }
sealed class PackagedMissingBatchJob(string batchId) : FakeJob
{
    public override string? Uuid => "package-missing-uuid";
    public override Dictionary<string, object?> Payload => new() { ["deleteWhenMissingModels"] = true, ["data"] = new Dictionary<string, object?> { ["batchId"] = batchId } };
}
sealed class PackagedMissingBatchSnapshot : IQueueCommandSnapshot
{
    public Type CommandType => typeof(PackagedMissingBatchCommand); public string Body => "missing";
    public object Restore() => throw new LaravelDotnet.Database.Eloquent.ModelNotFoundException(typeof(object));
}
sealed class PackagedMissingModelJob : FakeJob { public override Dictionary<string, object?> Payload => new() { ["deleteWhenMissingModels"] = true }; }
sealed class PackagedMissingModelSnapshot : IQueueCommandSnapshot
{
    public Type CommandType => typeof(PackagedSyncCommand); public string Body => "package-test";
    public object Restore() => throw new LaravelDotnet.Database.Eloquent.ModelNotFoundException(typeof(PackagedSyncCommand));
}
sealed class PackagedBusCommand { }
sealed class PackagedBlockingCommand : IShouldQueue, IInterruptible { public PackagedBlockingCommand() { } public void Handle() => Thread.Sleep(System.Threading.Timeout.Infinite); public void Interrupted(int signal) { Console.WriteLine($"signal:{signal}"); Console.Out.Flush(); } }
sealed class PackagedInterruptibleCommand : IShouldQueue, IInterruptible { public PackagedInterruptibleCommand() { } public static int? Signal; public void Handle(Worker worker) => worker.NotifyJobOfSignal(15); public void Interrupted(int signal) => Signal = signal; }
sealed class PackagedFailingChainCommand : Queueable, IShouldQueue { public PackagedFailingChainCommand() { } public static bool Caught, FailedCalled; public void Handle() => throw new InvalidOperationException("chain-failure"); public void Failed(Exception? error) { if (!Caught) throw new Exception("The Failed hook ran before its catch callback."); FailedCalled = true; } }
sealed class PackagedDynamoClient : Amazon.DynamoDBv2.AmazonDynamoDBClient
{
    public PackagedDynamoClient() : base(new Amazon.Runtime.AnonymousAWSCredentials(), Amazon.RegionEndpoint.USEast1) { }
    public Amazon.DynamoDBv2.Model.PutItemRequest? LastPut { get; private set; }
    public override Task<Amazon.DynamoDBv2.Model.PutItemResponse> PutItemAsync(Amazon.DynamoDBv2.Model.PutItemRequest request, CancellationToken cancellationToken = default) { LastPut = request; return Task.FromResult(new Amazon.DynamoDBv2.Model.PutItemResponse()); }
    public override Task<Amazon.DynamoDBv2.Model.QueryResponse> QueryAsync(Amazon.DynamoDBv2.Model.QueryRequest request, CancellationToken cancellationToken = default)
    {
        if (request.TableName != "failures" || request.ExpressionAttributeValues[":application"].S != "packaged" || request.ScanIndexForward != false) throw new Exception("Packaged DynamoDB query changed.");
        return Task.FromResult(new Amazon.DynamoDBv2.Model.QueryResponse { Items = new List<Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue>> { LastPut!.Item } });
    }
    public override Task<Amazon.DynamoDBv2.Model.GetItemResponse> GetItemAsync(Amazon.DynamoDBv2.Model.GetItemRequest request, CancellationToken cancellationToken = default) => Task.FromResult(new Amazon.DynamoDBv2.Model.GetItemResponse { Item = LastPut!.Item });
    public override Task<Amazon.DynamoDBv2.Model.DeleteItemResponse> DeleteItemAsync(Amazon.DynamoDBv2.Model.DeleteItemRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Key["application"].S != "packaged" || request.Key["uuid"].S != "packaged-dynamo") throw new Exception("Packaged DynamoDB delete key changed.");
        return Task.FromResult(new Amazon.DynamoDBv2.Model.DeleteItemResponse());
    }
}
sealed class PackagedBatchedCommand : Queueable, IShouldQueue, IBatchable, IInteractsWithQueue { public PackagedBatchedCommand() { } public string Message { get; set; } = ""; public string? BatchId { get; set; } [System.Text.Json.Serialization.JsonIgnore] public BatchFake? FakeBatch { get; set; } [System.Text.Json.Serialization.JsonIgnore] public QueueJob? Job { get; set; } public void Handle() => PackagedDurableCommand.Trace.Add(Message); }
sealed class PackagedDurableCommand : Queueable, IShouldQueue { public PackagedDurableCommand() { } public string Message { get; set; } = ""; public static string? Observed; public static List<string> Trace = new(); public void Handle() { Observed = Message; Trace.Add(Message); } }
sealed class PackagedNamedWorkerHandler { public PackagedNamedWorkerHandler() { } public static string? Observed; public void Fire(QueueJob job, object? data) { Observed = ((IReadOnlyDictionary<string, object?>)data!)["value"] as string; job.Delete(); } }
sealed class PackagedBusDependency { public string Value => "handled"; }
sealed class PackagedBusHandler(PackagedBusDependency dependency) { public string Handle(PackagedBusCommand command) => dependency.Value; }
[LaravelDotnet.Queue.Queue("mail"), Delay(10)]
sealed class PackagedQueuedCommand : Queueable, IShouldQueue { }
sealed class PackagedBusQueue : IQueue
{
    public string? Queue { get; private set; }
    public object? Delay { get; private set; }
    public object? Push(object command, string? queue = null) { Queue = queue; return "queued"; }
    public object? Later(object delay, object command, string? queue = null) { Delay = delay; return Push(command, queue); }
    public void Bulk(IReadOnlyList<object> commands, string? queue = null) { foreach (var command in commands) Push(command, queue); }
}
sealed class PackagedUriGenerator : LaravelDotnet.Routing.IUriUrlGenerator
{
    public string To(string path) => "https://example.com/" + path;
    public string Route(object? name, object? parameters, bool absolute) => "https://example.com/route";
    public string SignedRoute(object? name, object? parameters, object? expiration, bool absolute) => "https://example.com/signed";
    public string Action(object? action, object? parameters, bool absolute) => "https://example.com/action";
}
enum PackagedStatus
{
    [System.Text.Json.Serialization.JsonStringEnumMemberName("pending")] Pending,
    [System.Text.Json.Serialization.JsonStringEnumMemberName("done")] Done
}
sealed class PackagedPresenceVerifier : IPresenceVerifier
{
    public long GetCount(string collection, string column, object? value, object? excludeId = null, string? idColumn = null, IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null) => Equals(value, "taken") ? 1 : 0;
    public long GetMultiCount<T>(string collection, string column, IEnumerable<T> values, IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null) => 0;
}
sealed class PackagedCurrentPasswordVerifier : ICurrentPasswordVerifier
{
    public async ValueTask<bool> VerifyAsync(object? value, string? guard, CancellationToken cancellationToken = default)
    { await Task.Yield(); cancellationToken.ThrowIfCancellationRequested(); return guard == "api" && Equals(value, "correct"); }
}
'@.Replace('@STYLE_ENVIRONMENT_FIXTURE@', $styleEnvironmentFixture) | Set-Content -LiteralPath (Join-Path $projectDirectory 'Program.cs')
dotnet restore $project --configfile (Join-Path $projectDirectory 'NuGet.config') --packages (Join-Path $PackageDirectory 'packages')
$assets = Get-Content (Join-Path $projectDirectory 'obj/project.assets.json') -Raw | ConvertFrom-Json -AsHashtable
$hashingSpecs = (Get-Content (Join-Path $PSScriptRoot 'upstream.json') -Raw | ConvertFrom-Json -AsHashtable).dependencies
foreach ($dependency in @(
    @{ Key = 'hashlib'; Package = 'HashLib4CSharp' },
    @{ Key = 'dotnet-hashing'; Package = 'System.IO.Hashing' },
    @{ Key = 'bouncycastle'; Package = 'BouncyCastle.Cryptography' }
)) {
    $spec = $hashingSpecs[$dependency.Key]
    $library = $assets.libraries["$($dependency.Package)/$($spec.release)"]
    if (!$library -or $library.type -ne 'package') { throw "The consumer is missing the pinned hashing dependency $($dependency.Package)." }
    $notice = Join-Path $PackageDirectory "packages/$($library.path)/$($spec.packageNotice)"
    if ((Get-FileHash -LiteralPath $notice).Hash -ne $spec.packageNoticeSha256) { throw "The hashing dependency notice differs from its pin: $($dependency.Package)." }
}
Write-Output 'Verified all three pinned hashing dependency notices.'
$frameworkPackages = (Get-Content (Join-Path $PSScriptRoot '../src/LaravelDotnet/packages.lock.json') -Raw | ConvertFrom-Json -AsHashtable).dependencies['net10.0']
foreach ($packageName in 'AWSSDK.DynamoDBv2', 'AWSSDK.SQS', 'AWSSDK.Core') {
    $expectedVersion = $frameworkPackages[$packageName].resolved
    $library = $assets.libraries["$packageName/$expectedVersion"]
    if (!$library -or $library.type -ne 'package') { throw "The consumer is missing the pinned AWS dependency $packageName/$expectedVersion." }
    $metadataPath = Join-Path $PackageDirectory "packages/$($library.path)/$($packageName.ToLowerInvariant()).nuspec"
    $awsLicense = ([xml](Get-Content -LiteralPath $metadataPath -Raw)).package.metadata.license
    if ($awsLicense.type -ne 'expression' -or $awsLicense.InnerText -ne 'Apache-2.0') { throw "Unexpected AWS dependency license: $packageName." }
}
Write-Output 'Verified pinned AWS SDK dependencies and Apache license metadata.'
$redisPin = Get-Content (Join-Path $PSScriptRoot 'redis-reference-runtime.json') -Raw | ConvertFrom-Json
foreach ($packageName in 'StackExchange.Redis', 'RESPite') {
    $expectedVersion = $frameworkPackages[$packageName].resolved
    $library = $assets.libraries["$packageName/$expectedVersion"]
    if (!$library -or $expectedVersion -ne $redisPin.dotnetClient.version) { throw "The consumer is missing the pinned Redis dependency $packageName." }
    $metadataPath = Join-Path $PackageDirectory "packages/$($library.path)/$($packageName.ToLowerInvariant()).nuspec"
    $redisMetadata = ([xml](Get-Content -LiteralPath $metadataPath -Raw)).package.metadata
    if ($redisMetadata.license.type -ne 'expression' -or $redisMetadata.license.InnerText -ne 'MIT' -or $redisMetadata.repository.commit -ne '6501556e5519b583bd7d4dba134ad94fd23daf73') { throw "Unexpected Redis dependency license/source: $packageName." }
}
Write-Output 'Verified pinned Redis client dependencies, source and MIT metadata.'

$runtimeSpec = (Get-Content (Join-Path $PSScriptRoot 'upstream.json') -Raw | ConvertFrom-Json -AsHashtable).dependencies['icu-runtime']
foreach ($rid in 'win-x64', 'win-arm64', 'linux-x64', 'linux-arm64', 'linux-musl-x64', 'linux-musl-arm64', 'osx-x64', 'osx-arm64') {
    $library = $assets.libraries["Icu4C.Runtime.$rid/$($runtimeSpec.release)"]
    if (!$library -or $library.type -ne 'package') { throw "The consumer is missing the pinned ICU runtime for $rid." }
    $runtimeRoot = Join-Path $PackageDirectory "packages/$($library.path)"
    foreach ($notice in $runtimeSpec.files.GetEnumerator()) {
        if ((Get-FileHash (Join-Path $runtimeRoot $notice.Key)).Hash -ne $notice.Value) { throw "The ICU runtime notice differs from its pin: $rid $($notice.Key)." }
    }
    $names = if ($rid.StartsWith('win-')) { 'icudt77.dll', 'icuuc77.dll', 'icuin77.dll' }
        elseif ($rid.StartsWith('osx-')) { 'libicudata.77.1.dylib', 'libicuuc.77.1.dylib', 'libicui18n.77.1.dylib' }
        else { 'libicudata.so.77.1', 'libicuuc.so.77.1', 'libicui18n.so.77.1' }
    foreach ($name in $names) {
        if (!(Test-Path -LiteralPath (Join-Path $runtimeRoot "runtimes/$rid/native/$name") -PathType Leaf)) { throw "Missing ICU native asset: $rid $name." }
    }
}
Write-Output 'Verified pinned ICU native assets and notices for all eight runtime identifiers.'
$consumerArguments = @('run', '--project', $project, '--configuration', 'Release', '--no-restore')
if ($Profile -eq 'Windows') { $consumerArguments += @('--', '--windows-partition') }
elseif ($Profile -eq 'Beanstalkd') { $consumerArguments += @('--', '--beanstalkd-only') }
elseif ($Profile -eq 'LinuxQueues') { $consumerArguments += @('--', '--linux-queues') }
dotnet @consumerArguments
