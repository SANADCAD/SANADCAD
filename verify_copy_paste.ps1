[System.Reflection.Assembly]::LoadWithPartialName("PresentationCore") | Out-Null
[System.Reflection.Assembly]::LoadWithPartialName("PresentationFramework") | Out-Null
[System.Reflection.Assembly]::LoadWithPartialName("WindowsBase") | Out-Null
$asm = [System.Reflection.Assembly]::LoadFrom((Resolve-Path ".\CadSketch-Realism.exe").Path)
$ErrorActionPreference = "Stop"

function Check($cond, $msg) {
    if (-not $cond) { Write-Error "FAIL: $msg"; exit 1 }
    Write-Host "PASS: $msg" -ForegroundColor Green
}

# 1. Initialize MainWindow and Workspace
$editor = New-Object CadSketch.MainWindow
$ws = $editor.Workspace
$doc = $editor.Document

# 2. Create a Box
$box = [CadSketch.ModelIO]::Box("BaseBox", 0, 0, 0, 30, 20, 10, [System.Windows.Media.Colors]::LightGray)
$doc.Add($box)
Check ($doc.Items.Count -eq 1) "Initial box added to scene"

# 3. Select Top Face (Face 1)
$ws.Select(0, 1)
Check ($ws.Selected -eq 0 -and $ws.Face -eq 1) "Top face is selected (Selected=0, Face=1)"
Check ($ws.CanCopy) "Workspace.CanCopy is TRUE for selected face"

# 4. Copy via Ctrl+C shortcut
$copiedShortcut = $editor.ExecuteShortcut([System.Windows.Input.Key]::C, [System.Windows.Input.ModifierKeys]::Control)
Check ($copiedShortcut) "Ctrl+C shortcut executed successfully"
Check ($ws.CanPaste) "Workspace.CanPaste is TRUE after copying face"

# 5. Paste via Ctrl+V shortcut
$pastedShortcut = $editor.ExecuteShortcut([System.Windows.Input.Key]::V, [System.Windows.Input.ModifierKeys]::Control)
Check ($pastedShortcut) "Ctrl+V shortcut executed successfully"
Check ($doc.Items.Count -eq 2) "New model created in scene from pasted face (Total items: 2)"

$pastedModel = $doc.Items[1]
Check ($pastedModel.Faces.Count -eq 1) "Pasted model has 1 face (surface profile)"
$expectedArea = $box.FaceArea(1)
$actualArea = $pastedModel.FaceArea(0)
Check ([Math]::Abs($actualArea - $expectedArea) -lt 0.01) "Pasted face area matches source face ($actualArea vs $expectedArea)"
Check ($ws.Selected -eq 1 -and $ws.Face -eq 0) "Pasted face is automatically selected for immediate manipulation"

# 6. Extrude the pasted face
$ws.ApplyExtrusion(15.0)
$extrudedPasted = $doc.Items[1]
Check ($extrudedPasted.IsClosed()) "Extruding pasted face creates a 100% closed watertight solid"
$vol = [Math]::Abs([CadSketch.MeshHealth]::Volume($extrudedPasted))
$expectedVol = $expectedArea * 15.0
Check ([Math]::Abs($vol - $expectedVol) -lt 1.0) "Extruded solid volume matches area * height ($vol vs $expectedVol)"

# 7. Test Copy and Paste of Entire Object
$ws.Select(0, -1)
Check ($ws.Face -eq -1) "Whole object selected"
$editor.ExecuteShortcut([System.Windows.Input.Key]::C, [System.Windows.Input.ModifierKeys]::Control) | Out-Null
$editor.ExecuteShortcut([System.Windows.Input.Key]::V, [System.Windows.Input.ModifierKeys]::Control) | Out-Null
Check ($doc.Items.Count -eq 3) "Pasting whole object created 3rd item"
$pastedObj = $doc.Items[2]
Check ($pastedObj.IsClosed()) "Pasted object is closed solid identical to source"

# 8. Test Duplicate (Ctrl+D) on Face
$ws.Select(0, 1) # select face on original box
$editor.ExecuteShortcut([System.Windows.Input.Key]::D, [System.Windows.Input.ModifierKeys]::Control) | Out-Null
Check ($doc.Items.Count -eq 4) "Ctrl+D on face duplicates the face as a new profile (Total: 4)"
$dupFace = $doc.Items[3]
Check ($dupFace.Faces.Count -eq 1) "Duplicated face has 1 face profile"

Write-Host "`nSUCCESS: All Face & Object Copy, Paste (Ctrl+C, Ctrl+V) and Duplicate (Ctrl+D) tests passed!" -ForegroundColor Cyan
