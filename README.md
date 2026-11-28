# SANAD CAD · سند كاد — Open-Source 3D CAD, BIM & GPU PBR Studio

<p align="center">
  <img src="assets/sanadcad_icon.png" alt="SANAD CAD Icon" width="140" />
</p>

<p align="center">
  <strong>ENGINEERING WITHOUT LIMITS · هندسة بلا حدود</strong>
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

---

## About SANAD CAD · ما هو مشروع سند كاد؟

**English:** **SANAD CAD** *(formerly CadSketch Studio)* is a high-performance, open-source **3D CAD, BIM, Parametric Modeling, GPU Compute, and Physically Based Rendering (PBR / Path Tracing)** platform for Windows, built on **.NET 8 LTS (C# 12 + AVX2 SIMD)** and **Direct3D 11 / 12 + HLSL Shader Model 5.0**. It combines the intuitive direct-modeling speed of SketchUp, the drafting precision of AutoCAD, procedural node workflows inspired by Blender/Grasshopper, BIM intelligence, and an AI-native HTTP/MCP bridge inside a single self-contained native application.

**العربية:** **سند كاد (SANAD CAD)** هو منصة هندسية احترافية مفتوحة المصدر للرسم والتصميم الهندسي ثلاثي الأبعاد (**CAD**)، ونمذجة معلومات المباني (**BIM**)، والنمذجة البارامترية والإجرائية، والرندر الفيزيائي الفوري وتتبع الأشعة على كرت الشاشة (**Direct3D 11 / 12 + HLSL**) على نظام ويندوز باستخدام **.NET 8 LTS**. يجمع البرنامج في ملف تنفيذي واحد خفيف وسريع بين:
- سهولة النمذجة المباشرة والسحب والدفع،
- دقة الرسم الهندسي والمعماري وجداول الكميات،
- قوة المعالجة المتوازية على كرت الشاشة (**GPU-First Compute**)،
- وبروتوكول ذكاء اصطناعي مدمج (**AI Bridge & MCP**) للرسم والأتمتة الفورية.

---

## Help Us Build SANAD CAD · ساهم معنا في بناء سند كاد

We invite **volunteer engineers, C#/.NET developers, HLSL/DirectX 12 & WebGPU programmers, CAD/BIM specialists, UI/UX designers, and technical writers** worldwide to help shape the future of open-source engineering software!

- **Start Here / ابدأ من هنا:** Browse [`good first issue`](https://github.com/SANADCAD/SANADCAD/issues?q=is%3Aopen+label%3A%22good+first+issue%22) or [`help wanted`](https://github.com/SANADCAD/SANADCAD/issues?q=is%3Aopen+label%3A%22help+wanted%22).
- **Contribution Guide / دليل المساهمة:** Read [CONTRIBUTING.md](./CONTRIBUTING.md) (`Fork → Clone → Build → Branch → Test → PR`) and [PLUGINS_GUIDE.md](./PLUGINS_GUIDE.md).
- **نرحب بجميع المطورين والمهندسين المتطوعين من كل أنحاء العالم** للمساهمة في محركات الهندسة (`B-Rep / OCCT`)، الـ `BIM`، كرت الشاشة (`DXR / WebGPU`)، واجهات العقد (`Node Editor`)، والاختبارات والتوثيق.

---

## Screenshots & GPU Renders · لقطات حقيقية من الواجهة والرندر

| Modeling Viewport · نافذة النمذجة | Architectural GPU PBR Render · رندر معماري | Product Path-Traced Study · دراسة خامات |
| :---: | :---: | :---: |
| <img src="examples/studio-interface.png" alt="SANAD CAD Viewport" width="280" /> | <img src="examples/architecture-render.png" alt="Architecture Render" width="280" /> | <img src="pro-examples/product-studio-render.png" alt="Product Studio Render" width="280" /> |

---

## Why SANAD CAD? Competitive Edge & Measured Performance · المزايا والتنافسية

### 1. Where SANAD CAD Stands Against Industry Tools · موقع البرنامج مقارنةً بالبرامج الهندسية
| Capability · الميزة | SANAD CAD (`v2.5.1`) | Typical Free/OSS Alternatives | Notes · ملاحظات صادقة |
|---|---|---|---|
| **Single-File Zero-Setup Binary** | **Yes** (`~83 MB` self-contained `SANADCAD.exe`) | Usually heavy installers + Python/DLLs | يشتغل مباشرة بدون تثبيت معقد |
| **Slope-Preserving Extrusion (`Shift + Push/Pull`)** | **Yes** (Live 3D preview + watertight check) | Often axis-locked or manual vertex edit | بثق الأسطح المائلة مع الحفاظ على زاوية الميل |
| **GPU-First Compute Geometry (`cs_5_0`)** | **Yes** (`Transform`, `RayPick`, `O(N+K)` `Clash`) | CPU-only in most lightweight CAD tools | نقل الحسابات الثقيلة لكرت الشاشة تلقائياً |
| **Built-In GPU PBR + Monte Carlo Path Tracer** | **Yes** (`4096 PCSS`, `SSR`, `SSAO`, `MIS`, `Denoise`) | Requires external plugins or separate apps | رندر حي وتتبع مسارات مدمج داخل نفس النافذة |
| **AI-Native HTTP & MCP Engineering Bridge** | **Yes** (`127.0.0.1:18765`, token-protected file ops) | Rare or third-party scripts | تكامل أصلي مع وكلاء الذكاء الاصطناعي والـ MCP |
| **Native External SDKs (`OCCT`, `ODA DWG`, `Cycles`)** | **Runtime Probe + Internal Fallback** | Full native SDKs when bundled | غير مدمجة افتراضياً؛ يعمل المحرك الداخلي كبديل موثق |

### 2. Measured Hardware Benchmarks · قياسات أداء حقيقية مقاسة
Measured on **NVIDIA GeForce RTX 3090 (23.8 GB VRAM)** & **8-Thread CPU** ([benchmark-report.txt](./validation/benchmark-report.txt) / `PerformanceMonitorWindow`):
- **1,000,000-Vertex Transform:** CPU Sequential `10.25 ms` | CPU Multi-Core AVX2 `2.51 ms` | **GPU Hardware Kernel (Timestamp): `0.053 ms`** (`Upload: 9.85 ms`, `Readback: 4.25 ms`, `MaxErr: 0.00001`).
- **500-Object Studio Scene Responsiveness:** Add rectangle `~5.9–7.8 ms` | Push/Pull `~1.9–2.7 ms` | Hover `~0.8–1.4 ms/frame` | Orbit `~0.06 ms/frame`.

---

## Capabilities at a Glance · القدرات والمحركات بالتفصيل

| Domain · المجال | English Summary | الملخص بالعربية |
|---|---|---|
| **CAD & Direct Modeling** | 2D/3D sketching, `HalfEdgeTopology` healing, Bidirectional & Slope-Preserving `Shift + Push/Pull`, `SolidBoolean`, `Fillet`, `Chamfer`, `Shell`, `Loft`, `Sweep` | رسم ثنائي وثلاثي الأبعاد، إصلاح الطوبولوجيا، بثق ثنائي الاتجاه ومائل، عمليات بوليان وتنعيم وحفر وتفريغ |
| **BIM & Documentation** | `Walls`, `Slabs`, `Stairs`, `Roofs`, `Columns`, `Beams`, `CurtainWalls`, `Railings`, `Levels`, `XREF` linked projects, CSV Quantity Takeoff, 2D Vector `PDF`/`SVG` Sheets | عناصر معمارية وإنشائية ذكية، ربط مشاريع خارجية `XREF`، حصر كميات `CSV`، ولوحات تنفيذية `PDF`/`SVG` |
| **GPU Compute & Memory** | Direct3D 11 `cs_5_0` (`Transform`, `Distances`, `RayPick`, `O(N+K)` `BroadPhaseClash`), `SoaPointCloud` (AVX2 + Floating Origin), `InstancedPrototypeGroup`, `VramMemoryManager` (LRU), D3D12 `DXR Tier 1.1` probe | حسابات متوازية على كرت الشاشة، تخزين SoA، تكرار مرجعي للمكونات، إدارة ذكية للـ VRAM، وفحص DXR |
| **PBR & Path Tracing** | Live Direct3D 11 PBR (`4096 PCSS` Shadows, `SSR`, `SSAO`, Beer-Lambert Water, `ACES`), Persistent GPU Monte Carlo Path Tracer (`BVH`, `MIS`, `Adaptive Sampling`, `Denoise`, `AOVs`) | عرض فيزيائي حي بظلال ناعمة وانعكاسات وانكسار ماء وزجاج، مع متتبع أشعة مونت كارلو وتقليل تشويش |
| **Procedural & AI/MCP** | `GeometryNodeGraph`, `MaterialNode`, `ModifierStack`, Local HTTP AI Bridge (`127.0.0.1:18765`), `MCP` stdio/HTTP server, Session Persistence & `Open Recent` | عقد هندسة وخامات ومعدّلات غير مدمرة، جسر ذكاء اصطناعي محلي مؤمّن بتوكن، وحفظ تلقائي للجلسة وآخر الملفات |
| **File Exchange** | `.cadsketch` (`v1–v5`), `STEP AP214`, `IFC`, `GLB/glTF`, `USDA`, `DAE (COLLADA)`, `OBJ+MTL`, `STL`, `3MF`, `DXF (ASCII)`, `PDF`, `SVG` | توافق كامل مع مشاريع `.cadsketch` القديمة وتبادل معياري مع برامج الهندسة والرندر والطباعة 3D |

---

## Quick Start (Build & Run) · البناء والتشغيل السريع

- **Requirements / المتطلبات:** Windows 10/11 (x64), [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), Direct3D 11 GPU (`Direct3D 12 / DXR` optional).
- **Build / البناء:**
  ```powershell
  powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
  ```
- **Verify / تشغيل الاختبارات:**
  ```powershell
  powershell -NoProfile -ExecutionPolicy Bypass -File .\verify.ps1
  powershell -NoProfile -ExecutionPolicy Bypass -File .\verify-gpu-studio.ps1 -AssemblyName SANADCAD.exe
  ```

---

## Documentation · خريطة التوثيق

- [USER_GUIDE.md](./USER_GUIDE.md) — **Beginner's Quick Start Guide (Arabic & English) · دليل المبتدئين**
- [BUILDING.md](./BUILDING.md) — **Developer Build & Run Guide · دليل البناء للمطورين**
- [ARCHITECTURE.md](./ARCHITECTURE.md) — **Modular Engine Architecture · التوثيق المعماري للمحركات**
- [DEVELOPMENT_COMPLETION_MATRIX.md](./DEVELOPMENT_COMPLETION_MATRIX.md) — **Honest Feature Matrix · مصفوفة اكتمال الميزات**
- [ROADMAP.md](./ROADMAP.md) — **Actionable Development Roadmap · خارطة التطوير**
- [PLUGINS_GUIDE.md](./PLUGINS_GUIDE.md) — **Plugins & Extensions Guide · دليل الإضافات**
- [CONTRIBUTING.md](./CONTRIBUTING.md) · [CONTRIBUTORS.md](./CONTRIBUTORS.md) · [SECURITY.md](./SECURITY.md) · [CODE_OF_CONDUCT.md](./CODE_OF_CONDUCT.md) · [CHANGELOG.md](./CHANGELOG.md) · [THIRD_PARTY_NOTICES.md](./THIRD_PARTY_NOTICES.md)

---

## Contributors · المساهمون

SANAD CAD is built by an open-source community under **GNU AGPL-3.0**. Every merged contributor is recognized in [CONTRIBUTORS.md](./CONTRIBUTORS.md) and in our release notes. Want to see your name there? Pick an open task in [Issues](https://github.com/SANADCAD/SANADCAD/issues) and open a Pull Request!

يُبنى **سند كاد** بجهود مجتمع المصادر المفتوحة تحت رخصة **AGPL-3.0**. يُوثَّق اسم كل مساهم تُدمج إضافاته في [CONTRIBUTORS.md](./CONTRIBUTORS.md) وفي ملاحظات الإصدارات.

---

## Contact, Updates & Support · الدعم والتحديثات والتواصل

- **Project Email / البريد الرسمي للمشروع:** `sanadcad@gmail.com`
- **Community, Ideas & Partnerships / المناقشات والشراكات:** [GitHub Discussions](https://github.com/SANADCAD/SANADCAD/discussions)
- **Bug Reports & Tasks / المهام والأخطاء:** [GitHub Issues](https://github.com/SANADCAD/SANADCAD/issues)
- **Security Disclosures / الإبلاغ الأمني الخاص:** [GitHub Security Advisories](https://github.com/SANADCAD/SANADCAD/security/advisories/new)
- **Release Alerts / متابعة التحديثات:** Click **Watch → Releases** at the top of the repository.
