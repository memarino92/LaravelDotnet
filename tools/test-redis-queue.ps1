#requires -Version 7.3
param([string] $Filter = 'FullyQualifiedName~RedisQueue', [switch] $NoBuild, [switch] $ReferenceCheck, [string] $Php)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
. (Join-Path $PSScriptRoot 'redis-test-runtime.ps1')
$runtime = $null
$previousEndpoint = $env:LARAVELDOTNET_REDIS_ENDPOINT
$previousHost = $env:REDIS_HOST; $previousPort = $env:REDIS_PORT
$previousHeap = $env:DOTNET_GCHeapHardLimit; $previousReuse = $env:MSBUILDDISABLENODEREUSE; $previousCompiler = $env:UseSharedCompilation
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $env:DOTNET_GCHeapHardLimit = '0x40000000'; $env:MSBUILDDISABLENODEREUSE = '1'; $env:UseSharedCompilation = 'false'
    $runtime = Start-LaravelRedisTestServer
    $env:LARAVELDOTNET_REDIS_ENDPOINT = $runtime.Endpoint; $env:REDIS_HOST = '127.0.0.1'; $env:REDIS_PORT = "$($runtime.Port)"
    if ($ReferenceCheck) {
        if (!$Php) { $Php = if ($IsWindows) { Join-Path $env:LOCALAPPDATA 'LaravelDotnet/reference-runtime/php-8.4.29/php.exe' } else { 'php' } }
        ./tools/fixtures.ps1 -Suite redis-queue -Php $Php -Check
        ./tools/fixtures.ps1 -Suite redis-queue-integration -Php $Php -Check
    }
    python ./tools/generate-redis-queue-lua.py --check
    dotnet restore --locked-mode
    $arguments = @('test', 'tests/LaravelDotnet.Tests/LaravelDotnet.Tests.csproj', '-c', 'Release', '--no-restore')
    if ($NoBuild) { $arguments += '--no-build' }
    if ($Filter) { $arguments += @('--filter', $Filter) }
    dotnet @arguments
} finally {
    try { Stop-LaravelRedisTestServer $runtime; dotnet build-server shutdown }
    finally {
        $env:LARAVELDOTNET_REDIS_ENDPOINT = $previousEndpoint; $env:REDIS_HOST = $previousHost; $env:REDIS_PORT = $previousPort
        $env:DOTNET_GCHeapHardLimit = $previousHeap; $env:MSBUILDDISABLENODEREUSE = $previousReuse; $env:UseSharedCompilation = $previousCompiler
        Pop-Location
    }
}
