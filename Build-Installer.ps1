param([string]$InnoCompiler = 'ISCC.exe')

$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'Build.ps1') -OutputDirectory (Join-Path $PSScriptRoot 'bin\release-app')
& $InnoCompiler (Join-Path $PSScriptRoot 'installer\AeroDock.iss')
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
