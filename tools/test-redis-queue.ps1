#requires -Version 7.3
param([string] $Filter = 'FullyQualifiedName~RedisQueue', [switch] $NoBuild, [switch] $ReferenceCheck, [string] $Php)
$PSBoundParameters['Filter'] = $Filter
& (Join-Path $PSScriptRoot 'test-port.ps1') @PSBoundParameters
