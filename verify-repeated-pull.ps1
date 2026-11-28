param([string]$AssemblyPath=(Join-Path $PSScriptRoot 'CadSketch-Realism.exe'),[string]$ModelPath)
$ErrorActionPreference='Stop'
$assembly=(Resolve-Path -LiteralPath $AssemblyPath).ProviderPath
$testDirectory=Join-Path ([System.IO.Path]::GetTempPath()) ('CadSketch-RepeatedPull-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testDirectory | Out-Null
$assemblyCopy=Join-Path $testDirectory ([System.IO.Path]::GetFileName($assembly))
Copy-Item -LiteralPath $assembly -Destination $assemblyCopy
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs=@('System.dll','System.Core.dll','System.Xaml.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll') | ForEach-Object {'/reference:'+(Join-Path $framework $_)}
& (Join-Path $framework 'csc.exe') /nologo /target:exe /out:"$testDirectory\RepeatedPullVerify.exe" /reference:"$assemblyCopy" $refs "$PSScriptRoot\RepeatedPullVerify.cs"
if($LASTEXITCODE -ne 0){throw 'Repeated Push/Pull verification build failed'}
if($ModelPath){& "$testDirectory\RepeatedPullVerify.exe" (Resolve-Path -LiteralPath $ModelPath).ProviderPath}else{& "$testDirectory\RepeatedPullVerify.exe"}
if($LASTEXITCODE -ne 0){throw 'Repeated Push/Pull verification failed'}
