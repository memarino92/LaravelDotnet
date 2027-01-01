# Dot-source to own one isolated real Beanstalkd server. Never reuse a developer's server.
function Start-LaravelBeanstalkdTestServer {
    param([string] $WslDistribution = 'Debian')
    if ($WslDistribution -notmatch '^[A-Za-z0-9._-]+$') { throw 'Invalid WSL distribution name.' }
    $usesWsl = $IsWindows -and !$env:LARAVELDOTNET_BEANSTALKD_SERVER
    $startedDistribution = $false
    if ($usesWsl) {
        $running = @((wsl.exe --list --running --quiet) | ForEach-Object { ($_ -replace "`0", '').Trim() } | Where-Object { $_ })
        $startedDistribution = $WslDistribution -notin $running
    }
    $reservation = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $reservation.Start(); $port = $reservation.LocalEndpoint.Port; $reservation.Stop()
    $pidFile = '/tmp/laravel-beanstalkd-' + [guid]::NewGuid().ToString('N') + '.pid'
    $start = [Diagnostics.ProcessStartInfo]::new(); $start.UseShellExecute = $false; $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
    if ($usesWsl) {
        $start.FileName = 'wsl.exe'
        $launch = 'set -eu; echo $$ > "$1"; exec "$HOME/.cache/laraveldotnet/beanstalkd-1.13/beanstalkd" -l 127.0.0.1 -p "$2"'
        foreach ($argument in @('-d', $WslDistribution, '--exec', 'sh', '-lc', $launch, 'beanstalkd-test', $pidFile, "$port")) { $start.ArgumentList.Add($argument) }
    } else {
        $start.FileName = if ($env:LARAVELDOTNET_BEANSTALKD_SERVER) { $env:LARAVELDOTNET_BEANSTALKD_SERVER } else { Join-Path ([Environment]::GetFolderPath('UserProfile')) '.cache/laraveldotnet/beanstalkd-1.13/beanstalkd' }
        foreach ($argument in @('-l', '127.0.0.1', '-p', "$port")) { $start.ArgumentList.Add($argument) }
    }
    $process = [Diagnostics.Process]::Start($start)
    $runtime = [pscustomobject]@{ Process = $process; Port = $port; Endpoint = "127.0.0.1:$port"; UsesWsl = $usesWsl; WslDistribution = $WslDistribution; StartedDistribution = $startedDistribution; PidFile = $pidFile; Output = $process.StandardOutput.ReadToEndAsync(); Error = $process.StandardError.ReadToEndAsync() }
    try {
        $deadline = [DateTime]::UtcNow.AddSeconds(20)
        while ([DateTime]::UtcNow -lt $deadline) {
            if ($process.HasExited) { throw "Beanstalkd exited during startup. Run tools/setup-beanstalkd-reference.ps1 first. $($runtime.Error.GetAwaiter().GetResult())" }
            $client = [Net.Sockets.TcpClient]::new()
            try {
                [void]$client.ConnectAsync('127.0.0.1', $port).WaitAsync([TimeSpan]::FromMilliseconds(250)).GetAwaiter().GetResult()
                $client.ReceiveTimeout = 1000; $stream = $client.GetStream(); $stream.Write([Text.Encoding]::ASCII.GetBytes("stats`r`n"))
                $header = [byte[]]::new(3); $stream.ReadExactly($header)
                if ([Text.Encoding]::ASCII.GetString($header) -ceq 'OK ') { return $runtime }
            } catch { } finally { $client.Dispose() }
            Start-Sleep -Milliseconds 100
        }
        throw 'Beanstalkd startup timed out.'
    } catch { Stop-LaravelBeanstalkdTestServer $runtime; throw }
}

function Stop-LaravelBeanstalkdTestServer {
    param($Runtime)
    if (!$Runtime) { return }
    try {
        if ($Runtime.UsesWsl) {
            if ($Runtime.PidFile -notmatch '^/tmp/laravel-beanstalkd-[a-f0-9]{32}\.pid$') { throw 'Unexpected owned Beanstalkd PID path.' }
            if ($Runtime.Port -lt 1 -or $Runtime.Port -gt 65535) { throw 'Unexpected owned Beanstalkd port.' }
            $cleanup = @'
set -eu
pidfile="$1"
if [ -f "$pidfile" ]; then
    owned_pid=$(cat "$pidfile")
    case "$owned_pid" in ''|*[!0-9]*) exit 1;; esac
    if [ -r "/proc/$owned_pid/cmdline" ]; then
        command=$(tr '\000' ' ' < "/proc/$owned_pid/cmdline")
        expected="$HOME/.cache/laraveldotnet/beanstalkd-1.13/beanstalkd -l 127.0.0.1 -p $2 "
        test "$command" = "$expected" || exit 1
        kill -TERM "$owned_pid"
    fi
    rm -f -- "$pidfile"
fi
'@
            $stop = [Diagnostics.ProcessStartInfo]::new('wsl.exe'); $stop.UseShellExecute = $false; $stop.CreateNoWindow = $true
            foreach ($argument in @('-d', $Runtime.WslDistribution, '--exec', 'timeout', '3', 'sh', '-lc', $cleanup, 'beanstalkd-stop', $Runtime.PidFile, "$($Runtime.Port)")) { $stop.ArgumentList.Add($argument) }
            $cleanupProcess = [Diagnostics.Process]::Start($stop)
            try {
                if (!$cleanupProcess.WaitForExit(5000)) { $cleanupProcess.Kill($true); $cleanupProcess.WaitForExit(); throw 'Owned Beanstalkd cleanup timed out.' }
                if ($cleanupProcess.ExitCode -ne 0) { throw 'Owned Beanstalkd PID did not match its expected executable/port.' }
            } finally { $cleanupProcess.Dispose() }
        }
    } finally {
        try {
            if (!$Runtime.Process.HasExited -and !$Runtime.Process.WaitForExit(3000)) { $Runtime.Process.Kill($true); $Runtime.Process.WaitForExit() }
        } finally {
            $Runtime.Process.Dispose()
            if ($Runtime.UsesWsl -and $Runtime.StartedDistribution) {
                wsl.exe --terminate $Runtime.WslDistribution | Out-Null
                $remaining = @((wsl.exe --list --running --quiet) | ForEach-Object { ($_ -replace "`0", '').Trim() } | Where-Object { $_ })
                if ($remaining.Count -eq 0) { wsl.exe --shutdown }
            }
        }
    }
}
