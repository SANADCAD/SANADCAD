using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Media.Media3D;

namespace CadSketch {
// GPU-First Hybrid CAD Geometry Compute Engine (Direct3D 11 Compute Shaders cs_5_0)
// Keeps geometry buffers resident in VRAM for parallel transforms, batch distances, ray-triangle picking,
// and broad-phase clash detection across NVIDIA / AMD / Intel GPUs, paired with FP64 exact CPU commit!
public sealed class GpuGeometryCompute : IDisposable {
 const int D3D_DRIVER_TYPE_UNKNOWN = 0;
 const int D3D_DRIVER_TYPE_HARDWARE = 1;
 const int D3D11_SDK_VERSION = 7;
 const int D3D11_USAGE_DEFAULT = 0;
 const int D3D11_USAGE_STAGING = 3;
 const uint D3D11_BIND_CONSTANT_BUFFER = 0x4;
 const uint D3D11_BIND_SHADER_RESOURCE = 0x8;
 const uint D3D11_BIND_UNORDERED_ACCESS = 0x80;
 const uint D3D11_CPU_ACCESS_READ = 0x20000;
 const uint D3D11_RESOURCE_MISC_BUFFER_STRUCTURED = 0x40;
 const int D3D11_SRV_DIMENSION_BUFFEREX = 11;
 const int D3D11_UAV_DIMENSION_BUFFER = 1;
 const int D3D11_MAP_READ = 1;

 [DllImport("dxgi.dll")]
 static extern int CreateDXGIFactory1([In] ref Guid riid, out IntPtr ppFactory);

 [DllImport("d3d11.dll")]
 static extern int D3D11CreateDevice(IntPtr pAdapter, int driverType, IntPtr software, uint flags,
  [In] int[] pFeatureLevels, uint featureLevels, uint sdkVersion,
  out IntPtr ppDevice, out int pFeatureLevel, out IntPtr ppImmediateContext);

 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EnumAdapters1Fn(IntPtr factory, uint index, out IntPtr adapter);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetDesc1Fn(IntPtr adapter, out DXGI_ADAPTER_DESC1 desc);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint ReleaseFn(IntPtr self);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateBufferFn(IntPtr dev, ref D3D11_BUFFER_DESC desc, IntPtr initData, out IntPtr buf);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateSRVFn(IntPtr dev, IntPtr res, ref D3D11_SHADER_RESOURCE_VIEW_DESC desc, out IntPtr srv);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateUAVFn(IntPtr dev, IntPtr res, ref D3D11_UNORDERED_ACCESS_VIEW_DESC desc, out IntPtr uav);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateCSFn(IntPtr dev, IntPtr bc, IntPtr bcLen, IntPtr linkage, out IntPtr cs);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void CSSetSRVsFn(IntPtr ctx, uint slot, uint num, [In] IntPtr[] srvs);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void CSSetUAVsFn(IntPtr ctx, uint slot, uint num, [In] IntPtr[] uavs, [In] uint[] counts);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void CSSetShaderFn(IntPtr ctx, IntPtr shader, IntPtr cls, uint numCls);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void CSSetCBsFn(IntPtr ctx, uint slot, uint num, [In] IntPtr[] bufs);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DispatchFn(IntPtr ctx, uint x, uint y, uint z);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void CopyResourceFn(IntPtr ctx, IntPtr dst, IntPtr src);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void UpdateSubresourceFn(IntPtr ctx, IntPtr dst, uint sub, IntPtr box, IntPtr src, uint rowPitch, uint depthPitch);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int MapFn(IntPtr ctx, IntPtr res, uint sub, int mapType, uint flags, out D3D11_MAPPED_SUBRESOURCE mapped);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void UnmapFn(IntPtr ctx, IntPtr res, uint sub);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void FlushFn(IntPtr ctx);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateQueryFn(IntPtr dev, ref D3D11_QUERY_DESC desc, out IntPtr query);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void BeginQueryFn(IntPtr ctx, IntPtr query);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void EndQueryFn(IntPtr ctx, IntPtr query);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetDataFn(IntPtr ctx, IntPtr async, IntPtr data, uint dataSize, uint getDataFlags);

 [StructLayout(LayoutKind.Sequential)] struct D3D11_QUERY_DESC { public uint Query, MiscFlags; }
 [StructLayout(LayoutKind.Sequential)] struct D3D11_QUERY_DATA_TIMESTAMP_DISJOINT { public ulong Frequency; public int Disjoint; }
 [StructLayout(LayoutKind.Sequential)] struct D3D11_BUFFER_DESC { public uint ByteWidth; public int Usage; public uint BindFlags, CPUAccessFlags, MiscFlags, StructureByteStride; }
 [StructLayout(LayoutKind.Sequential)] struct D3D11_SUBRESOURCE_DATA { public IntPtr pSysMem; public uint SysMemPitch, SysMemSlicePitch; }
 [StructLayout(LayoutKind.Sequential)] struct D3D11_SHADER_RESOURCE_VIEW_DESC { public int Format, ViewDimension; public uint FirstElement, NumElements, Flags, Pad; }
 [StructLayout(LayoutKind.Sequential)] struct D3D11_UNORDERED_ACCESS_VIEW_DESC { public int Format, ViewDimension; public uint FirstElement, NumElements, Flags; }
 [StructLayout(LayoutKind.Sequential)] struct D3D11_MAPPED_SUBRESOURCE { public IntPtr pData; public uint RowPitch, DepthPitch; }
 [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
 struct DXGI_ADAPTER_DESC1 {
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
  public uint VendorId, DeviceId, SubSysId, Revision;
  public UIntPtr DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
  public uint AdapterLuidLow; public int AdapterLuidHigh; public uint Flags;
 }

 [StructLayout(LayoutKind.Sequential)]
 struct ComputeParamsCB {
  public float R0x, R0y, R0z, R0w;
  public float R1x, R1y, R1z, R1w;
  public float R2x, R2y, R2z, R2w;
  public float R3x, R3y, R3z, R3w;
  public uint ItemCount, ExtraCount;
  public float Param0, Param1;
 }

 IntPtr device, ctx;
 IntPtr csTransform, csDistances, csRayPick, csBroadClash, cbParams;
 // Resident VRAM buffer for interactive zero-reupload transforms
 IntPtr residentVramBuf, residentVramUav, residentStagingBuf;
 int residentVertexCapacity;

 public bool IsAvailable { get; private set; }
 public string AdapterName { get; private set; }

 static T VTable<T>(IntPtr comPtr, int slot) where T : class {
  IntPtr vt = Marshal.ReadIntPtr(comPtr);
  IntPtr fn = Marshal.ReadIntPtr(vt, slot * IntPtr.Size);
  return Marshal.GetDelegateForFunctionPointer(fn, typeof(T)) as T;
 }
 static void SafeRelease(ref IntPtr p) {
  if (p != IntPtr.Zero) { VTable<ReleaseFn>(p, 2)(p); p = IntPtr.Zero; }
 }

 public GpuGeometryCompute() {
  AdapterName = "Unavailable";
  try {
   IntPtr bestAdapter = SelectBestHardwareAdapter();
   int fl = 0;
   int[] levels = { 0xb000 }; // D3D_FEATURE_LEVEL_11_0 required for cs_5_0
   int hr = bestAdapter != IntPtr.Zero
    ? D3D11CreateDevice(bestAdapter, D3D_DRIVER_TYPE_UNKNOWN, IntPtr.Zero, 0, levels, 1, D3D11_SDK_VERSION, out device, out fl, out ctx)
    : D3D11CreateDevice(IntPtr.Zero, D3D_DRIVER_TYPE_HARDWARE, IntPtr.Zero, 0, levels, 1, D3D11_SDK_VERSION, out device, out fl, out ctx);
   SafeRelease(ref bestAdapter);
   if (hr < 0 || device == IntPtr.Zero || ctx == IntPtr.Zero) return;

   csTransform = LoadComputeShader("CadSketch.Shader.CSTransformVertices");
   csDistances = LoadComputeShader("CadSketch.Shader.CSBatchDistances");
   csRayPick = LoadComputeShader("CadSketch.Shader.CSBatchRayPick");
   csBroadClash = LoadComputeShader("CadSketch.Shader.CSBroadPhaseClash");

   D3D11_BUFFER_DESC cbd = new D3D11_BUFFER_DESC { ByteWidth = (uint)Marshal.SizeOf(typeof(ComputeParamsCB)), Usage = D3D11_USAGE_DEFAULT, BindFlags = D3D11_BIND_CONSTANT_BUFFER };
   if (VTable<CreateBufferFn>(device, 3)(device, ref cbd, IntPtr.Zero, out cbParams) < 0) return;

   IsAvailable = csTransform != IntPtr.Zero && csDistances != IntPtr.Zero && csRayPick != IntPtr.Zero && csBroadClash != IntPtr.Zero;
  } catch {
   IsAvailable = false;
  }
 }

 IntPtr SelectBestHardwareAdapter() {
  Guid iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
  IntPtr factory;
  if (CreateDXGIFactory1(ref iid, out factory) < 0 || factory == IntPtr.Zero) return IntPtr.Zero;
  IntPtr best = IntPtr.Zero;
  ulong bestVram = 0;
  try {
   var enumFn = VTable<EnumAdapters1Fn>(factory, 12);
   for (uint i = 0; i < 8; i++) {
    IntPtr ad;
    if (enumFn(factory, i, out ad) < 0 || ad == IntPtr.Zero) break;
    DXGI_ADAPTER_DESC1 desc;
    if (VTable<GetDesc1Fn>(ad, 10)(ad, out desc) >= 0 && (desc.Flags & 2) == 0) {
     ulong vram = desc.DedicatedVideoMemory.ToUInt64();
     if (vram >= bestVram) {
      SafeRelease(ref best);
      best = ad;
      bestVram = vram;
      AdapterName = (desc.Description ?? "GPU").Trim();
      continue;
     }
    }
    SafeRelease(ref ad);
   }
  } finally { SafeRelease(ref factory); }
  return best;
 }

 IntPtr LoadComputeShader(string resName) {
  Assembly asm = typeof(GpuGeometryCompute).Assembly;
  using (Stream s = asm.GetManifestResourceStream(resName)) {
   if (s == null) return IntPtr.Zero;
   byte[] bc = new byte[s.Length];
   s.Read(bc, 0, bc.Length);
   GCHandle h = GCHandle.Alloc(bc, GCHandleType.Pinned);
   try {
    IntPtr cs;
    if (VTable<CreateCSFn>(device, 18)(device, h.AddrOfPinnedObject(), (IntPtr)bc.Length, IntPtr.Zero, out cs) < 0) return IntPtr.Zero;
    return cs;
   } finally { h.Free(); }
  }
 }

 void UploadParams(ComputeParamsCB cb) {
  GCHandle h = GCHandle.Alloc(cb, GCHandleType.Pinned);
  try { VTable<UpdateSubresourceFn>(ctx, 48)(ctx, cbParams, 0, IntPtr.Zero, h.AddrOfPinnedObject(), 0, 0); }
  finally { h.Free(); }
 }

 IntPtr CreateStructuredBuffer(Array data, int elemCount, int stride, uint bindFlags, int usage, uint cpuAccess) {
  D3D11_BUFFER_DESC desc = new D3D11_BUFFER_DESC {
   ByteWidth = (uint)(elemCount * stride),
   Usage = usage,
   BindFlags = bindFlags,
   CPUAccessFlags = cpuAccess,
   MiscFlags = (bindFlags & (D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_UNORDERED_ACCESS)) != 0 ? D3D11_RESOURCE_MISC_BUFFER_STRUCTURED : 0u,
   StructureByteStride = (uint)stride
  };
  IntPtr buf;
  if (data != null) {
   GCHandle h = GCHandle.Alloc(data, GCHandleType.Pinned);
   try {
    D3D11_SUBRESOURCE_DATA init = new D3D11_SUBRESOURCE_DATA { pSysMem = h.AddrOfPinnedObject() };
    IntPtr initPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(D3D11_SUBRESOURCE_DATA)));
    try {
     Marshal.StructureToPtr(init, initPtr, false);
     if (VTable<CreateBufferFn>(device, 3)(device, ref desc, initPtr, out buf) < 0) return IntPtr.Zero;
     return buf;
    } finally { Marshal.FreeHGlobal(initPtr); }
   } finally { h.Free(); }
  }
  if (VTable<CreateBufferFn>(device, 3)(device, ref desc, IntPtr.Zero, out buf) < 0) return IntPtr.Zero;
  return buf;
 }

 IntPtr CreateSRV(IntPtr buf, int elemCount) {
  D3D11_SHADER_RESOURCE_VIEW_DESC d = new D3D11_SHADER_RESOURCE_VIEW_DESC { Format = 0, ViewDimension = D3D11_SRV_DIMENSION_BUFFEREX, FirstElement = 0, NumElements = (uint)elemCount };
  IntPtr srv;
  return VTable<CreateSRVFn>(device, 7)(device, buf, ref d, out srv) >= 0 ? srv : IntPtr.Zero;
 }

 IntPtr CreateUAV(IntPtr buf, int elemCount) {
  D3D11_UNORDERED_ACCESS_VIEW_DESC d = new D3D11_UNORDERED_ACCESS_VIEW_DESC { Format = 0, ViewDimension = D3D11_UAV_DIMENSION_BUFFER, FirstElement = 0, NumElements = (uint)elemCount };
  IntPtr uav;
  return VTable<CreateUAVFn>(device, 8)(device, buf, ref d, out uav) >= 0 ? uav : IntPtr.Zero;
 }

 void UnbindCompute() {
  IntPtr[] null1 = { IntPtr.Zero };
  uint[] cnt0 = { 0 };
  VTable<CSSetShaderFn>(ctx, 69)(ctx, IntPtr.Zero, IntPtr.Zero, 0);
  VTable<CSSetUAVsFn>(ctx, 68)(ctx, 0, 1, null1, cnt0);
  VTable<CSSetSRVsFn>(ctx, 67)(ctx, 0, 1, null1);
 }

 // Upload vertices ONCE into persistent VRAM buffer so repeated drag transforms stay 100% in GPU memory!
 public void UploadResidentVertices(float[] xyzw) {
  if (!IsAvailable || xyzw == null || xyzw.Length < 4) return;
  int count = xyzw.Length / 4;
  if (count != residentVertexCapacity) {
   SafeRelease(ref residentVramUav);
   SafeRelease(ref residentVramBuf);
   SafeRelease(ref residentStagingBuf);
   residentVramBuf = CreateStructuredBuffer(xyzw, count, 16, D3D11_BIND_UNORDERED_ACCESS | D3D11_BIND_SHADER_RESOURCE, D3D11_USAGE_DEFAULT, 0);
   residentVramUav = CreateUAV(residentVramBuf, count);
   residentStagingBuf = CreateStructuredBuffer(null, count, 16, 0, D3D11_USAGE_STAGING, D3D11_CPU_ACCESS_READ);
   residentVertexCapacity = count;
  } else {
   GCHandle h = GCHandle.Alloc(xyzw, GCHandleType.Pinned);
   try { VTable<UpdateSubresourceFn>(ctx, 48)(ctx, residentVramBuf, 0, IntPtr.Zero, h.AddrOfPinnedObject(), 0, 0); }
   finally { h.Free(); }
  }
 }

 // Executes parallel 3D transform directly on the resident VRAM buffer (ZERO CPU-GPU vertex upload!)
 public void DispatchResidentTransform(Matrix3D m) {
  if (!IsAvailable || residentVramUav == IntPtr.Zero || residentVertexCapacity <= 0) return;
  ComputeParamsCB cb = new ComputeParamsCB {
   R0x = (float)m.M11, R0y = (float)m.M12, R0z = (float)m.M13,
   R1x = (float)m.M21, R1y = (float)m.M22, R1z = (float)m.M23,
   R2x = (float)m.M31, R2y = (float)m.M32, R2z = (float)m.M33,
   R3x = (float)m.OffsetX, R3y = (float)m.OffsetY, R3z = (float)m.OffsetZ,
   ItemCount = (uint)residentVertexCapacity
  };
  UploadParams(cb);
  VTable<CSSetShaderFn>(ctx, 69)(ctx, csTransform, IntPtr.Zero, 0);
  VTable<CSSetCBsFn>(ctx, 71)(ctx, 0, 1, new[] { cbParams });
  VTable<CSSetUAVsFn>(ctx, 68)(ctx, 0, 1, new[] { residentVramUav }, new uint[] { 0 });
  uint groups = (uint)((residentVertexCapacity + 255) / 256);
  VTable<DispatchFn>(ctx, 41)(ctx, groups, 1, 1);
  UnbindCompute();
 }

 public float[] ReadbackResidentVertices() {
  if (!IsAvailable || residentVramBuf == IntPtr.Zero || residentStagingBuf == IntPtr.Zero) return null;
  VTable<CopyResourceFn>(ctx, 47)(ctx, residentStagingBuf, residentVramBuf);
  D3D11_MAPPED_SUBRESOURCE map;
  if (VTable<MapFn>(ctx, 14)(ctx, residentStagingBuf, 0, D3D11_MAP_READ, 0, out map) < 0) return null;
  float[] result = new float[residentVertexCapacity * 4];
  try { Marshal.Copy(map.pData, result, 0, result.Length); }
  finally { VTable<UnmapFn>(ctx, 15)(ctx, residentStagingBuf, 0); }
  return result;
 }

 // 1. One-shot parallel GPU vertex transform
 public float[] TransformVerticesGpu(float[] xyzw, Matrix3D m) {
  UploadResidentVertices(xyzw);
  DispatchResidentTransform(m);
  return ReadbackResidentVertices();
 }

 // 2. Parallel GPU batch Euclidean distance from reference point
 public float[] BatchDistancesGpu(float[] xyzw, Point3D refPt) {
  if (!IsAvailable || xyzw == null || xyzw.Length < 4) return null;
  int count = xyzw.Length / 4;
  IntPtr inBuf = CreateStructuredBuffer(xyzw, count, 16, D3D11_BIND_SHADER_RESOURCE, D3D11_USAGE_DEFAULT, 0);
  IntPtr inSrv = CreateSRV(inBuf, count);
  IntPtr outBuf = CreateStructuredBuffer(null, count, 4, D3D11_BIND_UNORDERED_ACCESS, D3D11_USAGE_DEFAULT, 0);
  IntPtr outUav = CreateUAV(outBuf, count);
  IntPtr stgBuf = CreateStructuredBuffer(null, count, 4, 0, D3D11_USAGE_STAGING, D3D11_CPU_ACCESS_READ);
  try {
   ComputeParamsCB cb = new ComputeParamsCB { R2x = (float)refPt.X, R2y = (float)refPt.Y, R2z = (float)refPt.Z, ItemCount = (uint)count };
   UploadParams(cb);
   VTable<CSSetShaderFn>(ctx, 69)(ctx, csDistances, IntPtr.Zero, 0);
   VTable<CSSetCBsFn>(ctx, 71)(ctx, 0, 1, new[] { cbParams });
   VTable<CSSetSRVsFn>(ctx, 67)(ctx, 0, 1, new[] { inSrv });
   VTable<CSSetUAVsFn>(ctx, 68)(ctx, 0, 1, new[] { outUav }, new uint[] { 0 });
   VTable<DispatchFn>(ctx, 41)(ctx, (uint)((count + 255) / 256), 1, 1);
   UnbindCompute();

   VTable<CopyResourceFn>(ctx, 47)(ctx, stgBuf, outBuf);
   D3D11_MAPPED_SUBRESOURCE map;
   if (VTable<MapFn>(ctx, 14)(ctx, stgBuf, 0, D3D11_MAP_READ, 0, out map) < 0) return null;
   float[] res = new float[count];
   try { Marshal.Copy(map.pData, res, 0, count); }
   finally { VTable<UnmapFn>(ctx, 15)(ctx, stgBuf, 0); }
   return res;
  } finally {
   SafeRelease(ref stgBuf); SafeRelease(ref outUav); SafeRelease(ref outBuf);
   SafeRelease(ref inSrv); SafeRelease(ref inBuf);
  }
 }

 // 3. Parallel GPU Moller-Trumbore Ray-Triangle Picking (packed 12 floats per triangle: A.xyzw, B.xyzw, C.xyzw)
 public bool BatchRayPickGpu(float[] triVerts12, Point3D rayOrigin, Vector3D rayDir, out int bestTriIndex, out float bestDist) {
  bestTriIndex = -1; bestDist = float.MaxValue;
  if (!IsAvailable || triVerts12 == null || triVerts12.Length < 12) return false;
  int count = triVerts12.Length / 12;
  IntPtr inBuf = CreateStructuredBuffer(triVerts12, count, 48, D3D11_BIND_SHADER_RESOURCE, D3D11_USAGE_DEFAULT, 0);
  IntPtr inSrv = CreateSRV(inBuf, count);
  IntPtr outBuf = CreateStructuredBuffer(null, count, 4, D3D11_BIND_UNORDERED_ACCESS, D3D11_USAGE_DEFAULT, 0);
  IntPtr outUav = CreateUAV(outBuf, count);
  IntPtr stgBuf = CreateStructuredBuffer(null, count, 4, 0, D3D11_USAGE_STAGING, D3D11_CPU_ACCESS_READ);
  try {
   ComputeParamsCB cb = new ComputeParamsCB {
    R0x = (float)rayOrigin.X, R0y = (float)rayOrigin.Y, R0z = (float)rayOrigin.Z,
    R1x = (float)rayDir.X, R1y = (float)rayDir.Y, R1z = (float)rayDir.Z,
    ItemCount = (uint)count
   };
   UploadParams(cb);
   VTable<CSSetShaderFn>(ctx, 69)(ctx, csRayPick, IntPtr.Zero, 0);
   VTable<CSSetCBsFn>(ctx, 71)(ctx, 0, 1, new[] { cbParams });
   VTable<CSSetSRVsFn>(ctx, 67)(ctx, 0, 1, new[] { inSrv });
   VTable<CSSetUAVsFn>(ctx, 68)(ctx, 0, 1, new[] { outUav }, new uint[] { 0 });
   VTable<DispatchFn>(ctx, 41)(ctx, (uint)((count + 255) / 256), 1, 1);
   UnbindCompute();

   VTable<CopyResourceFn>(ctx, 47)(ctx, stgBuf, outBuf);
   D3D11_MAPPED_SUBRESOURCE map;
   if (VTable<MapFn>(ctx, 14)(ctx, stgBuf, 0, D3D11_MAP_READ, 0, out map) < 0) return false;
   float[] hits = new float[count];
   try { Marshal.Copy(map.pData, hits, 0, count); }
   finally { VTable<UnmapFn>(ctx, 15)(ctx, stgBuf, 0); }

   for (int i = 0; i < count; i++) {
    if (hits[i] > 0 && hits[i] < bestDist) { bestDist = hits[i]; bestTriIndex = i; }
   }
   return bestTriIndex >= 0;
  } finally {
   SafeRelease(ref stgBuf); SafeRelease(ref outUav); SafeRelease(ref outBuf);
   SafeRelease(ref inSrv); SafeRelease(ref inBuf);
  }
 }

 // 4. Parallel GPU Broad-Phase AABB Clash Detection (X-sorted Sweep-and-Prune + Compact Pair Buffer, O(N + K) memory)
 public List<Tuple<int, int>> BroadPhaseClashGpu(Rect3D[] boxes, double minThickness = 0.02) {
  List<Tuple<int, int>> pairs = new List<Tuple<int, int>>();
  if (!IsAvailable || boxes == null || boxes.Length < 2) return pairs;
  int n = boxes.Length;
  int[] order = new int[n];
  for (int i = 0; i < n; i++) order[i] = i;
  Array.Sort(order, (a, b) => boxes[a].X.CompareTo(boxes[b].X));

  float[] packed = new float[n * 8];
  for (int i = 0; i < n; i++) {
   int origIdx = order[i];
   Rect3D b = boxes[origIdx];
   packed[i * 8 + 0] = (float)b.X; packed[i * 8 + 1] = (float)b.Y; packed[i * 8 + 2] = (float)b.Z;
   packed[i * 8 + 3] = BitConverter.Int32BitsToSingle(origIdx); // uint-exact index via asuint? No, shader casts (uint)a.MinPt.w:
   packed[i * 8 + 3] = origIdx; // Exact for all integers <= 16,777,216 in FP32
   packed[i * 8 + 4] = (float)(b.X + b.SizeX); packed[i * 8 + 5] = (float)(b.Y + b.SizeY); packed[i * 8 + 6] = (float)(b.Z + b.SizeZ);
  }
  int maxPairs = Math.Min(1000000, Math.Max(64, n * 16));
  IntPtr inBuf = CreateStructuredBuffer(packed, n, 32, D3D11_BIND_SHADER_RESOURCE, D3D11_USAGE_DEFAULT, 0);
  IntPtr inSrv = CreateSRV(inBuf, n);
  IntPtr outBuf = CreateStructuredBuffer(null, maxPairs, 8, D3D11_BIND_UNORDERED_ACCESS, D3D11_USAGE_DEFAULT, 0);
  IntPtr outUav = CreateUAV(outBuf, maxPairs);
  IntPtr countBuf = CreateStructuredBuffer(new uint[] { 0u }, 1, 4, D3D11_BIND_UNORDERED_ACCESS, D3D11_USAGE_DEFAULT, 0);
  IntPtr countUav = CreateUAV(countBuf, 1);
  IntPtr stgCount = CreateStructuredBuffer(null, 1, 4, 0, D3D11_USAGE_STAGING, D3D11_CPU_ACCESS_READ);
  IntPtr stgBuf = CreateStructuredBuffer(null, maxPairs, 8, 0, D3D11_USAGE_STAGING, D3D11_CPU_ACCESS_READ);
  try {
   ComputeParamsCB cb = new ComputeParamsCB { ItemCount = (uint)n, ExtraCount = (uint)maxPairs, Param0 = (float)minThickness };
   UploadParams(cb);
   VTable<CSSetShaderFn>(ctx, 69)(ctx, csBroadClash, IntPtr.Zero, 0);
   VTable<CSSetCBsFn>(ctx, 71)(ctx, 0, 1, new[] { cbParams });
   VTable<CSSetSRVsFn>(ctx, 67)(ctx, 0, 1, new[] { inSrv });
   VTable<CSSetUAVsFn>(ctx, 68)(ctx, 0, 2, new[] { outUav, countUav }, new uint[] { 0, 0 });
   VTable<DispatchFn>(ctx, 41)(ctx, (uint)((n + 255) / 256), 1, 1);
   VTable<CSSetShaderFn>(ctx, 69)(ctx, IntPtr.Zero, IntPtr.Zero, 0);
   VTable<CSSetUAVsFn>(ctx, 68)(ctx, 0, 2, new IntPtr[] { IntPtr.Zero, IntPtr.Zero }, new uint[] { 0, 0 });
   VTable<CSSetSRVsFn>(ctx, 67)(ctx, 0, 1, new[] { IntPtr.Zero });

   VTable<CopyResourceFn>(ctx, 47)(ctx, stgCount, countBuf);
   D3D11_MAPPED_SUBRESOURCE map;
   if (VTable<MapFn>(ctx, 14)(ctx, stgCount, 0, D3D11_MAP_READ, 0, out map) < 0) return pairs;
   int foundCount = 0;
   try { foundCount = Math.Min(maxPairs, Marshal.ReadInt32(map.pData)); }
   finally { VTable<UnmapFn>(ctx, 15)(ctx, stgCount, 0); }
   if (foundCount <= 0) return pairs;

   VTable<CopyResourceFn>(ctx, 47)(ctx, stgBuf, outBuf);
   if (VTable<MapFn>(ctx, 14)(ctx, stgBuf, 0, D3D11_MAP_READ, 0, out map) < 0) return pairs;
   int[] rawPairs = new int[foundCount * 2];
   try { Marshal.Copy(map.pData, rawPairs, 0, foundCount * 2); }
   finally { VTable<UnmapFn>(ctx, 15)(ctx, stgBuf, 0); }

   for (int k = 0; k < foundCount; k++) {
    int ia = rawPairs[k * 2 + 0];
    int ib = rawPairs[k * 2 + 1];
    if (ia >= 0 && ia < n && ib >= 0 && ib < n && ia != ib) pairs.Add(Tuple.Create(ia, ib));
   }
   return pairs;
  } finally {
   SafeRelease(ref stgBuf); SafeRelease(ref stgCount);
   SafeRelease(ref countUav); SafeRelease(ref countBuf);
   SafeRelease(ref outUav); SafeRelease(ref outBuf);
   SafeRelease(ref inSrv); SafeRelease(ref inBuf);
  }
 }

 double MeasureGpuTimestampMs(Action gpuWork) {
  if (!IsAvailable) { gpuWork(); return 0; }
  IntPtr qDisjoint = IntPtr.Zero, qStart = IntPtr.Zero, qEnd = IntPtr.Zero;
  try {
   var createQ = VTable<CreateQueryFn>(device, 24);
   var dDis = new D3D11_QUERY_DESC { Query = 3 }; // D3D11_QUERY_TIMESTAMP_DISJOINT
   var dTs = new D3D11_QUERY_DESC { Query = 2 };  // D3D11_QUERY_TIMESTAMP
   if (createQ(device, ref dDis, out qDisjoint) < 0 || createQ(device, ref dTs, out qStart) < 0 || createQ(device, ref dTs, out qEnd) < 0) {
    gpuWork();
    return 0;
   }
   var beginQ = VTable<BeginQueryFn>(ctx, 27);
   var endQ = VTable<EndQueryFn>(ctx, 28);
   var getData = VTable<GetDataFn>(ctx, 29);

   beginQ(ctx, qDisjoint);
   endQ(ctx, qStart);
   gpuWork();
   endQ(ctx, qEnd);
   endQ(ctx, qDisjoint);
   VTable<FlushFn>(ctx, 111)(ctx);

   IntPtr buf = Marshal.AllocHGlobal(16);
   try {
    int spin = 0;
    while (getData(ctx, qDisjoint, buf, 16, 0) == 1 && spin++ < 2000) System.Threading.Thread.SpinWait(200);
    var dis = Marshal.PtrToStructure<D3D11_QUERY_DATA_TIMESTAMP_DISJOINT>(buf);
    if (dis.Disjoint != 0 || dis.Frequency == 0) return 0;
    while (getData(ctx, qStart, buf, 8, 0) == 1 && spin++ < 2000) System.Threading.Thread.SpinWait(200);
    ulong t0 = (ulong)Marshal.ReadInt64(buf);
    while (getData(ctx, qEnd, buf, 8, 0) == 1 && spin++ < 2000) System.Threading.Thread.SpinWait(200);
    ulong t1 = (ulong)Marshal.ReadInt64(buf);
    return t1 >= t0 ? ((t1 - t0) * 1000.0) / dis.Frequency : 0;
   } finally { Marshal.FreeHGlobal(buf); }
  } finally {
   SafeRelease(ref qEnd); SafeRelease(ref qStart); SafeRelease(ref qDisjoint);
  }
 }

 // Real 1,000,000-Vertex Benchmark: Direct3D 11 Compute (FP32 Resident VRAM + Hardware Timestamp) vs CPU Sequential (FP64)
 public class ComputeBenchmarkReport {
  public string Adapter;
  public int VertexCount;
  public double CpuTransformMs;
  public double GpuUploadMs;
  public double GpuResidentDispatchMs;
  public double GpuKernelTimestampMs;
  public double GpuReadbackMs;
  public double EndToEndGpuMs { get { return GpuUploadMs + Math.Max(GpuResidentDispatchMs, GpuKernelTimestampMs) + GpuReadbackMs; } }
  public double MaxFp32VsFp64Error;
  public double ResidentSpeedup {
   get {
    double gpuMs = GpuKernelTimestampMs > 0.0005 ? GpuKernelTimestampMs : GpuResidentDispatchMs;
    return gpuMs > 0.0005 ? CpuTransformMs / gpuMs : 0;
   }
  }
  public string Summary() {
   return string.Format(CultureInfo.InvariantCulture,
    "GPU Compute ({0}) · {1:N0} Vertices\n" +
    "• CPU FP64 Sequential Transform: {2:0.2} ms\n" +
    "• GPU Dispatch Submit: {3:0.3} ms  |  GPU Hardware Kernel: {4:0.3} ms ({5:0.1}x vs Seq)\n" +
    "• Upload: {6:0.2} ms  |  Readback: {7:0.2} ms  |  End-to-End: {8:0.2} ms\n" +
    "• Max FP32 vs FP64 Error: {9:0.000000}",
    Adapter, VertexCount, CpuTransformMs, GpuResidentDispatchMs, GpuKernelTimestampMs, ResidentSpeedup, GpuUploadMs, GpuReadbackMs, EndToEndGpuMs, MaxFp32VsFp64Error);
  }
 }

 public ComputeBenchmarkReport RunMillionVertexBenchmark(int vertexCount = 1000000) {
  ComputeBenchmarkReport rep = new ComputeBenchmarkReport { Adapter = AdapterName, VertexCount = vertexCount };
  float[] gpuData = new float[vertexCount * 4];
  Point3D[] cpuPts = new Point3D[vertexCount];
  for (int i = 0; i < vertexCount; i++) {
   double x = (i % 1000) * 0.1, y = ((i / 1000) % 1000) * 0.1, z = (i % 7) * 0.25;
   cpuPts[i] = new Point3D(x, y, z);
   gpuData[i * 4 + 0] = (float)x; gpuData[i * 4 + 1] = (float)y; gpuData[i * 4 + 2] = (float)z; gpuData[i * 4 + 3] = 1f;
  }
  Matrix3D mat = Matrix3D.Identity;
  mat.Rotate(new Quaternion(new Vector3D(0, 0, 1), 37.5));
  mat.Translate(new Vector3D(12.5, -4.25, 3.75));

  // CPU FP64 sequential timing
  Stopwatch sw = Stopwatch.StartNew();
  for (int i = 0; i < vertexCount; i++) cpuPts[i] = mat.Transform(cpuPts[i]);
  sw.Stop();
  rep.CpuTransformMs = sw.Elapsed.TotalMilliseconds;

  if (!IsAvailable) return rep;

  // GPU Upload (one-time)
  sw.Restart();
  UploadResidentVertices(gpuData);
  sw.Stop();
  rep.GpuUploadMs = sw.Elapsed.TotalMilliseconds;

  // GPU Resident VRAM Compute Dispatch + Hardware Timestamp Query
  double submitMs = 0;
  rep.GpuKernelTimestampMs = MeasureGpuTimestampMs(() => {
   Stopwatch swSub = Stopwatch.StartNew();
   DispatchResidentTransform(mat);
   swSub.Stop();
   submitMs = swSub.Elapsed.TotalMilliseconds;
  });
  rep.GpuResidentDispatchMs = submitMs;

  // GPU Readback & accuracy check vs FP64 CPU ground truth
  sw.Restart();
  float[] outGpu = ReadbackResidentVertices();
  sw.Stop();
  rep.GpuReadbackMs = sw.Elapsed.TotalMilliseconds;

  double maxErr = 0;
  for (int i = 0; i < vertexCount; i += 97) {
   double dx = Math.Abs(outGpu[i * 4 + 0] - cpuPts[i].X);
   double dy = Math.Abs(outGpu[i * 4 + 1] - cpuPts[i].Y);
   double dz = Math.Abs(outGpu[i * 4 + 2] - cpuPts[i].Z);
   double err = Math.Max(dx, Math.Max(dy, dz));
   if (err > maxErr) maxErr = err;
  }
  rep.MaxFp32VsFp64Error = maxErr;
  return rep;
 }

 public void Dispose() {
  SafeRelease(ref residentStagingBuf);
  SafeRelease(ref residentVramUav);
  SafeRelease(ref residentVramBuf);
  SafeRelease(ref cbParams);
  SafeRelease(ref csBroadClash);
  SafeRelease(ref csRayPick);
  SafeRelease(ref csDistances);
  SafeRelease(ref csTransform);
  SafeRelease(ref ctx);
  SafeRelease(ref device);
 }
}

// Dual-Precision Hybrid Session: GPU FP32 VRAM compute during interactive drag -> FP64 exact CPU commit on release!
public sealed class DualPrecisionTransformSession {
 readonly GpuGeometryCompute gpu;
 readonly Model targetModel;
 Matrix3D accumulated = Matrix3D.Identity;
 bool uploaded;

 public DualPrecisionTransformSession(GpuGeometryCompute computeEngine, Model model) {
  gpu = computeEngine;
  targetModel = model;
 }

 public float[] PreviewStepOnGpu(Matrix3D delta) {
  accumulated = Matrix3D.Multiply(accumulated, delta);
  if (gpu == null || !gpu.IsAvailable || targetModel == null) return null;
  if (!uploaded) {
   float[] buf = new float[targetModel.Vertices.Count * 4];
   for (int i = 0; i < targetModel.Vertices.Count; i++) {
    Point3D p = targetModel.Vertices[i];
    buf[i * 4 + 0] = (float)p.X; buf[i * 4 + 1] = (float)p.Y; buf[i * 4 + 2] = (float)p.Z; buf[i * 4 + 3] = 1f;
   }
   gpu.UploadResidentVertices(buf);
   uploaded = true;
  }
  gpu.DispatchResidentTransform(delta);
  return gpu.ReadbackResidentVertices();
 }

 // Commits accumulated transform in full FP64 double precision on CPU and validates topology!
 public void CommitFp64Exact() {
  if (targetModel == null || accumulated.IsIdentity) return;
  targetModel.Transform(accumulated);
  targetModel.TouchGeometry();
  targetModel.InvalidateRegions();
  accumulated = Matrix3D.Identity;
  uploaded = false;
 }
}
}
