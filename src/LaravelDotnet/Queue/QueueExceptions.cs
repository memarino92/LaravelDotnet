using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace LaravelDotnet.Queue;

public class MaxAttemptsExceededException : Exception
{
    public QueueJob Job { get; private set; }
    public MaxAttemptsExceededException(QueueJob job) : this(job, job.ResolveName() + " has been attempted too many times.") { }
    protected MaxAttemptsExceededException(QueueJob job, string message) : base(message) => Job = job;
    public static MaxAttemptsExceededException ForJob(QueueJob job) { ArgumentNullException.ThrowIfNull(job); return new(job); }
    /// <summary>Creates an exception subtype with a public QueueJob constructor.</summary>
    public static TException ForJob<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TException>(QueueJob job)
        where TException : MaxAttemptsExceededException
    {
        ArgumentNullException.ThrowIfNull(job);
        try
        {
            var exception = (TException)(Activator.CreateInstance(typeof(TException), job) ?? throw new InvalidOperationException("The queue exception factory did not create an instance."));
            exception.Job = job; return exception;
        }
        catch (TargetInvocationException error) when (error.InnerException is not null) { ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
    }
}

public class TimeoutExceededException : MaxAttemptsExceededException
{
    public TimeoutExceededException(QueueJob job) : base(job, job.ResolveName() + " has timed out.") { }
    public new static TimeoutExceededException ForJob(QueueJob job) { ArgumentNullException.ThrowIfNull(job); return new(job); }
    /// <summary>Creates a timeout subtype with a public QueueJob constructor.</summary>
    public new static TException ForJob<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TException>(QueueJob job)
        where TException : TimeoutExceededException => MaxAttemptsExceededException.ForJob<TException>(job);
}
