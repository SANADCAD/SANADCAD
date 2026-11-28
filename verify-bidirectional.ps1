param([string]$AssemblyPath=(Join-Path $PSScriptRoot 'CadSketch-Realism.exe'))
$ErrorActionPreference='Stop'
$assembly=(Resolve-Path -LiteralPath $AssemblyPath).ProviderPath
$testDirectory=Join-Path ([System.IO.Path]::GetTempPath()) ('CadSketch-Bidirectional-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testDirectory | Out-Null
$assemblyCopy=Join-Path $testDirectory ([System.IO.Path]::GetFileName($assembly))
Copy-Item -LiteralPath $assembly -Destination $assemblyCopy
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs=@('System.dll','System.Core.dll','System.Xaml.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll') | ForEach-Object {'/reference:'+(Join-Path $framework $_)}
& (Join-Path $framework 'csc.exe') /nologo /target:exe /out:"$testDirectory\BidirectionalPullVerify.exe" /reference:"$assemblyCopy" $refs "$PSScriptRoot\BidirectionalPullVerify.cs"
if($LASTEXITCODE -ne 0){throw 'Bidirectional verification build failed'}
& "$testDirectory\BidirectionalPullVerify.exe"
if($LASTEXITCODE -ne 0){throw 'Bidirectional verification failed'}
