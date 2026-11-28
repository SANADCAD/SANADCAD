# Architecture Overview — SANAD CAD

SANAD CAD uses a **Modular Hybrid Architecture** on `.NET 8 LTS` (`net8.0-windows`, C# 12) combining CPU AVX2 SIMD precision, Direct3D 11/12 native COM VTable interop, and HLSL Shader Model 5.0 compute & graphics shaders.

## Core Subsystems

1. **Geometry & Analytical Modeling**
   - `Geometry.cs`, `HalfEdgeTopology.cs`, `ExtrusionKernel.cs`, `FaceSubdivision.cs`, `SolidBoolean.cs`, `SolidCraftModeling.cs`, `OpenCascadeBridge.cs`
   - Maintains FP64 exact coordinates, `HalfEdgeTopology` healing, persistent face IDs, and `X`-sorted sweep-line subdivision.
2. **GPU-First Compute & Unified Scene Memory**
   - `GpuGeometryCompute.cs` + `GeometryCompute.hlsl` (`CSTransformVertices`, `CSBatchDistances`, `CSBatchRayPick`, `CSBroadPhaseClash` `O(N+K)`).
   - `ComputeScheduler.cs` + `SoaGeometryBuffer.cs` (Floating Origin + AVX2 SIMD + CPU/GPU auto-routing).
   - `UnifiedSceneBuffers.cs` (`UnifiedSceneBufferCache`, `InstancedPrototypeGroup`, `VramMemoryManager` LRU Out-of-Core).
3. **Real-Time PBR & Monte Carlo Path Tracing**
   - `D3D11PbrEngine.cs` + `Studio.hlsl` (4096 PCSS shadows, SSR, SSAO, Beer-Lambert water, ACES).
   - `GpuPathTracer.cs` + `PathTracerCompute.hlsl` (BVH, MIS, Adaptive Sampling, Denoise, AOVs, Persistent Scene Hash).
   - `Dx12RayTracingEngine.cs` (D3D12 device, command queue, fence, DXR Tier 1.1 capability probe).
4. **BIM, Parametric Nodes & Documentation**
   - `BimArchitecture.cs`, `ParametricCore.cs` (`GeometryNodeGraph`), `MaterialProfiles.cs` (`MaterialNode`), `ModifierStack.cs`, `DocumentationSheets.cs` (`PDF`/`SVG`/`CSV`), `SceneGraph.cs` (`XREF`).
5. **AI Bridge, MCP & Security**
   - `AiAgentBridge.cs` (`127.0.0.1:18765` HTTP + `ai-bridge/inbox/` + `--ai` CLI), `McpAndValidation.cs`, `SecurityAndStability.cs` (Path traversal, XXE, atomic writes, NaN sanitizer).
