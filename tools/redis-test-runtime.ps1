# Dot-source to own a bounded, isolated real Redis server for a verification run.
function Start-LaravelRedisTestServer {
    param([string] $WslDistribution = 'Debian', [switch] $Cluster)
    $pin = Get-Content (Join-Path $PSScriptRoot 'redis-reference-runtime.json') -Raw | ConvertFrom-Json
    $nativeServer = $env:LARAVELDOTNET_REDIS_SERVER
    if ($IsWindows -and !$nativeServer) {
        $cachedServer = Join-Path $env:LOCALAPPDATA "LaravelDotnet/reference-runtime/redis-windows-$($pin.windowsServer.version)/$($pin.windowsServer.directory)/redis-server.exe"
        if (Test-Path -LiteralPath $cachedServer) { $nativeServer = $cachedServer }
    }
    $reservation = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $reservation.Start(); $port = $reservation.LocalEndpoint.Port; $reservation.Stop()
    $directory = [IO.Directory]::CreateTempSubdirectory('laravel-redis-').FullName
    $linuxPidFile = '/tmp/laravel-redis-' + [guid]::NewGuid().ToString('N') + '.pid'
    $linuxNodeFile = $linuxPidFile.Replace('.pid', '.nodes.conf')
    $usesWsl = $IsWindows -and !$nativeServer
    $arguments = @('--bind', '127.0.0.1', '--port', "$port", '--save', '', '--appendonly', 'no', '--daemonize', 'no', '--maxmemory', '64mb', '--maxmemory-policy', 'noeviction', '--databases', '16')
    if ($Cluster) {
        $busReservation = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0); $busReservation.Start(); $busPort = $busReservation.LocalEndpoint.Port; $busReservation.Stop()
        $nodeFile = if ($usesWsl) { $linuxNodeFile } else { (Join-Path $directory 'nodes.conf').Replace('\', '/') }
        $arguments += @('--cluster-enabled', 'yes', '--cluster-config-file', $nodeFile, '--cluster-port', "$busPort", '--cluster-announce-ip', '127.0.0.1', '--cluster-announce-port', "$port", '--cluster-announce-bus-port', "$busPort", '--cluster-node-timeout', '1000')
    }
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.UseShellExecute = $false; $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
    if ($usesWsl) {
        $arguments += @('--pidfile', $linuxPidFile)
        $start.FileName = 'wsl.exe'
        $launch = 'exec "$HOME/.cache/laraveldotnet/redis-' + $pin.server.version + '/src/redis-server" "$@"'
        foreach ($argument in @('-d', $WslDistribution, '--exec', 'sh', '-lc', $launch, 'redis-test') + $arguments) { $start.ArgumentList.Add($argument) }
    } else {
        $start.FileName = if ($nativeServer) { $nativeServer } else { Join-Path ([Environment]::GetFolderPath('UserProfile')) ".cache/laraveldotnet/redis-$($pin.server.version)/src/redis-server" }
        foreach ($argument in $arguments) { $start.ArgumentList.Add($argument) }
    }
    $process = [Diagnostics.Process]::Start($start)
    $runtime = [pscustomobject]@{ Process = $process; Port = $port; Endpoint = "127.0.0.1:$port"; Directory = $directory; UsesWsl = $usesWsl; LinuxPidFile = $linuxPidFile; LinuxNodeFile = $linuxNodeFile; WslDistribution = $WslDistribution; Output = $process.StandardOutput.ReadToEndAsync(); Error = $process.StandardError.ReadToEndAsync() }
    try {
        $deadline = [DateTime]::UtcNow.AddSeconds(20)
        while ([DateTime]::UtcNow -lt $deadline) {
            if ($process.HasExited) { throw "Redis exited during startup: $($runtime.Error.GetAwaiter().GetResult()) $($runtime.Output.GetAwaiter().GetResult())" }
            $client = [Net.Sockets.TcpClient]::new()
            try {
                [void]$client.ConnectAsync('127.0.0.1', $port).WaitAsync([TimeSpan]::FromMilliseconds(250)).GetAwaiter().GetResult()
                $client.ReceiveTimeout = 1000; $stream = $client.GetStream(); $request = [Text.Encoding]::ASCII.GetBytes("*1`r`n" + '$4' + "`r`nPING`r`n")
                $stream.Write($request); $reply = [byte[]]::new(32); $length = $stream.Read($reply)
                if ([Text.Encoding]::ASCII.GetString($reply, 0, $length).StartsWith('+PONG')) { return $runtime }
            } catch { } finally { $client.Dispose() }
            Start-Sleep -Milliseconds 100
        }
        throw 'Redis startup timed out.'
    } catch { Stop-LaravelRedisTestServer $runtime; throw }
}

function Stop-LaravelRedisTestServer {
    param($Runtime)
    if (!$Runtime) { return }
    try {
        if (!$Runtime.Process.HasExited) {
            $client = [Net.Sockets.TcpClient]::new()
            try {
                [void]$client.ConnectAsync('127.0.0.1', $Runtime.Port).WaitAsync([TimeSpan]::FromSeconds(2)).GetAwaiter().GetResult()
                $request = [Text.Encoding]::ASCII.GetBytes("*2`r`n" + '$8' + "`r`nSHUTDOWN`r`n" + '$6' + "`r`nNOSAVE`r`n")
                $client.GetStream().Write($request)
            } catch { } finally { $client.Dispose() }
            if (!$Runtime.Process.WaitForExit(5000)) { $Runtime.Process.Kill($true); $Runtime.Process.WaitForExit() }
        }
    } finally {
        if ($Runtime.UsesWsl) {
            if ($Runtime.LinuxPidFile -notmatch '^/tmp/laravel-redis-[a-f0-9]{32}\.pid$') { throw 'Unexpected owned Redis PID path.' }
            if ($Runtime.LinuxNodeFile -cne $Runtime.LinuxPidFile.Replace('.pid', '.nodes.conf')) { throw 'Unexpected owned Redis cluster configuration path.' }
            $cleanup = @'
set -eu
pidfile='__PIDFILE__'
if [ -f "$pidfile" ]; then
    owned_pid=$(cat "$pidfile")
    case "$owned_pid" in ''|*[!0-9]*) exit 1;; esac
    if [ -r "/proc/$owned_pid/cmdline" ] && tr '\0' ' ' < "/proc/$owned_pid/cmdline" | grep -Fq 'redis-server 127.0.0.1:__PORT__'; then
        kill -TERM "$owned_pid" 2>/dev/null || true
    fi
    rm -f -- "$pidfile"
fi
rm -f -- '__NODEFILE__'
'@
            $cleanup = $cleanup.Replace('__PIDFILE__', $Runtime.LinuxPidFile).Replace('__NODEFILE__', $Runtime.LinuxNodeFile).Replace('__PORT__', "$($Runtime.Port)")
            $stop = [Diagnostics.ProcessStartInfo]::new('wsl.exe'); $stop.UseShellExecute = $false; $stop.CreateNoWindow = $true
            foreach ($argument in @('-d', $Runtime.WslDistribution, '--exec', 'timeout', '3', 'sh', '-lc', $cleanup)) { $stop.ArgumentList.Add($argument) }
            $stopProcess = [Diagnostics.Process]::Start($stop)
            try { if (!$stopProcess.WaitForExit(5000)) { $stopProcess.Kill($true); $stopProcess.WaitForExit(); throw 'Owned Redis fallback cleanup timed out.' } if ($stopProcess.ExitCode -ne 0) { throw 'Owned Redis fallback cleanup failed.' } }
            finally { $stopProcess.Dispose() }
        }
        $Runtime.Process.Dispose()
        $path = [IO.Path]::GetFullPath($Runtime.Directory)
        if ([IO.Path]::GetDirectoryName($path) -ne [IO.Path]::GetTempPath().TrimEnd([IO.Path]::DirectorySeparatorChar)) { throw 'Unexpected Redis scratch directory.' }
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Recurse -Force }
    }
}

function Start-LaravelRedisTestCluster {
    param([string] $WslDistribution = 'Debian')
    $nodes = [Collections.Generic.List[object]]::new()
    try {
        1..3 | ForEach-Object { $nodes.Add((Start-LaravelRedisTestServer -WslDistribution $WslDistribution -Cluster)) }
        $pin = Get-Content (Join-Path $PSScriptRoot 'redis-reference-runtime.json') -Raw | ConvertFrom-Json
        $nativeCli = $env:LARAVELDOTNET_REDIS_CLI
        if ($IsWindows -and !$nativeCli) {
            $cachedCli = Join-Path $env:LOCALAPPDATA "LaravelDotnet/reference-runtime/redis-windows-$($pin.windowsServer.version)/$($pin.windowsServer.directory)/redis-cli.exe"
            if (Test-Path -LiteralPath $cachedCli) { $nativeCli = $cachedCli }
        }
        $arguments = @('--cluster', 'create') + @($nodes | ForEach-Object Endpoint) + @('--cluster-replicas', '0', '--cluster-yes')
        $start = [Diagnostics.ProcessStartInfo]::new(); $start.UseShellExecute = $false; $start.CreateNoWindow = $true; $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
        if ($IsWindows -and !$nativeCli) {
            $start.FileName = 'wsl.exe'
            $launch = 'exec "$HOME/.cache/laraveldotnet/redis-' + $pin.server.version + '/src/redis-cli" "$@"'
            foreach ($argument in @('-d', $WslDistribution, '--exec', 'sh', '-lc', $launch, 'redis-cluster') + $arguments) { $start.ArgumentList.Add($argument) }
        } else {
            $start.FileName = if ($nativeCli) { $nativeCli } else { Join-Path ([Environment]::GetFolderPath('UserProfile')) ".cache/laraveldotnet/redis-$($pin.server.version)/src/redis-cli" }
            foreach ($argument in $arguments) { $start.ArgumentList.Add($argument) }
        }
        $process = [Diagnostics.Process]::Start($start); $output = $process.StandardOutput.ReadToEndAsync(); $errorOutput = $process.StandardError.ReadToEndAsync()
        try {
            if (!$process.WaitForExit(20000)) { $process.Kill($true); $process.WaitForExit(); throw 'Redis cluster formation timed out.' }
            $text = $output.GetAwaiter().GetResult()
            if ($process.ExitCode -ne 0 -or $text -notmatch 'All 16384 slots covered') { throw "Redis cluster formation failed: $text $($errorOutput.GetAwaiter().GetResult())" }
        } finally { $process.Dispose() }
        return [pscustomobject]@{ Nodes = $nodes.ToArray(); Endpoints = (@($nodes | ForEach-Object Endpoint) -join ',') }
    } catch { foreach ($node in $nodes) { Stop-LaravelRedisTestServer $node }; throw }
}

function Stop-LaravelRedisTestCluster {
    param($Cluster)
    if (!$Cluster) { return }
    $failures = [Collections.Generic.List[object]]::new()
    foreach ($node in $Cluster.Nodes) { try { Stop-LaravelRedisTestServer $node } catch { $failures.Add($_) } }
    if ($failures.Count) { throw "Failed to stop an owned Redis cluster node: $($failures[0])" }
}
