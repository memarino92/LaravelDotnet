# Redis queue port status

The Redis transport is in progress on the feature branch. Core .NET transport APIs and real-server tests exist; the complete upstream integration replay and release gate are still pending.

The pinned `redis-queue` reference suite now executes all 14 original queue key/cluster-discovery methods and all three original Redis job methods unchanged, including the scan-prefix regression with the real PhpRedis extension. Strict service-boundary adapters verify configured arguments and call counts. Four native metadata observations cover attempts, missing attempts and IDs, and preservation of the exact reserved body. CLR tests replay all 17 original methods.

The separate `redis-queue-integration` fixture executes 34 original integration methods across 72 cases on real Redis 7.2.12 with PhpRedis 6.2.0 and Predis 3.9.0. It uses the original `InteractsWithRedis` trait, strict configured boundaries and original assertions. A Testbench lifecycle/assertion adapter supplies the application host. Generated IDs and inert serialized command states normalize only after assertions pass. Validated unordered membership blocks sort canonically; ordered equality assertions retain their order. Repeated fixture checks pass deterministically. The remaining native fork test requires real `pcntl`, which is unavailable in the Windows reference runtime.

The PHP reference runtime pins `illuminate/redis` to 13.45.0, Predis to 3.9.0 and the environment loader to 5.8.1, without changing previously locked packages. The .NET client is StackExchange.Redis 3.6.0 with RESPite 3.6.0. Its dependency requires System.IO.Hashing 10.0.16; that patch and its source/notice pins are updated together. Client MIT notices are included in the package.

```csharp
services.AddLaravelRedisQueue(_ => applicationOwnedMultiplexer,
    _ => new RegisteredQueueCommandCodec().RegisterJson<SendInvoice>("invoice"),
    configuration: new RedisQueueOptions { Prefix = "app:", RetryAfter = 60 });
```

The transport snapshots options and leaves the supplied multiplexer owned by the application. `GetQueue` returns Laravel's logical `queues:` name; `GetQueueRedisKey` additionally applies the physical prefix and cluster hash tags. Cluster detection is cached. Queue-route forwarding applies before physical key construction. Payload hooks see the logical `queues:` name without cluster tags. Handler submissions preserve explicitly null data.

`PushRaw`, delayed submissions, pop/reservation, migration, release and clear execute generated copies of the exact pinned Lua scripts. `tools/generate-redis-queue-lua.py --check` detects drift. Standalone bulk uses a transaction; cluster bulk uses chunks of up to 1,000 payloads with one notification per job. Delayed and after-commit commands retain their individual handling. Size, state browsing, enumeration and oldest-job inspection use the real Redis data structures.

`RedisJob.RawBody` retains the pre-reservation body. `ReservedBody` retains Redis's exact re-encoded body and is used for acknowledgement/release. Attempts are the original body count plus one. Standard durable codecs, encryption, events, transactions, worker delivery and retry restoration use the existing queue infrastructure.

`BlockFor` defaults to null. Blocking polling requires `BlockingConnectionFactory` to create an exclusively owned multiplexer with suitable timeouts. The transport closes that connection after BLPOP or cancellation and never blocks or disposes the shared multiplexer. A factory that returns the shared multiplexer is rejected without disposing it. Secondary-queue success suppresses the next primary blocking wait, matching native priority polling.

Prepare and test the reference runtime with:

```powershell
./tools/setup-redis-reference.ps1
./tools/test-redis-queue.ps1 -ReferenceCheck
```

Setup verifies pinned archive/DLL hashes, enables the extension only in the supplied reference PHP runtime, and builds the server with one compiler process. Windows uses the Debian WSL distribution; Linux builds natively. The test harness uses an ephemeral loopback port, disables persistence, limits Redis to 64 MiB and owns shutdown. Its fallback validates an owned PID file and server port if the Windows WSL wrapper dies. The local completion gate now owns this server around tests and package verification.

Work still required before the feature PR can merge:

- Complete .NET counterparts for the remaining original integration scenarios, including remaining payload/event/enum cases and cross-process blocking delivery.
- Verify against a physical multi-node cluster, beyond the existing cluster-key/script tests on a standalone server.
- Add fresh-process packaged Redis delivery and finish full Release/package verification.
- Update the manual Windows CI workflow with a suitable server runtime; automatic CI remains disabled.

The existing real-server tests cover reservation/release/retry, migration limits, all-state inspection, large bulk notifications, deferred transaction capture/rollback, fresh-scope encryption, worker delivery, priority polling, cancellation and connection ownership. The transport is not considered complete solely because these checks pass.
