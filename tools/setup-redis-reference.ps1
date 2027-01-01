#requires -Version 7.3
param([string] $WslDistribution = 'Debian', [string] $PhpDirectory, [switch] $ServerOnly, [switch] $NativeWindows)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$pin = Get-Content (Join-Path $PSScriptRoot 'redis-reference-runtime.json') -Raw | ConvertFrom-Json
if ($IsWindows -and !$ServerOnly) {
    if (!$PhpDirectory) { $PhpDirectory = Join-Path $env:LOCALAPPDATA 'LaravelDotnet/reference-runtime/php-8.4.29' }
    $php = Join-Path $PhpDirectory 'php.exe'
    if (!(Test-Path -LiteralPath $php)) { throw 'Install the pinned PHP 8.4.29 runtime first.' }
    if ((& $php -r 'echo PHP_VERSION;') -cne '8.4.29') { throw 'Pinned PHP 8.4.29 is required.' }
    $extension = Join-Path ([IO.Path]::GetDirectoryName($PhpDirectory)) "phpredis-$($pin.phpredis.version)"
    $dll = Join-Path $extension 'php_redis.dll'
    if (!(Test-Path -LiteralPath $dll)) {
        $archive = Join-Path ([IO.Path]::GetTempPath()) "laraveldotnet-phpredis-$($pin.phpredis.version).zip"
        try {
            Invoke-WebRequest $pin.phpredis.url -OutFile $archive
            if ((Get-FileHash $archive -Algorithm SHA256).Hash -ine $pin.phpredis.sha256) { throw 'PhpRedis archive hash mismatch.' }
            Expand-Archive -LiteralPath $archive -DestinationPath $extension -Force
        } finally { if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive } }
    }
    if ((Get-FileHash $dll -Algorithm SHA256).Hash -ine $pin.phpredis.dllSha256) { throw 'PhpRedis DLL hash mismatch.' }
    $ini = Join-Path $PhpDirectory 'php.ini'
    $line = 'extension="' + $dll.Replace('\', '/') + '"'
    if (!(Get-Content -LiteralPath $ini | Where-Object { $_ -ceq $line })) { Add-Content -LiteralPath $ini -Value $line }
    if ((& $php -r 'echo phpversion("redis");') -cne $pin.phpredis.version) { throw 'Pinned PhpRedis did not load.' }
    Write-Output "Verified PhpRedis $($pin.phpredis.version)."
}
if ($NativeWindows) {
    if (!$IsWindows) { throw 'NativeWindows is only supported on Windows.' }
    $destination = Join-Path $env:LOCALAPPDATA "LaravelDotnet/reference-runtime/redis-windows-$($pin.windowsServer.version)"
    $archive = Join-Path ([IO.Path]::GetTempPath()) "laraveldotnet-redis-windows-$($pin.windowsServer.version).zip"
    try {
        Invoke-WebRequest $pin.windowsServer.url -OutFile $archive
        if ((Get-FileHash $archive -Algorithm SHA256).Hash -ine $pin.windowsServer.sha256) { throw 'Windows Redis archive hash mismatch.' }
        Expand-Archive -LiteralPath $archive -DestinationPath $destination -Force
    } finally { if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive } }
    $env:LARAVELDOTNET_REDIS_SERVER = Join-Path $destination "$($pin.windowsServer.directory)/redis-server.exe"
    $env:LARAVELDOTNET_REDIS_CLI = Join-Path $destination "$($pin.windowsServer.directory)/redis-cli.exe"
    $version = & $env:LARAVELDOTNET_REDIS_SERVER --version
    if ($version -notmatch ('v=' + [regex]::Escape($pin.windowsServer.version) + '\b')) { throw 'The Windows Redis version differs from its pin.' }
    Write-Output $version
    return
}
$build = @'
set -eu
runtime="$HOME/.cache/laraveldotnet"
mkdir -p "$runtime"
cd "$runtime"
if [ ! -x "redis-__VERSION__/src/redis-server" ]; then
    timeout 60 curl --fail --location --silent --show-error '__URL__' -o redis.tar.gz
    echo '__SHA__  redis.tar.gz' | sha256sum --check --status
    tar -xzf redis.tar.gz
    cd 'redis-__VERSION__'
    timeout 300 make -j1 MALLOC=libc BUILD_TLS=no OPTIMIZATION=-O2 redis-server redis-cli > "$runtime/redis-build.log" 2>&1
fi
"$runtime/redis-__VERSION__/src/redis-server" --version
'@
$build = $build.Replace('__VERSION__', $pin.server.version).Replace('__URL__', $pin.server.url).Replace('__SHA__', $pin.server.sha256)
if ($IsWindows) { wsl -d $WslDistribution --exec sh -lc $build } else { sh -lc $build }
