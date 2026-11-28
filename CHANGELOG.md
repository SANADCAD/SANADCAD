# Changelog — SANAD CAD

All notable changes follow [Semantic Versioning](https://semver.org/).

## [2.5.1] — 2026-11-28 (Security & Privacy Hardened Release)
### Security & Privacy
- **Mandatory AI Bridge Auth for Sensitive Ops:** Enforced `X-CadSketch-Token` (CSPRNG session token or `CADSKETCH_API_TOKEN`) on `SAVE`, `EXPORT`, `XREF`, `FLOORPLAN`, `SHEET`, and `RENDER path=` requests in `AiAgentBridge.cs`.
- **Supply-Chain Hardening:** Pinned all GitHub Actions in `.github/workflows/*.yml` to full 40-char Commit SHAs and required `HOSTINGER_SSH_KNOWN_HOSTS` verification.
- **Clean History & Privacy:** Removed personal developer paths, old logo assets, and precompiled `.cso` artifacts.

## [2.5.0] — 2026-11-28 (SANAD CAD Open-Source Release Prep)
### Added
- **Rebranded Identity:** Renamed application branding, window titles, and product metadata to **SANAD CAD**, with custom multi-resolution icon (`assets/sanadcad.ico`, `assets/sanadcad_icon.png`), while maintaining 100% `.cadsketch` v1–v5 compatibility.
- **Session Persistence & Open Recent:** Automatic session restore (`last_session.json` + `last_session.cadsketch`) and `File → Open Recent` menu (`recent_files.json`).
- **Workspace Presets:** `2D CAD`, `3D Modeling`, `BIM Architecture`, and `GPU Render Studio` presets in `Window`.
- **Open-Source Governance & CI/CD:** Added `LICENSE` (proposed AGPL-3.0 draft), `THIRD_PARTY_NOTICES.md`, `CONTRIBUTING.md`, `SECURITY.md`, `CODE_OF_CONDUCT.md`, `ARCHITECTURE.md`, `BUILDING.md`, `ROADMAP.md`, `.gitattributes` (Git LFS), Dependabot, Issue/PR templates, `CODEOWNERS`, and GitHub Actions workflows (CI, Release, Hostinger VPS Web Deploy).

### Changed
- **O(N + K) GPU Broad-Phase Clash:** Replaced `N×N` clash buffer in `GeometryCompute.hlsl` with X-sorted Sweep-and-Prune + compact pair output via `InterlockedAdd`.
- **GPU Picking & Timestamp Queries:** Wired `BatchRayPickGpu` into `Workspace.HitSurfaceDirectRay` (`>= 512` faces) and added `D3D11_QUERY_TIMESTAMP` hardware kernel timing in `GpuGeometryCompute.cs` and `PerformanceMonitorWindow.cs`.
- **Modernized HTTP Client:** Replaced obsolete `WebRequest.Create` in `McpAndValidation.cs` with `HttpClient`.

## [2.4.0] — Precision Push/Pull & GPU Studio
- Bidirectional & slope-preserving `Shift + Push/Pull`, `HalfEdgeTopology`, `D3D11PbrEngine`, `GpuPathTracer`, and `AiAgentBridge`.
