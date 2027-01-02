#requires -Version 7.3
param([string] $Filter, [switch] $NoBuild, [switch] $ReferenceCheck, [string] $Php, [switch] $VerifyPackage,
    [ValidateSet('Full', 'Windows', 'Beanstalkd', 'LinuxQueues')][string] $Profile = 'Full')
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
. (Join-Path $PSScriptRoot 'redis-test-runtime.ps1')
. (Join-Path $PSScriptRoot 'beanstalkd-test-runtime.ps1')
. (Join-Path $PSScriptRoot 'test-result-verification.ps1')
$runtime = $null; $cluster = $null; $beanstalkd = $null; $results = $null
$previousBeanstalkd = $env:LARAVELDOTNET_BEANSTALKD_ENDPOINT
$previousEndpoint = $env:LARAVELDOTNET_REDIS_ENDPOINT; $previousCluster = $env:LARAVELDOTNET_REDIS_CLUSTER_ENDPOINTS
$previousHost = $env:REDIS_HOST; $previousPort = $env:REDIS_PORT
$previousHeap = $env:DOTNET_GCHeapHardLimit; $previousReuse = $env:MSBUILDDISABLENODEREUSE; $previousCompiler = $env:UseSharedCompilation
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $env:DOTNET_GCHeapHardLimit = '0x40000000'; $env:MSBUILDDISABLENODEREUSE = '1'; $env:UseSharedCompilation = 'false'
    if ($Profile -ne 'Windows') { $beanstalkd = Start-LaravelBeanstalkdTestServer; $env:LARAVELDOTNET_BEANSTALKD_ENDPOINT = $beanstalkd.Endpoint }
    if ($Profile -notin @('Beanstalkd', 'LinuxQueues')) {
        $runtime = Start-LaravelRedisTestServer; $cluster = Start-LaravelRedisTestCluster
        $env:LARAVELDOTNET_REDIS_ENDPOINT = $runtime.Endpoint; $env:LARAVELDOTNET_REDIS_CLUSTER_ENDPOINTS = $cluster.Endpoints
        $env:REDIS_HOST = '127.0.0.1'; $env:REDIS_PORT = "$($runtime.Port)"
    }
    if ($ReferenceCheck) {
        if (!$Php) { $Php = if ($IsWindows) { Join-Path $env:LOCALAPPDATA 'LaravelDotnet/reference-runtime/php-8.4.29/php.exe' } else { 'php' } }
        if ($Profile -notin @('Beanstalkd', 'LinuxQueues')) {
            ./tools/fixtures.ps1 -Suite redis-queue -Php $Php -Check
            ./tools/fixtures.ps1 -Suite redis-queue-integration -Php $Php -Check
        }
        ./tools/fixtures.ps1 -Suite beanstalkd-queue -Php $Php -Check
        ./tools/fixtures.ps1 -Suite queue-listener -Php $Php -Check
        ./tools/fixtures.ps1 -Suite queue-commit-policy -Php $Php -Check
        ./tools/fixtures.ps1 -Suite queue-exceptions -Php $Php -Check
        ./tools/fixtures.ps1 -Suite database-queue-unit -Php $Php -Check
        ./tools/fixtures.ps1 -Suite worker-signals -Php $Php -Check
        ./tools/fixtures.ps1 -Suite queue-work-command -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-parser -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-input -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-input-contract -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-command -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-application -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-dispatch -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-trees -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-output-style -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-verbosity -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-option-defaults -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-interactivity -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-select-prompts -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-confirmation -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-format-styles -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-width-data -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-formatter -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-output -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-message-helpers -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-message-verbosity -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-helper -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-progress -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-sections -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-progress-sections -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-table-models -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-tables -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-output-channels -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-command-mutex -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-task-components -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-view-messages -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-output-wrapping -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-terminal-questions -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-helper-trees -Php $Php -Check
        ./tools/fixtures.ps1 -Suite cursor-paginator-urls -Php $Php -Check
        ./tools/fixtures.ps1 -Suite pagination-cursor-codec -Php $Php -Check
        ./tools/fixtures.ps1 -Suite paginator-options -Php $Php -Check
        ./tools/fixtures.ps1 -Suite model-pagination-counts -Php $Php -Check
        ./tools/fixtures.ps1 -Suite database-simple-pagination -Php $Php -Check
        ./tools/fixtures.ps1 -Suite model-cursor-pagination -Php $Php -Check
        ./tools/fixtures.ps1 -Suite model-timestamp-ordering -Php $Php -Check
        ./tools/fixtures.ps1 -Suite union-cursor-queries -Php $Php -Check
        ./tools/fixtures.ps1 -Suite model-union-queries -Php $Php -Check
        ./tools/fixtures.ps1 -Suite subquery-sources -Php $Php -Check
        ./tools/fixtures.ps1 -Suite chunked-query-reads -Php $Php -Check
        ./tools/fixtures.ps1 -Suite key-based-query-batches -Php $Php -Check
        ./tools/fixtures.ps1 -Suite streaming-query-cursors -Php $Php -Check
        ./tools/fixtures.ps1 -Suite query-callback-composition -Php $Php -Check
        ./tools/fixtures.ps1 -Suite relative-date-predicates -Php $Php -Check
        ./tools/fixtures.ps1 -Suite sqlite-json-predicates -Php $Php -Check
        ./tools/fixtures.ps1 -Suite sqlite-json-updates -Php $Php -Check
        ./tools/fixtures.ps1 -Suite scalar-subqueries -Php $Php -Check
        ./tools/fixtures.ps1 -Suite subquery-membership -Php $Php -Check
        ./tools/fixtures.ps1 -Suite subquery-ordering -Php $Php -Check
        ./tools/fixtures.ps1 -Suite subquery-projections -Php $Php -Check
        ./tools/fixtures.ps1 -Suite existence-subqueries -Php $Php -Check
        ./tools/fixtures.ps1 -Suite model-predicates -Php $Php -Check
        ./tools/fixtures.ps1 -Suite calendar-predicates -Php $Php -Check
        ./tools/fixtures.ps1 -Suite model-clauses -Php $Php -Check
        ./tools/fixtures.ps1 -Suite model-joins -Php $Php -Check
        ./tools/fixtures.ps1 -Suite integer-membership -Php $Php -Check
        ./tools/fixtures.ps1 -Suite expression-ranges -Php $Php -Check
        ./tools/fixtures.ps1 -Suite condition-expressions -Php $Php -Check
        ./tools/fixtures.ps1 -Suite expression-contracts -Php $Php -Check
        ./tools/fixtures.ps1 -Suite expression-columns -Php $Php -Check
        ./tools/fixtures.ps1 -Suite sqlite-bitwise -Php $Php -Check
        ./tools/fixtures.ps1 -Suite before-query -Php $Php -Check
        ./tools/fixtures.ps1 -Suite sqlite-truncate -Php $Php -Check
        ./tools/fixtures.ps1 -Suite raw-sql -Php $Php -Check
        ./tools/fixtures.ps1 -Suite mixed-column-predicates -Php $Php -Check
        ./tools/fixtures.ps1 -Suite row-value-expressions -Php $Php -Check
        ./tools/fixtures.ps1 -Suite expression-membership -Php $Php -Check
        ./tools/fixtures.ps1 -Suite direct-aggregates -Php $Php -Check
        ./tools/fixtures.ps1 -Suite negated-expressions -Php $Php -Check
        ./tools/fixtures.ps1 -Suite expression-patterns -Php $Php -Check
        ./tools/fixtures.ps1 -Suite expression-calendar -Php $Php -Check
        ./tools/fixtures.ps1 -Suite join-expressions -Php $Php -Check
        ./tools/fixtures.ps1 -Suite join-subquery-membership -Php $Php -Check
        ./tools/fixtures.ps1 -Suite join-existence -Php $Php -Check
        ./tools/fixtures.ps1 -Suite nested-joins -Php $Php -Check
        ./tools/fixtures.ps1 -Suite nested-derived-joins -Php $Php -Check
        ./tools/fixtures.ps1 -Suite raw-join-predicates -Php $Php -Check
        ./tools/fixtures.ps1 -Suite simple-paginator -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-process-helper -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-debug-formatter -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-formatter-helper -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-cursor -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-progress-indicator -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-style-progress -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-error-style -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-style-tables -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-styled-messages -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-component-questions -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-manual-failure -Php $Php -Check
        ./tools/fixtures.ps1 -Suite console-ascii-data -Php $Php -Check
    }
    python ./tools/generate-conditional-rule-builders.py --check
    python ./tools/generate-relative-date-predicates.py --check
    python ./tools/generate-model-predicate-forwarders.py --check
    ./tools/test-test-result-verification.ps1
    python ./tools/generate-parameterized-rule-builders.py --check
    python ./tools/generate-macro-hosts.py --check
    python ./tools/generate-stringable.py --check
    python ./tools/generate-queue-lost-connections.py --check
    python ./tools/generate-redis-queue-lua.py --check
    dotnet restore --locked-mode
    if ($Profile -eq 'Beanstalkd') { $Filter = if ($Filter) { "($Filter)&(FullyQualifiedName~Beanstalkd)" } else { 'FullyQualifiedName~Beanstalkd' } }
    elseif ($Profile -eq 'LinuxQueues') {
        $queueFilter = '(FullyQualifiedName~Beanstalkd|FullyQualifiedName~QueueListener|FullyQualifiedName~QueueExceptionTests|FullyQualifiedName~WorkerSignalTests|FullyQualifiedName~QueueWorkCommandTests|FullyQualifiedName~LaravelDotnet.Tests.ConsoleSupport.|RequiresBeanstalkd=true)'
        $Filter = if ($Filter) { "($Filter)&$queueFilter" } else { $queueFilter }
    }
    $partitions = @(if ($Filter) { @{ Name = 'focused'; Filter = $Filter } } else {
        @{ Name = 'support'; Filter = 'FullyQualifiedName~LaravelDotnet.Tests.Support.' }
        @{ Name = 'framework'; Filter = 'FullyQualifiedName!~LaravelDotnet.Tests.Support.&FullyQualifiedName!~LaravelDotnet.Tests.ConsoleSupport.' }
        @{ Name = 'console'; Filter = 'FullyQualifiedName~LaravelDotnet.Tests.ConsoleSupport.' }
    })
    if ($Profile -eq 'Windows') {
        foreach ($partition in $partitions) { $partition.Filter = "($($partition.Filter))&(RequiresBeanstalkd!=true)" }
        Write-Output 'Windows CI partition excludes real Beanstalkd integration; the complementary Linux job verifies it and its package delivery.'
    }
    $results = [IO.Directory]::CreateTempSubdirectory('laravel-tests-').FullName
    $built = [bool]$NoBuild
    [long] $totalPassed = 0
    foreach ($partition in $partitions) {
        $arguments = @('test', '--no-restore', '-c', 'Release', '--filter', $partition.Filter, '--logger', "trx;LogFileName=$($partition.Name).trx", '--results-directory', $results)
        if ($built) { $arguments += '--no-build' }
        dotnet @arguments
        if ($LASTEXITCODE -ne 0) { throw "The $($partition.Name) test process exited with code $LASTEXITCODE." }
        $built = $true
        $report = Join-Path $results "$($partition.Name).trx"
        if (!(Test-Path -LiteralPath $report)) { throw "The $($partition.Name) test partition produced no verification report." }
        $verification = Assert-LaravelTestReport -Path $report
        $totalPassed += [long]$verification.Passed
        Write-Output "Verified $($verification.Passed) passed results in the $($partition.Name) partition without loading the report into memory."
    }
    if (@(Get-ChildItem -LiteralPath $results -Filter '*.trx' -File).Count -ne $partitions.Count) { throw 'Test partitions did not produce exactly one verification report each.' }
    Write-Output "Verified $totalPassed passed results across $($partitions.Count) test partitions."
    if ($VerifyPackage) { ./tools/verify-package.ps1 -Profile $Profile }
} finally {
    try {
        try { Stop-LaravelRedisTestCluster $cluster }
        finally {
            try { Stop-LaravelRedisTestServer $runtime }
            finally { try { Stop-LaravelBeanstalkdTestServer $beanstalkd } finally { dotnet build-server shutdown } }
        }
    } finally {
        $env:LARAVELDOTNET_REDIS_ENDPOINT = $previousEndpoint; $env:LARAVELDOTNET_REDIS_CLUSTER_ENDPOINTS = $previousCluster
        $env:LARAVELDOTNET_BEANSTALKD_ENDPOINT = $previousBeanstalkd
        $env:REDIS_HOST = $previousHost; $env:REDIS_PORT = $previousPort
        $env:DOTNET_GCHeapHardLimit = $previousHeap; $env:MSBUILDDISABLENODEREUSE = $previousReuse; $env:UseSharedCompilation = $previousCompiler
        try {
            if ($results) {
                $path = [IO.Path]::GetFullPath($results)
                if ([IO.Path]::GetDirectoryName($path) -ne [IO.Path]::GetTempPath().TrimEnd([IO.Path]::DirectorySeparatorChar)) { throw 'Unexpected test-results directory.' }
                if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Recurse -Force }
            }
        } finally { Pop-Location }
    }
}
