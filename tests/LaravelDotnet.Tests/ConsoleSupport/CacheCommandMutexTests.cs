using System.Text.Json;
using LaravelDotnet.Cache;
using LaravelDotnet.ConsoleSupport;
using Xunit;

namespace LaravelDotnet.Tests.ConsoleSupport;

public sealed class CacheCommandMutexTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now=DateTimeOffset.Parse("2026-01-01T00:00:00.2500000Z",global::System.Globalization.CultureInfo.InvariantCulture);
        public override DateTimeOffset GetUtcNow()=>Now;
    }
    private class MutexCommand : Command {protected override string CommandName=>"command-name";}
    private class IdentifiedCommand(object? identifier) : MutexCommand {public object? IsolatableId()=>identifier;}
    private sealed class ExpiringCommand(object? identifier,object? expiration) : IdentifiedCommand(identifier) {public object? IsolationLockExpiresAt()=>expiration;}
    private static object? Scalar(JsonElement value)=>value.ValueKind switch {JsonValueKind.Null=>null,JsonValueKind.Number=>value.GetInt64(),_=>value.GetString()};
    public static IEnumerable<object[]> Cases()
    {
        using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures","console-command-mutex.json")));
        foreach(var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetRawText()];
    }
    [Theory,MemberData(nameof(Cases))]
    public void MutexStoragePathsAndLifecycleMatchPinnedLaravel(string reference)
    {
        using var document=JsonDocument.Parse(reference); var row=document.RootElement; var clock=new Clock(); var repository=new CacheRepository(new ArrayCacheStore(clock));
        var cache=new ArrayCommandMutexCache(repository,row.GetProperty("locking").GetBoolean()); var resolved=new List<string?>();
        var mutex=new CacheCommandMutex(name=>{resolved.Add(name); return cache;},clock).UseStore(row.GetProperty("selected").GetString());
        var id=Scalar(row.GetProperty("id")); var expiration=Scalar(row.GetProperty("expiration"));
        var expiry=expiration switch {"duration"=>(object)TimeSpan.FromSeconds(2),"fraction"=>TimeSpan.FromMilliseconds(500),"deadline"=>clock.Now.AddSeconds(2),"past"=>clock.Now.AddSeconds(-1),_=>expiration};
        Command command=Equals(id,"absent")?new MutexCommand():Equals(expiration,"default")?new IdentifiedCommand(id):new ExpiringCommand(id,expiry);
        foreach(var frame in row.GetProperty("frames").EnumerateArray())
        {
            object? result=null;
            switch(frame.GetProperty("action").GetString()) {case "create":result=mutex.Create(command);break;case "exists":result=mutex.Exists(command);break;case "forget":result=mutex.Forget(command);break;case "advance":clock.Now+=TimeSpan.FromSeconds(3);break;}
            var expected=frame.GetProperty("result"); Assert.Equal(expected.ValueKind==JsonValueKind.Null?null:(object)expected.GetBoolean(),result);
        }
        Assert.Equal(row.GetProperty("resolved").EnumerateArray().Select(item=>item.GetString()),resolved);
    }
    [Fact]
    public void NamesAndNamedStoresUseTheNativeCommandIdentity()
    {
        var repository=new CacheRepository(new ArrayCacheStore()); var other=new CacheRepository(new ArrayCacheStore());
        var stores=new CacheStoreRegistry(repository).Register("other",other); var mutex=new CacheCommandMutex(stores); var command=new IdentifiedCommand("one");
        Assert.Equal("framework"+Path.DirectorySeparatorChar+"command-command-name-one",CacheCommandMutex.GetName(command));
        Assert.True(mutex.Create(command)); Assert.False(mutex.Create(new IdentifiedCommand("one"))); Assert.True(mutex.Create(new IdentifiedCommand("two")));
        Assert.Same(mutex,mutex.UseStore("other")); Assert.True(mutex.Create(command)); mutex.Forget(command);
        mutex.UseStore(null); Assert.True(mutex.Exists(command)); mutex.Forget(command); Assert.False(mutex.Exists(command)); Assert.False(mutex.Create(command));
    }
}
