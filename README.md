# SANAD CAD — Open-Source 3D CAD, BIM & GPU PBR Studio

<p align="center">
  <img src="assets/sanadcad_icon.png" alt="SANAD CAD Icon" width="140" />
</p>

<p align="center">
  <strong>ENGINEERING WITHOUT LIMITS · سند كاد</strong>
</p>

<p align="center">
  <a href="https://github.com/SANADCAD/SANADCAD/releases/latest">
    <img src="https://img.shields.io/badge/Download_SANAD_CAD-v2.5.1_(Windows_x64)-0078D4?style=for-the-badge&logo=windows" alt="Download SANAD CAD v2.5.1" />
  </a>
  <a href="https://github.com/SANADCAD/SANADCAD/actions">
    <img src="https://img.shields.io/github/actions/workflow/status/SANADCAD/SANADCAD/ci-build-test.yml?style=for-the-badge&label=CI%20Build" alt="CI Build" />
  </a>
  <a href="./LICENSE">
    <img src="https://img.shields.io/badge/License-AGPL--3.0-blue?style=for-the-badge" alt="License: AGPL-3.0" />
  </a>
  <a href="https://sanadcad.github.io/SANADCAD/">
    <img src="https://img.shields.io/badge/Website-GitHub_Pages-10B981?style=for-the-badge" alt="Website" />
  </a>
  <a href="https://github.com/SANADCAD/SANADCAD/discussions">
    <img src="https://img.shields.io/badge/Community-Discussions-8B5CF6?style=for-the-badge" alt="Discussions" />
  </a>
</p>

**SANAD CAD** *(formerly CadSketch Studio)* is a high-performance Windows 3D CAD, BIM, Parametric Modeling, and Direct3D 11/12 GPU PBR & Path Tracing application built on **.NET 8 LTS (C# 12 + AVX2 SIMD)** and **HLSL Shader Model 5.0** — licensed under **GNU AGPL-3.0**.

## Help Us Build SANAD CAD

We invite **volunteer engineers, C#/.NET developers, HLSL/DirectX 12 & WebGPU programmers, CAD/BIM specialists, UI/UX designers, and technical writers** worldwide to join us in building a truly open-source, high-performance engineering platform!

- **Start Here:** Browse [`good first issue`](https://github.com/SANADCAD/SANADCAD/issues?q=is%3Aopen+label%3A%22good+first+issue%22) or [`help wanted`](https://github.com/SANADCAD/SANADCAD/issues?q=is%3Aopen+label%3A%22help+wanted%22) tasks.
- **Workflow:** Read [CONTRIBUTING.md](./CONTRIBUTING.md) (`Fork → Clone → Build → Branch → Test → PR`) and [PLUGINS_GUIDE.md](./PLUGINS_GUIDE.md).
- **ساهم معنا في بناء SANAD CAD:** نرحب بجميع المطورين والمهندسين المتطوعين من كل أنحاء العالم للمساهمة في تطوير محركات الهندسة، الـ BIM، كرت الشاشة (`Direct3D 12 / DXR / WebGPU`)، الذكاء الاصطناعي، والاختبارات. راجع [دليل المساهمة](./CONTRIBUTING.md) والمهام المفتوحة للبدء!

---

## Screenshots & GPU Renders

| Modeling Viewport | Architectural GPU PBR Render | Product Path-Traced Study |
| :---: | :---: | :---: |
| <img src="examples/studio-interface.png" alt="SANAD CAD Viewport" width="280" /> | <img src="examples/architecture-render.png" alt="Architecture Render" width="280" /> | <img src="pro-examples/product-studio-render.png" alt="Product Studio Render" width="280" /> |

---

## المميزات الرئيسية (العربية)

- **نمذجة هندسية مباشرة ومعمارية (CAD / BIM):**
  - رسم ثنائي وثلاثي الأبعاد (`Line`, `Rectangle`, `Circle`, `Arc`, `Bezier`, `Spline`, `Text3D`) مع نظام التقاط واستنتاج دقيق (`Snapping & Inference`).
  - بثق ثنائي الاتجاه (`Bidirectional Push/Pull`) مع دعم البثق المائل عبر `Shift + Push/Pull`، وعمليات المجسمات الصلبة (`SolidBoolean`, `Fillet`, `Chamfer`, `Shell`, `Loft`, `Sweep`).
  - عناصر **BIM** ذكية (`Walls`, `Slabs`, `Stairs`, `Roofs`, `Columns`, `Beams`, `CurtainWalls`, `Railings`, `Levels`)، جداول حصر الكميات (`CSV`)، وربط المشاريع الخارجية (`XREF`)، ولوحات تنفيذية (`PDF / SVG`).
  - **الاحتفاظ بالجلسة (`Session Persistence`)** وقائمة **`File → Open Recent`** وبيئات العمل (`2D CAD`, `3D Modeling`, `BIM Architecture`, `GPU Render Studio`).
  - **توافق كامل** مع جميع ملفات `.cadsketch` السابقة (الإصدارات `1–5`).
- **محرك GPU Compute والرندر الفيزيائي:**
  - حسابات هندسية متوازية على كرت الشاشة (`CSTransformVertices`, `CSBatchDistances`, `CSBatchRayPick`, `CSBroadPhaseClash` بتعقيد ذاكرة `O(N+K)`).
  - رندر حي فوري (`Direct3D 11 PBR`: ظلال `4096 PCSS`, `SSR`, `SSAO`, انكسار الماء والزجاج، `ACES Tone Mapping`).
  - تتبع مسارات ضوئية (`GPU Monte Carlo Path Tracer`) مع `BVH`، `Adaptive Sampling`، `Denoising`، وفحص قدرات **DirectX 12 DXR** (`Tier 1.1`).
- **الذكاء الاصطناعي والأتمتة (`AI Bridge & MCP`):**
  - خادم محلي آمن على `http://127.0.0.1:18765` (`/state`, `/draw`, `/mcp`, `/render.png`) ومجلد أوامر حي `ai-bridge/inbox/`.

---

## Key Features (English)

- **CAD / BIM & Parametric Modeling:** Direct modeling, bidirectional & slope-preserving `Shift + Push/Pull`, `HalfEdgeTopology` healing, `SolidBoolean`, `GeometryNodeGraph`, `MaterialNode` graphs, `BIM Families`, `XREF` linking, and `PDF/SVG` construction sheets.
- **GPU-First Compute & Rendering:** D3D11 Compute Shaders (`cs_5_0`), `UnifiedSceneBufferCache`, `InstancedPrototypeGroup`, `VramMemoryManager` (LRU Out-of-Core), Hardware GPU Timestamp benchmarks, live Direct3D 11 PBR viewport, and GPU Monte Carlo Path Tracing.
- **File Exchange:** Native `.cadsketch` (`v1–v5`), `STEP AP214`, `IFC`, `GLB/glTF`, `USDA`, `DAE (COLLADA)`, `OBJ+MTL`, `STL`, `3MF`, `DXF (ASCII)`, `PDF`, `SVG`.

---

## Quick Start (Build & Run)

- **Requirements:** Windows 10/11 (x64), [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), Direct3D 11 GPU (Direct3D 12 / DXR optional).
- **Build:**
  ```powershell
  powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
  ```
- **Verify:**
  ```powershell
  powershell -NoProfile -ExecutionPolicy Bypass -File .\verify.ps1
  powershell -NoProfile -ExecutionPolicy Bypass -File .\verify-gpu-studio.ps1 -AssemblyName SANADCAD.exe
  ```

## Documentation
- [USER_GUIDE.md](./USER_GUIDE.md) — **Beginner's Quick Start Guide (Arabic & English)**
- [BUILDING.md](./BUILDING.md) — Clean-repo build & developer setup guide
- [ARCHITECTURE.md](./ARCHITECTURE.md) — Modular engine architecture (Geometry, GPU, PBR, BIM, AI/MCP)
- [DEVELOPMENT_COMPLETION_MATRIX.md](./DEVELOPMENT_COMPLETION_MATRIX.md) — Honest feature status (`VERIFIED` / `TESTED` / `PARTIAL` / `BLOCKED`)
- [ROADMAP.md](./ROADMAP.md) — Actionable community development tasks
- [CONTRIBUTING.md](./CONTRIBUTING.md) · [CONTRIBUTORS.md](./CONTRIBUTORS.md) · [PLUGINS_GUIDE.md](./PLUGINS_GUIDE.md) · [SECURITY.md](./SECURITY.md) · [CODE_OF_CONDUCT.md](./CODE_OF_CONDUCT.md) · [CHANGELOG.md](./CHANGELOG.md) · [THIRD_PARTY_NOTICES.md](./THIRD_PARTY_NOTICES.md)

## Contributors

SANAD CAD is built by an open-source community under **AGPL-3.0**. Every merged contributor is recognized in [CONTRIBUTORS.md](./CONTRIBUTORS.md) and in our release notes. Want to see your name there? Pick an open task in [Issues](https://github.com/SANADCAD/SANADCAD/issues) and open a Pull Request!

---

## Capabilities at a Glance

| Domain | Implemented Engines & Capabilities |
|---|---|
| **CAD & Direct Modeling** | 2D/3D sketching, `HalfEdgeTopology` healing, Bidirectional & Slope-Preserving `Shift + Push/Pull`, `SolidBoolean`, `Fillet`, `Chamfer`, `Shell`, `Loft`, `Sweep` |
| **BIM & Documentation** | `Walls`, `Slabs`, `Stairs`, `Roofs`, `Columns`, `Beams`, `CurtainWalls`, `Railings`, `Levels`, `XREF` linked projects, CSV Quantity Takeoff, 2D Vector `PDF`/`SVG` Sheets |
| **GPU Compute & Memory** | Direct3D 11 `cs_5_0` (`Transform`, `Distances`, `RayPick`, `O(N+K)` `BroadPhaseClash`), `SoaPointCloud` (AVX2 + Floating Origin), `InstancedPrototypeGroup`, `VramMemoryManager` (LRU), D3D12 `DXR Tier 1.1` probe |
| **PBR & Path Tracing** | Live Direct3D 11 PBR (`4096 PCSS` Shadows, `SSR`, `SSAO`, Beer-Lambert Water, `ACES`), Persistent GPU Monte Carlo Path Tracer (`BVH`, `MIS`, `Adaptive Sampling`, `Denoise`, `AOVs`) |
| **Procedural & AI/MCP** | `GeometryNodeGraph`, `MaterialNode`, `ModifierStack`, Local HTTP AI Bridge (`127.0.0.1:18765`), `MCP` stdio/HTTP server, Session Persistence & `Open Recent` |
| **File Exchange** | `.cadsketch` (`v1–v5`), `STEP AP214`, `IFC`, `GLB/glTF`, `USDA`, `DAE (COLLADA)`, `OBJ+MTL`, `STL`, `3MF`, `DXF (ASCII)`, `PDF`, `SVG` |

---

## الدعم والتحديثات والتواصل (Contact, Updates & Support)

نرحب بجميع المطورين والمهندسين والمهتمين للمساهمة أو متابعة التحديثات أو تقديم الدعم لتطوير **SANAD CAD**:

- **البريد الرسمي للمشروع (Project Email):** `sanadcad@gmail.com`
- **مناقشات المجتمع والأفكار والشراكات:** [GitHub Discussions](https://github.com/SANADCAD/SANADCAD/discussions)
- **الإبلاغ عن الأخطاء أو المساهمة البرمجية:** [GitHub Issues](https://github.com/SANADCAD/SANADCAD/issues) (ابدأ بمهام `good first issue`)
- **الإبلاغ الخاص عن الثغرات الأمنية:** [GitHub Security Advisories](https://github.com/SANADCAD/SANADCAD/security/advisories/new)
- **متابعة الإصدارات والتحديثات:** اضغط **Watch → Releases** أعلى الصفحة ليصلك إشعار فوري عند صدور أي نسخة جديدة.
