using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using Microsoft.Win32;

namespace CadSketch {
// Section 11 (Mode 3) & 15: Real Physically-Based Monte Carlo GPU Path Tracer (Direct3D 11 Compute cs_5_0)
// Uploads scene triangles + linear GPU BVH to VRAM, dispatches multi-bounce Monte Carlo GI + Soft Sun + Fresnel +
// Refraction + Emissive Lights + Progressive Accumulation + ACES Filmic Tone Mapping + AOV Passes!
public sealed class GpuPathTracer : IDisposable {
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
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateQueryFn(IntPtr d,ref QueryDesc desc,out IntPtr query);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void EndQueryFn(IntPtr c,IntPtr query);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int QueryStatusFn(IntPtr c,IntPtr query,IntPtr data,uint size,uint flags);
 [StructLayout(LayoutKind.Sequential)] struct QueryDesc {public uint Query,Misc;}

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
 struct PathTraceParamsCB {
  public float CamPosX, CamPosY, CamPosZ, FovRad;
  public float CamFwdX, CamFwdY, CamFwdZ, Aspect;
  public float CamRightX, CamRightY, CamRightZ, WorldWidth;
  public float CamUpX, CamUpY, CamUpZ, IsPerspective;
  public float SunDirX, SunDirY, SunDirZ, SunIntensity;
  public float SunColR, SunColG, SunColB, SunSoftness;
  public float SkyZenR, SkyZenG, SkyZenB, AmbientScale;
  public float SkyHorR, SkyHorG, SkyHorB, GroundZ;
  public uint Width, Height, SampleIndex, MaxBounces;
  public uint TriCount, NodeCount, AovMode;
  public float Exposure;
  public float RayEpsilon,SceneScale,GroundEnabled,EmissiveScale;
  public float ReliefScale,GroundLayer,GroundRoughness,GroundTexture;
  public float DenoiseEnabled,Transparent,GroundRepeat,GroundScanned;
  public uint LightCount,EnvironmentWidth,EnvironmentHeight;
  public float EnvironmentPad;
  public float LensRadius,FocusDistance,DiffuseBounces,PostBloom;
 }

 [StructLayout(LayoutKind.Sequential)]
 struct PtTriangle {
  public float Ax, Ay, Az, Roughness;
  public float Bx, By, Bz, Metalness;
  public float Cx, Cy, Cz, Transmission;
  public float Nx, Ny, Nz, Ior;
  public float AlbedoR, AlbedoG, AlbedoB, Emissive;
  public float NaX,NaY,NaZ,Ua;
  public float NbX,NbY,NbZ,Va;
  public float NcX,NcY,NcZ,Ub;
  public float Vb,Uc,Vc,Layer;
  public float F0R,F0G,F0B,CoatAniso;
  public float MappingMode,TextureMode,TextureScale,Pad;
 }

 [StructLayout(LayoutKind.Sequential)]
 struct PtBvhNode {
  public float MinX, MinY, MinZ;
  public uint LeftOrFirst;
  public float MaxX, MaxY, MaxZ;
  public uint Count;
 }

 IntPtr device, ctx, csTrace, csResolve,csDenoise,cbParams;
 IntPtr triBuf, triSrv, bvhBuf, bvhSrv;
 IntPtr accumBuf, accumUav, outBuf, outUav, stagingBuf;
 int uploadedTriCount, uploadedNodeCount, allocW, allocH;
 double sceneGroundZ;
 double sceneScale=1,groundRepeat;
 int groundLayer;
 GpuLightingProbe lightingProbe;
 GpuMaterialAtlas materialAtlas;
 IntPtr guideBuf,guideUav,albedoBuf,albedoUav;
 IntPtr filterBuf,filterUav;
 IntPtr fence;
 RenderSettings uploadedSettings;
 IntPtr lightBuf,lightSrv,environmentBuf,environmentSrv;
 int lightCount;
 readonly object renderGate=new object();
 bool sceneUploaded;
 long lastUploadedSceneHash;
 public long PersistentUploadSkips { get; private set; }
 public long FullSceneUploads { get; private set; }
 public readonly VramMemoryManager VramManager = new VramMemoryManager();
 LightProbe distributionProbe;
 double distributionSun=-1,distributionAmbient=-1;

 public bool IsAvailable { get; private set; }
 public string AdapterName { get; private set; }
 public int TriangleCount { get { return uploadedTriCount; } }
 public int BvhNodeCount { get { return uploadedNodeCount; } }

 static T VTable<T>(IntPtr comPtr, int slot) where T : class {
  IntPtr vt = Marshal.ReadIntPtr(comPtr);
  IntPtr fn = Marshal.ReadIntPtr(vt, slot * IntPtr.Size);
  return Marshal.GetDelegateForFunctionPointer(fn, typeof(T)) as T;
 }
 static void SafeRelease(ref IntPtr p) {
  if (p != IntPtr.Zero) { VTable<ReleaseFn>(p, 2)(p); p = IntPtr.Zero; }
 }

 public GpuPathTracer() {
  AdapterName = "Unavailable";
  try {
   IntPtr ad = SelectBestHardwareAdapter();
   int fl = 0;
   int[] levels = { 0xb000 };
   int hr = ad != IntPtr.Zero
    ? D3D11CreateDevice(ad, D3D_DRIVER_TYPE_UNKNOWN, IntPtr.Zero, 0, levels, 1, D3D11_SDK_VERSION, out device, out fl, out ctx)
    : D3D11CreateDevice(IntPtr.Zero, D3D_DRIVER_TYPE_HARDWARE, IntPtr.Zero, 0, levels, 1, D3D11_SDK_VERSION, out device, out fl, out ctx);
   SafeRelease(ref ad);
   if (hr < 0 || device == IntPtr.Zero || ctx == IntPtr.Zero) return;

   csTrace = LoadComputeShader("CadSketch.Shader.CSPathTrace");
   csResolve = LoadComputeShader("CadSketch.Shader.CSPathResolve");
   csDenoise=LoadComputeShader("CadSketch.Shader.CSPathDenoise");
   D3D11_BUFFER_DESC cbd = new D3D11_BUFFER_DESC { ByteWidth = (uint)Marshal.SizeOf(typeof(PathTraceParamsCB)), Usage = D3D11_USAGE_DEFAULT, BindFlags = D3D11_BIND_CONSTANT_BUFFER };
   if (VTable<CreateBufferFn>(device, 3)(device, ref cbd, IntPtr.Zero, out cbParams) < 0) return;

   IsAvailable=csTrace!=IntPtr.Zero&&csResolve!=IntPtr.Zero&&csDenoise!=IntPtr.Zero;
   if(IsAvailable)lightingProbe=new GpuLightingProbe(device);
   if(IsAvailable){var query=new QueryDesc();Marshal.ThrowExceptionForHR(VTable<CreateQueryFn>(device,24)(device,ref query,out fence));}
  } catch { IsAvailable = false; }
 }

 IntPtr SelectBestHardwareAdapter() {
  Guid iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
  IntPtr factory;
  if (CreateDXGIFactory1(ref iid, out factory) < 0 || factory == IntPtr.Zero) return IntPtr.Zero;
  IntPtr best = IntPtr.Zero; ulong bestVram = 0;
  try {
   var enumFn = VTable<EnumAdapters1Fn>(factory, 12);
   for (uint i = 0; i < 8; i++) {
    IntPtr ad;
    if (enumFn(factory, i, out ad) < 0 || ad == IntPtr.Zero) break;
    DXGI_ADAPTER_DESC1 desc;
    if (VTable<GetDesc1Fn>(ad, 10)(ad, out desc) >= 0 && (desc.Flags & 2) == 0) {
     ulong vram = desc.DedicatedVideoMemory.ToUInt64();
     if (vram >= bestVram) { SafeRelease(ref best); best = ad; bestVram = vram; AdapterName = (desc.Description ?? "GPU").Trim(); continue; }
    }
    SafeRelease(ref ad);
   }
  } finally { SafeRelease(ref factory); }
  return best;
 }

 IntPtr LoadComputeShader(string resName) {
  using (Stream s = typeof(GpuPathTracer).Assembly.GetManifestResourceStream(resName)) {
   if (s == null) return IntPtr.Zero;
   byte[] bc = new byte[s.Length]; s.Read(bc, 0, bc.Length);
   GCHandle h = GCHandle.Alloc(bc, GCHandleType.Pinned);
   try {
    IntPtr cs;
    return VTable<CreateCSFn>(device, 18)(device, h.AddrOfPinnedObject(), (IntPtr)bc.Length, IntPtr.Zero, out cs) >= 0 ? cs : IntPtr.Zero;
   } finally { h.Free(); }
  }
 }

 IntPtr CreateStructuredBuffer(Array data, int count, int stride, uint bindFlags, int usage, uint cpuAccess) {
  D3D11_BUFFER_DESC desc = new D3D11_BUFFER_DESC {
   ByteWidth = (uint)(Math.Max(1, count) * stride), Usage = usage, BindFlags = bindFlags, CPUAccessFlags = cpuAccess,
   MiscFlags = (bindFlags & (D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_UNORDERED_ACCESS)) != 0 ? D3D11_RESOURCE_MISC_BUFFER_STRUCTURED : 0u,
   StructureByteStride = (uint)stride
  };
  IntPtr buf;
  if (data != null && count > 0) {
   GCHandle h = GCHandle.Alloc(data, GCHandleType.Pinned);
   try {
    D3D11_SUBRESOURCE_DATA init = new D3D11_SUBRESOURCE_DATA { pSysMem = h.AddrOfPinnedObject() };
    IntPtr ip = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(D3D11_SUBRESOURCE_DATA)));
    try { Marshal.StructureToPtr(init, ip, false); if (VTable<CreateBufferFn>(device, 3)(device, ref desc, ip, out buf) < 0) return IntPtr.Zero; return buf; }
    finally { Marshal.FreeHGlobal(ip); }
   } finally { h.Free(); }
  }
  return VTable<CreateBufferFn>(device, 3)(device, ref desc, IntPtr.Zero, out buf) >= 0 ? buf : IntPtr.Zero;
 }

 IntPtr CreateSRV(IntPtr buf, int count) {
  D3D11_SHADER_RESOURCE_VIEW_DESC d = new D3D11_SHADER_RESOURCE_VIEW_DESC { Format = 0, ViewDimension = D3D11_SRV_DIMENSION_BUFFEREX, FirstElement = 0, NumElements = (uint)Math.Max(1, count) };
  IntPtr srv; return VTable<CreateSRVFn>(device, 7)(device, buf, ref d, out srv) >= 0 ? srv : IntPtr.Zero;
 }

 IntPtr CreateUAV(IntPtr buf, int count) {
  D3D11_UNORDERED_ACCESS_VIEW_DESC d = new D3D11_UNORDERED_ACCESS_VIEW_DESC { Format = 0, ViewDimension = D3D11_UAV_DIMENSION_BUFFER, FirstElement = 0, NumElements = (uint)Math.Max(1, count) };
  IntPtr uav; return VTable<CreateUAVFn>(device, 8)(device, buf, ref d, out uav) >= 0 ? uav : IntPtr.Zero;
 }

 static float SrgbToLinear(byte c) { return (float)Math.Pow(c / 255.0, 2.2); }

 static long ComputeSceneUploadHash(IList<Model> models, RenderSettings s) {
  long h = 1469598103934665603L;
  if (s != null) h = unchecked(h * 397L ^ (s.GroundStyle ?? "").GetHashCode() ^ (s.Ground ? 1L : 0L) ^ s.Relief3D.GetHashCode());
  if (models != null) {
   for (int i = 0; i < models.Count; i++) {
    Model m = models[i];
    if (m == null || !m.Visible) continue;
    long col = ((long)m.Color.A << 24) | ((long)m.Color.R << 16) | ((long)m.Color.G << 8) | m.Color.B;
    h = unchecked(h * 1099511628211L ^ (m.PersistentId ?? "").GetHashCode() ^ m.GeometryVersion ^ (m.MaterialVersion * 65537L) ^ (col * 16777619L) ^ (m.Finish ?? "").GetHashCode() ^ m.Vertices.Count ^ m.Faces.Count);
   }
  }
  return h;
 }
 public void UploadScene(IList<Model> models,RenderSettings settings=null) {
  lock(renderGate){
   long h = ComputeSceneUploadHash(models, settings);
   if (sceneUploaded && h == lastUploadedSceneHash) { PersistentUploadSkips++; return; }
   UploadSceneCore(models,settings);
   lastUploadedSceneHash = h;
   FullSceneUploads++;
  }
 }
 void UploadSceneCore(IList<Model> models,RenderSettings settings) {
  if (!IsAvailable) return;
  sceneUploaded=false;
  List<PtTriangle> tris = new List<PtTriangle>();
  Rect3D allBounds = Geometry.Bounds(models ?? new List<Model>());
  sceneScale=allBounds.IsEmpty?20:Math.Max(.001,Math.Sqrt(allBounds.SizeX*allBounds.SizeX+allBounds.SizeY*allBounds.SizeY+allBounds.SizeZ*allBounds.SizeZ));
  sceneGroundZ=(allBounds.IsEmpty?0:Math.Min(0,allBounds.Z))-sceneScale*1e-5;
  uploadedSettings=settings??new RenderSettings();
  if(materialAtlas!=null)materialAtlas.Dispose();
  materialAtlas=new GpuMaterialAtlas(device,ctx);
  string groundFinish=uploadedSettings.GroundStyle=="Studio"?"Paint":uploadedSettings.GroundStyle=="Grass"?"Grass":uploadedSettings.GroundStyle=="Plaza"?"Tile":"Concrete";
  groundLayer=materialAtlas.Add(groundFinish,uploadedSettings.GroundStyle=="Studio"?Color.FromRgb(208,208,204):Surfaces.DefaultColor(groundFinish));
  groundRepeat=Math.Max(.0001,sceneScale*.16);

  if (models != null) {
   foreach (Model m in models) {
    if (m == null || !m.Visible) continue;
    var normals=m.CornerNormals();
    for (int f = 0; f < m.Faces.Count; f++) {
     if (m.IsFaceHidden(f)) continue;
     string fin = m.GetFaceFinish(f);
     Color col = m.GetFaceColor(f);
     bool isMirror = (fin ?? "").IndexOf("Mirror", StringComparison.OrdinalIgnoreCase) >= 0;
     bool isGlass = MaterialProfiles.Glass(fin) || MaterialProfiles.Water(fin);
     bool isMetal = MaterialProfiles.Metal(fin) || isMirror;
     bool isEmissive = MaterialProfiles.Emissive(fin);
     var profile=PbrMaterialLibrary.GetProfile(fin);
     float rough=isMirror?.02f:profile.Roughness;
     float metal=isMetal?1f:0f;
     float trans=isGlass?1f:0f;
     float ior = MaterialProfiles.Water(fin) ? 1.333f : (isGlass ? 1.52f : 1.5f);
     float emis=isEmissive?4.5f:0f;
     float ar = SrgbToLinear(col.R), ag = SrgbToLinear(col.G), ab = SrgbToLinear(col.B);
     Vector3D fn = m.Normal(f);
     bool textured=Surfaces.Textured(fin);
     int layer=materialAtlas.Add(fin,col);
     float textureMode=ScannedMaterial.For(fin)!=null?2f:textured?1f:0f;

     foreach (int[] tri in m.Triangles(f)) {
      Point3D a = m.Vertices[tri[0]], b = m.Vertices[tri[1]], c = m.Vertices[tri[2]];
      var na=normals[f][Array.IndexOf(m.Faces[f],tri[0])];var nb=normals[f][Array.IndexOf(m.Faces[f],tri[1])];var nc=normals[f][Array.IndexOf(m.Faces[f],tri[2])];
      Point ua=Surfaces.UV(a,fn,m,f),ub=Surfaces.UV(b,fn,m,f),uc=Surfaces.UV(c,fn,m,f);
      tris.Add(new PtTriangle {
       Ax = (float)a.X, Ay = (float)a.Y, Az = (float)a.Z, Roughness = rough,
       Bx = (float)b.X, By = (float)b.Y, Bz = (float)b.Z, Metalness = metal,
       Cx = (float)c.X, Cy = (float)c.Y, Cz = (float)c.Z, Transmission = trans,
       Nx = (float)fn.X, Ny = (float)fn.Y, Nz = (float)fn.Z, Ior = ior,
       AlbedoR = ar, AlbedoG = ag, AlbedoB = ab, Emissive = emis,
       NaX=(float)na.X,NaY=(float)na.Y,NaZ=(float)na.Z,Ua=(float)ua.X,
       NbX=(float)nb.X,NbY=(float)nb.Y,NbZ=(float)nb.Z,Va=(float)ua.Y,
       NcX=(float)nc.X,NcY=(float)nc.Y,NcZ=(float)nc.Z,Ub=(float)ub.X,
       Vb=(float)ub.Y,Uc=(float)uc.X,Vc=(float)uc.Y,Layer=layer,
       F0R=profile.F0R,F0G=profile.F0G,F0B=profile.F0B,CoatAniso=isMetal?-profile.Anisotropy:profile.ClearCoat,
       MappingMode=m.UvMode==UvMappingMode.Triplanar?1:0,TextureMode=textureMode,TextureScale=(float)(1/Math.Max(1e-6,m.TextureSize))
      });
     }
    }
   }
  }
  materialAtlas.Upload();

  // Build flat linear GPU BVH (sibling pair layout: Left = LeftOrFirst, Right = LeftOrFirst + 1)
  PtTriangle[] triArr = tris.ToArray();
  List<PtBvhNode> nodes = new List<PtBvhNode>();
  if (triArr.Length > 0) {
   nodes.Add(new PtBvhNode()); // Root node at 0
   BuildTriBvh(triArr, 0, triArr.Length, 0, nodes);
  }
  var lightData=new List<float>();double totalPower=0;
  for(int i=0;i<triArr.Length;i++) {
   var t=triArr[i];if(t.Emissive<=0)continue;
   var a=new Vector3D(t.Bx-t.Ax,t.By-t.Ay,t.Bz-t.Az);
   var b=new Vector3D(t.Cx-t.Ax,t.Cy-t.Ay,t.Cz-t.Az);
   double area=Vector3D.CrossProduct(a,b).Length*.5;
   double power=area*(t.AlbedoR*.2126+t.AlbedoG*.7152+t.AlbedoB*.0722)*t.Emissive;
   if(power<=0)continue;
   totalPower+=power;lightData.Add(i);lightData.Add((float)totalPower);lightData.Add((float)area);lightData.Add((float)power);
  }
  lightCount=lightData.Count/4;
  if(totalPower>0)for(int i=0;i<lightData.Count;i+=4) {
   lightData[i+1]/=(float)totalPower;lightData[i+3]/=(float)totalPower;
   int ti=(int)lightData[i];triArr[ti].Pad=lightData[i+3]/lightData[i+2];
  }
  SafeRelease(ref lightSrv);SafeRelease(ref lightBuf);
  lightBuf=CreateStructuredBuffer(lightData.ToArray(),lightCount,16,D3D11_BIND_SHADER_RESOURCE,D3D11_USAGE_DEFAULT,0);
  lightSrv=CreateSRV(lightBuf,lightCount);

  SafeRelease(ref triSrv); SafeRelease(ref triBuf);
  SafeRelease(ref bvhSrv); SafeRelease(ref bvhBuf);
  uploadedTriCount = triArr.Length;
  uploadedNodeCount = nodes.Count;
  if (uploadedTriCount > 0) {
   triBuf = CreateStructuredBuffer(triArr, uploadedTriCount, Marshal.SizeOf(typeof(PtTriangle)), D3D11_BIND_SHADER_RESOURCE, D3D11_USAGE_DEFAULT, 0);
   triSrv = CreateSRV(triBuf, uploadedTriCount);
   bvhBuf = CreateStructuredBuffer(nodes.ToArray(), uploadedNodeCount, Marshal.SizeOf(typeof(PtBvhNode)), D3D11_BIND_SHADER_RESOURCE, D3D11_USAGE_DEFAULT, 0);
   bvhSrv = CreateSRV(bvhBuf, uploadedNodeCount);
  }
  if(uploadedTriCount>0&&(triSrv==IntPtr.Zero||bvhSrv==IntPtr.Zero))throw new InvalidOperationException("Scene upload failed.");
  sceneUploaded=true;
 }

 static void BuildTriBvh(PtTriangle[] tris, int start, int count, int nodeIdx, List<PtBvhNode> nodes,int depth=0) {
  float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
  float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
  float cMinX = float.MaxValue, cMinY = float.MaxValue, cMinZ = float.MaxValue;
  float cMaxX = float.MinValue, cMaxY = float.MinValue, cMaxZ = float.MinValue;
  for (int i = start; i < start + count; i++) {
   PtTriangle t = tris[i];
   float tx0 = Math.Min(t.Ax, Math.Min(t.Bx, t.Cx)), tx1 = Math.Max(t.Ax, Math.Max(t.Bx, t.Cx));
   float ty0 = Math.Min(t.Ay, Math.Min(t.By, t.Cy)), ty1 = Math.Max(t.Ay, Math.Max(t.By, t.Cy));
   float tz0 = Math.Min(t.Az, Math.Min(t.Bz, t.Cz)), tz1 = Math.Max(t.Az, Math.Max(t.Bz, t.Cz));
   if (tx0 < minX) minX = tx0; if (ty0 < minY) minY = ty0; if (tz0 < minZ) minZ = tz0;
   if (tx1 > maxX) maxX = tx1; if (ty1 > maxY) maxY = ty1; if (tz1 > maxZ) maxZ = tz1;
   float cx = (tx0 + tx1) * 0.5f, cy = (ty0 + ty1) * 0.5f, cz = (tz0 + tz1) * 0.5f;
   if (cx < cMinX) cMinX = cx; if (cy < cMinY) cMinY = cy; if (cz < cMinZ) cMinZ = cz;
   if (cx > cMaxX) cMaxX = cx; if (cy > cMaxY) cMaxY = cy; if (cz > cMaxZ) cMaxZ = cz;
  }
  if (count <= 4||depth>=30) {
   nodes[nodeIdx] = new PtBvhNode { MinX = minX - 1e-4f, MinY = minY - 1e-4f, MinZ = minZ - 1e-4f, LeftOrFirst = (uint)start, MaxX = maxX + 1e-4f, MaxY = maxY + 1e-4f, MaxZ = maxZ + 1e-4f, Count = (uint)count };
   return;
  }
  float ex = cMaxX - cMinX, ey = cMaxY - cMinY, ez = cMaxZ - cMinZ;
  int axis = ex >= ey && ex >= ez ? 0 : (ey >= ez ? 1 : 2);
  float split = axis == 0 ? (cMinX + cMaxX) * 0.5f : (axis == 1 ? (cMinY + cMaxY) * 0.5f : (cMinZ + cMaxZ) * 0.5f);
  int mid = start;
  for (int i = start; i < start + count; i++) {
   PtTriangle t = tris[i];
   float cv = axis == 0 ? (t.Ax + t.Bx + t.Cx) / 3f : (axis == 1 ? (t.Ay + t.By + t.Cy) / 3f : (t.Az + t.Bz + t.Cz) / 3f);
   if (cv < split) { PtTriangle tmp = tris[i]; tris[i] = tris[mid]; tris[mid] = tmp; mid++; }
  }
  int leftCount = mid - start;
  if (leftCount == 0 || leftCount == count) leftCount = count / 2;

  int leftIdx = nodes.Count;
  nodes.Add(new PtBvhNode());
  nodes.Add(new PtBvhNode());
  nodes[nodeIdx] = new PtBvhNode { MinX = minX - 1e-4f, MinY = minY - 1e-4f, MinZ = minZ - 1e-4f, LeftOrFirst = (uint)leftIdx, MaxX = maxX + 1e-4f, MaxY = maxY + 1e-4f, MaxZ = maxZ + 1e-4f, Count = 0 };
  BuildTriBvh(tris, start, leftCount, leftIdx, nodes,depth+1);
  BuildTriBvh(tris, start + leftCount, count - leftCount, leftIdx + 1, nodes,depth+1);
 }

 void EnsureTargetBuffers(int width, int height) {
  if (allocW == width && allocH == height && accumUav != IntPtr.Zero) return;
  SafeRelease(ref stagingBuf); SafeRelease(ref outUav); SafeRelease(ref outBuf);
  SafeRelease(ref accumUav); SafeRelease(ref accumBuf);
  SafeRelease(ref guideUav);SafeRelease(ref guideBuf);SafeRelease(ref albedoUav);SafeRelease(ref albedoBuf);
  SafeRelease(ref filterUav);SafeRelease(ref filterBuf);
  int pixels = width * height;
  accumBuf = CreateStructuredBuffer(null, pixels, 16, D3D11_BIND_UNORDERED_ACCESS, D3D11_USAGE_DEFAULT, 0);
  accumUav = CreateUAV(accumBuf, pixels);
  outBuf = CreateStructuredBuffer(null, pixels, 4, D3D11_BIND_UNORDERED_ACCESS, D3D11_USAGE_DEFAULT, 0);
  outUav = CreateUAV(outBuf, pixels);
  stagingBuf = CreateStructuredBuffer(null, pixels, 4, 0, D3D11_USAGE_STAGING, D3D11_CPU_ACCESS_READ);
  allocW = width; allocH = height;
  guideBuf=CreateStructuredBuffer(null,pixels,16,D3D11_BIND_UNORDERED_ACCESS,D3D11_USAGE_DEFAULT,0);
  guideUav=CreateUAV(guideBuf,pixels);
  albedoBuf=CreateStructuredBuffer(null,pixels,16,D3D11_BIND_UNORDERED_ACCESS,D3D11_USAGE_DEFAULT,0);
  albedoUav=CreateUAV(albedoBuf,pixels);
  filterBuf=CreateStructuredBuffer(null,pixels,16,D3D11_BIND_UNORDERED_ACCESS,D3D11_USAGE_DEFAULT,0);
  filterUav=CreateUAV(filterBuf,pixels);
 }

 public BitmapSource Render(CameraFrame cam, int width, int height, int samples = 32, int maxBounces = 4, int aovMode = 0, double sunAzDeg = 225, double sunElDeg = 42, double exposure = 1.0, double ambientScale = 0.85) {
  return Render(cam,width,height,samples,maxBounces,aovMode,new RenderSettings{SunAzimuth=sunAzDeg,SunElevation=sunElDeg,Exposure=exposure,AmbientIntensity=ambientScale},CancellationToken.None,null);
 }

 public BitmapSource Render(CameraFrame cam,int width,int height,int samples,int maxBounces,int aovMode,RenderSettings settings,CancellationToken token,Action<int> progress) {
  lock(renderGate) {
  try{return RenderCore(cam,width,height,samples,maxBounces,aovMode,settings,token,progress);}
  finally {
   if(ctx!=IntPtr.Zero) {
    VTable<CSSetShaderFn>(ctx,69)(ctx,IntPtr.Zero,IntPtr.Zero,0);
    VTable<CSSetUAVsFn>(ctx,68)(ctx,0,5,new IntPtr[5],new uint[5]);
    VTable<CSSetSRVsFn>(ctx,67)(ctx,0,11,new IntPtr[11]);
   }
  }
  }
 }
 void WaitForGpu(CancellationToken token) {
  VTable<EndQueryFn>(ctx,28)(ctx,fence);
  var status=VTable<QueryStatusFn>(ctx,29);int result;
  while((result=status(ctx,fence,IntPtr.Zero,0,0))==1){token.ThrowIfCancellationRequested();Thread.Sleep(1);}
  Marshal.ThrowExceptionForHR(result);
 }
 void SetEnvironmentDistribution(LightProbe probe,RenderSettings settings) {
  if(probe==distributionProbe&&distributionSun==settings.SunIntensity&&distributionAmbient==settings.AmbientIntensity&&(probe==null||environmentSrv!=IntPtr.Zero))return;
  SafeRelease(ref environmentSrv);SafeRelease(ref environmentBuf);
  distributionProbe=probe;distributionSun=settings.SunIntensity;distributionAmbient=settings.AmbientIntensity;
  if(probe==null)return;
  int w=probe.Width,h=w/2,count=w*h;var density=new double[count];var luminance=new double[count];double total=0;
  for(int i=0;i<count;i++) {
   Rgb rgb=LightProbe.Decode(probe.Fill[0][i])*settings.AmbientIntensity+LightProbe.Decode(probe.Key[0][i])*settings.SunIntensity;
   luminance[i]=Math.Max(1e-8,rgb.R*.2126+rgb.G*.7152+rgb.B*.0722);
  }
  for(int y=0;y<h;y++) {
   double solidAngle=2*Math.PI/w*(Math.Cos(Math.PI*y/h)-Math.Cos(Math.PI*(y+1)/h));
   for(int x=0;x<w;x++) {
    int i=y*w+x;double importance=0;
    // Cover the bilinear footprint around bright HDR texels, including the wrap seam and poles.
    for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++)importance=Math.Max(importance,luminance[Math.Max(0,Math.Min(h-1,y+dy))*w+((x+dx+w)%w)]);
    density[i]=importance*solidAngle;total+=density[i];
   }
  }
  var values=new float[count*4];var scaled=new double[count];var small=new Stack<int>();var large=new Stack<int>();
  for(int i=0;i<count;i++) {
   int y=i/w;double area=2*Math.PI/w*(Math.Cos(Math.PI*y/h)-Math.Cos(Math.PI*(y+1)/h));
   values[i*4+2]=(float)(density[i]/total/area);scaled[i]=density[i]*count/total;
   if(scaled[i]<1)small.Push(i);else large.Push(i);
  }
  while(small.Count>0&&large.Count>0) {
   int a=small.Pop(),b=large.Pop();values[a*4]=(float)scaled[a];values[a*4+1]=b;
   scaled[b]+=scaled[a]-1;if(scaled[b]<1)small.Push(b);else large.Push(b);
  }
  while(large.Count>0){int i=large.Pop();values[i*4]=1;values[i*4+1]=i;}
  while(small.Count>0){int i=small.Pop();values[i*4]=1;values[i*4+1]=i;}
  environmentBuf=CreateStructuredBuffer(values,count,16,D3D11_BIND_SHADER_RESOURCE,D3D11_USAGE_DEFAULT,0);
  environmentSrv=CreateSRV(environmentBuf,count);
 }
 BitmapSource RenderCore(CameraFrame cam,int width,int height,int samples,int maxBounces,int aovMode,RenderSettings settings,CancellationToken token,Action<int> progress) {
  if (!IsAvailable) throw new Exception("Hardware Direct3D 11 Compute (cs_5_0) is unavailable for GPU Path Tracing.");
  if(width<1||height<1||width>16384||height>16384)throw new ArgumentOutOfRangeException("Invalid render dimensions");
  if(!sceneUploaded)throw new InvalidOperationException("Upload a scene before rendering.");
  samples=Math.Max(1,Math.Min(4096,samples));
  token.ThrowIfCancellationRequested();
  EnsureTargetBuffers(width, height);
  var probe=lightingProbe.Apply(ctx,settings,cam,width/(double)height,true);
  Color directColor,topColor,horizonColor;
  GpuRenderViewport.LightingColors(settings,out directColor,out topColor,out horizonColor);
  var top=Rgb.From(topColor);var horizon=Rgb.From(horizonColor);
  materialAtlas.Bind();
  SetEnvironmentDistribution(probe==null?null:probe.Probe,settings);
  VTable<CSSetSRVsFn>(ctx,67)(ctx,4,2,new[]{lightSrv,environmentSrv});

  Point3D eye = cam.Position;
  Vector3D fwd = -cam.Radial; fwd.Normalize();
  Vector3D right = cam.Right; right.Normalize();
  Vector3D up = cam.Up; up.Normalize();

  double az=settings.SunAzimuth*Math.PI/180,el=settings.SunElevation*Math.PI/180;
  Vector3D sunDir = new Vector3D(Math.Cos(el) * Math.Cos(az), Math.Cos(el) * Math.Sin(az), Math.Sin(el));
  sunDir.Normalize();

  uint gx = (uint)((width + 7) / 8), gy = (uint)((height + 7) / 8);
  IntPtr[] srvs = { triSrv, bvhSrv };
  IntPtr[] uavs={accumUav,outUav,guideUav,albedoUav};
  uint[] cnts=new uint[4];

  Stopwatch sw = Stopwatch.StartNew();
  PathTraceParamsCB cb=new PathTraceParamsCB();
  for (int s = 0; s < Math.Max(1, samples); s++) {
   token.ThrowIfCancellationRequested();
   cb = new PathTraceParamsCB {
    CamPosX = (float)eye.X, CamPosY = (float)eye.Y, CamPosZ = (float)eye.Z, FovRad = (float)(cam.FieldOfView * Math.PI / 180.0),
    CamFwdX = (float)fwd.X, CamFwdY = (float)fwd.Y, CamFwdZ = (float)fwd.Z, Aspect = (float)width / Math.Max(1, height),
    CamRightX = (float)right.X, CamRightY = (float)right.Y, CamRightZ = (float)right.Z, WorldWidth = (float)cam.Width,
    CamUpX = (float)up.X, CamUpY = (float)up.Y, CamUpZ = (float)up.Z, IsPerspective = cam.Perspective ? 1f : 0f,
    SunDirX = (float)sunDir.X, SunDirY = (float)sunDir.Y, SunDirZ = (float)sunDir.Z, SunIntensity = (float)settings.SunIntensity,
    SunColR=probe==null?directColor.R/255f*3.2f:(float)probe.Probe.KeyFlux.R,SunColG=probe==null?directColor.G/255f*3.2f:(float)probe.Probe.KeyFlux.G,SunColB=probe==null?directColor.B/255f*3.2f:(float)probe.Probe.KeyFlux.B,
    SunSoftness=(float)((probe==null?.012:probe.Probe.KeyRadius)*settings.SunSoftness),
    SkyZenR=(float)top.R,SkyZenG=(float)top.G,SkyZenB=(float)top.B,AmbientScale=(float)settings.AmbientIntensity,
    SkyHorR=(float)horizon.R,SkyHorG=(float)horizon.G,SkyHorB=(float)horizon.B,GroundZ=(float)sceneGroundZ,
    Width = (uint)width, Height = (uint)height, SampleIndex = (uint)s, MaxBounces = (uint)Math.Max(1, Math.Min(12, maxBounces)),
    TriCount = (uint)uploadedTriCount, NodeCount = (uint)uploadedNodeCount, AovMode = (uint)aovMode, Exposure = (float)settings.Exposure,
    RayEpsilon=(float)Math.Max(1e-7,sceneScale*1e-6),SceneScale=(float)sceneScale,GroundEnabled=settings.Ground&&!settings.Transparent?1:0,EmissiveScale=(float)settings.EmissiveStrength,
    ReliefScale=settings.Relief3D?(float)settings.ReliefStrength:0,GroundLayer=groundLayer,GroundRoughness=uploadedSettings.GroundStyle=="Studio"?.48f:uploadedSettings.GroundStyle=="Plaza"?.14f:uploadedSettings.GroundStyle=="Grass"?.9f:.78f,GroundTexture=uploadedSettings.GroundStyle=="Studio"?0:1,
    DenoiseEnabled=settings.Denoise?1:0,Transparent=settings.Transparent?1:0,GroundRepeat=(float)groundRepeat,GroundScanned=uploadedSettings.GroundStyle=="Concrete"?1:0,
    LightCount=(uint)lightCount,EnvironmentWidth=probe==null?0u:(uint)probe.Probe.Width,EnvironmentHeight=probe==null?0u:(uint)probe.Probe.Width/2,
    LensRadius=(float)(settings.Aperture*cam.Distance),FocusDistance=(float)cam.Distance,DiffuseBounces=settings.IndirectBounces,PostBloom=(float)settings.Bloom
   };
   GCHandle h = GCHandle.Alloc(cb, GCHandleType.Pinned);
   try { VTable<UpdateSubresourceFn>(ctx, 48)(ctx, cbParams, 0, IntPtr.Zero, h.AddrOfPinnedObject(), 0, 0); }
   finally { h.Free(); }

   VTable<CSSetShaderFn>(ctx, 69)(ctx, csTrace, IntPtr.Zero, 0);
   VTable<CSSetCBsFn>(ctx, 71)(ctx, 0, 1, new[] { cbParams });
   VTable<CSSetSRVsFn>(ctx, 67)(ctx, 0, 2, srvs);
   VTable<CSSetUAVsFn>(ctx, 68)(ctx, 0, 4, uavs, cnts);
   VTable<DispatchFn>(ctx, 41)(ctx, gx, gy, 1);
   if((s+1)%4==0){WaitForGpu(token);if(progress!=null)progress((s+1)*95/samples);}
  }
  if(settings.Denoise&&aovMode==0) {
   IntPtr source=accumUav,destination=filterUav;
   for(int step=1;step<=4;step*=2) {
    token.ThrowIfCancellationRequested();
    cb.EnvironmentPad=step;
    var pin=GCHandle.Alloc(cb,GCHandleType.Pinned);
    try{VTable<UpdateSubresourceFn>(ctx,48)(ctx,cbParams,0,IntPtr.Zero,pin.AddrOfPinnedObject(),0,0);}
    finally{pin.Free();}
    VTable<CSSetUAVsFn>(ctx,68)(ctx,0,5,new[]{source,outUav,guideUav,albedoUav,destination},new uint[5]);
    VTable<CSSetShaderFn>(ctx,69)(ctx,csDenoise,IntPtr.Zero,0);
    VTable<DispatchFn>(ctx,41)(ctx,gx,gy,1);
    var swap=source;source=destination;destination=swap;
   }
   VTable<CSSetUAVsFn>(ctx,68)(ctx,0,5,new[]{source,outUav,guideUav,albedoUav,IntPtr.Zero},new uint[5]);
  }

  // Tone-map & resolve accumulated linear buffer into BGRA8888
  VTable<CSSetShaderFn>(ctx, 69)(ctx, csResolve, IntPtr.Zero, 0);
  VTable<DispatchFn>(ctx, 41)(ctx, gx, gy, 1);

  // Unbind
  VTable<CSSetShaderFn>(ctx, 69)(ctx, IntPtr.Zero, IntPtr.Zero, 0);
  VTable<CSSetUAVsFn>(ctx,68)(ctx,0,5,new IntPtr[5],new uint[5]);
  VTable<CSSetSRVsFn>(ctx, 67)(ctx, 0, 2, new[] { IntPtr.Zero, IntPtr.Zero });

  // Single readback at the end!
  VTable<CopyResourceFn>(ctx, 47)(ctx, stagingBuf, outBuf);
  D3D11_MAPPED_SUBRESOURCE map;
  if (VTable<MapFn>(ctx, 14)(ctx, stagingBuf, 0, D3D11_MAP_READ, 0, out map) < 0) throw new Exception("Path tracer readback failed.");
  byte[] pixels = new byte[width * height * 4];
  try { Marshal.Copy(map.pData, pixels, 0, pixels.Length); }
  finally { VTable<UnmapFn>(ctx, 15)(ctx, stagingBuf, 0); }
  sw.Stop();

  double totalRays = (double)width * height * samples * maxBounces;
  ComputeScheduler.LastPathTraceSpp = samples;
  ComputeScheduler.LastPathTraceMraysPerSec = sw.Elapsed.TotalSeconds > 1e-4 ? (totalRays / 1e6) / sw.Elapsed.TotalSeconds : 0;

  BitmapSource bmp = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
  bmp.Freeze();
  token.ThrowIfCancellationRequested();if(progress!=null)progress(100);
  return bmp;
 }

 public void Dispose() {
  lock(renderGate) {
  IsAvailable=false;sceneUploaded=false;
  if(lightingProbe!=null){lightingProbe.Dispose();lightingProbe=null;}
  if(materialAtlas!=null){materialAtlas.Dispose();materialAtlas=null;}
  SafeRelease(ref lightSrv);SafeRelease(ref lightBuf);SafeRelease(ref environmentSrv);SafeRelease(ref environmentBuf);
  SafeRelease(ref guideUav);SafeRelease(ref guideBuf);SafeRelease(ref albedoUav);SafeRelease(ref albedoBuf);SafeRelease(ref fence);
  SafeRelease(ref filterUav);SafeRelease(ref filterBuf);SafeRelease(ref csDenoise);
  SafeRelease(ref stagingBuf); SafeRelease(ref outUav); SafeRelease(ref outBuf);
  SafeRelease(ref accumUav); SafeRelease(ref accumBuf);
  SafeRelease(ref bvhSrv); SafeRelease(ref bvhBuf);
  SafeRelease(ref triSrv); SafeRelease(ref triBuf);
  SafeRelease(ref cbParams); SafeRelease(ref csResolve); SafeRelease(ref csTrace);
  SafeRelease(ref ctx); SafeRelease(ref device);
  }
 }
}

public class GpuPathTracerWindow : Window {
 BitmapSource lastImage;
 public GpuPathTracerWindow(Window owner, Scene scene, CameraFrame cam) {
  Owner = owner;
  Title = "CadSketch GPU Monte Carlo Path Tracer (Direct3D 11 Compute cs_5_0)";
  Width = 1040; Height = 700;
  WindowStartupLocation = WindowStartupLocation.CenterOwner;
  Background = new SolidColorBrush(Color.FromRgb(22, 26, 32));

  DockPanel root = new DockPanel();
  Content = root;

  WrapPanel bar = new WrapPanel { Margin = new Thickness(12, 10, 12, 8), VerticalAlignment = VerticalAlignment.Center };
  DockPanel.SetDock(bar, Dock.Top);

  ComboBox sppBox = new ComboBox { Width = 90, Margin = new Thickness(4, 0, 10, 0) };
  foreach (int s in new[] { 16, 32, 64, 128, 256 }) sppBox.Items.Add(s + " SPP");
  sppBox.SelectedIndex = 2;

  ComboBox bounceBox = new ComboBox { Width = 105, Margin = new Thickness(4, 0, 10, 0) };
  foreach (int b in new[] { 1, 2, 4, 6, 8 }) bounceBox.Items.Add(b + " Bounces");
  bounceBox.SelectedIndex = 2;

  ComboBox aovBox = new ComboBox { Width = 110, Margin = new Thickness(4, 0, 10, 0) };
  foreach (string a in new[] { "Beauty (GI)", "AOV: Albedo", "AOV: Normal", "AOV: Depth" }) aovBox.Items.Add(a);
  aovBox.SelectedIndex = 0;

  Button renderBtn = new Button { Content = "▶ Render GPU Path Trace", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 0) };
  Button saveBtn = new Button { Content = "Save PNG…", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 10, 0), IsEnabled = false };
  var stopBtn=new Button{Content="Stop",Padding=new Thickness(10,5,10,5),Margin=new Thickness(0,0,8,0),IsEnabled=false};
  CancellationTokenSource cancellation=null;
  stopBtn.Click+=(s,e)=>{if(cancellation!=null)cancellation.Cancel();};
  Closing+=(s,e)=>{if(cancellation!=null)cancellation.Cancel();};
  TextBlock info = new TextBlock { Foreground = Brushes.LightGray, VerticalAlignment = VerticalAlignment.Center, Text = "Ready" };

  bar.Children.Add(new TextBlock { Text = "Samples:", Foreground = Brushes.WhiteSmoke, VerticalAlignment = VerticalAlignment.Center });
  bar.Children.Add(sppBox);
  bar.Children.Add(new TextBlock { Text = "GI Bounces:", Foreground = Brushes.WhiteSmoke, VerticalAlignment = VerticalAlignment.Center });
  bar.Children.Add(bounceBox);
  bar.Children.Add(new TextBlock { Text = "Pass:", Foreground = Brushes.WhiteSmoke, VerticalAlignment = VerticalAlignment.Center });
  bar.Children.Add(aovBox);
  bar.Children.Add(renderBtn);
  bar.Children.Add(stopBtn);
  bar.Children.Add(saveBtn);
  bar.Children.Add(info);
  root.Children.Add(bar);

  Image preview = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(10) };
  root.Children.Add(preview);

  Func<Task> doRender=async()=>{
   if(cancellation!=null)return;
   int[] spps = { 16, 32, 64, 128, 256 };
   int[] bncs = { 1, 2, 4, 6, 8 };
   int spp = spps[Math.Max(0, sppBox.SelectedIndex)];
   int bnc = bncs[Math.Max(0, bounceBox.SelectedIndex)];
   int aov = Math.Max(0, aovBox.SelectedIndex);
   var snapshot=scene.Items.Select(m=>m.Copy()).ToList();
   var settings=new RenderSettings();
   cancellation=new CancellationTokenSource();var token=cancellation.Token;
   renderBtn.IsEnabled=false;saveBtn.IsEnabled=false;stopBtn.IsEnabled=true;
   IProgress<int> progress=new Progress<int>(p=>info.Text="Rendering · "+p+"% · "+spp+" samples");
   var sw=Stopwatch.StartNew();string adapter="";int triangles=0;
   try {
    lastImage=await Task.Run(()=>{
     using(var pt=new GpuPathTracer()) {
      if(!pt.IsAvailable)throw new InvalidOperationException("GPU compute is unavailable.");
      pt.UploadScene(snapshot,settings);adapter=pt.AdapterName;triangles=pt.TriangleCount;
      return pt.Render(cam,960,540,spp,bnc,aov,settings,token,p=>progress.Report(p));
     }
    },token);
    token.ThrowIfCancellationRequested();preview.Source=lastImage;saveBtn.IsEnabled=true;
    info.Text=string.Format(CultureInfo.InvariantCulture,"{0} · {1:N0} triangles · {2} samples · {3:0.0} s",adapter,triangles,spp,sw.Elapsed.TotalSeconds);
   }catch(OperationCanceledException){info.Text="Render stopped.";}
   catch(Exception ex){info.Text=ex.Message;}
   finally{cancellation.Dispose();cancellation=null;renderBtn.IsEnabled=true;stopBtn.IsEnabled=false;}
  };

  renderBtn.Click+=async(s,e)=>await doRender();
  saveBtn.Click += (s, e) => {
   if (lastImage == null) return;
   SaveFileDialog sd = new SaveFileDialog { Filter = "PNG Image (*.png)|*.png", DefaultExt = ".png", FileName = "pathtrace-gpu.png" };
   if (sd.ShowDialog(this) == true) {
    PngBitmapEncoder enc = new PngBitmapEncoder();
    enc.Frames.Add(BitmapFrame.Create(lastImage));
    using (FileStream fs = File.Create(sd.FileName)) enc.Save(fs);
   }
  };
  Loaded+=async(s,e)=>await doRender();
 }
}
}
