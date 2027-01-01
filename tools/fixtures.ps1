#requires -Version 7.3
param([switch] $Check, [string] $Php = 'php', [string] $Suite, [string] $Python = 'python', [string] $ReferenceAutoload)
$ErrorActionPreference = 'Stop'
$upstream = Get-Content (Join-Path $PSScriptRoot 'upstream.json') -Raw | ConvertFrom-Json -AsHashtable
$suites = if ($Suite) { $Suite } else { $upstream.fixtures.Keys }
$fixtureDir = Join-Path $PSScriptRoot '../tests/LaravelDotnet.Tests/Fixtures'
$destinations = @{}
$scratch = [IO.Directory]::CreateTempSubdirectory('laravel-fixtures-')
try {
    foreach ($name in $suites) {
        $spec = $upstream.fixtures[$name]
        if (!$spec) { throw "Unknown fixture suite [$name]." }
        $source = if ($spec.dependency) { $upstream.dependencies[$spec.dependency] } else { $upstream }
        $destinations[$name] = if ($spec.destination) { Join-Path $PSScriptRoot $spec.destination } else { Join-Path $fixtureDir "$name.json" }
        foreach ($entry in $spec.files.GetEnumerator()) {
            $url = if ($source.baseUrl) { "$($source.baseUrl.TrimEnd('/'))/$($entry.Key)" }
                else { "https://raw.githubusercontent.com/$($source.repository)/$($source.commit)/$($entry.Key)" }
            $sourceName = if ($spec.sourceNames -and $spec.sourceNames.ContainsKey($entry.Key)) { $spec.sourceNames[$entry.Key] } else { [IO.Path]::GetFileName($entry.Key) }
            if ($sourceName -in @('.', '..') -or $sourceName -ne [IO.Path]::GetFileName($sourceName)) { throw "Invalid fixture source filename [$sourceName]." }
            $file = Join-Path $scratch.FullName $sourceName
            Invoke-WebRequest $url -OutFile $file
            if ((Get-FileHash $file -Algorithm SHA256).Hash -ne $entry.Value) {
                throw "Unexpected upstream contents for $($entry.Key) at $($source.commit ?? $source.release)"
            }
        }
        $generated = Join-Path $scratch.FullName "$name.json"
        $runtime = if ($spec.runtime -eq 'python') { $Python } else { $Php }
        $exportArguments = @($scratch.FullName, $generated)
        if ($spec.reference) {
            $autoload = if ($ReferenceAutoload) { $ReferenceAutoload }
                elseif ($spec.referenceFramework) { Join-Path $PSScriptRoot 'reference-framework/vendor/autoload.php' }
                else { Join-Path $PSScriptRoot 'reference-validation/vendor/autoload.php' }
            if (!(Test-Path -LiteralPath $autoload)) { throw "Install the suite's pinned reference dependencies with Composer or pass -ReferenceAutoload: $autoload" }
            $exportArguments += $autoload
        }
        & $runtime (Join-Path $PSScriptRoot $spec.exporter) @exportArguments
        if ($LASTEXITCODE -ne 0) { throw "Fixture export failed for $name." }
        if ($Check -and (Get-FileHash $generated).Hash -ne (Get-FileHash $destinations[$name]).Hash) {
            throw "Fixture $name has changed. Run tools/fixtures.ps1 and review the diff."
        }
    }
    if (!$Check) {
        foreach ($name in $suites) {
            Copy-Item -LiteralPath (Join-Path $scratch.FullName "$name.json") -Destination $destinations[$name]
        }
    }
} finally {
    foreach ($file in $scratch.EnumerateFiles()) { $file.Delete() }
    $scratch.Delete()
}
