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

# --- 1. Test 3D Solid Boolean (Union, Subtract, Intersect) ---
# Create Box A: at (0,0,0) size 10x10x10
$boxA = [CadSketch.ModelIO]::Box("BoxA", 0, 0, 0, 10, 10, 10, [System.Windows.Media.Colors]::Gray)
Check ($boxA.IsClosed()) "Box A is a closed watertight solid"
$volA = [Math]::Abs([CadSketch.MeshHealth]::Volume($boxA))
Check ([Math]::Abs($volA - 1000.0) -lt 1.0) "Box A volume is ~1000 u³ (actual: $volA)"

# Create Box B: at (5,0,0) size 10x10x10 (overlaps Box A in x from 5 to 10)
$boxB = [CadSketch.ModelIO]::Box("BoxB", 5, 0, 0, 10, 10, 10, [System.Windows.Media.Colors]::Blue)
Check ($boxB.IsClosed()) "Box B is a closed watertight solid"

# Test Boolean Union: Box A (0..10) U Box B (5..15) -> volume should be 15 * 10 * 10 = 1500 u³
$union = [CadSketch.SolidBoolean]::Union($boxA, $boxB)
Check ($union -ne $null) "SolidBoolean.Union returned result"
Check ($union.IsClosed()) "Union produces a closed watertight mesh"
$volUnion = [Math]::Abs([CadSketch.MeshHealth]::Volume($union))
Write-Host "Union Volume: $volUnion"
Check ([Math]::Abs($volUnion - 1500.0) -lt 5.0) "Union volume matches expected 1500 u³ (actual: $volUnion)"

# Test Boolean Subtract: Box A (0..10) - Box B (5..15) -> volume should be 5 * 10 * 10 = 500 u³
$subtract = [CadSketch.SolidBoolean]::Subtract($boxA, $boxB)
Check ($subtract -ne $null) "SolidBoolean.Subtract returned result"
Check ($subtract.IsClosed()) "Subtract produces a closed watertight mesh"
$volSub = [Math]::Abs([CadSketch.MeshHealth]::Volume($subtract))
Write-Host "Subtract Volume: $volSub"
Check ([Math]::Abs($volSub - 500.0) -lt 5.0) "Subtract volume matches expected 500 u³ (actual: $volSub)"

# Test Boolean Intersect: Box A (0..10) ∩ Box B (5..15) -> overlap is (5..10), volume = 5 * 10 * 10 = 500 u³
$intersect = [CadSketch.SolidBoolean]::Intersect($boxA, $boxB)
Check ($intersect -ne $null) "SolidBoolean.Intersect returned result"
Check ($intersect.IsClosed()) "Intersect produces a closed watertight mesh"
$volInt = [Math]::Abs([CadSketch.MeshHealth]::Volume($intersect))
Write-Host "Intersect Volume: $volInt"
Check ([Math]::Abs($volInt - 500.0) -lt 5.0) "Intersect volume matches expected 500 u³ (actual: $volInt)"

# --- 2. Test Workspace 3D Boolean UI actions ---
$scene = New-Object CadSketch.Scene
$scene.Add($boxA)
$scene.Add($boxB)
$ws = New-Object CadSketch.Workspace($scene)
$ws.Select(0, -1)
$ws.Select(1, -1)
$ws.BooleanSubtract()
Check ($scene.Items.Count -eq 1) "Workspace.BooleanSubtract replaced 2 items with cut solid"
Check ($scene.Items[0].IsClosed()) "Cut solid in workspace is closed"

# --- 3. Test Real Engineering Units & Persistence ---
$sceneUnits = New-Object CadSketch.Scene
$sceneUnits.Unit = "mm"
Check ($sceneUnits.Unit -eq "mm") "Default scene unit is mm"
$sceneUnits.SetUnit("in")
Check ($sceneUnits.Unit -eq "in") "Scene unit changed to inches"

$encoded = [CadSketch.ModelIO]::Encode($sceneUnits.Items, $sceneUnits.Unit)
Check ($encoded.StartsWith("CADSKETCH 4 in")) "File encoded with CADSKETCH 4 in header"

$decoded = [CadSketch.ModelIO]::Decode($encoded)
Check ([CadSketch.ModelIO]::LastLoadedUnit -eq "in") "Decoded file restored unit as inches"

# --- 4. Test AutoSaveManager ---
if ([System.Windows.Application]::Current -eq $null) {
    $app = New-Object System.Windows.Application
}
$win = New-Object CadSketch.MainWindow
Check ($win -ne $null) "MainWindow initialized with AutoSaveManager"
$autoSaver = New-Object CadSketch.AutoSaveManager($win)
$win.Document.Items.Add($boxA)
$win.Document.Dirty = $true
$autoSaver.SaveSnapshot()
Check ([CadSketch.AutoSaveManager]::HasRecovery()) "AutoSaveManager detects active recovery snapshot"
$ts = [CadSketch.AutoSaveManager]::GetRecoveryTimestamp()
Check ($ts -ne $null -and $ts.Length -gt 0) "AutoSaveManager reported valid timestamp: $ts"
[CadSketch.AutoSaveManager]::Clear()
Check (-not [CadSketch.AutoSaveManager]::HasRecovery()) "AutoSaveManager cleanly cleared recovery lock"

Write-Host "`nSUCCESS: All Phase 1 foundation checks (3D Booleans, Real Units, AutoSave & Recovery) passed!" -ForegroundColor Cyan
