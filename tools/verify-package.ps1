#requires -Version 7.3
param([ValidateSet('Full', 'Windows', 'Beanstalkd', 'LinuxQueues')][string] $Profile = 'Full')
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = Join-Path $PSScriptRoot '..'
$outputDir = [IO.Directory]::CreateTempSubdirectory('laravel-package-')
try {
    dotnet pack (Join-Path $root 'src/LaravelDotnet/LaravelDotnet.csproj') --configuration Release --no-build --no-restore --output $outputDir.FullName
    $packages = @($outputDir.GetFiles('*.nupkg'))
    $colormath = (Get-Content (Join-Path $PSScriptRoot 'upstream.json') -Raw | ConvertFrom-Json -AsHashtable).dependencies.colormath
    if ((Get-FileHash (Join-Path $root 'LICENSE.colormath.md')).Hash -ine $colormath.license.sha256) { throw 'The colormath notice differs from its pinned MIT source.' }
    $wcwidth = (Get-Content (Join-Path $PSScriptRoot 'upstream.json') -Raw | ConvertFrom-Json -AsHashtable).dependencies.wcwidth
    if ((Get-FileHash (Join-Path $root 'LICENSE.wcwidth.md')).Hash -ine $wcwidth.license.sha256) { throw 'The wcwidth notice differs from its pinned MIT source.' }
    $termwind = (Get-Content (Join-Path $PSScriptRoot 'upstream.json') -Raw | ConvertFrom-Json -AsHashtable).dependencies.termwind
    if ((Get-FileHash (Join-Path $root 'LICENSE.termwind.md')).Hash -ine $termwind.license.sha256) { throw 'The Termwind notice differs from its pinned MIT source.' }
    if ($packages.Count -ne 1) { throw 'Expected one framework package.' }
    $zip = [IO.Compression.ZipFile]::OpenRead($packages[0].FullName)
    try {
        $redisNotice = $zip.GetEntry('LICENSE.redis-client.md')
        if (!$redisNotice) { throw 'The package is missing the Redis client notice.' }
        $redisStream = $redisNotice.Open()
        try { $redisHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($redisStream)) } finally { $redisStream.Dispose() }
        if ($redisHash -ne (Get-FileHash (Join-Path $root 'LICENSE.redis-client.md')).Hash) { throw 'The packaged Redis client notice differs from the repository.' }
        foreach ($name in 'LICENSE', 'LICENSE.laravel.md', 'LICENSE.symfony.md', 'LICENSE.colormath.md', 'LICENSE.wcwidth.md', 'LICENSE.doctrine.md', 'LICENSE.unicode.md', 'LICENSE.timelib.md', 'LICENSE.egulias.md', 'LICENSE.icu.md', 'LICENSE.libmagic.md', 'LICENSE.libgnurx.md', 'LICENSE.avifinfo.md', 'LICENSE.pcre.md', 'LICENSE.php.md', 'LICENSE.zend.md', 'LICENSE.tcl.md', 'LICENSE.portable-ascii.md', 'LICENSE.icu-runtime.md', 'LICENSE.hashing.md', 'LICENSE.aws-sdk.md', 'LICENSE.uri.md', 'LICENSE.markdig.md', 'LICENSE.commonmark.md', 'LICENSE.carbon.md', 'LICENSE.termwind.md', 'third-party/libgnurx-source.zip', 'README.md') {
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
        if ($metadata.license.type -ne 'expression' -or $metadata.license.InnerText -ne 'MIT AND Unicode-3.0 AND BSD-2-Clause AND BSD-3-Clause AND LGPL-2.1-or-later AND PHP-3.01 AND Zend-2.0 AND TCL AND Apache-2.0' -or $metadata.readme -ne 'README.md') {
            throw 'The package must declare all component licenses and its embedded README.'
        }
    } finally { $zip.Dispose() }
    Write-Output 'Verified the package license metadata, license notices, corresponding source, and the README.'
    & (Join-Path $PSScriptRoot 'verify-package-consumer.ps1') -PackageDirectory $outputDir.FullName -Version $metadata.version -Profile $Profile
} finally {
    $target = [IO.Path]::GetFullPath($outputDir.FullName)
    $temporaryRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    if ([IO.Path]::GetDirectoryName($target) -ne $temporaryRoot -or !$outputDir.Name.StartsWith('laravel-package-', [StringComparison]::Ordinal)) {
        throw 'Package cleanup target is outside the expected temporary directory.'
    }
    Remove-Item -LiteralPath $target -Recurse -Force
}
