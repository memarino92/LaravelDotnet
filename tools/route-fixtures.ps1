#requires -Version 7.3
param([switch] $Check, [string] $Php = 'php')
$ErrorActionPreference = 'Stop'
$upstream = Get-Content (Join-Path $PSScriptRoot 'upstream.json') -Raw | ConvertFrom-Json -AsHashtable
$fixture = Join-Path $PSScriptRoot '../tests/LaravelDotnet.Tests/Fixtures/route-uri.json'
$scratch = [IO.Directory]::CreateTempSubdirectory('laravel-fixtures-')
try {
    foreach ($entry in $upstream.files.GetEnumerator()) {
        $url = "https://raw.githubusercontent.com/$($upstream.repository)/$($upstream.commit)/$($entry.Key)"
        $file = Join-Path $scratch.FullName ([IO.Path]::GetFileName($entry.Key))
        Invoke-WebRequest $url -OutFile $file
        if ((Get-FileHash $file -Algorithm SHA256).Hash -ne $entry.Value) {
            throw "Unexpected upstream contents for $($entry.Key) at $($upstream.commit)"
        }
    }
    $generated = Join-Path $scratch.FullName 'route-uri.json'
    & $Php (Join-Path $PSScriptRoot 'export-route-fixtures.php') $scratch.FullName $generated
    if ($LASTEXITCODE -ne 0) { throw 'PHP fixture export failed.' }
    if ($Check) {
        if ((Get-FileHash $generated).Hash -ne (Get-FileHash $fixture).Hash) {
            throw 'Route fixtures have changed. Run tools/route-fixtures.ps1 and review the diff.'
        }
    } else {
        Copy-Item -LiteralPath $generated -Destination $fixture
    }
} finally {
    foreach ($file in $scratch.EnumerateFiles()) { $file.Delete() }
    $scratch.Delete()
}
