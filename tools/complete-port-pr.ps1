#requires -Version 7.3
param([Parameter(Mandatory)][ValidateRange(1, [int]::MaxValue)][int] $Number)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Push-Location (Join-Path $PSScriptRoot '..')
. (Join-Path $PSScriptRoot 'redis-test-runtime.ps1')
$redisRuntime = $null
$previousRedisEndpoint = $env:LARAVELDOTNET_REDIS_ENDPOINT
try {
    $originUrl = git remote get-url origin
    $repo = gh repo view $originUrl --json nameWithOwner,defaultBranchRef | ConvertFrom-Json
    $repository = $repo.nameWithOwner
    $base = $repo.defaultBranchRef.name
    $pr = gh pr view $Number --repo $repository --json state,isDraft,isCrossRepository,headRefOid,headRefName,baseRefName,mergeCommit | ConvertFrom-Json
    $branch = $pr.headRefName
    $tip = $pr.headRefOid
    $ref = "refs/heads/$branch"
    $checkout = git branch --show-current
    if ($pr.isCrossRepository -or $pr.baseRefName -cne $base -or $branch -ceq $base) {
        throw "PR #$Number must be a same-repository feature branch targeting $base."
    }
    if ($checkout -cnotin @($branch, $base) -or (git status --porcelain)) {
        throw "Run from a clean checkout of $branch or $base."
    }
    if ($pr.state -eq 'OPEN') {
        if ($pr.isDraft -or $checkout -cne $branch -or (git rev-parse HEAD) -ne $tip) {
            throw "The open PR must be ready for review and checked out at its published head."
        }
        python ./tools/generate-conditional-rule-builders.py --check
        python ./tools/generate-parameterized-rule-builders.py --check
        python ./tools/generate-macro-hosts.py --check
        python ./tools/generate-stringable.py --check
        python ./tools/generate-queue-lost-connections.py --check
        python ./tools/generate-redis-queue-lua.py --check
        dotnet restore --locked-mode
        $redisRuntime = Start-LaravelRedisTestServer
        $env:LARAVELDOTNET_REDIS_ENDPOINT = $redisRuntime.Endpoint
        $testResults = Join-Path ([IO.Path]::GetTempPath()) ('laravel-tests-' + [guid]::NewGuid().ToString('N'))
        try {
            $partitions = @(
                @{ Name = 'support'; Filter = 'FullyQualifiedName~LaravelDotnet.Tests.Support.' },
                @{ Name = 'framework'; Filter = 'FullyQualifiedName!~LaravelDotnet.Tests.Support.' }
            )
            foreach ($partition in $partitions) {
                $reportName = "$($partition.Name).trx"
                dotnet test --no-restore -c Release --filter $partition.Filter --logger "trx;LogFileName=$reportName" --results-directory $testResults
                if (!(Test-Path -LiteralPath (Join-Path $testResults $reportName))) {
                    throw "The $($partition.Name) test partition produced no verification report."
                }
            }
            $reports = @(Get-ChildItem -LiteralPath $testResults -Filter '*.trx' -File)
            if ($reports.Count -ne $partitions.Count) { throw 'The test partitions did not produce exactly one verification report each.' }
            foreach ($report in $reports) {
                [xml] $result = Get-Content -LiteralPath $report.FullName -Raw
                $summary = $result.TestRun.ResultSummary
                if (!$summary -or [int] $summary.Counters.executed -le 0 -or
                    [int] $summary.Counters.failed -ne 0 -or
                    $summary.outcome -ne 'Completed' -or
                    @($summary.RunInfos.RunInfo | Where-Object { $_.outcome -eq 'Error' }).Count) {
                    throw "Test verification did not complete successfully: $($report.FullName)"
                }
            }
        } finally {
            $resolvedResults = [IO.Path]::GetFullPath($testResults)
            if ([IO.Path]::GetDirectoryName($resolvedResults) -ne [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar)) {
                throw 'Refusing to remove test results outside the temporary directory.'
            }
            if (Test-Path -LiteralPath $resolvedResults) { Remove-Item -LiteralPath $resolvedResults -Recurse -Force }
        }
        ./tools/verify-package.ps1
        if (git status --porcelain) { throw 'Verification changed the working tree.' }
        if ((git rev-parse HEAD) -ne $tip) { throw 'The checked-out commit changed during verification.' }
        gh pr merge $Number --repo $repository --rebase --match-head-commit $tip
        $pr = gh pr view $Number --repo $repository --json state,mergeCommit | ConvertFrom-Json
    }
    if ($pr.state -ne 'MERGED' -or !$pr.mergeCommit.oid) { throw "PR #$Number has not merged." }
    if (git status --porcelain) { throw "The checkout changed during verification. Preserving the working tree." }
    if ((git branch --show-current) -cne $checkout) { throw "The checked-out branch changed during verification." }
    if ($checkout -cne $base) { git switch $base }
    git pull --ff-only origin $base
    git merge-base --is-ancestor $pr.mergeCommit.oid "refs/remotes/origin/$base"

    $remote = git ls-remote --heads origin $ref
    if ($remote) {
        if (($remote -split '\s+')[0] -ne $tip) { throw "The remote branch advanced. Preserving $branch." }
        try { git push "--force-with-lease=${ref}:$tip" origin ":$ref" }
        catch {
            # The repository may auto-delete the branch between lookup and push.
            if (git ls-remote --heads origin $ref) { throw }
        }
    }
    $local = git for-each-ref '--format=%(objectname) %(refname)' $ref
    if ($local -contains "$tip $ref") {
        if ((git worktree list --porcelain) -ccontains "branch $ref") {
            throw "Another worktree has $branch checked out. Preserving the branch."
        }
        # Rebase changes commit IDs. Remove only the precise local tip that GitHub merged.
        git update-ref -d $ref $tip
        $sections = git config --local --list --name-only
        if ($sections | Where-Object { ($_ -creplace '\.[^.]+$', '') -ceq "branch.$branch" }) {
            git config --local --remove-section "branch.$branch"
        }
    } elseif ($local | Where-Object { ($_ -split ' ', 2)[1] -ceq $ref }) {
        throw "The local branch advanced. Preserving $branch."
    }
    git fetch --prune origin
    Write-Output "PR #$Number merged at $($pr.mergeCommit.oid). Verified $base and cleaned up $branch."
} finally {
    try { Stop-LaravelRedisTestServer $redisRuntime }
    finally { $env:LARAVELDOTNET_REDIS_ENDPOINT = $previousRedisEndpoint; Pop-Location }
}
