# Architecture Overview — SANAD CAD · البنية المعمارية

## English
SANAD CAD uses a **Modular Hybrid Architecture** on `.NET 8 LTS` (`net8.0-windows`, C# 12) combining CPU AVX2 SIMD precision, Direct3D 11/12 native COM VTable interop, and HLSL Shader Model 5.0 compute & graphics shaders.

### Core Subsystems
1. **Geometry & Analytical Modeling:** `Geometry.cs`, `HalfEdgeTopology.cs`, `ExtrusionKernel.cs`, `FaceSubdivision.cs`, `SolidBoolean.cs`, `SolidCraftModeling.cs`, `OpenCascadeBridge.cs` (FP64 coordinates, `HalfEdgeTopology` healing, persistent face IDs, `X`-sorted sweep-line subdivision).
2. **GPU-First Compute & Unified Scene Memory:** `GpuGeometryCompute.cs` + `GeometryCompute.hlsl` (`CSTransformVertices`, `CSBatchDistances`, `CSBatchRayPick`, `O(N+K)` `CSBroadPhaseClash`), `ComputeScheduler.cs` + `SoaGeometryBuffer.cs` (Floating Origin + AVX2 SIMD), `UnifiedSceneBuffers.cs` (`UnifiedSceneBufferCache`, `InstancedPrototypeGroup`, `VramMemoryManager` LRU Out-of-Core).
3. **Real-Time PBR & Monte Carlo Path Tracing:** `D3D11PbrEngine.cs` + `Studio.hlsl` (4096 PCSS shadows, SSR, SSAO, Beer-Lambert water, ACES), `GpuPathTracer.cs` + `PathTracerCompute.hlsl` (BVH, MIS, Adaptive Sampling, Denoise, AOVs, Persistent Scene Hash), `Dx12RayTracingEngine.cs` (D3D12 device, command queue, fence, DXR Tier 1.1 capability probe).
4. **BIM, Parametric Nodes & Documentation:** `BimArchitecture.cs`, `ParametricCore.cs` (`GeometryNodeGraph`), `MaterialProfiles.cs` (`MaterialNode`), `ModifierStack.cs`, `DocumentationSheets.cs` (`PDF`/`SVG`/`CSV`), `SceneGraph.cs` (`XREF`).
5. **AI Bridge, MCP & Security:** `AiAgentBridge.cs` (`127.0.0.1:18765` HTTP + `./ai-bridge/inbox/` + `--ai` CLI), `McpAndValidation.cs`, `SecurityAndStability.cs` (Path traversal block, XXE prohibition, atomic writes, NaN sanitizer, mandatory session token on sensitive file ops).

---

## العربية — النظرة المعمارية للمحركات
يعتمد **سند كاد** بنية هجينة معيارية على **`.NET 8 LTS`** تجمع بين دقة المعالج (`FP64` + `AVX2 SIMD`) والاتصال المباشر بـ **Direct3D 11/12** وشيدرات **HLSL (`cs_5_0` / `vs_4_0` / `ps_4_0`)**:
1. **النواة الهندسية:** إحداثيات `FP64` دقيقة، طوبولوجيا `Half-Edge` لإصلاح الأجسام، وبثق ثنائي الاتجاه ومائل (`Shift + Push/Pull`).
2. **محرك GPU Compute والذاكرة الموحدة:** تحويل الرؤوس والتقاط الأشعة وكشف التعارض المضغوط `O(N+K)` على كرت الشاشة، مع ذاكرة موحدة وتكرار مرجعي (`Instancing`) وإدارة ميزانية `VRAM` (`LRU Out-of-Core`).
3. **محرك الرندر وتتبع الأشعة:** عرض فيزيائي حي `D3D11 PBR` + متتبع مسارات ضوئية دائم `GpuPathTracer` + فحص قدرات `DirectX 12 DXR Tier 1.1`.
4. **الـ BIM والعقد الإجرائية واللوحات:** جدران وأعمدة وكمرات وواجهات زجاجية وحصر كميات `CSV` ولوحات `PDF/SVG` وربط `XREF`.
5. **جسر الذكاء الاصطناعي والأمان:** خادم محلي معزول على `127.0.0.1:18765` وبروتوكول `MCP` مع توكن جلسة إلزامي للعمليات الحساسة وحماية من اجتياز المسارات و`XXE`.
