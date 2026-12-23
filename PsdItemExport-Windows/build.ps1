param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$test = Join-Path $OutputDirectory 'StrokeTests.exe'
& $csc /nologo /optimize+ /platform:x64 /target:exe "/out:$test" "$PSScriptRoot\..\Shared\PsdReader.cs" "$PSScriptRoot\Source\FastExport.cs" "$PSScriptRoot\tests\StrokeTests.cs"
if ($LASTEXITCODE) { throw 'Could not compile stroke tests.' }
& $test
if ($LASTEXITCODE) { throw 'Stroke tests failed.' }
