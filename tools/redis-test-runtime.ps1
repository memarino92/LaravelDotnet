# Dot-source to own a bounded, isolated real Redis server for a verification run.
function Start-LaravelRedisTestServer {
    param([string] $WslDistribution = 'Debian')
    $pin = Get-Content (Join-Path $PSScriptRoot 'redis-reference-runtime.json') -Raw | ConvertFrom-Json
    $reservation = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $reservation.Start(); $port = $reservation.LocalEndpoint.Port; $reservation.Stop()
    $directory = [IO.Directory]::CreateTempSubdirectory('laravel-redis-').FullName
    $linuxPidFile = '/tmp/laravel-redis-' + [guid]::NewGuid().ToString('N') + '.pid'
    $arguments = @('--bind', '127.0.0.1', '--port', "$port", '--save', '', '--appendonly', 'no', '--daemonize', 'no', '--maxmemory', '64mb', '--maxmemory-policy', 'noeviction', '--databases', '16')
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.UseShellExecute = $false; $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
    if ($IsWindows) {
        $arguments += @('--pidfile', $linuxPidFile)
        $start.FileName = 'wsl.exe'
        $launch = 'exec "$HOME/.cache/laraveldotnet/redis-' + $pin.server.version + '/src/redis-server" "$@"'
        foreach ($argument in @('-d', $WslDistribution, '--exec', 'sh', '-lc', $launch, 'redis-test') + $arguments) { $start.ArgumentList.Add($argument) }
    } else {
        $start.FileName = Join-Path ([Environment]::GetFolderPath('UserProfile')) ".cache/laraveldotnet/redis-$($pin.server.version)/src/redis-server"
        foreach ($argument in $arguments) { $start.ArgumentList.Add($argument) }
    }
    $process = [Diagnostics.Process]::Start($start)
    $runtime = [pscustomobject]@{ Process = $process; Port = $port; Endpoint = "127.0.0.1:$port"; Directory = $directory; LinuxPidFile = $linuxPidFile; WslDistribution = $WslDistribution; Output = $process.StandardOutput.ReadToEndAsync(); Error = $process.StandardError.ReadToEndAsync() }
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
        if ($IsWindows) {
            if ($Runtime.LinuxPidFile -notmatch '^/tmp/laravel-redis-[a-f0-9]{32}\.pid$') { throw 'Unexpected owned Redis PID path.' }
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
'@
            $cleanup = $cleanup.Replace('__PIDFILE__', $Runtime.LinuxPidFile).Replace('__PORT__', "$($Runtime.Port)")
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
