# Redis queue port status

The Redis transport is in progress. There is no .NET Redis queue API yet.

The pinned `redis-queue` reference suite executes 13 original queue key/cluster-discovery methods and all three original Redis job methods unchanged. Strict service-boundary adapters verify configured arguments and call counts. Four native metadata observations cover attempts, missing attempts and IDs, and preservation of the exact reserved body.

One original cluster scan test requires the real PHP Redis extension and remains explicitly inventoried when that extension is unavailable. The fixture also inventories all 35 methods in the separate real-Redis integration class. These methods have not run through this harness yet; an in-memory Redis substitute does not establish their behavior.

The PHP reference runtime now pins `illuminate/redis` to 13.45.0. Its addition did not update existing locked package versions. Source hashes cover queue/job/Lua behavior and the native Redis connection classes. The next implementation must cover:

- Cluster-safe queue keys, cached cluster detection, queue enumeration and prefix handling, including the extension-gated scan regression.
- Atomic push/bulk/delayed submission, reservation, expired/delayed migration, exact-body acknowledgement/release, clearing and notification lists using the pinned Lua contracts.
- Standard .NET durable command codecs, encryption, events, transactions, worker delivery and resource ownership.
- Size/state/browsing/oldest-job inspection, priority polling and bounded blocking behavior.
- An established .NET Redis client, real-server integration, package/dependency notices and fresh-process delivery verification.

Docker is installed on the development machine, but its daemon was not running at the initial inspection. The integration harness must have bounded startup, execution and cleanup and must not leave server, client, compiler or test processes behind.
