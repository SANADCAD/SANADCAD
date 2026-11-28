# SANAD CAD Roadmap · خارطة التطوير (Actionable Community Tasks)

This roadmap translates [DEVELOPMENT_COMPLETION_MATRIX.md](./DEVELOPMENT_COMPLETION_MATRIX.md) into concrete engineering tasks for contributors.

## Completed & Verified Foundations · الأسس المكتملة والمختبرة
- [x] **GPU-First Compute Pipeline:** `CSTransformVertices`, `CSBatchDistances`, `CSBatchRayPick`, and compact `O(N+K)` `CSBroadPhaseClash` wired into modeling & BIM tools.
- [x] **Unified Scene Buffers & VRAM Budget:** `UnifiedSceneBufferCache`, `InstancedPrototypeGroup`, and `VramMemoryManager` (LRU Out-of-Core).
- [x] **Slope-Preserving Extrusion:** `Shift + Push/Pull` with live 3D preview.
- [x] **Persistent Render Engine & Adaptive Path Tracing:** `GpuPathTracer` hash caching, variance-guided `Adaptive Sampling`, `Denoising`, and `Direct3D 11` PBR Studio.
- [x] **Hardware Timestamp Benchmarks:** Separated `CPU Seq`, `CPU Multi-Core`, `Upload`, `Submit`, `GPU Kernel(TS)`, `Readback`, and `EndToEnd` metrics.
- [x] **Session Persistence, Open Recent & Workspace Presets:** Automatic camera/scene restore and `File → Open Recent`.

## Active & Upcoming Tasks · المهام المفتوحة للمجتمع
- [ ] **P1 — Full DXR Acceleration Structure Pipeline (`Dx12RayTracingEngine.cs`):** Build `BLAS`/`TLAS` & inline/DXR ray tracing pipeline. *(تطوير مسار تتبع الأشعة العتادي الكامل على DirectX 12 DXR).*
- [ ] **P2 — Open CASCADE Native C++ Bridge (`OpenCascadeBridge.cs`):** Optional `CadSketchOcctBridge.dll` CMake/vcpkg project for NURBS/B-Rep STEP/IGES. *(جسر C++ اختياري لمكتبة Open CASCADE).*
- [ ] **P3 — Visual Node Editor UI:** Dockable WPF node graph editor for `GeometryNodeGraph` and `MaterialNode`. *(محرر عقد مرئي تفاعلي للهندسة والخامات).*
- [ ] **P4 — Multi-Channel OpenEXR & Compositor:** Export Beauty, Albedo, Normal, Depth, and Object ID passes to `.exr`. *(تصدير طبقات الرندر بصيغة OpenEXR).*
- [ ] **P5 — WebGPU Lightweight Viewer:** Browser-based `.glb` scene previewer for web sharing. *(عارض WebGPU خفيف للمتصفح).*
