# Queue monitoring

`AddLaravelQueues` registers a scoped `QueueMonitor` using the queue manager and event dispatcher.

```csharp
var monitor = scope.ServiceProvider.GetRequiredService<QueueMonitor>();
var snapshot = monitor.Inspect("emails,database:high", maximum: 1000);
monitor.Run("emails,database:high", maximum: 1000, json: true, output: Console.Out);
```

`Inspect` returns structured entries without displaying output or dispatching events. `Run` reads a complete snapshot, writes JSON or plain text, then dispatches `QueueBusy` for each entry whose size is **greater than or equal to** the threshold. It returns zero on success. A listener failure propagates after output and stops subsequent alerts. Metric failures prevent output and alerts; writer failures prevent alerts.

Names split on commas and the first colon. Unqualified names use the manager's current default connection; subsequent colons belong to the queue name. Whitespace, duplicates, empty segments and `"0"` remain intact, matching the monitor command rather than the clear command. Each metric independently resolves the connection, in size/pending/delayed/reserved/oldest order. Transport inspection is sequential and does not promise a transactional snapshot.

JSON fields are `connection`, `queue`, `size`, `pending`, `delayed`, `reserved`, `oldest_pending` and `status`. Status is `OK` or `ALERT`; unavailable counts remain null. Text reports the same counts with `N/A` fallbacks and an English relative age for the oldest pending Unix timestamp. A null or zero oldest timestamp displays `N/A`. Text omits Laravel's dotted column padding and terminal colors. Calendar age calculations preserve month overflow, including January 31 to February 28 displaying four weeks.

Existing `IQueueInspection` transports work directly. Custom transports can implement `IQueueMonitoringMetrics` to report nullable optional counts without implementing job browsing. When both capabilities exist, the monitoring-specific contract takes priority. A transport with neither fails explicitly. The delegate constructor supports custom connection/default resolution; scoped registration uses the standard manager.

Cancellation is checked before inspection, before each metric, while displaying entries and before alerts. It does not undo already written output or dispatched events. The service does not poll or schedule itself; applications choose when to invoke it.

The pinned tree has no dedicated monitor command test. The `queue-monitoring` fixture therefore records 21 production observations rather than claiming original unit-test coverage. They cover thresholds, parsing, null metrics, relative ages, duplicate alerts and partial failures. CLR replay verifies ordered calls, structured/JSON results, semantic text and events. SQLite, cancellation, writer-failure and unsupported-transport tests verify integration. Package verification reads actual database metrics and receives the packaged `QueueBusy` event.
