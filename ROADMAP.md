# SANAD CAD Roadmap (Actionable Community Tasks)

This roadmap translates the architectural plan and [DEVELOPMENT_COMPLETION_MATRIX.md](./DEVELOPMENT_COMPLETION_MATRIX.md) into concrete, verifiable engineering tasks.

## Completed & Verified Foundations
- [x] **GPU-First Compute Pipeline:** `CSTransformVertices`, `CSBatchDistances`, `CSBatchRayPick`, and compact `O(N+K)` `CSBroadPhaseClash` wired into `Model.Transform`, `Workspace.HitSurfaceDirectRay`, and `BimConnectedExtensions.DetectClashes`.
- [x] **Unified Scene Buffers & VRAM Budget:** `UnifiedSceneBufferCache`, `InstancedPrototypeGroup`, and `VramMemoryManager` (LRU Out-of-Core).
- [x] **Slope-Preserving Extrusion:** `Shift + Push/Pull` with live 3D preview.
- [x] **Persistent Render Engine & Adaptive Path Tracing:** `GpuPathTracer` hash caching, variance-guided `Adaptive Sampling`, `Denoising`, and `Direct3D 11` PBR Studio.
- [x] **Hardware Timestamp Benchmarks:** Separated `CPU Seq`, `CPU Multi-Core`, `Upload`, `Submit`, `GPU Kernel(TS)`, `Readback`, and `EndToEnd` metrics.
- [x] **Session Persistence, Open Recent & Workspace Presets:** Automatic camera/scene restore and `File → Open Recent`.

## Active & Upcoming Tasks
- [ ] **P1 — Full DXR Acceleration Structure Pipeline (`Dx12RayTracingEngine.cs`):**
  - Extend current DX12 device/queue/DXR Tier 1.1 capability probe to full `BLAS`/`TLAS` build & inline ray-query/DXR shader table execution.
- [ ] **P2 — Open CASCADE Native C++ Bridge (`OpenCascadeBridge.cs`):**
  - Provide optional `CadSketchOcctBridge.dll` build scripts (vcpkg/CMake) for exact NURBS/B-Rep STEP/IGES round-trips alongside the built-in analytical kernel.
- [ ] **P3 — Visual Node Editor UI:**
  - Connect `GeometryNodeGraph` and `MaterialNode` graphs to a dockable visual node canvas.
- [ ] **P4 — Multi-Channel OpenEXR & Compositor:**
  - Export Beauty, Albedo, Normal, Depth, and Object ID passes to multichannel `.exr`.
- [ ] **P5 — Native DWG & IfcOpenShell Integration (Optional External SDKs):**
  - Document and test external `ODAFileConverter.exe` and `IfcOpenShell` bindings without bundling proprietary binaries.
