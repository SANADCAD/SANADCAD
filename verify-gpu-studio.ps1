param([string]$AssemblyName='SANADCAD.exe',[switch]$Images)
$ErrorActionPreference='Stop'

$localDotnetDir = Join-Path $env:USERPROFILE '.dotnet'
$localDotnetExe = Join-Path $localDotnetDir 'dotnet.exe'
$dotnetExe = if (Test-Path $localDotnetExe) { $localDotnetExe } else { 'dotnet' }
if (Test-Path $localDotnetExe) { $env:DOTNET_ROOT = $localDotnetDir }

$hostDll = Join-Path $PSScriptRoot 'bin\Release\net8.0-windows\win-x64\SANADCAD.dll'
if (-not (Test-Path $hostDll)) { throw "Missing .NET 8 build output: $hostDll. Run .\build.ps1 first." }

$tempRoot=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$dir=Join-Path $tempRoot ('CadGpuVerifyNet8-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir | Out-Null
try {
 $csproj = @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0-windows</TargetFramework>
    <UseWPF>true</UseWPF>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <AssemblyName>GpuStudioVerify</AssemblyName>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$(Join-Path $PSScriptRoot 'GpuStudioVerify.cs')" />
    <Reference Include="SANADCAD"><HintPath>$hostDll</HintPath></Reference>
  </ItemGroup>
</Project>
"@
 $projPath = Join-Path $dir 'GpuStudioVerify.csproj'
 Set-Content -LiteralPath $projPath -Value $csproj -Encoding UTF8
 $outDir = Join-Path $dir 'out'
 & $dotnetExe build $projPath -c Release -o $outDir --nologo -v q
 if($LASTEXITCODE -ne 0){throw 'GPU verification build failed'}
 $runner=Join-Path $outDir 'GpuStudioVerify.exe'
 if($Images){& $runner $PSScriptRoot '-Images'}else{& $runner $PSScriptRoot}
 if($LASTEXITCODE -ne 0){throw 'GPU verification failed'}
} finally {
 if([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($dir)) -eq $tempRoot.TrimEnd('\')){Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction SilentlyContinue}
}
