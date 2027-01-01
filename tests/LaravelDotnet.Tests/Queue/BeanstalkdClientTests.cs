using System.Net;
using System.Net.Sockets;
using System.Text;
using LaravelDotnet.Queue;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class BeanstalkdClientTests
{
    [Fact]
    public async Task PutUsesUtf8ByteLengthAndPreservesUint64Identity()
    {
        const string payload = "héllo\r\n世界\0";
        await Exchange(async (stream, token) =>
        {
            Assert.Equal("use emails", await Line(stream, token)); await Send(stream, "USING emails\r\n", token);
            Assert.Equal("put 1024 5 60 " + Encoding.UTF8.GetByteCount(payload), await Line(stream, token));
            Assert.Equal(payload, await Body(stream, Encoding.UTF8.GetByteCount(payload), token));
            foreach (var value in Encoding.ASCII.GetBytes("INSERTED 18446744073709551615\r\n")) await stream.WriteAsync(new[] { value }, token);
        }, client =>
        {
            client.UseTube(new("emails")); Assert.Equal("18446744073709551615", client.Put(payload, 1024, 5, 60)); return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task ReservationStatisticsAndLifecycleCommandsStayFramed()
    {
        const string payload = "{\"job\":\"foo\",\"data\":\"日本語\"}";
        await Exchange(async (stream, token) =>
        {
            Assert.Equal("reserve-with-timeout 0", await Line(stream, token));
            await Send(stream, "RESERVED 18446744073709551615 " + Encoding.UTF8.GetByteCount(payload) + "\r\n" + payload + "\r\n", token);
            Assert.Equal("stats-job 18446744073709551615", await Line(stream, token)); await Yaml(stream, "---\nreserves: 4\n", token);
            Assert.Equal("stats-tube emails", await Line(stream, token)); await Yaml(stream, "---\ncurrent-jobs-ready: 3\ncurrent-jobs-delayed: 5\ncurrent-jobs-reserved: 2\ncurrent-jobs-buried: 9\ncurrent-waiting: 0\n", token);
            Assert.Equal("release 18446744073709551615 1024 7", await Line(stream, token)); await Send(stream, "RELEASED\r\n", token);
            Assert.Equal("bury 18446744073709551615 1024", await Line(stream, token)); await Send(stream, "BURIED\r\n", token);
            Assert.Equal("delete 18446744073709551615", await Line(stream, token)); await Send(stream, "DELETED\r\n", token);
        }, async client =>
        {
            var message = Assert.IsType<BeanstalkdMessage>(await client.ReserveWithTimeoutAsync(0)); Assert.Equal(payload, message.Body);
            Assert.Equal(4, client.StatsJob(message).Reserves); Assert.Equal(new(3, 5, 2, 9), client.StatsTube(new("emails")));
            client.Release(message, 1024, 7); client.Bury(message); client.Delete(message);
        });
    }

    [Fact]
    public async Task CompleteServerErrorsLeaveTheSessionUsable()
    {
        await Exchange(async (stream, token) =>
        {
            Assert.Equal("delete 1", await Line(stream, token)); await Send(stream, "NOT_FOUND\r\n", token);
            Assert.Equal("reserve-with-timeout 0", await Line(stream, token)); await Send(stream, "DEADLINE_SOON\r\n", token);
            Assert.Equal("reserve-with-timeout 0", await Line(stream, token)); await Send(stream, "TIMED_OUT\r\n", token);
        }, async client =>
        {
            Assert.Equal("NOT_FOUND", Assert.Throws<BeanstalkdException>(() => client.Delete(new("1", ""))).Response);
            Assert.Equal("DEADLINE_SOON", (await Assert.ThrowsAsync<BeanstalkdException>(async () => await client.ReserveWithTimeoutAsync(0))).Response);
            Assert.Null(await client.ReserveWithTimeoutAsync(0));
        });
    }

    [Theory]
    [InlineData("RESERVED 1 3\r\nabcxx")]
    [InlineData("RESERVED 1 99999999\r\n")]
    [InlineData("RESERVED 1 invalid\r\n")]
    [InlineData("OK 3\r\nabc\r\n")]
    public async Task MalformedFramesCloseTheSession(string response)
    {
        await Exchange(async (stream, token) =>
        {
            Assert.Equal("reserve-with-timeout 0", await Line(stream, token)); await Send(stream, response, token);
            await Closed(stream, token);
        }, async client => { await Assert.ThrowsAsync<InvalidDataException>(async () => await client.ReserveWithTimeoutAsync(0)); });
    }

    [Fact]
    public async Task CancellationClosesTheBlockedConnectionAndReconnectRestoresTubeState()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15)); var token = deadline.Token;
        var reserved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = Task.Run(async () =>
        {
            using (var first = await listener.AcceptTcpClientAsync(token))
            {
                var stream = first.GetStream();
                Assert.Equal("use emails", await Line(stream, token)); await Send(stream, "USING emails\r\n", token);
                Assert.Equal("watch emails", await Line(stream, token)); await Send(stream, "WATCHING 2\r\n", token);
                Assert.Equal("ignore default", await Line(stream, token)); await Send(stream, "WATCHING 1\r\n", token);
                Assert.Equal("reserve-with-timeout 60", await Line(stream, token)); reserved.SetResult();
                await Closed(stream, token);
            }
            using var second = await listener.AcceptTcpClientAsync(token); var resumed = second.GetStream();
            Assert.Equal("use emails", await Line(resumed, token)); await Send(resumed, "USING emails\r\n", token);
            Assert.Equal("watch emails", await Line(resumed, token)); await Send(resumed, "WATCHING 2\r\n", token);
            Assert.Equal("ignore default", await Line(resumed, token)); await Send(resumed, "WATCHING 1\r\n", token);
            Assert.Equal("reserve-with-timeout 0", await Line(resumed, token)); await Send(resumed, "TIMED_OUT\r\n", token);
        }, token);
        using var client = new BeanstalkdClient(port: ((IPEndPoint)listener.LocalEndpoint).Port);
        try
        {
            client.UseTube(new("emails")); client.Watch(new("emails")); client.Ignore(new("default"));
            using var cancellation = new CancellationTokenSource(); var waiting = client.ReserveWithTimeoutAsync(60, cancellation.Token).AsTask();
            await reserved.Task.WaitAsync(token); cancellation.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
            Assert.Null(await client.ReserveWithTimeoutAsync(0, token)); await server.WaitAsync(token);
        }
        finally { deadline.Cancel(); listener.Stop(); try { await server; } catch (OperationCanceledException) { } }
    }

    [Theory]
    [InlineData("")]
    [InlineData("-first")]
    [InlineData("space here")]
    [InlineData("bad\r\nput 1 0 60 0")]
    [InlineData("trailing\n")]
    [InlineData("日本語")]
    public void TubeNamesCannotInsertProtocolCommands(string value) => Assert.Throws<ArgumentException>(() => new BeanstalkdTubeName(value));

    [Fact]
    public void TubeNameByteLimitAndProtocolAlphabet()
    {
        Assert.Equal("a-+/;.$_()09", new BeanstalkdTubeName("a-+/;.$_()09").Value);
        Assert.Equal(200, new BeanstalkdTubeName(new string('x', 200)).Value.Length);
        Assert.Throws<ArgumentException>(() => new BeanstalkdTubeName(new string('x', 201)));
    }
    private static async Task Exchange(Func<NetworkStream, CancellationToken, Task> serve, Func<BeanstalkdClient, Task> consume)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15)); var token = deadline.Token;
        using var client = new BeanstalkdClient(port: ((IPEndPoint)listener.LocalEndpoint).Port);
        var server = Task.Run(async () => { using var connection = await listener.AcceptTcpClientAsync(token); await serve(connection.GetStream(), token); }, token);
        var consumer = Task.Run(() => consume(client), token);
        try { await Task.WhenAll(server, consumer).WaitAsync(token); }
        finally { deadline.Cancel(); client.Dispose(); listener.Stop(); try { await Task.WhenAll(server, consumer); } catch (Exception) when (server.IsFaulted || consumer.IsFaulted || deadline.IsCancellationRequested) { } }
    }
    private static async Task<string> Line(NetworkStream stream, CancellationToken token)
    {
        var bytes = new List<byte>(); var one = new byte[1];
        while (bytes.Count < 4096)
        {
            await stream.ReadExactlyAsync(one, token); bytes.Add(one[0]);
            if (bytes.Count >= 2 && bytes[^2] == 13 && bytes[^1] == 10) return Encoding.UTF8.GetString(bytes.ToArray(), 0, bytes.Count - 2);
        }
        throw new InvalidDataException();
    }
    private static async Task Closed(NetworkStream stream, CancellationToken token)
    {
        try { Assert.Equal(0, await stream.ReadAsync(new byte[1], token)); }
        catch (IOException error) when (error.InnerException is SocketException socket && socket.SocketErrorCode is SocketError.ConnectionReset or SocketError.ConnectionAborted) { }
    }
    private static async Task<string> Body(NetworkStream stream, int count, CancellationToken token)
    {
        var bytes = new byte[count]; await stream.ReadExactlyAsync(bytes, token); var crlf = new byte[2]; await stream.ReadExactlyAsync(crlf, token); Assert.Equal(new byte[] { 13, 10 }, crlf); return Encoding.UTF8.GetString(bytes);
    }
    private static async Task Send(NetworkStream stream, string text, CancellationToken token) => await stream.WriteAsync(Encoding.UTF8.GetBytes(text), token);
    private static Task Yaml(NetworkStream stream, string body, CancellationToken token) => Send(stream, "OK " + Encoding.UTF8.GetByteCount(body) + "\r\n" + body + "\r\n", token);
}
