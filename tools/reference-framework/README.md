# Full native Laravel integration tests

This isolated PHP test runtime runs original Laravel integration classes through real Testbench and PHPUnit. It complements the component-based fixture exporters in `reference-validation`.

The direct pins are Laravel 13.45.0, Testbench Core 11.6.0, PHPUnit 12.5.8, Double 1.2.1 and Mockery 1.6.12. Their transitive graph is committed in `composer.lock`. Use PHP 8.4.29 and Composer 2.11.4, the reference runtime versions used locally and by the manual Windows workflow.

```powershell
composer install --working-dir=tools/reference-framework --no-interaction --prefer-dist --no-scripts --no-plugins
./tools/test-native-framework.ps1 -Suite queue-work-command -Php php
./tools/test-native-framework.ps1 -Suite console-parser -Php php
./tools/test-native-framework.ps1 -Suite console-input -Php php
./tools/test-native-framework.ps1 -Suite console-command -Php php
./tools/test-native-framework.ps1 -Suite console-application -Php php
```

The runner verifies direct dependency versions, the framework commit and production source hashes, downloads original test files for each suite at the pinned commit, and checks their SHA-256 hashes. It runs every original method without source edits, then validates the complete method inventory, positive assertions (apart from exact manifest cases that upstream explicitly declares assertion-free), and zero failures, errors or skips in the JUnit report. Warnings and deprecations fail verification. A bounded, owned PHP subprocess uses a 512 MiB memory limit and is killed and awaited on failure or timeout; its temporary files are cleaned up.

The queue work suite passes all 19 original methods with 48 assertions against real SQLite. It covers command output, strict cache expectations, sticky-state flushing and failed-job listener lifetime using Laravel's full bootstrap. The console parser suite passes all seven original methods with 79 assertions. The console input suite passes all 28 original methods with 419 assertions. The console command suite passes all sixteen original methods with 41 assertions, including real pre-fed interactive choices and strict DI doubles. The console application suite passes all fourteen original methods with 49 assertions, including its real isolated-process discovery test. Suites declare their own verified bootstrap dependencies in `suites.json`; source directory structure is preserved so original relative includes execute unchanged.

Six explicit Composer advisory IDs are ignored only in this test project's configuration to preserve the immutable Laravel 13.45.0 reference baseline. Other advisory blocking remains enabled. This runtime is used solely by local test subprocesses. The application and NuGet package use the .NET project; PHP dependencies and generated vendor files are excluded from the repository and package. Dependency license/source metadata is retained by Composer, with each installed package's accompanying notices.

Method inventory uses PHP tokens scoped to the target test class, excluding fake test declarations inside strings, comments, helper/anonymous classes and non-public methods. Its regression check runs in the same owned subprocess. Verified bootstrap files use `require_once` for isolated PHPUnit tests.

The progress suite preserves the original expectNotToPerformAssertions case testRegularTimeRemainingWithDifferentStartAtAndCustomDisplay. Its exact inventory name is allowed only in that pinned suite; PHPUnit still rejects unexpected assertion-free/risky tests. The other 105 cases require positive assertions. Inventory rejection messages include missing/extra case names and assertion counts for diagnosis.
