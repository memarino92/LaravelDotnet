namespace LaravelDotnet.Queue;

[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class TriesAttribute(int tries) : Attribute { public int Tries { get; } = tries; }
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class TimeoutAttribute(int seconds) : Attribute { public int Seconds { get; } = seconds; }
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class MaxExceptionsAttribute(int count) : Attribute { public int Count { get; } = count; }
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class BackoffAttribute(params int[] seconds) : Attribute { public IReadOnlyList<int> Seconds { get; } = seconds.ToArray(); }
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class FailOnTimeoutAttribute : Attribute { }
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class CountCrashesAsExceptionsAttribute : Attribute { }
