param([string]$AssemblyName='CadSketch-Realism.exe')
$ErrorActionPreference='Stop'
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs=@('System.dll','System.Core.dll','System.Xaml.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll') | ForEach-Object {'/reference:'+(Join-Path $framework $_)}
& (Join-Path $framework 'csc.exe') /nologo /target:exe /out:"$PSScriptRoot\SnapOriginVerify.exe" /reference:"$PSScriptRoot\$AssemblyName" $refs "$PSScriptRoot\SnapOriginVerify.cs"
if($LASTEXITCODE -ne 0){throw 'Origin verification build failed'}
& "$PSScriptRoot\SnapOriginVerify.exe"
if($LASTEXITCODE -ne 0){throw 'Origin verification failed'}
