# Redis queue transport

Generated payloads retain `delay`: null for immediate submissions, or the resolved seconds for delayed submissions, including delayed bulk commands. Workers use this value as retry backoff when `backoff` is absent or null; an explicit zero backoff takes precedence. Raw submissions preserve the supplied payload unchanged.

`AddLaravelRedisQueue` registers a scoped Redis transport over an application-owned StackExchange.Redis multiplexer and explicitly registered durable command schemas.

The pinned `redis-queue` reference suite now executes all 14 original queue key/cluster-discovery methods and all three original Redis job methods unchanged, including the scan-prefix regression with the real PhpRedis extension. Strict service-boundary adapters verify configured arguments and call counts. Four native metadata observations cover attempts, missing attempts and IDs, and preservation of the exact reserved body. CLR tests replay all 17 original methods.

The separate `redis-queue-integration` fixture executes 34 original integration methods across 72 cases on real Redis 7.2.12 with PhpRedis 6.2.0 and Predis 3.9.0. It uses the original `InteractsWithRedis` trait, strict configured boundaries and original assertions. A Testbench lifecycle/assertion adapter supplies the application host. Generated IDs and inert serialized command states normalize only after assertions pass. Validated unordered membership blocks sort canonically; ordered equality assertions retain their order. Repeated fixture checks pass deterministically. The remaining native fork test requires real `pcntl`, which is unavailable in the Windows reference runtime.

CLR replay covers all 72 captured cases using registered CLR command schemas. Native class names map explicitly to those schemas; numeric score strings normalize only for inequality comparisons, retaining strict comparisons elsewhere. The fork test's producer/consumer scenario is exercised by separate .NET package processes with bounded execution and cleanup.

The PHP reference runtime pins `illuminate/redis` to 13.45.0, Predis to 3.9.0 and the environment loader to 5.8.1, without changing previously locked packages. The .NET client is StackExchange.Redis 3.6.0 with RESPite 3.6.0. Its dependency requires System.IO.Hashing 10.0.16; that patch and its source/notice pins are updated together. Client MIT notices are included in the package.

```csharp
services.AddLaravelRedisQueue(_ => applicationOwnedMultiplexer,
    _ => new RegisteredQueueCommandCodec().RegisterJson<SendInvoice>("invoice"),
    configuration: new RedisQueueOptions { Prefix = "app:", RetryAfter = 60 });
```

The transport snapshots options and leaves the supplied multiplexer owned by the application. `GetQueue` returns Laravel's logical `queues:` name; `GetQueueRedisKey` additionally applies the physical prefix and cluster hash tags. Cluster detection is cached. Queue-route forwarding applies before physical key construction. Payload hooks see the logical `queues:` name without cluster tags. Handler submissions preserve explicitly null data.

Direct queue selectors accept annotated enums, scalars and nullable objects consistently with other queue APIs. False-like selectors use the configured default. Jobs and inspection entries retain the requested queue identity when routing forwards storage to another name.

`PushRaw`, delayed submissions, pop/reservation, migration, release and clear execute generated copies of the exact pinned Lua scripts. `tools/generate-redis-queue-lua.py --check` detects drift. Standalone bulk uses a transaction; cluster bulk uses chunks of up to 1,000 payloads with one notification per job. Delayed and after-commit commands retain their individual handling. Size, state browsing, enumeration and oldest-job inspection use the real Redis data structures.

`RedisJob.RawBody` retains the pre-reservation body. `ReservedBody` retains Redis's exact re-encoded body and is used for acknowledgement/release. Attempts are the original body count plus one. Standard durable codecs, encryption, events, transactions, worker delivery and retry restoration use the existing queue infrastructure.

`BlockFor` defaults to null. Blocking polling requires `BlockingConnectionFactory` to create an exclusively owned multiplexer with suitable timeouts. The transport closes that connection after BLPOP or cancellation and never blocks or disposes the shared multiplexer. A factory that returns the shared multiplexer is rejected without disposing it. Secondary-queue success suppresses the next primary blocking wait, matching native priority polling.

Prepare and test the reference runtime with:

```powershell
./tools/setup-redis-reference.ps1 -NativeWindows
./tools/test-redis-queue.ps1 -ReferenceCheck
```

On Windows, `-NativeWindows` installs a hash-pinned [Redis for Windows development build](https://github.com/redis-windows/redis-windows/releases/tag/7.2.12), enabling hosted verification without WSL or Docker. It is a test runtime and is not included in the framework NuGet package. The harness automatically discovers the cached build; `LARAVELDOTNET_REDIS_SERVER` and `LARAVELDOTNET_REDIS_CLI` can select explicit executable paths. The manual Windows workflow uses this setup and retains its SHA-pinned actions and `workflow_dispatch` trigger.

Omit `-NativeWindows` to build the pinned official source with one compiler process in Debian WSL or natively on Linux. `-ServerOnly` omits Windows PHP extension setup. Setup verifies archive/DLL hashes and enables PhpRedis only in the supplied PHP 8.4.29 reference runtime. The harness uses ephemeral loopback ports, disables persistence, limits each Redis node to 64 MiB and owns standalone/three-primary cluster shutdown. Its WSL fallback validates an owned PID file and server port even if the Windows wrapper dies.

`./tools/test-port.ps1 -VerifyPackage` runs the full suite and isolated package consumer with these owned servers. `tools/complete-port-pr.ps1` invokes the same runner before rebase merging. The runner bounds managed memory, disables reusable build/compiler processes, verifies completed test reports and cleans up servers/build processes in `finally`. Automatic CI remains disabled.

Real-server tests cover reservation/release/retry, migration limits, all-state inspection, large bulk notifications, deferred transaction capture/rollback, fresh-scope encryption, worker delivery, priority polling, cancellation and connection ownership. A physical three-primary cluster verifies operations across all primaries and same-slot Lua keys for normal, empty and malformed brace patterns, plus blocking wake-up/cancellation. Package verification checks fresh-process encrypted restoration/acknowledgement and a separate producer waking an actual BLPOP wait.
