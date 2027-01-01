#requires -Version 7.3
param([string] $Report, [long] $Expected, [switch] $CheckMemory)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'test-result-verification.ps1')
if ($Report) {
    $result = Assert-LaravelTestReport -Path $Report
    if ($result.Passed -ne $Expected) { throw 'The large report count did not match.' }
    if ([GC]::GetGCMemoryInfo().TotalAvailableMemoryBytes -gt 96MB) { throw 'The report verifier did not run with the requested heap bound.' }
    Write-Output "Verified $Expected streaming results with $([math]::Round([GC]::GetGCMemoryInfo().TotalAvailableMemoryBytes / 1MB)) MiB available to the managed heap."
    return
}
$scratch = [IO.Directory]::CreateTempSubdirectory('laravel-trx-verifier-')
try {
    $path = Join-Path $scratch.FullName 'report.trx'
    $valid = '<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><Results><UnitTestResult outcome="Passed"><Output><StdOut>output</StdOut></Output></UnitTestResult></Results><ResultSummary outcome="Completed"><Counters total="1" executed="1" passed="1" failed="0" error="0" notExecuted="0"/><RunInfos><RunInfo outcome="Warning"/></RunInfos></ResultSummary></TestRun>'
    [IO.File]::WriteAllText($path, $valid)
    $result = Assert-LaravelTestReport -Path $path
    if ($result.Passed -ne 1 -or $result.Executed -ne 1) { throw 'The valid report was not accepted.' }
    $invalid = @(
        $valid.Replace('outcome="Passed"', 'outcome="Failed"'),
        $valid.Replace('outcome="Passed"', 'outcome="NotExecuted"'),
        $valid.Replace('outcome="Passed"', 'outcome="InProgress"'),
        $valid.Replace('outcome="Completed"', 'outcome="Aborted"'),
        $valid.Replace('failed="0"', 'failed="1"'),
        $valid.Replace('error="0"', 'error="1"'),
        $valid.Replace('notExecuted="0"', 'notExecuted="1"'),
        $valid.Replace('total="1"', 'total="2"'),
        $valid.Replace('executed="1"', 'executed="0"'),
        $valid.Replace('passed="1"', 'passed="2"'),
        $valid.Replace('passed="1"', 'passed="-1"'),
        $valid.Replace('passed="1"', 'passed="bad"'),
        $valid.Replace('passed="1"', 'passed="99999999999999999999999"'),
        $valid.Replace(' passed="1"', ''),
        $valid.Replace('<UnitTestResult outcome="Passed"><Output><StdOut>output</StdOut></Output></UnitTestResult>', ''),
        $valid.Replace('<Counters total="1" executed="1" passed="1" failed="0" error="0" notExecuted="0"/>', ''),
        $valid.Replace('</ResultSummary>', '<Counters total="1" executed="1" passed="1" failed="0"/></ResultSummary>'),
        $valid.Replace('</TestRun>', '<ResultSummary outcome="Completed"><Counters total="1" executed="1" passed="1" failed="0"/></ResultSummary></TestRun>'),
        $valid.Replace('</TestRun>', '<Results/></TestRun>'),
        $valid.Replace('<RunInfo outcome="Warning"/>', '<RunInfo outcome="Error"/>'),
        $valid.Replace('schemas/VisualStudio/TeamTest/2010', 'schemas/VisualStudio/TeamTest/foreign'),
        $valid.Replace('<UnitTestResult outcome=', '<UnitTestResult xmlns="urn:foreign" outcome='),
        $valid.Substring(0, $valid.Length - 7),
        ('<!DOCTYPE TestRun [<!ENTITY data "forbidden">]>' + $valid),
        '<wrong/>',
        ''
    )
    foreach ($xml in $invalid) {
        [IO.File]::WriteAllText($path, $xml)
        $rejected = $false
        try { Assert-LaravelTestReport -Path $path | Out-Null } catch { $rejected = $true }
        if (!$rejected) { throw "Invalid report was accepted: $xml" }
        # A rejected report must not retain an open file handle.
        $exclusive = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
        $exclusive.Dispose()
    }
    Write-Output "Verified streaming TRX acceptance, $($invalid.Count) rejection cases and report-handle cleanup."
    if ($CheckMemory) {
        $large = Join-Path $scratch.FullName 'large.trx'
        $writer = [IO.StreamWriter]::new($large, $false, [Text.UTF8Encoding]::new($false))
        try {
            $writer.Write('<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><Results>')
            $row = '<UnitTestResult outcome="Passed"><Output><StdOut>' + ('x' * 4096) + '</StdOut></Output></UnitTestResult>'
            for ($index = 0; $index -lt 16000; $index++) { $writer.Write($row) }
            $writer.Write('</Results><ResultSummary outcome="Completed"><Counters total="16000" executed="16000" passed="16000" failed="0"/></ResultSummary></TestRun>')
        } finally { $writer.Dispose() }
        $process = [Diagnostics.Process]::new(); $started = $false; $stdout = $null; $stderr = $null
        try {
            $process.StartInfo.FileName = (Get-Process -Id $PID).Path
            $process.StartInfo.UseShellExecute = $false; $process.StartInfo.CreateNoWindow = $true
            $process.StartInfo.RedirectStandardOutput = $true; $process.StartInfo.RedirectStandardError = $true
            $process.StartInfo.Environment['DOTNET_GCHeapHardLimit'] = '0x6000000'
            foreach ($argument in @('-NoProfile', '-File', $PSCommandPath, '-Report', $large, '-Expected', '16000')) { $process.StartInfo.ArgumentList.Add($argument) }
            $started = $process.Start()
            if (!$started) { throw 'The bounded verifier process did not start.' }
            $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
            if (!$process.WaitForExit(60000)) { throw 'The bounded verifier exceeded its 60-second deadline.' }
            $output = $stdout.GetAwaiter().GetResult(); $errors = $stderr.GetAwaiter().GetResult()
            if ($process.ExitCode -ne 0) { throw "Bounded verifier failed ($($process.ExitCode)): $errors$output" }
            Write-Output $output.TrimEnd()
        } finally {
            if ($started -and !$process.HasExited) { $process.Kill($true); $process.WaitForExit() }
            if ($stdout) { $null = $stdout.GetAwaiter().GetResult() }
            if ($stderr) { $null = $stderr.GetAwaiter().GetResult() }
            $process.Dispose()
        }
    }
} finally {
    foreach ($file in $scratch.EnumerateFiles()) { $file.Delete() }
    $scratch.Delete()
}
