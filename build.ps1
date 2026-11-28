param([string]$OutputName="SANADCAD.exe")
$ErrorActionPreference = 'Stop'

# Locate .NET 8 SDK (local %USERPROFILE%\.dotnet or system PATH)
$localDotnetDir = Join-Path $env:USERPROFILE '.dotnet'
$localDotnetExe = Join-Path $localDotnetDir 'dotnet.exe'
$dotnetExe = if (Test-Path $localDotnetExe) { $localDotnetExe } else { 'dotnet' }
if (Test-Path $localDotnetExe) {
 $env:DOTNET_ROOT = $localDotnetDir
 if ([Environment]::GetEnvironmentVariable('DOTNET_ROOT', 'User') -ne $localDotnetDir) {
  [Environment]::SetEnvironmentVariable('DOTNET_ROOT', $localDotnetDir, 'User')
 }
 $uPath = [Environment]::GetEnvironmentVariable('Path', 'User')
 if ([string]::IsNullOrEmpty($uPath) -or ($uPath -notlike "*$localDotnetDir*")) {
  [Environment]::SetEnvironmentVariable('Path', ($localDotnetDir + ';' + $uPath).TrimEnd(';'), 'User')
 }
}

$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$pubDir = Join-Path $tempRoot ('CadStudioNet8Pub-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $pubDir | Out-Null
try {
 & $dotnetExe publish (Join-Path $PSScriptRoot 'SANADCAD.csproj') -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o $pubDir --nologo
 if ($LASTEXITCODE -ne 0) { throw '.NET 8 publish failed' }
 $builtExe = Join-Path $pubDir 'SANADCAD.exe'
 if (-not (Test-Path $builtExe)) { throw 'Expected SANADCAD.exe not found in publish output' }
 Copy-Item -LiteralPath $builtExe -Destination (Join-Path $PSScriptRoot $OutputName) -Force
} finally {
 if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($pubDir)) -eq $tempRoot.TrimEnd('\')) {
  Remove-Item -LiteralPath $pubDir -Recurse -Force -ErrorAction SilentlyContinue
 }
}
