# Developer Build & Run Guide — SANAD CAD

## Prerequisites
- Windows 10 or Windows 11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (`8.0.x`)
- Windows 10/11 system `d3dcompiler_47.dll` (included in Windows) and a Direct3D 11-capable GPU

## Clean-Clone Build
```powershell
git clone https://github.com/YOUR_USERNAME/sanad-cad.git
cd sanad-cad
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```
This compiles all 13 HLSL shaders (`vs_4_0`, `ps_4_0`, `cs_5_0`) and publishes the single self-contained executable `SANADCAD.exe` in the repository root.

## Running Automated Verification
```powershell
# Core geometry, CAD/BIM exchange, and Master Roadmap suites
powershell -NoProfile -ExecutionPolicy Bypass -File .\verify.ps1

# Direct3D 11 GPU PBR & Path Tracer suite (requires hardware GPU)
powershell -NoProfile -ExecutionPolicy Bypass -File .\verify-gpu-studio.ps1 -AssemblyName SANADCAD.exe
```

## Sample Projects for Testing
- [examples/architecture.cadsketch](./examples/architecture.cadsketch) — Basic architectural massing
- [examples/material-studio.cadsketch](./examples/material-studio.cadsketch) — Glazed ceramic, glass, oak, and stone PBR study
- [examples/ModernVilla_Realism.cadsketch](./examples/ModernVilla_Realism.cadsketch) — Multi-material villa scene
- [pro-examples/printable-vase.cadsketch](./pro-examples/printable-vase.cadsketch) — 3D printing STL/3MF sample
