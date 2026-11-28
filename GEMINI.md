# GEMINI.md â€” Gemini & Google AI Agent Instructions for CadSketch Pro Â· GPU Studio

Read and strictly follow **[AGENTS.md](./AGENTS.md)** in this workspace root at the start of every task.

## Key Operating Standards:
- **STRICT Single Executable Rule (NON-NEGOTIABLE):** **`C:\Users\wael\Desktop\cad\SANADCAD.exe`** is the **ONLY** `.exe` allowed in this repository. Every modification MUST update and overwrite this exact file via `.\build.ps1`. **NEVER** create a new `.exe` file or side-by-side fork (and delete any temporary test `.exe` immediately after running). Always stop `CadSketch*` before building, verify, and relaunch `SANADCAD.exe`.
- **Language & Links:** Respond concisely in **Arabic** with clickable `file:///c:/Users/wael/Desktop/cad/...` links.
- **.NET 8 LTS & PowerShell 5.1:** `build.ps1` publishes `SANADCAD.csproj` targeting `net8.0-windows` (`C# 12`, `PublishSingleFile=true`, Hardware `SIMD/AVX2`, `System.Text.Json`, plus 13 embedded HLSL `vs_4_0`/`ps_4_0`/`cs_5_0` shaders via `d3dcompiler_47.dll`). Do not use `&&` in Windows PowerShell 5.1.
- **Live 3D Drawing Bridge (`http://127.0.0.1:18765`):** Use `GET /state`, `POST /draw` (UTF-8 DSL / Arabic / English / Python), and `GET /render.png?w=1600&h=900&samples=32` (Right-Handed Z-Up coordinates), visually inspect the rendered PNG, and enable `GPULIVE`.

