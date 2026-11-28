# CLAUDE.md — AI Agent Instructions for SANAD CAD

Read and follow **[AGENTS.md](./AGENTS.md)** in this repository root before making code edits, builds, or 3D drawings.

## Summary of Rules:
1. **Single Canonical Executable:** `.\build.ps1` builds `./SANADCAD.exe` (`net8.0-windows`, C# 12, `PublishSingleFile=true`). Stop running `SANADCAD*` processes before building, run verification suites, and delete any temporary test `.exe` files.
2. **Compiler & HLSL:** `Studio.hlsl` (`vs_4_0`/`ps_4_0`), `GeometryCompute.hlsl` (`cs_5_0`), and `PathTracerCompute.hlsl` (`cs_5_0`) compile automatically via `d3dcompiler_47.dll`. Register new `.cs` files in `SANADCAD.csproj`.
3. **PowerShell 5.1:** Chain commands with `; if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }` (never `&&`).
4. **Live 3D AI Bridge:** `SANADCAD.exe` hosts an HTTP bridge at `http://127.0.0.1:18765` (`/state`, `/help`, `/draw`, `/mcp`, `/render.png`) in Right-Handed Z-Up coordinates (`Z = 0` ground).
5. **Verification:** Run `.\verify.ps1` and `.\verify-gpu-studio.ps1 -AssemblyName SANADCAD.exe` after code changes.
