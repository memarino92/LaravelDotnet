# Beanstalkd queue port status

The Beanstalkd transport is in progress. There is no .NET Beanstalkd queue API yet.

The `beanstalkd-queue` fixture executes all six original `QueueBeanstalkdQueueTest` methods and all five original `QueueBeanstalkdJobTest` methods unchanged. Production Laravel queue/job classes and Pheanstalk 8.0.2 value classes run directly. Strict configured client boundaries check method arguments, types and counts. The job-ID double preserves the original mock's empty-string default when no return is configured. Clock and UUID values are fixed before the originals; inert serialized command state normalizes only after their assertions pass.

Laravel's pinned queue package accepts Pheanstalk 7 or 8. The reference runtime pins 8.0.2 without updating existing locked packages. Source hashes cover the production queue/job/base lifecycle and the client's actual job/tube value classes.

The original cases cover handler payloads, immediate/delayed submission, delay attributes in bulk, ordinary/blocking reservation, deletion, handler execution/failure callbacks, release and burying.

Six additional native production observations capture ready/delayed/reserved counts while excluding buried jobs, unsupported aggregate/browsing capabilities, watch-list replacement with an empty reservation, and attempt counts of zero, one and four. These use the real Pheanstalk statistics classes with pinned source hashes and preserve a uint64-sized job ID as a string. They establish expected behavior for the upcoming CLR replay; no .NET transport is claimed yet.

Further implementation and real-server integration remain necessary for the full transport:

- Tube validation, selection, watch-list replacement and timeout/empty reservation behavior.
- Ready/delayed/reserved counts and reservation statistics used for attempt counts.
- Standard .NET durable codecs, encryption, after-commit callbacks, event order, worker delivery and connection ownership.
- Real server/client protocol behavior, bounded waits/cancellation, package delivery and license/dependency verification.

The native driver returns zero for aggregate counts, empty collections for job browsing and null for oldest-job creation time. It does not implement Laravel's clearable-queue capability. Preserve these explicit native boundaries rather than presenting unsupported operations as implemented.

`bury()` marks the job released before asking the backend to bury it. `release()` uses the default priority and the supplied delay. Deletion and failure callbacks retain the base queue-job lifecycle and the exact client job identity. These semantics are visible in the captured original assertions and boundary calls.
