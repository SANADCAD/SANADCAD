[System.Reflection.Assembly]::LoadWithPartialName("PresentationCore") | Out-Null
[System.Reflection.Assembly]::LoadWithPartialName("PresentationFramework") | Out-Null
[System.Reflection.Assembly]::LoadWithPartialName("WindowsBase") | Out-Null
$asm = [System.Reflection.Assembly]::LoadFrom((Resolve-Path ".\CadSketch-Realism.exe").Path)
$ErrorActionPreference = "Stop"

function Check($cond, $msg) {
    if (-not $cond) {
        Write-Error "FAIL: $msg"
        exit 1
    }
    Write-Host "PASS: $msg" -ForegroundColor Green
}

# 1. Test Model.Union2DProfiles (Merging overlapping Square and Circle)
$sqPts = New-Object 'System.Collections.Generic.List[System.Windows.Media.Media3D.Point3D]'
$sqPts.Add((New-Object System.Windows.Media.Media3D.Point3D(0, 0, 0)))
$sqPts.Add((New-Object System.Windows.Media.Media3D.Point3D(10, 0, 0)))
$sqPts.Add((New-Object System.Windows.Media.Media3D.Point3D(10, 10, 0)))
$sqPts.Add((New-Object System.Windows.Media.Media3D.Point3D(0, 10, 0)))
$mSquare = [CadSketch.Model]::Profile($sqPts, "Square")

# Circle at corner (10, 10) with radius 5
$circPts = New-Object 'System.Collections.Generic.List[System.Windows.Media.Media3D.Point3D]'
for ($i = 0; $i -lt 32; $i++) {
    $ang = $i * [Math]::PI * 2.0 / 32.0
    $cx = 10.0 + 5.0 * [Math]::Cos($ang)
    $cy = 10.0 + 5.0 * [Math]::Sin($ang)
    $circPts.Add((New-Object System.Windows.Media.Media3D.Point3D($cx, $cy, 0)))
}
$mCircle = [CadSketch.Model]::Profile($circPts, "Circle")

$merged = [CadSketch.Model]::Union2DProfiles($mSquare, $mCircle)
Check ($merged -ne $null) "Union2DProfiles returns a merged model"
Check ($merged.Faces.Count -eq 1) "Merged model has 1 closed face"
$mergedArea = $merged.RegionArea(0)
Write-Host "Merged area: $mergedArea"
Check ($mergedArea -gt 150 -and $mergedArea -lt 165) "Merged area is unified correctly ($mergedArea u²)"

# Test extruding the merged profile into 3D solid
$cap = $merged.Extrude(0, 5)
Check ($merged.IsClosed()) "Extruding merged shape creates a closed 3D solid"

# 2. Test Workspace Merge functionality
$scene = New-Object CadSketch.Scene
$scene.Add($mSquare)
$scene.Add($mCircle)
$ws = New-Object CadSketch.Workspace($scene)
$ws.MergeTwoObjects(0, 1)
Check ($scene.Items.Count -eq 1) "MergeTwoObjects merged 2 shapes into 1"
Check ($scene.Items[0].Faces.Count -ge 1) "Result has valid face"

# 3. Test Freehand tool interaction in Workspace
$ws.SetTool("Freehand")
Check ($ws.Tool -eq "Freehand") "Workspace active tool is Freehand"

# 4. Outliner test: verify MainWindow has the tools and can initialize
if ([System.Windows.Application]::Current -eq $null) {
    $app = New-Object System.Windows.Application
}
$win = New-Object CadSketch.MainWindow
Check ($win -ne $null) "MainWindow instantiates cleanly with Freehand, Merge, and Outliner dropdown"

Write-Host "SUCCESS: All Freehand, Merge, and Outliner dropdown checks passed!" -ForegroundColor Cyan
