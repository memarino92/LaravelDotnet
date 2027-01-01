namespace LaravelDotnet.Queue;

/// <summary>A protocol tube name: at most 200 ASCII bytes, with no leading hyphen.</summary>
public sealed record BeanstalkdTubeName
{
    public string Value { get; }
    public BeanstalkdTubeName(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length is 0 or > 200 || value[0] == '-' || value.Any(character =>
            !char.IsAsciiLetterOrDigit(character) && !"-+/;.$_()".Contains(character)))
            throw new ArgumentException("Invalid Beanstalkd tube name.", nameof(value));
        Value = value;
    }
    public override string ToString() => Value;
}

/// <summary>Server identity stays a string so uint64 job IDs round-trip without signed conversion.</summary>
public sealed record BeanstalkdMessage(string Id, string Body);
public sealed record BeanstalkdTubeStatistics(long Ready, long Delayed, long Reserved, long Buried = 0, long Waiting = 0);
public sealed record BeanstalkdJobStatistics(int Reserves);

/// <summary>An application-owned, stateful Beanstalkd session. Queue operations serialize tube selection and reservation on this instance.</summary>
public interface IBeanstalkdClient
{
    void UseTube(BeanstalkdTubeName tube);
    string Put(string payload, uint priority, long delay, long timeToRun);
    void Watch(BeanstalkdTubeName tube);
    IReadOnlyList<BeanstalkdTubeName> ListTubesWatched();
    void Ignore(BeanstalkdTubeName tube);
    ValueTask<BeanstalkdMessage?> ReserveWithTimeoutAsync(int seconds, CancellationToken cancellationToken = default);
    BeanstalkdTubeStatistics StatsTube(BeanstalkdTubeName tube);
    BeanstalkdJobStatistics StatsJob(BeanstalkdMessage message);
    void Delete(BeanstalkdMessage message);
    void Release(BeanstalkdMessage message, uint priority, long delay);
    void Bury(BeanstalkdMessage message, uint priority = 1024);
}
