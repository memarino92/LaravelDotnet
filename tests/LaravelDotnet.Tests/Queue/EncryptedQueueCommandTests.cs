using System.Text.Json;
using LaravelDotnet.Encryption;
using LaravelDotnet.Queue;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using System.Text.Json.Nodes;
using LaravelDotnet.Bus;
using LaravelDotnet.Events;

namespace LaravelDotnet.Tests.Queue;

public class EncryptedQueueCommandTests
{
    public static IEnumerable<object[]> NativeCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "encrypted-queue-commands.json")));
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetRawText()];
    }
    [Theory, MemberData(nameof(NativeCases))]
    public async Task OriginalEncryptedJobAssertionsReplay(string source, string json)
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        var encryption = new Encrypter(Encrypter.GenerateKey("aes-256-cbc"), "aes-256-cbc");
        using var services = new ServiceCollection().AddLaravelEncryption(encryption).AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec().RegisterJson<NativeEncryptedJob>("encrypted").RegisterJson<NativePlainJob>("plain")).BuildServiceProvider(validateScopes: true);
        using var scope = services.CreateScope(); var provider = scope.ServiceProvider;
        var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository();
        var plain = source is "testNonEncryptedJobPayloadIsStoredRaw" or "testQueueCanProcessUnEncryptedJob";
        NativePlainJob.Ran = NativeEncryptedJob.Ran = false;
        provider.GetRequiredService<BusDispatcher>().Dispatch(plain ? new NativePlainJob() : new NativeEncryptedJob());
        var job = Assert.IsType<DatabaseJob>(queue.Pop()); var assertions = new List<object?[]>();
        using var payload = JsonDocument.Parse(job.RawBody); var command = payload.RootElement.GetProperty("data").GetProperty("command").GetString()!;
        switch (source)
        {
            case "testEncryptedJobPayloadIsStoredEncrypted": Assert.NotEmpty(Assert.IsType<string>(encryption.Decrypt(command))); assertions.Add(["notEmpty", true]); break;
            case "testNonEncryptedJobPayloadIsStoredRaw":
                Assert.IsType<NativePlainJob>(queue.RestoreCommand(job).Restore()); assertions.Add(["instanceOf", true]);
                var error = Assert.Throws<DecryptException>(() => encryption.Decrypt(command)); assertions.Add(["exception", nameof(DecryptException), error.Message]); break;
            default: await job.FireAsync(provider); Assert.True(plain ? NativePlainJob.Ran : NativeEncryptedJob.Ran); assertions.Add(["true", true]); break;
        }
        using var expected = JsonDocument.Parse(json); Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected.RootElement.GetProperty("assertions").GetRawText()), JsonSerializer.SerializeToNode(assertions)));
    }

    [Fact]
    public void SyncPayloadIsEncryptedAndAuthenticatedBeforeHandleAndFailureHook()
    {
        var encryption = new CountingEncrypter();
        using var services = new ServiceCollection().AddLaravelSyncQueue().AddLaravelEncryption(encryption).BuildServiceProvider();
        var events = services.GetRequiredService<EventDispatcher>(); string? raw = null;
        events.Listen<LaravelDotnet.Queue.Events.JobProcessing>(value => raw = value.Job.RawBody);
        SecretCommand.Observed = null; services.GetRequiredService<SyncQueue>().Push(new SecretCommand { Secret = "sync-secret" });
        Assert.Equal("sync-secret", SecretCommand.Observed); Assert.DoesNotContain("sync-secret", raw!); Assert.Equal(1, encryption.Decryptions);
        FailingSecret.Failure = null; Assert.Throws<ApplicationException>(() => services.GetRequiredService<SyncQueue>().Push(new FailingSecret()));
        Assert.Equal("encrypted failure", FailingSecret.Failure); Assert.Equal(3, encryption.Decryptions);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BooleanPropertyControlsEncryption(bool enabled)
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        var queue = new DatabaseQueue(db, codec: new RegisteredQueueCommandCodec().RegisterJson<PropertyCommand>("property"), encrypter: new Encrypter(Encrypter.GenerateKey("aes-256-gcm"), "aes-256-gcm")); queue.CreateRepository();
        queue.PushCommand(new PropertyCommand { ShouldBeEncrypted = enabled }); var job = Assert.IsType<DatabaseJob>(queue.Pop());
        using var payload = JsonDocument.Parse(job.RawBody); Assert.Equal(enabled, payload.RootElement.GetProperty("data").TryGetProperty("commandEncrypted", out _)); Assert.IsType<PropertyCommand>(queue.RestoreCommand(job).Restore());
    }

    [Fact]
    public async Task DatabaseFailureRestoresEncryptedCommandInConsumingScope()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var encryption = new CountingEncrypter();
        using var services = new ServiceCollection().AddLaravelEncryption(encryption).AddLaravelDatabaseQueue(_ => db, _ => new RegisteredQueueCommandCodec().RegisterJson<FailingSecret>("failing-secret")).BuildServiceProvider(validateScopes: true);
        using var scope = services.CreateScope(); var provider = scope.ServiceProvider; var queue = (DatabaseQueue)provider.GetRequiredService<QueueManager>().Connection(); queue.CreateRepository(); queue.PushCommand(new FailingSecret());
        var job = Assert.IsType<DatabaseJob>(queue.Pop()); FailingSecret.Failure = null;
        var failure = await Assert.ThrowsAsync<ApplicationException>(() => job.FireAsync(provider).AsTask()); job.Fail(failure);
        Assert.Equal("encrypted failure", FailingSecret.Failure); Assert.Equal(2, encryption.Decryptions); Assert.Equal(0, queue.Size());
    }
    [Fact]
    public async Task DurableMarkedCommandIsEncryptedAndRestoredWithFreshCodec()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        var encryption = new Encrypter(Encrypter.GenerateKey("aes-256-gcm"), "aes-256-gcm");
        var writer = new DatabaseQueue(db, codec: Codec(), encrypter: encryption); writer.CreateRepository();
        writer.PushCommand(new SecretCommand { Secret = "private-command-value" });
        var reader = new DatabaseQueue(db, codec: Codec(), encrypter: encryption); var job = Assert.IsType<DatabaseJob>(reader.Pop());
        using var body = JsonDocument.Parse(job.RawBody); var data = body.RootElement.GetProperty("data");
        Assert.True(data.GetProperty("commandEncrypted").GetBoolean()); Assert.DoesNotContain("private-command-value", job.RawBody);
        var plaintext = Assert.IsType<string>(encryption.Decrypt(data.GetProperty("command").GetString())); Assert.Contains("private-command-value", plaintext);
        Assert.Equal("private-command-value", Assert.IsType<SecretCommand>(reader.RestoreCommand(job).Restore()).Secret);
        using var services = new ServiceCollection().AddLaravelSyncQueue().AddSingleton<IEncrypter>(encryption).BuildServiceProvider();
        SecretCommand.Observed = null; await job.FireAsync(services); Assert.Equal("private-command-value", SecretCommand.Observed); Assert.True(job.IsDeleted);
    }

    [Fact]
    public void MarkerWithoutEncrypterAndUnmarkedCommandsKeepPlainCodecBodies()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open(); var queue = new DatabaseQueue(db, codec: Codec()); queue.CreateRepository();
        queue.PushCommand(new SecretCommand { Secret = "unconfigured" });
        var job = Assert.IsType<DatabaseJob>(queue.Pop()); Assert.Contains("unconfigured", job.RawBody);
        using var json = JsonDocument.Parse(job.RawBody); Assert.False(json.RootElement.GetProperty("data").TryGetProperty("commandEncrypted", out _));
        Assert.Equal("unconfigured", Assert.IsType<SecretCommand>(queue.RestoreCommand(job).Restore()).Secret);
        var encryption = new Encrypter(Encrypter.GenerateKey("aes-256-gcm"), "aes-256-gcm");
        var unmarked = new DatabaseQueue(db, codec: Codec(), encrypter: encryption); unmarked.PushCommand(new PlainCommand { Value = "plain" });
        var plain = Assert.IsType<DatabaseJob>(unmarked.Pop()); Assert.Contains("plain", plain.RawBody); Assert.IsType<PlainCommand>(unmarked.RestoreCommand(plain).Restore());
    }

    [Fact]
    public void WrongOrMissingKeyFailsBeforeCodecRestorationAndRotationWorks()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        var original = new Encrypter(Encrypter.GenerateKey("aes-256-cbc"), "aes-256-cbc"); var writer = new DatabaseQueue(db, codec: Codec(), encrypter: original); writer.CreateRepository(); writer.PushCommand(new SecretCommand());
        var missing = new DatabaseQueue(db, codec: Codec()); var job = Assert.IsType<DatabaseJob>(missing.Pop());
        Assert.Equal("Unable to extract job payload.", Assert.Throws<InvalidOperationException>(() => missing.RestoreCommand(job)).Message);
        var current = new Encrypter(Encrypter.GenerateKey("aes-256-cbc"), "aes-256-cbc"); var reader = new DatabaseQueue(db, codec: Codec(), encrypter: current);
        Assert.Throws<DecryptException>(() => reader.RestoreCommand(job)); current.PreviousKeys([original.GetKey()]); Assert.IsType<SecretCommand>(reader.RestoreCommand(job).Restore());
    }

    private static RegisteredQueueCommandCodec Codec() => new RegisteredQueueCommandCodec().RegisterJson<SecretCommand>("secret-v1").RegisterJson<PlainCommand>("plain-v1");
    public sealed class SecretCommand : IShouldQueue, IShouldBeEncrypted
    {
        public string Secret { get; set; } = "secret";
        public static string? Observed { get; set; }
        public void Handle() => Observed = Secret;
    }
    public sealed class PlainCommand { public string Value { get; set; } = ""; }
    public sealed class PropertyCommand { public bool ShouldBeEncrypted { get; set; } }
    public sealed class NativeEncryptedJob : IShouldQueue, IShouldBeEncrypted { public static bool Ran; public void Handle() => Ran = true; }
    public sealed class NativePlainJob : IShouldQueue { public static bool Ran; public void Handle() => Ran = true; }
    public sealed class FailingSecret : IShouldBeEncrypted
    {
        public static string? Failure;
        public void Handle() => throw new ApplicationException("encrypted failure");
        public void Failed(Exception error) => Failure = error.Message;
    }
    private sealed class CountingEncrypter() : Encrypter(GenerateKey("aes-256-gcm"), "aes-256-gcm")
    {
        public int Decryptions { get; private set; }
        public override object? Decrypt(object? payload, bool unserialize = true) { Decryptions++; return base.Decrypt(payload, unserialize); }
    }
}
