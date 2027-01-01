# Beanstalkd queue transport

The Beanstalkd queue integrates application-owned TCP sessions with the existing durable command codec, worker and transaction infrastructure.

`AddLaravelBeanstalkdQueue` registers a scoped queue using an application-owned `IBeanstalkdClient` and registered durable command schemas. `BeanstalkdClient` supplies the TCP implementation without an additional NuGet dependency:

```csharp
using var client = new BeanstalkdClient("127.0.0.1", 11300);
services.AddLaravelBeanstalkdQueue(_ => client,
    _ => new RegisteredQueueCommandCodec().RegisterJson<SendInvoice>("invoice"),
    configuration: new BeanstalkdQueueOptions { DefaultQueue = "invoices", TimeToRun = 60, BlockFor = 5 });
```

The queue snapshots its configuration and leaves client disposal to its owner. Queue wrappers sharing a client serialize tube selection, publishing, reservation and acknowledgements. Use separate client sessions for publishing while a consumer blocks. `PopAsync` supports cancellation; an interrupted protocol frame closes the socket, and the next command reconnects and restores acknowledged tube/watch state. Mutating commands are never automatically retried. Complete server errors remain distinct from malformed frames.

Handler and durable-command payloads support hooks, dispatch context, encryption, after-commit callbacks and rollback lease cleanup through the existing queue infrastructure. Job IDs remain strings, including uint64-sized IDs. Payload delays provide the native retry-backoff fallback.

The `beanstalkd-queue` fixture executes all six original `QueueBeanstalkdQueueTest` methods and all five original `QueueBeanstalkdJobTest` methods unchanged. Production Laravel queue/job classes and Pheanstalk 8.0.2 value classes run directly. Strict configured client boundaries check method arguments, types and counts. The job-ID double preserves the original mock's empty-string default when no return is configured. Clock and UUID values are fixed before the originals; inert serialized command state normalizes only after their assertions pass.

Laravel's pinned queue package accepts Pheanstalk 7 or 8. The reference runtime pins 8.0.2 without updating existing locked packages. Source hashes cover the production queue/job/base lifecycle and the client's actual job/tube value classes.

The original cases cover handler payloads, immediate/delayed submission, delay attributes in bulk, ordinary/blocking reservation, deletion, handler execution/failure callbacks, release and burying.

Six additional native production observations capture ready/delayed/reserved counts while excluding buried jobs, unsupported aggregate/browsing capabilities, watch-list replacement with an empty reservation, and attempt counts of zero, one and four. These use the real Pheanstalk statistics classes with pinned source hashes and preserve a uint64-sized job ID as a string. CLR tests replay all 11 original methods and all six observations. PHP serialized command state maps to an explicitly registered CLR schema; handler payloads and backend arguments retain exact structural comparisons.

The current focused suite passes 30 tests: native replay, TCP framing/error/cancellation checks, and real-server integration. Real Beanstalkd 1.13 cases verify durable restoration/acknowledgement, delayed delivery, release/re-reservation, server attempt counts, burying, deletion, transaction snapshots/rollback, event order, forwarding, null data and bulk delays. Scripted TCP peers additionally verify UTF-8 byte counts, fragmented responses, embedded CRLF/NUL body data, uint64 IDs, malformed-frame closure and reconnect state; these are protocol tests, not substitutes for real-server integration.

`tools/setup-beanstalkd-reference.ps1` builds the official 1.13 source archive with one compiler process on Linux or WSL Debian. The archive SHA-256, version and upstream commit are pinned in `tools/beanstalkd-reference-runtime.json`; the hash also matches the Homebrew formula. The development server is not redistributed in the NuGet package.

`tools/test-port.ps1` now owns a separate ephemeral-port Beanstalkd server alongside Redis. `-ReferenceCheck` also checks the Beanstalkd native fixture. `tools/beanstalkd-test-runtime.ps1` bounds startup and validates the exact executable/port before cleaning a WSL server by PID, even after its Windows wrapper dies. A WSL distribution already running before this harness starts is preserved; one started by the harness is stopped during cleanup. Forced-wrapper termination and owned VM shutdown have been checked. `LARAVELDOTNET_BEANSTALKD_SERVER` can select an explicitly installed native binary.

Package verification proves encrypted durable restoration in a fresh consumer process, deletion after worker execution, and a separate producer waking a consumer whose blocked state is confirmed through real server statistics. Child processes have bounded waits, drained diagnostic output and forced cleanup on timeout. The inspection/release probe consumes one attempt, so that verification consumer explicitly allows two attempts.

The default `Full` verification profile runs the entire suite and all package checks with owned Redis and Beanstalkd servers. The manually triggered workflow partitions platform coverage: `-Profile Windows` runs the Windows suite and package checks except real Beanstalkd delivery; the complementary Ubuntu `-Profile LinuxQueues` job runs Beanstalkd and listener tests and package delivery against the pinned native server. The standalone `Beanstalkd` profile remains available. Focused Windows tests and package checks passed locally; the complete Linux queue profile also passed in an isolated Linux checkout with SDK 10.0.102. The PR completion script always uses the default full gate.

The native driver returns zero for aggregate counts, empty collections for job browsing and null for oldest-job creation time. It does not implement Laravel's clearable-queue capability. Preserve these explicit native boundaries rather than presenting unsupported operations as implemented.

`bury()` marks the job released before asking the backend to bury it. `release()` uses the default priority and the supplied delay. Deletion and failure callbacks retain the base queue-job lifecycle and the exact client job identity. These semantics are visible in the captured original assertions and boundary calls.
