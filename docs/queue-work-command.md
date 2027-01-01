# Queue work command port status

The command layer is in progress. The existing worker executes iterations and daemons, but the framework does not yet provide the complete `queue:work` console command. Applications still own their command entry point.

The `queue-work-command` reference fixture pins `WorkCommandTest.php`, production `WorkCommand`, `Worker`, `WorkerOptions` and the console command base. Ten observations execute the real command constructor, Symfony option binding, queue selection, worker option construction and one-job/daemon dispatch. A controlled worker boundary checks the configured name and cache identity and records the selected mode. It does not execute jobs or emulate command output. Two independent exports match deterministically.

The observations cover signature defaults, configured and explicit queues, false-like queue options, `--once`, deprecated `--daemon` and `--delay`, backoff lists, and all worker options. Native scalar strings remain visible in the fixture; the CLR command must convert them to its typed options without changing their meaning.

All nineteen original integration methods are explicitly listed in `remainingMethods`. They have not yet executed in this fixture. Their required coverage includes one-job execution, daemon limits and exit codes, output timezones, sticky connection flushing, restart/pause controls, listener lifetime, released/failed status, stop reasons and JSON output. A passing option capture does not establish those behaviors or complete this feature.

Next steps are to implement the command API and replay the original cases against actual native and CLR SQLite workers, then verify command output and packaged invocation. Full local verification and rebase merge remain required before the feature is complete.
