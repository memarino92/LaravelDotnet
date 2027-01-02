#requires -Version 7.3
param([string] $Suite = 'queue-work-command', [string] $Php = 'php')
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$reference = Join-Path $PSScriptRoot 'reference-framework'
$upstream = Get-Content (Join-Path $PSScriptRoot 'upstream.json') -Raw | ConvertFrom-Json -AsHashtable
$spec = (Get-Content (Join-Path $reference 'suites.json') -Raw | ConvertFrom-Json -AsHashtable)[$Suite]
if (!$spec) { throw "Unknown full native test suite [$Suite]." }
$sourceSpec = if ($spec.dependency) { $upstream.dependencies[$spec.dependency] } else { $upstream }
if (!$sourceSpec.repository -or !$sourceSpec.commit) { throw 'The native suite must reference a pinned source repository.' }
$autoload = Join-Path $reference 'vendor/autoload.php'
if (!(Test-Path -LiteralPath $autoload)) { throw 'Install tools/reference-framework/composer.lock before running the full native tests.' }
$installed = Get-Content (Join-Path $reference 'vendor/composer/installed.json') -Raw | ConvertFrom-Json
$requirements = (Get-Content (Join-Path $reference 'composer.json') -Raw | ConvertFrom-Json -AsHashtable).require
foreach ($entry in $requirements.GetEnumerator()) {
    $package = @($installed.packages | Where-Object name -eq $entry.Key)
    if ($package.Count -ne 1 -or $package[0].version.TrimStart('v') -cne $entry.Value) { throw "The native test dependency must match its exact pin: $($entry.Key)." }
}
$framework = @($installed.packages | Where-Object name -eq 'laravel/framework')
if ($framework.Count -ne 1 -or $framework[0].source.reference -cne $upstream.commit) { throw 'The full native runtime must use the pinned Laravel commit.' }
if ($spec.dependency) {
    $component = @($installed.packages | Where-Object name -eq $spec.package)
    if ($component.Count -ne 1 -or $component[0].source.reference -cne $sourceSpec.commit) { throw 'The native component runtime must match its pinned source commit.' }
}
foreach ($entry in $spec.runtimeFiles.GetEnumerator()) {
    if ((Get-FileHash (Join-Path $reference "vendor/$($entry.Key)") -Algorithm SHA256).Hash -ine $entry.Value) { throw "Native runtime changed: $($entry.Key)" }
}
$scratch = [IO.Directory]::CreateTempSubdirectory('laravel-native-')
$process = $null
function Resolve-NativeSourcePath([string] $RelativePath) {
    $root = [IO.Path]::GetFullPath($scratch.FullName) + [IO.Path]::DirectorySeparatorChar
    $path = [IO.Path]::GetFullPath((Join-Path $scratch.FullName $RelativePath))
    $comparison = if ($IsWindows) { [StringComparison]::OrdinalIgnoreCase } else { [StringComparison]::Ordinal }
    if (!$path.StartsWith($root, $comparison)) { throw "Native source path escapes its scratch directory: $RelativePath" }
    return $path
}
try {
    foreach ($entry in $spec.files.GetEnumerator()) {
        $path = Resolve-NativeSourcePath $entry.Key
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path)) | Out-Null
        Invoke-WebRequest "https://raw.githubusercontent.com/$($sourceSpec.repository)/$($sourceSpec.commit)/$($entry.Key)" -OutFile $path -TimeoutSec 30
        if ((Get-FileHash $path -Algorithm SHA256).Hash -ine $entry.Value) { throw "Native test source changed: $($entry.Key)" }
    }
    if (!$spec.files.ContainsKey($spec.testFile)) { throw 'The native test file must be a hash-pinned source.' }
    $inventory = Join-Path $scratch.FullName 'inventory.json'
    $inventoryPhp = @'
require_once base64_decode('@HELPER@');
require_once base64_decode('@CHECK@');
$source=base64_decode('@SOURCE@'); $shortClass=base64_decode('@CLASS@');
$methods=\LaravelDotnetReference\NativeTestInventory::fromSource(file_get_contents($source),$shortClass);
$cases=$methods;
if (base64_decode('@PROVIDERS@')==='1') {
    require_once base64_decode('@PROVIDER_CHECK@');
    require_once $source;
    $classes=array_values(array_filter(get_declared_classes(),function($class) use ($source,$shortClass) {
        $reflection=new ReflectionClass($class);
        return $reflection->getShortName()===$shortClass && $reflection->getFileName()===realpath($source);
    }));
    if (count($classes)!==1) throw new RuntimeException('The original native provider test class is ambiguous.');
    $cases=\LaravelDotnetReference\NativeTestInventory::caseNames($classes[0],$methods);
}
file_put_contents(base64_decode('@OUTPUT@'), json_encode(compact('methods','cases'), JSON_THROW_ON_ERROR), LOCK_EX);
'@
    foreach ($entry in @{
        '@HELPER@' = Join-Path $PSScriptRoot 'native-test-inventory.php'
        '@CHECK@' = Join-Path $PSScriptRoot 'test-native-test-inventory.php'
        '@OUTPUT@' = $inventory
        '@SOURCE@' = Resolve-NativeSourcePath $spec.testFile
        '@CLASS@' = [IO.Path]::GetFileNameWithoutExtension($spec.testFile)
        '@PROVIDERS@' = if ($spec.inventoryDataProviders) { '1' } else { '0' }
        '@PROVIDER_CHECK@' = Join-Path $PSScriptRoot 'test-native-provider-inventory.php'
    }.GetEnumerator()) { $inventoryPhp = $inventoryPhp.Replace($entry.Key, [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($entry.Value))) }
    $encodedAutoload = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($autoload))
    $bootstrapRequires = (@($spec.bootstrapFiles) | ForEach-Object {
        if (!$spec.files.ContainsKey($_)) { throw "The native bootstrap file must be a hash-pinned source: $_" }
        $encodedSource = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes((Resolve-NativeSourcePath $_)))
        "require_once base64_decode('$encodedSource');"
    }) -join "`n"
    @"
<?php
if (PHP_VERSION !== '8.4.29') throw new RuntimeException('Pinned PHP 8.4.29 required.');
require base64_decode('$encodedAutoload');
$bootstrapRequires
$inventoryPhp
"@ | Set-Content -LiteralPath (Join-Path $scratch.FullName 'bootstrap.php')
    @"
<phpunit bootstrap="bootstrap.php" colors="false">
  <testsuites><testsuite name="$Suite"><file>$($spec.testFile)</file></testsuite></testsuites>
  <php>
    <env name="APP_ENV" value="testing" force="true" />
    <env name="QUEUE_CONNECTION" value="database" force="true" />
    <env name="DB_CONNECTION" value="sqlite" force="true" />
    <env name="DB_DATABASE" value=":memory:" force="true" />
    <env name="CACHE_STORE" value="array" force="true" />
  </php>
</phpunit>
"@ | Set-Content -LiteralPath (Join-Path $scratch.FullName 'phpunit.xml')
    $report = Join-Path $scratch.FullName 'native.xml'
    $start = [Diagnostics.ProcessStartInfo]::new((Get-Command $Php -ErrorAction Stop).Source)
    $start.UseShellExecute = $false; $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
    $start.WorkingDirectory = $reference
    # Native tests that invoke bare "php" must use the same pinned runtime as PHPUnit.
    $start.Environment['PATH'] = [IO.Path]::GetDirectoryName($start.FileName) + [IO.Path]::PathSeparator + $start.Environment['PATH']
    if ($spec.environment) {
        foreach ($entry in $spec.environment.GetEnumerator()) {
            if ($entry.Value -isnot [string]) { throw 'Native suite environment overrides must be strings.' }
            $start.Environment[$entry.Key] = $entry.Value
        }
    }
    foreach ($argument in @('-d', 'memory_limit=512M', '-d', 'date.timezone=UTC', (Join-Path $reference 'vendor/phpunit/phpunit/phpunit'),
        '--configuration', (Join-Path $scratch.FullName 'phpunit.xml'), '--no-progress', '--colors=never', '--do-not-cache-result',
        '--fail-on-warning', '--fail-on-risky', '--fail-on-deprecation', '--fail-on-phpunit-deprecation', '--log-junit', $report)) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::Start($start)
    $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
    $deadline = [DateTime]::UtcNow.AddSeconds(180)
    while (!$process.WaitForExit(1000)) { if ([DateTime]::UtcNow -ge $deadline) { throw 'The owned native PHPUnit process exceeded 180 seconds.' } }
    Write-Output $stdout.GetAwaiter().GetResult()
    $errorText = $stderr.GetAwaiter().GetResult(); if ($errorText) { Write-Output $errorText }
    if ($process.ExitCode -ne 0) { throw "Native PHPUnit failed with exit code $($process.ExitCode)." }
    $inventoryData = Get-Content -LiteralPath $inventory -Raw | ConvertFrom-Json
    $expected = @($inventoryData.cases)
    if (@($inventoryData.methods).Count -eq 0 -or $expected.Count -eq 0) { throw 'The pinned native test contains no original public methods/cases.' }
    $assertionFree = @($spec.assertionFreeCases ?? @())
    if (@($assertionFree | Where-Object { $_ -isnot [string] -or $_ -cnotin $expected }).Count -or @($assertionFree | Select-Object -Unique).Count -ne $assertionFree.Count) {
        throw 'Assertion-free native cases must name distinct original inventory cases.'
    }
    [xml]$document = Get-Content -LiteralPath $report -Raw
    $cases = @($document.SelectNodes('//testcase'))
    if ($cases.Count -ne $expected.Count -or $document.SelectNodes('//failure|//error|//skipped').Count -gt 0 -or
        (Compare-Object $expected @($cases | ForEach-Object name | Sort-Object) -CaseSensitive) -or @($cases | Where-Object { [int]$_.assertions -le 0 -and $_.name -cnotin $assertionFree }).Count) {
        $differences = @(Compare-Object $expected @($cases | ForEach-Object name | Sort-Object) -CaseSensitive | Select-Object -First 10 | ForEach-Object { "$($_.SideIndicator) $($_.InputObject)" }) -join '; '
        $emptyAssertions = @($cases | Where-Object { [int]$_.assertions -le 0 } | Select-Object -First 10 | ForEach-Object name) -join '; '
        throw "Native verification did not execute every original method with assertions and without failures, errors or skips. Expected $($expected.Count), received $($cases.Count). Case differences: [$differences]. Cases without assertions: [$emptyAssertions]."
    }
    Write-Output "Verified all $(@($inventoryData.methods).Count) original $Suite methods / $($cases.Count) cases unchanged with pinned Laravel and PHPUnit."
} finally {
    if ($process) { try { if (!$process.HasExited) { $process.Kill($true); if (!$process.WaitForExit(5000)) { throw 'The owned native PHPUnit process did not terminate.' } } } finally { $process.Dispose() } }
    $resolved = [IO.Path]::GetFullPath($scratch.FullName)
    if ([IO.Path]::GetDirectoryName($resolved) -ne [IO.Path]::GetTempPath().TrimEnd([IO.Path]::DirectorySeparatorChar)) { throw 'Unexpected native test scratch directory.' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
