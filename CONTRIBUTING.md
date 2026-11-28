# Contributing to SANAD CAD

Thank you for helping improve **SANAD CAD**!

## Development Rules
1. **Backward Compatibility:** Never break loading of `.cadsketch` files (versions `1–5`).
2. **No Mocks or Stubs:** Every UI button or engine feature must execute real logic and pass automated verification.
3. **Single Binary Policy (Local Build):** `.\build.ps1` produces `SANADCAD.exe` (`net8.0-windows`, self-contained). Do not leave temporary test `.exe` files in the repository root.
4. **PowerShell 5.1 & HLSL:** Compile all shaders cleanly via `SANADCAD.csproj` (`d3dcompiler_47.dll`). Compute `ddx`/`ddy` before any dynamic branching in `Studio.hlsl`.
5. **New C# Files:** Register any newly added `.cs` file in `<Compile Include="..." />` inside `SANADCAD.csproj`.

## Before Opening a Pull Request
Run both test suites from a clean build:
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\verify.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\verify-gpu-studio.ps1 -AssemblyName SANADCAD.exe
```
Describe what changed, which engines were touched, and include test output in your PR.
