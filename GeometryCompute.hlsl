// Direct3D 11 HLSL Compute Shaders (Shader Model 5.0 cs_5_0)
// GPU-First Hybrid CAD Geometry Compute Engine (NVIDIA / AMD / Intel compatible via D3D11 Compute)

cbuffer ComputeParams : register(b0) {
    float4 Row0; // Matrix row 0 (m11, m12, m13, 0) OR RayOrigin.xyz + Count
    float4 Row1; // Matrix row 1 (m21, m22, m23, 0) OR RayDir.xyz + Pad
    float4 Row2; // Matrix row 2 (m31, m32, m33, 0) OR RefPoint.xyz + MinThickness
    float4 Row3; // Translation  (tx,  ty,  tz,  Count)
    uint   ItemCount;
    uint   ExtraCount;
    float  Param0;
    float  Param1;
};

// 1. Parallel Vertex Transform (Move / Rotate / Scale millions of vertices directly in VRAM)
RWStructuredBuffer<float4> VerticesRW : register(u0);

[numthreads(256, 1, 1)]
void CSTransformVertices(uint3 dtid : SV_DispatchThreadID) {
    uint i = dtid.x;
    if (i >= ItemCount) return;
    float4 p = VerticesRW[i];
    // WPF Matrix3D row-vector convention: p' = p * M
    float x = p.x * Row0.x + p.y * Row1.x + p.z * Row2.x + Row3.x;
    float y = p.x * Row0.y + p.y * Row1.y + p.z * Row2.y + Row3.y;
    float z = p.x * Row0.z + p.y * Row1.z + p.z * Row2.z + Row3.z;
    VerticesRW[i] = float4(x, y, z, p.w);
}

// 2. Parallel Batch Euclidean Distance from Reference Point (millions of vertices)
StructuredBuffer<float4>   PointsIn     : register(t0);
RWStructuredBuffer<float>  DistancesOut : register(u0);

[numthreads(256, 1, 1)]
void CSBatchDistances(uint3 dtid : SV_DispatchThreadID) {
    uint i = dtid.x;
    if (i >= ItemCount) return;
    float3 d = PointsIn[i].xyz - Row2.xyz;
    DistancesOut[i] = sqrt(dot(d, d));
}

// 3. Parallel Moller-Trumbore Ray-Triangle Intersection (GPU Face Picking)
struct GpuTriangle {
    float4 A;
    float4 B;
    float4 C;
};
StructuredBuffer<GpuTriangle> TrianglesIn : register(t0);
RWStructuredBuffer<float>     RayHitsOut  : register(u0);

[numthreads(256, 1, 1)]
void CSBatchRayPick(uint3 dtid : SV_DispatchThreadID) {
    uint i = dtid.x;
    if (i >= ItemCount) return;
    GpuTriangle tri = TrianglesIn[i];
    float3 ro = Row0.xyz;
    float3 rd = Row1.xyz;
    float3 e1 = tri.B.xyz - tri.A.xyz;
    float3 e2 = tri.C.xyz - tri.A.xyz;
    float3 pvec = cross(rd, e2);
    float det = dot(e1, pvec);
    float hitT = -1.0;
    if (abs(det) > 1e-8) {
        float invDet = 1.0 / det;
        float3 tvec = ro - tri.A.xyz;
        float u = dot(tvec, pvec) * invDet;
        if (u >= -1e-5 && u <= 1.00001) {
            float3 qvec = cross(tvec, e1);
            float v = dot(rd, qvec) * invDet;
            if (v >= -1e-5 && (u + v) <= 1.00001) {
                float t = dot(e2, qvec) * invDet;
                if (t > 1e-5) hitT = t;
            }
        }
    }
    RayHitsOut[i] = hitT;
}

// 4. Parallel Broad-Phase AABB Clash Detection (X-sorted Sweep-and-Prune + Compact Pair Buffer, O(N + K) memory)
struct GpuBox {
    float4 MinPt; // xyz = min, w = original solid index
    float4 MaxPt; // xyz = max, w = 0
};
StructuredBuffer<GpuBox> BoxesIn       : register(t0);
RWStructuredBuffer<uint2> PairOut      : register(u0);
RWStructuredBuffer<uint>  PairCountOut : register(u1);

[numthreads(256, 1, 1)]
void CSBroadPhaseClash(uint3 dtid : SV_DispatchThreadID) {
    uint i = dtid.x;
    if (i >= ItemCount) return;
    GpuBox a = BoxesIn[i];
    float minThk = Param0;
    float aMaxX = a.MaxPt.x - minThk;
    [loop]
    for (uint j = i + 1; j < ItemCount; j++) {
        GpuBox b = BoxesIn[j];
        if (b.MinPt.x >= aMaxX) break; // Sorted by MinPt.x: no further boxes can overlap!
        float dy = min(a.MaxPt.y, b.MaxPt.y) - max(a.MinPt.y, b.MinPt.y);
        if (dy <= minThk) continue;
        float dz = min(a.MaxPt.z, b.MaxPt.z) - max(a.MinPt.z, b.MinPt.z);
        if (dz <= minThk) continue;
        uint slot;
        InterlockedAdd(PairCountOut[0], 1u, slot);
        if (slot < ExtraCount) {
            uint ia = (uint)a.MinPt.w;
            uint ib = (uint)b.MinPt.w;
            PairOut[slot] = (ia < ib) ? uint2(ia, ib) : uint2(ib, ia);
        }
    }
}
