using System.Text.Json;
using LaravelDotnet.Queue;
using Xunit;

namespace LaravelDotnet.Tests.Queue;

public sealed class QueueExceptionTests
{
    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "queue-exceptions.json")));
    public static IEnumerable<object[]> Originals()
    {
        using var fixture = Fixture(); foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [row.GetProperty("source").GetString()!, row.GetProperty("assertions")[0][1].GetString()!];
    }
    [Theory, MemberData(nameof(Originals))]
    public void OriginalFactoriesPreserveMessageAndExactJobIdentity(string source, string expected)
    {
        var job = new Job(); var error = source switch
        {
            "test_it_can_create_timeout_exception_for_job" => TimeoutExceededException.ForJob(job),
            "test_it_can_create_max_attempts_exception_for_job" => MaxAttemptsExceededException.ForJob(job),
            _ => throw new InvalidOperationException(source)
        };
        Assert.Equal(expected, error.Message); Assert.Same(job, error.Job);
    }
    public static IEnumerable<object[]> Policies()
    {
        using var fixture = Fixture(); foreach (var row in fixture.RootElement.GetProperty("policies").EnumerateArray())
            yield return [row.GetProperty("kind").GetString()!, row.GetProperty("class").GetString()!, row.GetProperty("message").GetString()!, row.GetProperty("sameJob").GetBoolean(), row.GetProperty("maxFamily").GetBoolean(), row.GetProperty("timeoutFamily").GetBoolean()];
    }
    [Theory, MemberData(nameof(Policies))]
    public void NativeSubtypeAndFamilyPoliciesReplay(string kind, string type, string message, bool sameJob, bool maxFamily, bool timeoutFamily)
    {
        var job = new Job(); var error = kind switch
        {
            "max" => MaxAttemptsExceededException.ForJob(job), "timeout" => TimeoutExceededException.ForJob(job),
            "customMax" => MaxAttemptsExceededException.ForJob<NativeCustomMax>(job), "customTimeout" => TimeoutExceededException.ForJob<NativeCustomTimeout>(job),
            "overwriteJob" => MaxAttemptsExceededException.ForJob<NativeOverwriteJob>(job),
            _ => throw new InvalidOperationException(kind)
        };
        Assert.Equal(type, error.GetType().Name); Assert.Equal(message, error.Message); Assert.Equal(sameJob, ReferenceEquals(job, error.Job));
        Assert.Equal(maxFamily, error is MaxAttemptsExceededException); Assert.Equal(timeoutFamily, error is TimeoutExceededException);
    }
    [Fact]
    public void ExistingConstructorsKeepMessagesAndTimeoutIsCatchableAsMaxAttempts()
    {
        var job = new Job(); Assert.Equal(MaxAttemptsExceededException.ForJob(job).Message, new MaxAttemptsExceededException(job).Message);
        Assert.Equal(TimeoutExceededException.ForJob(job).Message, new TimeoutExceededException(job).Message);
        MaxAttemptsExceededException? caught = null;
        try { throw TimeoutExceededException.ForJob(job); } catch (MaxAttemptsExceededException error) { caught = error; }
        Assert.IsType<TimeoutExceededException>(caught); Assert.Same(job, caught.Job);
    }
    [Fact]
    public void TypedFactoriesPreserveConstructorFailureAndValidateInputs()
    {
        Assert.Same(ThrowingException.Failure, Assert.Throws<InvalidOperationException>(() => MaxAttemptsExceededException.ForJob<ThrowingException>(new Job())));
        Assert.Throws<ArgumentNullException>(() => MaxAttemptsExceededException.ForJob(null!));
        Assert.Throws<ArgumentNullException>(() => TimeoutExceededException.ForJob(null!));
        Assert.Throws<ArgumentNullException>(() => MaxAttemptsExceededException.ForJob<NativeCustomMax>(null!));
        Assert.Throws<MissingMethodException>(() => MaxAttemptsExceededException.ForJob<MissingJobConstructor>(new Job()));
    }
    public sealed class ThrowingException : MaxAttemptsExceededException
    {
        public static readonly InvalidOperationException Failure = new("custom constructor");
        public ThrowingException(QueueJob job) : base(job) => throw Failure;
    }
    public sealed class MissingJobConstructor() : MaxAttemptsExceededException(new Job());
    public sealed class Job : QueueJob { public override string ResolveName() => "App\\Jobs\\UnderlyingJob"; }
    public sealed class NativeCustomMax(QueueJob job) : MaxAttemptsExceededException(job);
    public sealed class NativeCustomTimeout(QueueJob job) : TimeoutExceededException(job);
    public sealed class NativeOverwriteJob : MaxAttemptsExceededException
    {
        public NativeOverwriteJob(QueueJob job) : base(new Job()) { _ = job; }
    }
}
