param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) { throw 'Missing .NET Framework x64 compiler.' }

$test = Join-Path $OutputDirectory 'PsdReaderTests.exe'
& $csc /nologo /optimize+ /platform:x64 /target:exe "/out:$test" "$PSScriptRoot\Source\PsdReader.cs" "$PSScriptRoot\tests\PsdReaderTests.cs"
if ($LASTEXITCODE) { throw 'Could not compile PSD reader tests.' }
& $test
if ($LASTEXITCODE) { throw 'PSD reader tests failed.' }

& "$PSScriptRoot\Source\build.cmd"
if ($LASTEXITCODE) { throw 'Could not compile ItemExport.exe.' }
