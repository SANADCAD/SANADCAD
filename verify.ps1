param([string]$AssemblyName = 'SANADCAD.exe')
$ErrorActionPreference = 'Stop'

$localDotnetDir = Join-Path $env:USERPROFILE '.dotnet'
$localDotnetExe = Join-Path $localDotnetDir 'dotnet.exe'
$dotnetExe = if (Test-Path $localDotnetExe) { $localDotnetExe } else { 'dotnet' }
if (Test-Path $localDotnetExe) { $env:DOTNET_ROOT = $localDotnetDir }

$hostDll = Join-Path $PSScriptRoot 'bin\Release\net8.0-windows\win-x64\SANADCAD.dll'
if (-not (Test-Path $hostDll)) { throw "Missing .NET 8 build output: $hostDll. Run .\build.ps1 first." }

$reportDir = Join-Path $PSScriptRoot 'validation'
if (-not (Test-Path $reportDir)) { New-Item -ItemType Directory -Path $reportDir | Out-Null }
$reportPath = Join-Path $reportDir 'verify-latest-report.txt'
$logLines = New-Object System.Collections.Generic.List[string]
$logLines.Add("=== CadSketch Pro .NET 8 Verification Report (" + (Get-Date -Format "yyyy-MM-dd HH:mm:ss") + ") ===")
$logLines.Add("Runtime: .NET 8 LTS (net8.0-windows) | Assembly: $AssemblyName")

function Run-Net8Verifier([string]$Name, [string]$SourceFile) {
  $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
  $dir = Join-Path $tempRoot ("CadNet8Verify-" + $Name + "-" + [Guid]::NewGuid().ToString('N'))
  New-Item -ItemType Directory -Path $dir | Out-Null
  try {
    $csproj = @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0-windows</TargetFramework>
    <UseWPF>true</UseWPF>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <AssemblyName>$Name</AssemblyName>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$SourceFile" />
    <Reference Include="SANADCAD"><HintPath>$hostDll</HintPath></Reference>
  </ItemGroup>
</Project>
"@
    $projPath = Join-Path $dir ($Name + '.csproj')
    Set-Content -LiteralPath $projPath -Value $csproj -Encoding UTF8
    $outDir = Join-Path $dir 'out'
    & $dotnetExe build $projPath -c Release -o $outDir --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "$Name build failed" }
    $valSrc = Join-Path $PSScriptRoot 'validation'
    if (Test-Path $valSrc) { Copy-Item -LiteralPath $valSrc -Destination (Join-Path $outDir 'validation') -Recurse -Force }
    $exe = Join-Path $outDir ($Name + '.exe')
    $prevPref = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $lines = & $exe 2>&1
    $code = $LASTEXITCODE
    $ErrorActionPreference = $prevPref
    $lines | ForEach-Object { Write-Output $_; $logLines.Add([string]$_) }
    if ($code -ne 0) { throw "$Name failed (exit $code)" }
  }
  finally {
    if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($dir)) -eq $tempRoot.TrimEnd('\')) {
      Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction SilentlyContinue
    }
  }
}

try {
  Run-Net8Verifier 'Verify' (Join-Path $PSScriptRoot 'Verify.cs')
  Run-Net8Verifier 'ProVerify' (Join-Path $PSScriptRoot 'ProVerify.cs')
  Run-Net8Verifier 'MasterUpgradeVerify' (Join-Path $PSScriptRoot 'MasterUpgradeVerify.cs')

  $logLines.Add("=== ALL .NET 8 VERIFICATION SUITES PASSED ===")
  Set-Content -LiteralPath $reportPath -Value $logLines -Encoding UTF8
} finally {
  # Enforce strict single-binary rule: always clean up temporary verifier EXEs
  foreach ($tmpExe in @('Verify.exe', 'ProVerify.exe', 'MasterUpgradeVerify.exe')) {
    $p = Join-Path $PSScriptRoot $tmpExe
    if (Test-Path $p) { Remove-Item -LiteralPath $p -Force -ErrorAction SilentlyContinue }
  }
}
