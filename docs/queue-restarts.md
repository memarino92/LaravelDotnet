# Queue worker restart signals

`AddLaravelQueues` registers a scoped `QueueWorkerRestarter` using the scope's worker and shared cache repository.

```csharp
var restarter = scope.ServiceProvider.GetRequiredService<QueueWorkerRestarter>();
var exitCode = restarter.Restart(Console.Out);
```

When `Worker.Restartable` is false, the service reports `Queue restarting is currently disabled.`, returns one and leaves any existing signal intact. Otherwise it writes the current Unix timestamp in whole seconds to `illuminate:queue:restart` without expiration, reports `Broadcasting queue restart signal.` and returns zero. The .NET worker setting is scoped to the worker instance; PHP's command reads a static worker flag.

Daemons snapshot the timestamp at startup and compare it after the current job. A changed timestamp stops an enabled daemon before it claims another job. This publishes a cooperative signal; it does not kill processes or launch replacements. Applications own worker supervision. Broadcasts in the same second write the same value and do not create distinct generations, matching Laravel.

The default array cache shares signals inside one process. Cross-process deployments must provide shared cache infrastructure consistently to broadcasters and workers. The constructor overload accepting `Func<string, long, bool>` supports a custom permanent-write boundary. It must write to the same store/key observed by the workers. Like the pinned command, a false storage return is ignored; thrown storage errors propagate and suppress the success message. Cancellation is checked before broadcasting.

Both original Laravel restart integration methods execute unchanged through a Testbench adapter that invokes the real command, cache repository, array store and facade. Five native policies cover repeated timestamps, existing disabled signals and false/throwing writes. CLR tests replay those observations and verify real SQLite delivery stops before the next claim, disabled workers drain normally, signals do not expire and cancelled broadcasts do not write.
