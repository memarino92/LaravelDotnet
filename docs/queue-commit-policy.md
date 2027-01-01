# Queue commit policy

Sync, database, SQS, Redis and Beanstalkd queues share one internal commit-policy decision. Each transport retains its own transaction availability, database transaction handling, rollback lease cleanup and publication callbacks.

The `queue-commit-policy` fixture executes all five original `BeforeCommitContractTest` methods without changing their bodies. Native traits and strict assertions run directly, with an assertion-host import adapter for false assertions.

Forty-four additional observations invoke the genuine production `Queue::shouldDispatchAfterCommit` through `SyncQueue`. They cover connection defaults, jobs with and without the marker contract, unset/null/boolean/numeric/string/array overrides, handler strings and closures. The fixture retains both the native untyped return and the boolean decision used by its caller.

For a job implementing `ShouldQueueAfterCommit`, only an explicit boolean false overrides the contract. Other false-like values still defer. Without the contract, a non-null job override takes precedence over the connection default and uses ordinary truthiness. Unset/null overrides fall back to the configured connection default.

CLR tests replay all five original cases and all 44 production decisions against public properties and fields. Two hundred transport cases submit the object vectors through all five queues, verify publication before/after the deferred callback, and preserve behavior when no transaction manager is available. Handler and closure policy vectors use the connection default.

Package verification uses a real ambient transaction and SQLite queue: an explicit false marker override publishes immediately, the marker default waits for commit, and both commands are restored and acknowledged by the worker in the expected order.

Tests requiring a real Beanstalkd server declare `RequiresBeanstalkd=true`. The Windows verification profile excludes that capability, while the complementary Linux queue profile includes it. The default full local PR gate runs all cases with owned servers. `-ReferenceCheck` includes the native commit-policy fixture.
