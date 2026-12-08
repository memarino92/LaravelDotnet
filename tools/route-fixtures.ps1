#requires -Version 7.3
param([switch] $Check, [string] $Php = 'php')
& (Join-Path $PSScriptRoot 'fixtures.ps1') -Suite route-uri -Check:$Check -Php $Php
