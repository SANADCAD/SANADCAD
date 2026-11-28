param([string]$AssemblyName='CadSketch-Realism.exe')
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs = @('System.dll','System.Core.dll','System.Xaml.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll') | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
$dir = Join-Path $env:TEMP ('CadSketchMaterialVerify-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir | Out-Null
try {
 Copy-Item -LiteralPath (Join-Path $PSScriptRoot $AssemblyName) -Destination (Join-Path $dir $AssemblyName)
 & (Join-Path $framework 'csc.exe') /nologo /target:exe /out:"$dir\MaterialRenderVerify.exe" /reference:"$dir\$AssemblyName" $refs "$PSScriptRoot\MaterialRenderVerify.cs"
 if ($LASTEXITCODE -ne 0) { throw 'Verification build failed' }
 & "$dir\MaterialRenderVerify.exe"
 if ($LASTEXITCODE -ne 0) { throw 'Material and render verification failed' }
} finally { Remove-Item -LiteralPath $dir -Recurse -Force }
