#requires -Version 7.3
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = Join-Path $PSScriptRoot '..'
$outputDir = [IO.Directory]::CreateTempSubdirectory('laravel-package-')
try {
    dotnet pack (Join-Path $root 'src/LaravelDotnet/LaravelDotnet.csproj') --configuration Release --no-build --no-restore --output $outputDir.FullName
    $packages = @($outputDir.GetFiles('*.nupkg'))
    if ($packages.Count -ne 1) { throw 'Expected one framework package.' }
    $zip = [IO.Compression.ZipFile]::OpenRead($packages[0].FullName)
    try {
        foreach ($name in 'LICENSE', 'LICENSE.laravel.md', 'LICENSE.symfony.md', 'LICENSE.doctrine.md', 'LICENSE.unicode.md', 'LICENSE.timelib.md', 'LICENSE.egulias.md', 'LICENSE.icu.md', 'README.md') {
            $entry = $zip.GetEntry($name)
            if (!$entry) { throw "The package is missing $name." }
            $stream = $entry.Open()
            try { $actual = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
            finally { $stream.Dispose() }
            if ($actual -ne (Get-FileHash (Join-Path $root $name)).Hash) { throw "The packaged $name differs from the repository." }
        }
        $reader = [IO.StreamReader]::new($zip.GetEntry('LaravelDotnet.nuspec').Open())
        try { $metadata = ([xml]$reader.ReadToEnd()).package.metadata }
        finally { $reader.Dispose() }
        if ($metadata.license.type -ne 'expression' -or $metadata.license.InnerText -ne 'MIT AND Unicode-3.0' -or $metadata.readme -ne 'README.md') {
            throw 'The package must declare MIT AND Unicode-3.0 and its embedded README.'
        }
    } finally { $zip.Dispose() }
    Write-Output 'Verified the package license metadata, license notices, and the README.'
} finally {
    foreach ($file in $outputDir.EnumerateFiles()) { $file.Delete() }
    $outputDir.Delete()
}
