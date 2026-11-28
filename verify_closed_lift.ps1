[System.Reflection.Assembly]::LoadWithPartialName("PresentationCore") | Out-Null
[System.Reflection.Assembly]::LoadWithPartialName("PresentationFramework") | Out-Null
[System.Reflection.Assembly]::LoadWithPartialName("WindowsBase") | Out-Null
$asm = [System.Reflection.Assembly]::LoadFrom((Resolve-Path ".\CadSketch-Realism.exe").Path)
$ErrorActionPreference = "Stop"

function Check($cond, $msg) {
    if (-not $cond) { Write-Error "FAIL: $msg"; exit 1 }
    Write-Host "PASS: $msg" -ForegroundColor Green
}

# 1. Base Box
$box = [CadSketch.ModelIO]::Box("Rectangle 1", 0, 0, 0, 20, 20, 10, [System.Windows.Media.Colors]::Silver)

# 2. Circle on top face
$circle = [CadSketch.ModelIO]::Circle((New-Object System.Windows.Media.Media3D.Point3D(20, 20, 10)), (New-Object System.Windows.Media.Media3D.Vector3D(1, 0, 0)), (New-Object System.Windows.Media.Media3D.Vector3D(0, 1, 0)), 5)

$scene = New-Object CadSketch.Scene
$scene.Add($box)
$scene.Add($circle)
$ws = New-Object CadSketch.Workspace($scene)

$topFace = 1
$ws.MergeTwoFacesOrObjects(0, $topFace, 1, 0)
Check ($scene.Items.Count -eq 1) "Circle merged and removed from scene"

# 3. ApplyExtrusion via Workspace
$ws.Select(0, $ws.Face)
$ws.ApplyExtrusion(5.0)

$lifted = $scene.Items[0]
Check ($lifted -ne $null) "Lifted model exists"
Check ($lifted.IsClosed()) "Lifted model is 100% CLOSED WATERTIGHT SOLID"

# Check downward faces at Z=10 (the bottom face under the overhanging circle)
$overhangBottomFaces = 0
$overhangBottomArea = 0.0
for ($f = 0; $f -lt $lifted.Faces.Count; $f++) {
    $n = $lifted.Normal($f)
    if ($n.Z -lt -0.8) {
        $allZ10 = $true
        foreach ($v in $lifted.Faces[$f]) {
            if ([Math]::Abs($lifted.Vertices[$v].Z - 10.0) -gt 0.05) { $allZ10 = $false; break; }
        }
        if ($allZ10) {
            $overhangBottomFaces++
            $overhangBottomArea += $lifted.FaceArea($f)
        }
    }
}
Write-Host "Overhang bottom faces at Z=10: $overhangBottomFaces, Area=$overhangBottomArea mm²"
Check ($overhangBottomFaces -gt 0) "Bottom face under overhanging circle exists (count: $overhangBottomFaces)"
Check ([Math]::Abs($overhangBottomArea - 58.81) -lt 1.0) "Bottom face area under circle matches analytical overhang (~58.8 mm²)"

$rep = [CadSketch.MeshHealth]::Inspect($lifted)
Write-Host "Mesh Report: Shells=$($rep.Shells), BoundaryEdges=$($rep.BoundaryEdges), Printable=$($rep.Printable)"
Check ($rep.BoundaryEdges -eq 0) "Zero boundary edges (no open gaps)"
Check ($rep.NonManifoldEdges -eq 0) "Zero non-manifold edges"
Check ($rep.Printable) "Model is 100% printable solid"

Write-Host "`nSUCCESS: The overhanging circle has its bottom face and the side walls are cleanly welded!" -ForegroundColor Cyan
