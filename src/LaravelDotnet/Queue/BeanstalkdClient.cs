using System.Globalization;
using System.Net.Sockets;
using System.Text;

namespace LaravelDotnet.Queue;

public sealed class BeanstalkdException(string response) : IOException("Beanstalkd returned " + response)
{
    public string Response { get; } = response;
}

/// <summary>A serialized TCP protocol session. Interrupted frames close the connection; mutating commands are never retried.</summary>
public sealed class BeanstalkdClient : IBeanstalkdClient, IDisposable
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private readonly string host;
    private readonly int port;
    private readonly TimeSpan timeout;
    private readonly int maxBodyBytes;
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly CancellationTokenSource stopping = new();
    private TcpClient? socket;
    private NetworkStream? stream;
    private string used = "default";
    private readonly HashSet<string> watched = new(StringComparer.Ordinal) { "default" };
    private int disposed;
    public BeanstalkdClient(string host = "127.0.0.1", int port = 11300, TimeSpan? commandTimeout = null, int maxBodyBytes = 16 * 1024 * 1024)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        timeout = commandTimeout ?? TimeSpan.FromSeconds(5);
        if (timeout <= TimeSpan.Zero || timeout.TotalMilliseconds > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(commandTimeout));
        if (maxBodyBytes < 1) throw new ArgumentOutOfRangeException(nameof(maxBodyBytes));
        this.host = host; this.port = port; this.maxBodyBytes = maxBodyBytes;
    }
    private async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> operation, int reserveSeconds = 0, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, stopping.Token);
        await gate.WaitAsync(linked.Token).ConfigureAwait(false);
        try
        {
            linked.CancelAfter(timeout);
            if (stream is null)
            {
                socket = new() { NoDelay = true };
                await socket.ConnectAsync(host, port, linked.Token).ConfigureAwait(false); stream = socket.GetStream();
                if (used != "default") await ExpectAsync("use " + used, "USING " + used, linked.Token).ConfigureAwait(false);
                foreach (var tube in watched.Where(tube => tube != "default")) await CountResponseAsync("watch " + tube, "WATCHING", linked.Token).ConfigureAwait(false);
                if (!watched.Contains("default")) await CountResponseAsync("ignore default", "WATCHING", linked.Token).ConfigureAwait(false);
            }
            linked.CancelAfter(timeout + TimeSpan.FromSeconds(reserveSeconds));
            return await operation(linked.Token).ConfigureAwait(false);
        }
        catch (BeanstalkdException) { throw; }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && !stopping.IsCancellationRequested)
        { Disconnect(); throw new TimeoutException("The Beanstalkd command timed out; the session was closed."); }
        catch { Disconnect(); throw; }
        finally { gate.Release(); }
    }
    private T Execute<T>(Func<CancellationToken, Task<T>> operation) => ExecuteAsync(operation).GetAwaiter().GetResult();
    private async Task WriteLineAsync(string line, CancellationToken cancellationToken) => await stream!.WriteAsync(Utf8.GetBytes(line + "\r\n"), cancellationToken).ConfigureAwait(false);
    private async Task<string> ReadLineAsync(CancellationToken cancellationToken)
    {
        var bytes = new byte[4096]; var one = new byte[1]; var count = 0;
        while (count < bytes.Length)
        {
            await stream!.ReadExactlyAsync(one, cancellationToken).ConfigureAwait(false); bytes[count++] = one[0];
            if (count >= 2 && bytes[count - 2] == 13 && bytes[count - 1] == 10) return Utf8.GetString(bytes, 0, count - 2);
        }
        throw new InvalidDataException("Beanstalkd response header exceeded 4096 bytes.");
    }
    private async Task ExpectAsync(string command, string expected, CancellationToken cancellationToken)
    {
        await WriteLineAsync(command, cancellationToken).ConfigureAwait(false); var response = await ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (response != expected) throw Unexpected(response);
    }
    private async Task<long> CountResponseAsync(string command, string prefix, CancellationToken cancellationToken)
    {
        await WriteLineAsync(command, cancellationToken).ConfigureAwait(false); var response = await ReadLineAsync(cancellationToken).ConfigureAwait(false);
        var parts = response.Split(' ');
        if (parts.Length != 2 || parts[0] != prefix || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var count)) throw Unexpected(response);
        return count;
    }
    private async Task<string> ReadBodyAsync(string length, CancellationToken cancellationToken)
    {
        if (!int.TryParse(length, NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count > maxBodyBytes) throw new InvalidDataException("Invalid Beanstalkd response body length.");
        var body = new byte[count]; await stream!.ReadExactlyAsync(body, cancellationToken).ConfigureAwait(false);
        var suffix = new byte[2]; await stream.ReadExactlyAsync(suffix, cancellationToken).ConfigureAwait(false);
        if (suffix[0] != 13 || suffix[1] != 10) throw new InvalidDataException("Beanstalkd body is missing CRLF.");
        return Utf8.GetString(body);
    }
    private async Task<string> QueryBodyAsync(string command, CancellationToken cancellationToken)
    {
        await WriteLineAsync(command, cancellationToken).ConfigureAwait(false); var response = await ReadLineAsync(cancellationToken).ConfigureAwait(false); var parts = response.Split(' ');
        if (parts.Length != 2 || parts[0] != "OK") throw Unexpected(response);
        return await ReadBodyAsync(parts[1], cancellationToken).ConfigureAwait(false);
    }
    private static string Id(BeanstalkdMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (message.Id.Length == 0 || message.Id.Any(character => !char.IsAsciiDigit(character))) throw new ArgumentException("Job ID must be a numeric string.", nameof(message));
        return message.Id;
    }
    private static long Unsigned(long value, string parameter) => value < 0 ? throw new ArgumentOutOfRangeException(parameter) : value;
    public void UseTube(BeanstalkdTubeName tube) => Execute(async token => { await ExpectAsync("use " + tube.Value, "USING " + tube.Value, token).ConfigureAwait(false); used = tube.Value; return true; });
    public string Put(string payload, uint priority, long delay, long timeToRun)
    {
        var body = Utf8.GetBytes(payload); if (body.Length > maxBodyBytes) throw new ArgumentException("Payload exceeds the configured body limit.", nameof(payload));
        var command = FormattableString.Invariant($"put {priority} {Unsigned(delay, nameof(delay))} {Unsigned(timeToRun, nameof(timeToRun))} {body.Length}");
        return Execute(async token =>
        {
            await WriteLineAsync(command, token).ConfigureAwait(false); await stream!.WriteAsync(body, token).ConfigureAwait(false); await stream.WriteAsync("\r\n"u8.ToArray(), token).ConfigureAwait(false);
            var response = await ReadLineAsync(token).ConfigureAwait(false); var parts = response.Split(' ');
            if (parts.Length == 2 && parts[0] == "INSERTED" && parts[1].Length > 0 && parts[1].All(char.IsAsciiDigit)) return parts[1];
            throw Unexpected(response);
        });
    }
    public void Watch(BeanstalkdTubeName tube) => Execute(async token => { await CountResponseAsync("watch " + tube.Value, "WATCHING", token).ConfigureAwait(false); watched.Add(tube.Value); return true; });
    public IReadOnlyList<BeanstalkdTubeName> ListTubesWatched() => Execute<IReadOnlyList<BeanstalkdTubeName>>(async token =>
    {
        var body = await QueryBodyAsync("list-tubes-watched", token).ConfigureAwait(false);
        return body.Split('\n').Select(line => line.Trim()).Where(line => line.StartsWith("- ", StringComparison.Ordinal)).Select(line => new BeanstalkdTubeName(line[2..])).ToArray();
    });
    public void Ignore(BeanstalkdTubeName tube) => Execute(async token => { await CountResponseAsync("ignore " + tube.Value, "WATCHING", token).ConfigureAwait(false); watched.Remove(tube.Value); return true; });
    public async ValueTask<BeanstalkdMessage?> ReserveWithTimeoutAsync(int seconds, CancellationToken cancellationToken = default)
    {
        if (seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
        return await ExecuteAsync<BeanstalkdMessage?>(async token =>
        {
            await WriteLineAsync("reserve-with-timeout " + seconds.ToString(CultureInfo.InvariantCulture), token).ConfigureAwait(false);
            var response = await ReadLineAsync(token).ConfigureAwait(false); if (response == "TIMED_OUT") return null;
            var parts = response.Split(' ');
            if (parts.Length != 3 || parts[0] != "RESERVED" || parts[1].Length == 0 || parts[1].Any(character => !char.IsAsciiDigit(character))) throw Unexpected(response);
            return new(parts[1], await ReadBodyAsync(parts[2], token).ConfigureAwait(false));
        }, seconds, cancellationToken).ConfigureAwait(false);
    }
    private static Dictionary<string, string> Statistics(string body)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in body.Split('\n')) { var separator = line.IndexOf(':'); if (separator > 0) values[line[..separator].Trim()] = line[(separator + 1)..].Trim(); }
        return values;
    }
    private static long Counter(Dictionary<string, string> values, string name) => values.TryGetValue(name, out var value) && long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count)
        ? count : throw new InvalidDataException("Missing or invalid Beanstalkd statistic: " + name);
    public BeanstalkdTubeStatistics StatsTube(BeanstalkdTubeName tube) => Execute(async token =>
    {
        var values = Statistics(await QueryBodyAsync("stats-tube " + tube.Value, token).ConfigureAwait(false));
        return new BeanstalkdTubeStatistics(Counter(values, "current-jobs-ready"), Counter(values, "current-jobs-delayed"), Counter(values, "current-jobs-reserved"), Counter(values, "current-jobs-buried"), Counter(values, "current-waiting"));
    });
    public BeanstalkdJobStatistics StatsJob(BeanstalkdMessage message)
    {
        var id = Id(message); return Execute(async token => new BeanstalkdJobStatistics(checked((int)Counter(Statistics(await QueryBodyAsync("stats-job " + id, token).ConfigureAwait(false)), "reserves"))));
    }
    public void Delete(BeanstalkdMessage message) { var id = Id(message); Execute(async token => { await ExpectAsync("delete " + id, "DELETED", token).ConfigureAwait(false); return true; }); }
    public void Release(BeanstalkdMessage message, uint priority, long delay)
    {
        var command = FormattableString.Invariant($"release {Id(message)} {priority} {Unsigned(delay, nameof(delay))}");
        Execute(async token => { await ExpectAsync(command, "RELEASED", token).ConfigureAwait(false); return true; });
    }
    public void Bury(BeanstalkdMessage message, uint priority = 1024)
    {
        var command = FormattableString.Invariant($"bury {Id(message)} {priority}");
        Execute(async token => { await ExpectAsync(command, "BURIED", token).ConfigureAwait(false); return true; });
    }
    private void Disconnect() { stream = null; socket?.Dispose(); socket = null; }
    private static Exception Unexpected(string response)
    {
        if (response is "NOT_FOUND" or "NOT_IGNORED" or "DEADLINE_SOON" or "BAD_FORMAT" or "UNKNOWN_COMMAND" or "OUT_OF_MEMORY" or "INTERNAL_ERROR" or "DRAINING" or "JOB_TOO_BIG" or "EXPECTED_CRLF"
            || response.StartsWith("BURIED ", StringComparison.Ordinal) && response.Length > 7 && response[7..].All(char.IsAsciiDigit))
            return new BeanstalkdException(response);
        return new InvalidDataException("Unexpected Beanstalkd response: " + response);
    }
    public void Dispose() { if (Interlocked.Exchange(ref disposed, 1) != 0) return; stopping.Cancel(); socket?.Dispose(); }
}
