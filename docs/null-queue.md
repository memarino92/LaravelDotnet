# Null queue transport

Select the built-in `null` driver to discard queued submissions:

```csharp
services.AddLaravelQueues(options => options.DefaultConnection = "null");
```

The implicit `"null"` connection needs no additional configuration. To name it differently, call `options.ConfigureConnection("disabled", "null")`, then select `"disabled"`. Custom connectors registered under `"null"` are preserved. Connections remain cached within their normal DI scope.

`NullQueue` accepts push, delayed, bulk and raw submissions without serializing, cloning, inspecting options or executing their commands. Payload hooks and job execution events do not run. Invalid raw JSON and commands containing runtime resources can be discarded without a codec. The queue leaves application-owned resources open. Normal bus dispatch selection still applies before transport submission.

All size counters return zero; pending/delayed/reserved inspection returns empty lists. `Pop` and oldest-pending timestamps return null. Worker polling therefore finds no work. A null result is a successful submission for failover queues, so a null driver stops retries on later connections. `GetJobExpiration` remains available for explicit retry-window inspection and uses the optional queue clock, as in Laravel.

`NullFailedJobProvider` separately disables persistence of failures from executing queue drivers; configure it through failed-job storage when that is the behavior needed.

The `null-queue` fixture observes production native NullConnector/NullQueue behavior, with commands whose serialization, cloning and execution throw if invoked. Payload hooks also throw if reached. This is production-observation coverage rather than original null-queue unit methods. CLR replay exercises the same results with an application-owned stream, and additional tests cover bus dispatch, worker polling, connection caching, custom connectors and failover stopping. The seven original retry-window methods now replay through the CLR null driver too. Package verification exercises these public surfaces through the NuGet artifact.
