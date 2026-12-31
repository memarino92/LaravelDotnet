using System.Globalization;
using LaravelDotnet.Support;

namespace LaravelDotnet.Queue;

public sealed class QueueInteractionAssertionException(string message) : Exception(message);

/// <summary>Laravel queue interactions for commands implementing IInteractsWithQueue.</summary>
public static class QueueInteractionExtensions
{
    public static int Attempts(this IInteractsWithQueue command) => command.Job?.Attempts ?? 1;
    public static void Delete(this IInteractsWithQueue command) => command.Job?.Delete();
    public static void Fail(this IInteractsWithQueue command, object? error = null)
    {
        var exception = error switch
        {
            null => null,
            string message => new ManuallyFailedException(message),
            Exception value => value,
            _ => throw new ArgumentException("The fail method requires a string or an instance of Throwable.", nameof(error)),
        };
        command.Job?.Fail(exception);
    }
    public static void Release(this IInteractsWithQueue command) => command.Release(0);
    public static void Release(this IInteractsWithQueue command, object? delay, TimeProvider? clock = null) => command.Job?.Release(delay is null ? null : Delay(delay, clock));
    public static void ReleaseUsingBackoff(this IInteractsWithQueue command)
    {
        if (command.Job is not { } job) return;
        if (job.Backoff is not { } backoff) { command.Release(); return; }
        var schedule = DataString.Read(backoff, false)!.Split(',');
        var index = command.Attempts() - 1;
        var value = schedule[index >= 0 && index < schedule.Length ? index : schedule.Length - 1];
        // PHP integer casts accept a numeric prefix and truncate toward zero.
        var number = PhpNumber.NumericPrefix().Match(value);
        var delay = number.Success ? DataNumber.Integer(number.Value, 0, false) ?? 0 : 0;
        command.Release(delay);
    }
    public static T SetJob<T>(this T command, QueueJob job) where T : IInteractsWithQueue { ArgumentNullException.ThrowIfNull(job); command.Job = job; return command; }
    public static T WithFakeQueueInteractions<T>(this T command) where T : IInteractsWithQueue { command.Job = new FakeJob(); return command; }
    public static T AssertDeleted<T>(this T command) where T : IInteractsWithQueue => Check(command, Fake(command).IsDeleted, "Job was expected to be deleted, but was not.");
    public static T AssertNotDeleted<T>(this T command) where T : IInteractsWithQueue => Check(command, !Fake(command).IsDeleted, "Job was unexpectedly deleted.");
    public static T AssertFailed<T>(this T command) where T : IInteractsWithQueue => Check(command, Fake(command).HasFailed, "Job was expected to be manually failed, but was not.");
    public static T AssertNotFailed<T>(this T command) where T : IInteractsWithQueue => Check(command, !Fake(command).HasFailed, "Job was unexpectedly failed manually.");
    public static T AssertNotReleased<T>(this T command) where T : IInteractsWithQueue => Check(command, !Fake(command).IsReleased, "Job was unexpectedly released.");
    public static T AssertReleased<T>(this T command, object? delay = null, TimeProvider? clock = null) where T : IInteractsWithQueue
    {
        var job = Fake(command); Check(command, job.IsReleased, "Job was expected to be released, but was not.");
        if (delay is not null)
        {
            delay = Delay(delay, clock);
            Check(command, StrictDelayEquals(delay, job.ReleaseDelay), $"Expected job to be released with delay of [{delay}] seconds, but was released with delay of [{job.ReleaseDelay}] seconds.");
        }
        return command;
    }
    public static T AssertFailedWith<T>(this T command, object error) where T : IInteractsWithQueue
    {
        command.AssertFailed(); var actual = Fake(command).FailedWith;
        if (error is Type type) return Check(command, actual is not null && type.IsInstanceOfType(actual), $"Expected job to be manually failed with [{type.Name}] but job failed with [{actual?.GetType().Name}].");
        if (error is string message) error = new ManuallyFailedException(message);
        if (error is Exception expected)
        {
            Check(command, actual is not null && expected.GetType().IsInstanceOfType(actual), $"Expected job to be manually failed with [{expected.GetType().Name}] but job failed with [{actual?.GetType().Name}].");
            Check(command, expected.HResult == actual!.HResult, $"Expected exception code [{expected.HResult}] but job failed with exception code [{actual.HResult}].");
            Check(command, expected.Message == actual.Message, $"Expected exception message [{expected.Message}] but job failed with exception message [{actual.Message}].");
        }
        return command;
    }
    private static FakeJob Fake(IInteractsWithQueue command) => command.Job as FakeJob ?? throw new InvalidOperationException("Queue interactions have not been faked.");
    private static T Check<T>(T command, bool condition, string message) { if (!condition) throw new QueueInteractionAssertionException(message); return command; }
    private static object Delay(object delay, TimeProvider? clock)
    {
        if (delay is DateTime date) delay = new DateTimeOffset(date);
        return delay is DateTimeOffset instant ? Math.Max(0, instant.ToUnixTimeSeconds() - (clock ?? TimeProvider.System).GetUtcNow().ToUnixTimeSeconds()) : delay;
    }
    private static bool StrictDelayEquals(object expected, object? actual) =>
        expected is byte or sbyte or short or ushort or int or uint or long && actual is byte or sbyte or short or ushort or int or uint or long
            ? Convert.ToInt64(expected, CultureInfo.InvariantCulture) == Convert.ToInt64(actual, CultureInfo.InvariantCulture) : Equals(expected, actual);
}
