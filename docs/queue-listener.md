# Queue listener port status

The listener is the next queue component in progress. There is no .NET listener API yet.

The `queue-listener` fixture runs all five original `QueueListenerTest` methods without changing their bodies. It uses the actual Laravel Listener, ListenerOptions and WorkerOptions classes and Symfony Process command construction, with pinned source hashes. Import adapters observe constructed processes and supply scalar equality assertions. Original assertions run before executable/path placeholders and argument-vector canonicalization.

The two process-running cases retain the original configured process-run, parent-memory and stop doubles, including typed integer defaults and strict call counts. They do not spawn child processes. The other three cases construct real Symfony Process instances and assert command lines, working directories and timeout settings. The fixture records their original argument vectors so the .NET port can use `ProcessStartInfo.ArgumentList` without adopting shell quoting.

Native behavior to preserve includes:

- Launching a worker with `queue:work`, an optional connection, `--once`, name, queue, backoff, memory, sleep, tries, optional force and optional environment, in native order.
- Applying the timeout to the child process rather than adding a timeout CLI option.
- Forwarding worker output, then checking the listener process's own memory and stopping at or above the limit.
- Repeated worker execution with optional rest between runs.

CLR replay, actual child execution, cancellation/timeout cleanup, documentation of the application worker entry point and package verification remain necessary before implementation can be considered complete.
