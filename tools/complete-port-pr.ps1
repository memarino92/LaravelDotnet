#requires -Version 7.3
param([Parameter(Mandatory)][ValidateRange(1, [int]::MaxValue)][int] $Number)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Push-Location (Join-Path $PSScriptRoot '..')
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
        # A push also runs CI. Wait specifically for Verify port's pull_request run.
        $deadline = [DateTimeOffset]::UtcNow.AddMinutes(2)
        do {
            $run = gh run list --repo $repository --workflow verify.yml --branch $branch --commit $tip --event pull_request --limit 1 --json databaseId --jq '.[0].databaseId // empty'
            if ($run) { break }
            Start-Sleep -Seconds 3
        } while ([DateTimeOffset]::UtcNow -lt $deadline)
        if (!$run) { throw "The pull-request workflow for $tip has not appeared. Retry when GitHub schedules it." }
        gh run watch $run --repo $repository --interval 5 --compact --exit-status
        gh pr checks $Number --repo $repository --watch --interval 5
        gh pr merge $Number --repo $repository --rebase --match-head-commit $tip
        $pr = gh pr view $Number --repo $repository --json state,mergeCommit | ConvertFrom-Json
    }
    if ($pr.state -ne 'MERGED' -or !$pr.mergeCommit.oid) { throw "PR #$Number has not merged." }
    if (git status --porcelain) { throw "The checkout changed while CI ran. Preserving the working tree." }
    if ((git branch --show-current) -cne $checkout) { throw "The checked-out branch changed while CI ran." }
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
    Pop-Location
}
