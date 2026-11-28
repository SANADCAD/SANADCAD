Read and strictly follow [AGENTS.md](../AGENTS.md) in the repository root.

- **Single Canonical Binary:** `CadSketch-Studio.exe` built by `build.ps1`. Do not create or keep secondary `.exe` forks.
- **Language:** Reply concisely in Arabic with clickable `file:///c:/Users/wael/Desktop/cad/...` links.
- **Compiler:** Strict C# 5.0 (`csc.exe` v4.0.30319) + HLSL SM 4.0 (`Studio.hlsl`). No C# 6+ syntax (`$"..."`, `?.`, `out var`, `nameof`, `=>` members).
- **Verification:** Run `.\verify.ps1` and `.\verify-gpu-studio.ps1 -AssemblyName CadSketch-Studio.exe` after edits.
- **Live 3D AI Bridge:** Draw and inspect via `http://127.0.0.1:18765` (`/state`, `/draw`, `/render.png`, Z-Up coordinates).
