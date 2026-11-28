# CLAUDE.md — Claude Code Instructions for CadSketch Pro · GPU Studio

Read and strictly follow **[AGENTS.md](./AGENTS.md)** in this repository root before making any code edits, builds, or 3D drawings.

## Critical Summary of Rules in `AGENTS.md`:
1. **STRICT Single Canonical Executable (NON-NEGOTIABLE):** Every modification MUST update and overwrite **`C:\Users\wael\Desktop\cad\CadSketch-Studio.exe`** via `.\build.ps1`. **NEVER** create a new `.exe` file or side-by-side fork (`CadSketch-MaterialStudio.exe`, `CadSketch-Realism.exe`, etc.), and delete any temporary test `.exe` immediately after verification. Stop running `CadSketch*` processes before building, verify, then relaunch `CadSketch-Studio.exe`.
2. **User Communication:** Always reply concisely in **Arabic** (unless asked otherwise) with clickable `[File.cs](file:///c:/Users/wael/Desktop/cad/File.cs)` links.
3. **Compiler & Shell Constraints:**
   - `build.ps1` publishes `CadSketch-Studio.csproj` on **`.NET 8 LTS` (`net8.0-windows`, C# 12, `PublishSingleFile=true`)** using `%USERPROFILE%\.dotnet\dotnet.exe` or `dotnet`.
   - `Studio.hlsl` (`vs_4_0`/`ps_4_0`), `GeometryCompute.hlsl` (`cs_5_0`), and `PathTracerCompute.hlsl` (`cs_5_0`) compile automatically via `d3dcompiler_47.dll`. Keep `ddx`/`ddy` outside divergent branches.
   - Register any new `.cs` file in `CadSketch-Studio.csproj`.
   - In Windows PowerShell 5.1, chain commands with `; if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }` (never `&&`).
4. **Live 3D AI Drawing & Visual Self-Check (`AiAgentBridge`):**
   - `CadSketch-Studio.exe` hosts a zero-setup HTTP bridge at `http://127.0.0.1:18765` (`GET /state`, `GET /help`, `POST /draw`, `GET /render.png?w=1600&h=900&samples=32`), plus file-drop `ai-bridge/inbox/` and CLI `--ai`.
   - Coordinate system is **Right-Handed Z-Up** (`Z = 0` is ground). After drawing via `POST /draw`, always fetch `GET /render.png`, visually inspect the rendered PNG, fix any alignment issues, and enable `GPULIVE`.
5. **Mandatory Verification:** Run both `.\verify.ps1` and `.\verify-gpu-studio.ps1 -AssemblyName CadSketch-Studio.exe` after code changes.
