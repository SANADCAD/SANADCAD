param([string]$AssemblyName='CadSketch-Realism.exe',[switch]$Images)
$ErrorActionPreference='Stop'
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs=@('System.dll','System.Core.dll','System.Xaml.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll') | ForEach-Object {'/reference:'+(Join-Path $framework $_)}
$dir=Join-Path $env:TEMP ('CadSketchDepth-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir | Out-Null
try {
 Copy-Item -LiteralPath (Join-Path $PSScriptRoot $AssemblyName) -Destination (Join-Path $dir $AssemblyName)
 & (Join-Path $framework 'csc.exe') /nologo /target:exe /out:"$dir\DepthVerify.exe" /reference:"$dir\$AssemblyName" $refs "$PSScriptRoot\DepthVerify.cs"
 if($LASTEXITCODE -ne 0){throw 'Depth verification build failed'}
 if($Images){& "$dir\DepthVerify.exe" (Join-Path $PSScriptRoot 'validation-output')}else{& "$dir\DepthVerify.exe"}
 if($LASTEXITCODE -ne 0){throw 'Depth verification failed'}
} finally { Remove-Item -LiteralPath $dir -Recurse -Force }
