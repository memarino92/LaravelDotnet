#requires -Version 7.3
param([string] $WslDistribution = 'Debian')
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$pin = Get-Content (Join-Path $PSScriptRoot 'beanstalkd-reference-runtime.json') -Raw | ConvertFrom-Json
if ($WslDistribution -notmatch '^[A-Za-z0-9._-]+$') { throw 'Invalid WSL distribution name.' }
# Fixed commands use the checked-in pin, never shell-interpolated user paths.
if ($pin.version -cne '1.13' -or $pin.sha256 -cne '26292dcdc0a7011d2f8ad968612f2cd8b2ef07687224876015399ae85e9e5263') { throw 'Review the Beanstalkd runtime pin before changing its build.' }
$script = @'
set -eu
root="$HOME/.cache/laraveldotnet"
mkdir -p "$root"
cd "$root"
curl --fail --location --max-time 60 --output beanstalkd-1.13.tar.gz https://github.com/beanstalkd/beanstalkd/archive/refs/tags/v1.13.tar.gz
printf '%s\n' '26292dcdc0a7011d2f8ad968612f2cd8b2ef07687224876015399ae85e9e5263  beanstalkd-1.13.tar.gz' | sha256sum --check --status
tar -xzf beanstalkd-1.13.tar.gz
cd beanstalkd-1.13
make clean
timeout 120 make -j1 USE_SYSTEMD=no
test "$(./beanstalkd -v)" = 'beanstalkd 1.13'
printf 'Installed pinned Beanstalkd 1.13 at %s/beanstalkd\n' "$PWD"
'@
if ($IsWindows) { wsl.exe -d $WslDistribution --exec sh -lc $script }
else { & sh -lc $script }
