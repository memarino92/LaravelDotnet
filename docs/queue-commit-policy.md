# Queue commit-policy port status

The shared commit-policy cleanup is in progress. Existing transports already implement after-commit behavior; the next change will consolidate their repeated precedence logic and verify it against the remaining pinned contract tests.

The `queue-commit-policy` fixture executes all five original `BeforeCommitContractTest` methods without changing their bodies. Native traits and strict assertions run directly, with an assertion-host import adapter for false assertions.

Forty-four additional observations invoke the genuine production `Queue::shouldDispatchAfterCommit` through `SyncQueue`. They cover connection defaults, jobs with and without the marker contract, unset/null/boolean/numeric/string/array overrides, handler strings and closures. The fixture retains both the native untyped return and the boolean decision used by its caller.

For a job implementing `ShouldQueueAfterCommit`, only an explicit boolean false overrides the contract. Other false-like values still defer. Without the contract, a non-null job override takes precedence over the connection default and uses ordinary truthiness. Unset/null overrides fall back to the configured connection default.

CLR replay and transport integration remain to be added before consolidating the sync, database, SQS, Redis and Beanstalkd decision paths. Transport-specific transaction availability and rollback lease cleanup must remain intact.
