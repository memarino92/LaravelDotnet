# Queue exceptions

`MaxAttemptsExceededException.ForJob(job)` and `TimeoutExceededException.ForJob(job)` create errors using the job's resolved name and retain its exact reference. Existing job constructors remain available. Workers use these factories for attempt exhaustion and timeout handling.

`TimeoutExceededException` inherits `MaxAttemptsExceededException`, matching Laravel. Catch timeout errors before the broader max-attempts family when handling both. Code that previously caught max-attempts errors and then timeout errors must reverse those catch blocks when recompiling.

Both classes are extensible. C# has no inherited late-static constructor dispatch, so use the typed factory to preserve an application subtype:

```csharp
var error = TimeoutExceededException.ForJob<ApplicationTimeout>(job);
public sealed class ApplicationTimeout(QueueJob job) : TimeoutExceededException(job);
```

Typed factories require a public constructor taking `QueueJob`; public constructors carry trimming metadata annotations. The factory restores the supplied job reference after construction and propagates original constructor exceptions without reflection wrappers. Missing constructors fail with `MissingMethodException`; null factory jobs are rejected.

The `queue-exceptions` fixture runs both original `QueueExceptionTest` methods unchanged. Actual Laravel factories produce the errors; strict original assertions verify the resolved job name in the message and exact job identity before normalization.

Five additional native observations cover max-attempts and timeout factories plus subclasses. They record the resulting subtype, message, job identity and membership in both exception families, including a custom constructor that replaces its job before the factory restores it.

CLR tests replay both originals and all five policies, plus constructor compatibility, base-family catching, input validation and constructor failures. Worker tests verify non-killing timeout behavior retains the family and original job. Package verification checks factories, custom subtypes and real worker timeout policy; existing bounded child-process checks continue to verify hard termination. The Linux queue profile includes exception tests and package checks alongside listener/Beanstalkd coverage.
