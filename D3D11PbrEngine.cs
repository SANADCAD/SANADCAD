using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace CadSketch {
// Native Direct3D 11 + HLSL PBR GPU Renderer with Texture Mapping, Shadow Mapping, IBL, and ACES Tone Mapping.
internal sealed class D3D11PbrEngine : IDisposable {
 internal const int MaxLights = 8;
 const int DXGI_FORMAT_R16G16B16A16_FLOAT = 10;
 const int DXGI_FORMAT_R11G11B10_FLOAT = 26;
 const int D3D_DRIVER_TYPE_UNKNOWN = 0;
 const int D3D_DRIVER_TYPE_HARDWARE = 1;
 const int D3D_DRIVER_TYPE_WARP = 5;
 const int D3D11_SDK_VERSION = 7;
 const int D3D11_USAGE_DEFAULT = 0;
 const int D3D11_USAGE_STAGING = 3;
 const int D3D11_BIND_VERTEX_BUFFER = 0x1;
 const int D3D11_BIND_INDEX_BUFFER = 0x2;
 const int D3D11_BIND_CONSTANT_BUFFER = 0x4;
 const int D3D11_BIND_SHADER_RESOURCE = 0x8;
 const int D3D11_BIND_RENDER_TARGET = 0x20;
 const int D3D11_BIND_DEPTH_STENCIL = 0x40;
 const int D3D11_CPU_ACCESS_READ = 0x20000;
 const int DXGI_FORMAT_R32G32B32_FLOAT = 6;
 const int DXGI_FORMAT_R32G32_FLOAT = 16;
 const int DXGI_FORMAT_R32_TYPELESS = 39;
 const int DXGI_FORMAT_D32_FLOAT = 40;
 const int DXGI_FORMAT_R32_FLOAT = 41;
 const int DXGI_FORMAT_R32_UINT = 42;
 const int DXGI_FORMAT_D24_UNORM_S8_UINT = 45;
 const int DXGI_FORMAT_B8G8R8A8_UNORM = 87;
 const int D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST = 4;
 const int D3D11_MAP_READ = 1;
 const int D3D11_CLEAR_DEPTH = 1;

 [DllImport("dxgi.dll")]
 static extern int CreateDXGIFactory1([In] ref Guid riid, out IntPtr ppFactory);

 [DllImport("d3d11.dll")]
 static extern int D3D11CreateDevice(IntPtr pAdapter, int driverType, IntPtr software, uint flags, IntPtr pFeatureLevels, uint featureLevels, uint sdkVersion, out IntPtr ppDevice, out int pFeatureLevel, out IntPtr ppImmediateContext);

 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EnumAdapters1Fn(IntPtr factory, uint index, out IntPtr adapter);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetDesc1Fn(IntPtr adapter, out DXGI_ADAPTER_DESC1 desc);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint ReleaseFn(IntPtr self);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateBufferFn(IntPtr dev, ref D3D11_BUFFER_DESC desc, IntPtr initData, out IntPtr buf);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateTexture2DFn(IntPtr dev, ref D3D11_TEXTURE2D_DESC desc, IntPtr initData, out IntPtr tex);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateSRVFn(IntPtr dev, IntPtr res, ref D3D11_SHADER_RESOURCE_VIEW_DESC desc, out IntPtr srv);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateRTVFn(IntPtr dev, IntPtr res, IntPtr desc, out IntPtr rtv);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateDSVFn(IntPtr dev, IntPtr res, ref D3D11_DEPTH_STENCIL_VIEW_DESC desc, out IntPtr dsv);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateInputLayoutFn(IntPtr dev, [In] D3D11_INPUT_ELEMENT_DESC[] elems, uint count, IntPtr bc, IntPtr bcLen, out IntPtr layout);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateVSFn(IntPtr dev, IntPtr bc, IntPtr bcLen, IntPtr linkage, out IntPtr vs);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreatePSFn(IntPtr dev, IntPtr bc, IntPtr bcLen, IntPtr linkage, out IntPtr ps);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateRastFn(IntPtr dev, ref D3D11_RASTERIZER_DESC desc, out IntPtr rs);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateSamplerFn(IntPtr dev, ref D3D11_SAMPLER_DESC desc, out IntPtr samp);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateDSVNullFn(IntPtr dev, IntPtr res, IntPtr desc, out IntPtr dsv);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateBlendFn(IntPtr dev, ref D3D11_BLEND_DESC desc, out IntPtr bs);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateDSSFn(IntPtr dev, ref D3D11_DEPTH_STENCIL_DESC desc, out IntPtr dss);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void OMSetBlendFn(IntPtr ctx, IntPtr bs, [In] float[] factor, uint mask);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void OMSetDSSFn(IntPtr ctx, IntPtr dss, uint stencilRef);

 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetCBsFn(IntPtr ctx, uint slot, uint num, [In] IntPtr[] bufs);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void PSSetSRVsFn(IntPtr ctx, uint slot, uint num, [In] IntPtr[] srvs);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void SetShaderFn(IntPtr ctx, IntPtr shader, IntPtr cls, uint numCls);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void PSSetSamplersFn(IntPtr ctx, uint slot, uint num, [In] IntPtr[] samps);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DrawIndexedFn(IntPtr ctx, uint idxCount, uint startIdx, int baseVtx);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DrawFn(IntPtr ctx, uint vertexCount, uint start);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int MapFn(IntPtr ctx, IntPtr res, uint sub, int mapType, uint flags, out D3D11_MAPPED_SUBRESOURCE mapped);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void UnmapFn(IntPtr ctx, IntPtr res, uint sub);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void IASetLayoutFn(IntPtr ctx, IntPtr layout);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void IASetVBsFn(IntPtr ctx, uint slot, uint num, [In] IntPtr[] bufs, [In] uint[] strides, [In] uint[] offsets);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void IASetIBFn(IntPtr ctx, IntPtr buf, int fmt, uint offset);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void IASetTopoFn(IntPtr ctx, int topo);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void OMSetRTsFn(IntPtr ctx, uint num, [In] IntPtr[] rtvs, IntPtr dsv);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void RSSetStateFn(IntPtr ctx, IntPtr rs);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void RSSetViewportsFn(IntPtr ctx, uint num, [In] D3D11_VIEWPORT[] vps);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void CopyResourceFn(IntPtr ctx, IntPtr dst, IntPtr src);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void UpdateSubresourceFn(IntPtr ctx, IntPtr dst, uint sub, IntPtr box, IntPtr src, uint rowPitch, uint depthPitch);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void ClearRTVFn(IntPtr ctx, IntPtr rtv, [In] float[] rgba);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void ClearDSVFn(IntPtr ctx, IntPtr dsv, uint flags, float depth, byte stencil);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void GenerateMipsFn(IntPtr ctx, IntPtr srv);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void ResolveSubresourceFn(IntPtr ctx, IntPtr dst, uint dstSub, IntPtr src, uint srcSub, int format);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CheckMsaaFn(IntPtr dev, int format, uint sampleCount, out uint numQualityLevels);
 [StructLayout(LayoutKind.Sequential)] struct QueryDesc {public int Type;public uint Flags;}
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateQueryFn(IntPtr dev,ref QueryDesc desc,out IntPtr query);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void EndQueryFn(IntPtr ctx,IntPtr query);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int QueryStatusFn(IntPtr ctx,IntPtr query,IntPtr data,uint bytes,uint flags);

 [StructLayout(LayoutKind.Sequential)] struct D3D11_BUFFER_DESC { public uint ByteWidth; public int Usage; public uint BindFlags; public uint CPUAccessFlags; public uint MiscFlags; public uint StructureByteStride; }
 [StructLayout(LayoutKind.Sequential)] struct D3D11_SUBRESOURCE_DATA { public IntPtr pSysMem; public uint SysMemPitch; public uint SysMemSlicePitch; }
 [StructLayout(LayoutKind.Sequential)] struct D3D11_TEXTURE2D_DESC { public uint Width, Height, MipLevels, ArraySize; public int Format; public uint SampleCount, SampleQuality; public int Usage; public uint BindFlags, CPUAccessFlags, MiscFlags; }
 [StructLayout(LayoutKind.Sequential)] struct D3D11_SHADER_RESOURCE_VIEW_DESC { public int Format, ViewDimension; public uint MostDetailedMip, MipLevels, Pad0, Pad1; }
 [StructLayout(LayoutKind.Sequential)] struct D3D11_DEPTH_STENCIL_VIEW_DESC { public int Format, ViewDimension; public uint Flags, MipSlice, Pad0, Pad1; }
 [StructLayout(LayoutKind.Sequential)] struct D3D11_INPUT_ELEMENT_DESC { [MarshalAs(UnmanagedType.LPStr)] public string SemanticName; public uint SemanticIndex; public int Format; public uint InputSlot, AlignedByteOffset; public int InputSlotClass; public uint InstanceDataStepRate; }
 [StructLayout(LayoutKind.Sequential)] struct D3D11_RASTERIZER_DESC { public int FillMode, CullMode; public int FrontCounterClockwise, DepthBias; public float DepthBiasClamp, SlopeScaledDepthBias; public int DepthClipEnable, ScissorEnable, MultisampleEnable, AntialiasedLineEnable; }
 [StructLayout(LayoutKind.Sequential)] struct D3D11_RENDER_TARGET_BLEND_DESC { public int BlendEnable, SrcBlend, DestBlend, BlendOp, SrcBlendAlpha, DestBlendAlpha, BlendOpAlpha; public byte RenderTargetWriteMask; }
 [StructLayout(LayoutKind.Sequential)] struct D3D11_BLEND_DESC { public int AlphaToCoverageEnable, IndependentBlendEnable; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public D3D11_RENDER_TARGET_BLEND_DESC[] RenderTarget; }
 [StructLayout(LayoutKind.Sequential)] struct D3D11_DEPTH_STENCILOP_DESC { public int StencilFailOp, StencilDepthFailOp, StencilPassOp, StencilFunc; }
 [StructLayout(LayoutKind.Sequential)] struct D3D11_DEPTH_STENCIL_DESC { public int DepthEnable, DepthWriteMask, DepthFunc, StencilEnable; public byte StencilReadMask, StencilWriteMask; public D3D11_DEPTH_STENCILOP_DESC FrontFace, BackFace; }
 [StructLayout(LayoutKind.Sequential)] struct D3D11_SAMPLER_DESC { public int Filter, AddressU, AddressV, AddressW; public float MipLODBias; public uint MaxAnisotropy; public int ComparisonFunc; public float Border0, Border1, Border2, Border3, MinLOD, MaxLOD; }
 [StructLayout(LayoutKind.Sequential)] struct D3D11_VIEWPORT { public float TopLeftX, TopLeftY, Width, Height, MinDepth, MaxDepth; }
 [StructLayout(LayoutKind.Sequential)] struct D3D11_MAPPED_SUBRESOURCE { public IntPtr pData; public uint RowPitch, DepthPitch; }

 [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
 struct DXGI_ADAPTER_DESC1 {
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
  public uint VendorId, DeviceId, SubSysId, Revision;
  public UIntPtr DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
  public uint AdapterLuidLow;
  public int AdapterLuidHigh;
  public uint Flags;
 }

 [StructLayout(LayoutKind.Sequential)]
 public struct PbrVertex {
  public float px, py, pz;
  public float nx, ny, nz;
  public float u, v;
  public float r, g, b, a;
  public float rough, metal, emissive, useTex;
  public float f0r, f0g, f0b, coatAniso;
  public float edge0, edge1, edge2, isBlade;
 }

 public struct DrawBatch {
  public uint StartIndex;
  public uint IndexCount;
  public IntPtr TextureSrv;
  public IntPtr PbrSrv;
  public bool Transparent;
  public bool IsGround;
  public Point3D Center;
 }

 [StructLayout(LayoutKind.Sequential)]
 struct FrameConstants {
  public float m00, m01, m02, m03, m10, m11, m12, m13, m20, m21, m22, m23, m30, m31, m32, m33;
  public float s00, s01, s02, s03, s10, s11, s12, s13, s20, s21, s22, s23, s30, s31, s32, s33;
  public float camX, camY, camZ, exposure;
  public float sunX, sunY, sunZ, skyMode;
  public float sunR, sunG, sunB, groundMode;
  public float skyTopR, skyTopG, skyTopB, groundZ;
  public float skyBotR, skyBotG, skyBotB, sceneSize;
  public float frameSeed, sunSoftness, analysisMode, ambientIntensity;
  public float reliefScale, indirectScale, shadowMapSize, invScreenW;
  public float invScreenH, ssrEnabled, ssaoEnabled, emissiveStrength;
  public float secNX, secNY, secNZ, secD;
 }

 IntPtr dev, ctx, vsMain, psMain, psGBuffer, vsShadow, layout, rsDefault, rsShadow, bsOpaque, bsAlpha, dssDefault, sampLinear, sampClamp, cbFrame;
 IntPtr rtTex, rtView, msaaTex, msaaView, dsTex, dsView, gbufTex, gbufRtv, gbufSrv, gbufDsTex, gbufDsView, stageTex;
 IntPtr shadowTex, shadowDsv, shadowSrv;
 IntPtr radianceTex, radianceRtv, radianceSrv, rtSrv, sumTex, sumRtv, sumSrv;
 IntPtr opaqueTex,opaqueSrv;
 IntPtr hdrTex,hdrRtv,hdrSrv,psSky;
 GpuLightingProbe lightingProbe;
 IntPtr vsScreen, psAccumulate, psResolve, bsAdd, cbPost, cbLights;
 IntPtr sampleFence;
 readonly float[] postParams = new float[4];
 Vector3D lastShadowDirection;
 bool shadowValid;
 internal int GeometryUploads { get; private set; }
 internal int FrameReadbacks { get; private set; }
 IntPtr fallbackTex, fallbackSrv, fallbackPbrTex, fallbackPbrSrv;
 IntPtr vb, ib;
 readonly Dictionary<string, IntPtr> texResources = new Dictionary<string, IntPtr>();
 readonly Dictionary<string, IntPtr> texSrvs = new Dictionary<string, IntPtr>();
 readonly Dictionary<string, IntPtr> pbrResources = new Dictionary<string, IntPtr>();
 readonly Dictionary<string, IntPtr> pbrSrvs = new Dictionary<string, IntPtr>();
 readonly List<DrawBatch> batches = new List<DrawBatch>();
 readonly List<DrawBatch> transparentBatches=new List<DrawBatch>();
 IntPtr depthReadOnly, rsBackFaces, rsFrontFaces;
 int curW, curH;
 uint msaaSamples = 1, supportedSamples = 1;
 int shadowRes = 2048;
 public bool IsInitialized { get; private set; }
 public bool IsHardwareGpu { get; private set; }
 public string DriverInfo { get; private set; }

 static T VCall<T>(IntPtr comPtr, int slot) where T : class {
  IntPtr vt = Marshal.ReadIntPtr(comPtr);
  IntPtr fn = Marshal.ReadIntPtr(vt, slot * IntPtr.Size);
  return Marshal.GetDelegateForFunctionPointer(fn, typeof(T)) as T;
 }
 static void SafeRelease(ref IntPtr p) { if (p != IntPtr.Zero) { try { VCall<ReleaseFn>(p, 2)(p); } catch { } p = IntPtr.Zero; } }

 public D3D11PbrEngine() {
  int fl = 0;
  int hr = -1;
  string pickedDesc = null;
  IntPtr factory = IntPtr.Zero;
  IntPtr bestAdapter = IntPtr.Zero;
  List<IntPtr> adapters = new List<IntPtr>();
  try {
   Guid iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
   if (CreateDXGIFactory1(ref iid, out factory) >= 0 && factory != IntPtr.Zero) {
    var enumAdapters = VCall<EnumAdapters1Fn>(factory, 12);
    ulong bestVram = 0;
    for (uint i = 0; ; i++) {
     IntPtr adp;
     if (enumAdapters(factory, i, out adp) < 0 || adp == IntPtr.Zero) break;
     adapters.Add(adp);
     DXGI_ADAPTER_DESC1 desc;
     if (VCall<GetDesc1Fn>(adp, 10)(adp, out desc) >= 0) {
      if ((desc.Flags & 2u) != 0) continue; // skip software adapters
      ulong vram = desc.DedicatedVideoMemory.ToUInt64();
      if (bestAdapter == IntPtr.Zero || vram > bestVram) {
       bestVram = vram;
       bestAdapter = adp;
       pickedDesc = desc.Description != null ? desc.Description.Trim() : null;
      }
     }
    }
    if (bestAdapter != IntPtr.Zero) {
     hr = D3D11CreateDevice(bestAdapter, D3D_DRIVER_TYPE_UNKNOWN, IntPtr.Zero, 0, IntPtr.Zero, 0, D3D11_SDK_VERSION, out dev, out fl, out ctx);
    }
   }
  } catch { }
  finally {
   foreach (IntPtr a in adapters) { IntPtr tmp = a; SafeRelease(ref tmp); }
   SafeRelease(ref factory);
  }

  if (hr >= 0 && dev != IntPtr.Zero) {
   IsHardwareGpu = true;
   shadowRes = 4096;
   DriverInfo = string.IsNullOrEmpty(pickedDesc) ? "Direct3D 11 Discrete GPU" : "Direct3D 11 Hardware (" + pickedDesc + ")";
  } else {
   hr = D3D11CreateDevice(IntPtr.Zero, D3D_DRIVER_TYPE_HARDWARE, IntPtr.Zero, 0, IntPtr.Zero, 0, D3D11_SDK_VERSION, out dev, out fl, out ctx);
   if (hr >= 0 && dev != IntPtr.Zero) {
    IsHardwareGpu = true;
    shadowRes = 4096;
    DriverInfo = "Direct3D 11 Hardware";
   } else {
    hr = D3D11CreateDevice(IntPtr.Zero, D3D_DRIVER_TYPE_WARP, IntPtr.Zero, 0, IntPtr.Zero, 0, D3D11_SDK_VERSION, out dev, out fl, out ctx);
    IsHardwareGpu = false;
    shadowRes = 2048;
    DriverInfo = "Direct3D 11 WARP";
   }
  }
  if (hr < 0 || dev == IntPtr.Zero) { DriverInfo = "Unavailable"; return; }
  try {
   IsInitialized = InitShadersAndStates();
  } catch (Exception ex) { DriverInfo += " · " + ex.Message; }
  if (!IsInitialized) Dispose();
 }

 static byte[] ShaderCode(string entry) {
  using(var stream=typeof(D3D11PbrEngine).Assembly.GetManifestResourceStream("CadSketch.Shader."+entry)) {
   if(stream==null)throw new InvalidOperationException("Missing Direct3D shader "+entry);
   using(var reader=new System.IO.BinaryReader(stream))return reader.ReadBytes((int)stream.Length);
  }
 }

 IntPtr CreateShader(byte[] code,bool vertex) {
  var pin=GCHandle.Alloc(code,GCHandleType.Pinned);
  try {
   IntPtr shader, bytes=pin.AddrOfPinnedObject(), size=new IntPtr(code.Length);
   int hr=vertex?VCall<CreateVSFn>(dev,12)(dev,bytes,size,IntPtr.Zero,out shader):VCall<CreatePSFn>(dev,15)(dev,bytes,size,IntPtr.Zero,out shader);
   Marshal.ThrowExceptionForHR(hr);
   return shader;
  } finally {pin.Free();}
 }

 void UpdateConstants(IntPtr buffer, float[] values) {
  var pin = GCHandle.Alloc(values,GCHandleType.Pinned);
  try { VCall<UpdateSubresourceFn>(ctx,48)(ctx,buffer,0,IntPtr.Zero,pin.AddrOfPinnedObject(),0,0); }
  finally { pin.Free(); }
 }

 internal void SetLights(IList<PreviewLighting.Lamp> lamps) {
  float[] data = new float[MaxLights*12];
  for (int i=0;i<lamps.Count;i++) {
   var lamp=lamps[i]; int p=i*4, c=p+MaxLights*4, n=c+MaxLights*4;
   data[p]=(float)lamp.Center.X; data[p+1]=(float)lamp.Center.Y; data[p+2]=(float)lamp.Center.Z; data[p+3]=(float)lamp.Area;
   var col=Rgb.From(lamp.Color);
   data[c]=(float)col.R; data[c+1]=(float)col.G; data[c+2]=(float)col.B;
   data[n]=(float)lamp.Normal.X; data[n+1]=(float)lamp.Normal.Y; data[n+2]=(float)lamp.Normal.Z;
  }
  UpdateConstants(cbLights,data);
 }

 bool InitShadersAndStates() {
  byte[] meshShader=ShaderCode("VSMain");
  vsMain=CreateShader(meshShader,true);
  vsShadow=CreateShader(ShaderCode("VSShadow"),true);
  psMain=CreateShader(ShaderCode("PSMain"),false);
  psGBuffer=CreateShader(ShaderCode("PSGBuffer"),false);
  vsScreen=CreateShader(ShaderCode("VSScreen"),true);
  psAccumulate=CreateShader(ShaderCode("PSAccumulate"),false);
  psResolve=CreateShader(ShaderCode("PSResolve"),false);
  psSky=CreateShader(ShaderCode("PSSky"),false);
  lightingProbe=new GpuLightingProbe(dev);

  D3D11_INPUT_ELEMENT_DESC[] elems = new[] {
   new D3D11_INPUT_ELEMENT_DESC { SemanticName = "POSITION", Format = DXGI_FORMAT_R32G32B32_FLOAT, AlignedByteOffset = 0 },
   new D3D11_INPUT_ELEMENT_DESC { SemanticName = "NORMAL",   Format = DXGI_FORMAT_R32G32B32_FLOAT, AlignedByteOffset = 12 },
   new D3D11_INPUT_ELEMENT_DESC { SemanticName = "TEXCOORD", SemanticIndex = 0, Format = DXGI_FORMAT_R32G32_FLOAT, AlignedByteOffset = 24 },
   new D3D11_INPUT_ELEMENT_DESC { SemanticName = "COLOR",    Format = 2, AlignedByteOffset = 32 },
   new D3D11_INPUT_ELEMENT_DESC { SemanticName = "TEXCOORD", SemanticIndex = 1, Format = 2, AlignedByteOffset = 48 },
   new D3D11_INPUT_ELEMENT_DESC { SemanticName = "TEXCOORD", SemanticIndex = 2, Format = 2, AlignedByteOffset = 64 },
   new D3D11_INPUT_ELEMENT_DESC { SemanticName = "TEXCOORD", SemanticIndex = 3, Format = 2, AlignedByteOffset = 80 }
  };
  var pin=GCHandle.Alloc(meshShader,GCHandleType.Pinned);
  try {Marshal.ThrowExceptionForHR(VCall<CreateInputLayoutFn>(dev,11)(dev,elems,(uint)elems.Length,pin.AddrOfPinnedObject(),new IntPtr(meshShader.Length),out layout));}
  finally {pin.Free();}

  D3D11_RASTERIZER_DESC rd = new D3D11_RASTERIZER_DESC { FillMode = 3, CullMode = 1, DepthClipEnable = 1, MultisampleEnable = 1 };
  VCall<CreateRastFn>(dev, 22)(dev, ref rd, out rsDefault);
  var glassRaster=rd;
  glassRaster.FrontCounterClockwise=1;glassRaster.CullMode=2;
  VCall<CreateRastFn>(dev,22)(dev,ref glassRaster,out rsBackFaces);
  glassRaster.CullMode=3;
  VCall<CreateRastFn>(dev,22)(dev,ref glassRaster,out rsFrontFaces);
  rd.DepthBias = 160; rd.SlopeScaledDepthBias = 1.0f;
  VCall<CreateRastFn>(dev, 22)(dev, ref rd, out rsShadow);

  D3D11_SAMPLER_DESC sd = new D3D11_SAMPLER_DESC { Filter = 0x55 /* ANISOTROPIC */, AddressU = 1 /* WRAP */, AddressV = 1, AddressW = 1, MaxAnisotropy = 16, MaxLOD = float.MaxValue };
  VCall<CreateSamplerFn>(dev, 23)(dev, ref sd, out sampLinear);
  D3D11_SAMPLER_DESC sc = new D3D11_SAMPLER_DESC { Filter = 0x15 /* MIN_MAG_MIP_LINEAR */, AddressU = 3 /* CLAMP */, AddressV = 3, AddressW = 3, MaxAnisotropy = 1, MaxLOD = float.MaxValue };
  VCall<CreateSamplerFn>(dev, 23)(dev, ref sc, out sampClamp);

  uint qColor = 0, qDepth = 0;
  var checkMsaa = VCall<CheckMsaaFn>(dev, 30);
  if (IsHardwareGpu &&
      checkMsaa(dev, DXGI_FORMAT_R16G16B16A16_FLOAT, 8, out qColor) >= 0 && qColor > 0 &&
      checkMsaa(dev, DXGI_FORMAT_D24_UNORM_S8_UINT, 8, out qDepth) >= 0 && qDepth > 0) {
   msaaSamples = 8;
  } else if (checkMsaa(dev, DXGI_FORMAT_R16G16B16A16_FLOAT, 4, out qColor) >= 0 && qColor > 0 &&
             checkMsaa(dev, DXGI_FORMAT_D24_UNORM_S8_UINT, 4, out qDepth) >= 0 && qDepth > 0) {
   msaaSamples = 4;
  } else if (checkMsaa(dev, DXGI_FORMAT_R16G16B16A16_FLOAT, 2, out qColor) >= 0 && qColor > 0 &&
             checkMsaa(dev, DXGI_FORMAT_D24_UNORM_S8_UINT, 2, out qDepth) >= 0 && qDepth > 0) {
   msaaSamples = 2;
  } else {
   msaaSamples = 1;
  }

  supportedSamples = msaaSamples;
  D3D11_BLEND_DESC bdo = new D3D11_BLEND_DESC { RenderTarget = new D3D11_RENDER_TARGET_BLEND_DESC[8] };
  bdo.RenderTarget[0] = new D3D11_RENDER_TARGET_BLEND_DESC { BlendEnable = 0, SrcBlend = 2, DestBlend = 1, BlendOp = 1, SrcBlendAlpha = 2, DestBlendAlpha = 1, BlendOpAlpha = 1, RenderTargetWriteMask = 0x0F };
  VCall<CreateBlendFn>(dev, 20)(dev, ref bdo, out bsOpaque);
  D3D11_BLEND_DESC bda = new D3D11_BLEND_DESC { RenderTarget = new D3D11_RENDER_TARGET_BLEND_DESC[8] };
  bda.RenderTarget[0] = new D3D11_RENDER_TARGET_BLEND_DESC { BlendEnable = 1, SrcBlend = 5 /* SRC_ALPHA */, DestBlend = 6 /* INV_SRC_ALPHA */, BlendOp = 1 /* ADD */, SrcBlendAlpha = 2 /* ONE */, DestBlendAlpha = 6, BlendOpAlpha = 1, RenderTargetWriteMask = 0x0F };
  VCall<CreateBlendFn>(dev, 20)(dev, ref bda, out bsAlpha);
  D3D11_BLEND_DESC add = new D3D11_BLEND_DESC { RenderTarget = new D3D11_RENDER_TARGET_BLEND_DESC[8] };
  add.RenderTarget[0] = new D3D11_RENDER_TARGET_BLEND_DESC { BlendEnable=1, SrcBlend=2, DestBlend=2, BlendOp=1, SrcBlendAlpha=2, DestBlendAlpha=2, BlendOpAlpha=1, RenderTargetWriteMask=15 };
  VCall<CreateBlendFn>(dev,20)(dev,ref add,out bsAdd);
  dssDefault = IntPtr.Zero;
  var stencil=new D3D11_DEPTH_STENCILOP_DESC { StencilFailOp=1,StencilDepthFailOp=1,StencilPassOp=1,StencilFunc=8 };
  var transparentDepth=new D3D11_DEPTH_STENCIL_DESC { DepthEnable=1,DepthWriteMask=0,DepthFunc=4,FrontFace=stencil,BackFace=stencil };
  Marshal.ThrowExceptionForHR(VCall<CreateDSSFn>(dev,21)(dev,ref transparentDepth,out depthReadOnly));

  D3D11_BUFFER_DESC cbd = new D3D11_BUFFER_DESC { ByteWidth = (uint)Marshal.SizeOf(typeof(FrameConstants)), Usage = D3D11_USAGE_DEFAULT, BindFlags = D3D11_BIND_CONSTANT_BUFFER };
  VCall<CreateBufferFn>(dev, 3)(dev, ref cbd, IntPtr.Zero, out cbFrame);
  cbd.ByteWidth = MaxLights*12*sizeof(float);
  VCall<CreateBufferFn>(dev,3)(dev,ref cbd,IntPtr.Zero,out cbLights);
  cbd.ByteWidth = 16;
  VCall<CreateBufferFn>(dev,3)(dev,ref cbd,IntPtr.Zero,out cbPost);
  var queryDesc=new QueryDesc(); // D3D11_QUERY_EVENT
  Marshal.ThrowExceptionForHR(VCall<CreateQueryFn>(dev,24)(dev,ref queryDesc,out sampleFence));

  D3D11_TEXTURE2D_DESC std = new D3D11_TEXTURE2D_DESC { Width = (uint)shadowRes, Height = (uint)shadowRes, MipLevels = 1, ArraySize = 1, Format = DXGI_FORMAT_R32_TYPELESS, SampleCount = 1, Usage = D3D11_USAGE_DEFAULT, BindFlags = D3D11_BIND_DEPTH_STENCIL | D3D11_BIND_SHADER_RESOURCE };
  VCall<CreateTexture2DFn>(dev, 5)(dev, ref std, IntPtr.Zero, out shadowTex);
  D3D11_DEPTH_STENCIL_VIEW_DESC dsvd = new D3D11_DEPTH_STENCIL_VIEW_DESC { Format = DXGI_FORMAT_D32_FLOAT, ViewDimension = 3 /* TEXTURE2D */ };
  VCall<CreateDSVFn>(dev, 10)(dev, shadowTex, ref dsvd, out shadowDsv);
  D3D11_SHADER_RESOURCE_VIEW_DESC srvd = new D3D11_SHADER_RESOURCE_VIEW_DESC { Format = DXGI_FORMAT_R32_FLOAT, ViewDimension = 4, MipLevels = 1 };
  VCall<CreateSRVFn>(dev, 7)(dev, shadowTex, ref srvd, out shadowSrv);

  CreateTextureFromBytes("white", new byte[] { 255, 255, 255, 255 }, 1, 1, out fallbackTex, out fallbackSrv);
  CreateTextureFromBytes("pbr_neutral", new byte[] { 128, 128, 128, 255 }, 1, 1, out fallbackPbrTex, out fallbackPbrSrv);
  return layout != IntPtr.Zero && vsMain != IntPtr.Zero && psMain != IntPtr.Zero && psGBuffer != IntPtr.Zero
   && vsShadow != IntPtr.Zero && cbLights != IntPtr.Zero && cbPost != IntPtr.Zero && bsAdd != IntPtr.Zero;
 }

 void CreateTextureFromBytes(string key, byte[] bgra, int w, int h, out IntPtr tex, out IntPtr srv) {
  GCHandle handle = GCHandle.Alloc(bgra, GCHandleType.Pinned);
  try {
   D3D11_TEXTURE2D_DESC td = new D3D11_TEXTURE2D_DESC {
    Width = (uint)w, Height = (uint)h, MipLevels = 0, ArraySize = 1,
    Format = DXGI_FORMAT_B8G8R8A8_UNORM, SampleCount = 1, Usage = D3D11_USAGE_DEFAULT,
    BindFlags = D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_RENDER_TARGET,
    MiscFlags = 1 /* D3D11_RESOURCE_MISC_GENERATE_MIPS */
   };
   VCall<CreateTexture2DFn>(dev, 5)(dev, ref td, IntPtr.Zero, out tex);
   VCall<UpdateSubresourceFn>(ctx, 48)(ctx, tex, 0, IntPtr.Zero, handle.AddrOfPinnedObject(), (uint)(w * 4), 0);
   D3D11_SHADER_RESOURCE_VIEW_DESC srvd = new D3D11_SHADER_RESOURCE_VIEW_DESC { Format = DXGI_FORMAT_B8G8R8A8_UNORM, ViewDimension = 4, MostDetailedMip = 0, MipLevels = 0xFFFFFFFF };
   VCall<CreateSRVFn>(dev, 7)(dev, tex, ref srvd, out srv);
   VCall<GenerateMipsFn>(ctx, 54)(ctx, srv);
  } finally { handle.Free(); }
 }

 public IntPtr GetOrCreateTexture(string finish, Color color) {
  if (!Surfaces.Textured(finish)) return fallbackSrv;
  string key = finish + "|" + color.ToString();
  IntPtr srv;
  if (texSrvs.TryGetValue(key, out srv)) return srv;
  BitmapSource bmp = Surfaces.Texture(finish, color);
  FormatConvertedBitmap fcb = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
  fcb.Freeze();
  int w = fcb.PixelWidth, h = fcb.PixelHeight;
  byte[] px = new byte[w * h * 4];
  fcb.CopyPixels(px, w * 4, 0);
  IntPtr tex;
  CreateTextureFromBytes(key, px, w, h, out tex, out srv);
  texResources[key] = tex;
  texSrvs[key] = srv;
  return srv;
 }

 public IntPtr GetOrCreatePbrMap(string finish) {
  if(!Surfaces.Textured(finish))return fallbackPbrSrv;
  IntPtr srv;
  if(pbrSrvs.TryGetValue(finish,out srv))return srv;
  var map=SurfaceMapData.Create(finish);
  IntPtr tex;
  CreateTextureFromBytes("pbr|"+finish,map.Pixels,map.Width,map.Height,out tex,out srv);
  pbrResources[finish]=tex;pbrSrvs[finish]=srv;
  return srv;
 }
 public void UploadGeometry(PbrVertex[] vertices, uint[] indices, List<DrawBatch> drawBatches) {
  shadowValid = false;
  GeometryUploads++;
  SafeRelease(ref vb); SafeRelease(ref ib);
  batches.Clear();
  if (drawBatches != null) batches.AddRange(drawBatches);
  transparentBatches.Clear();
  foreach(var batch in batches)if(batch.Transparent)transparentBatches.Add(batch);
  if (vertices == null || vertices.Length == 0 || indices == null || indices.Length == 0) return;

  var createBuf = VCall<CreateBufferFn>(dev, 3);
  GCHandle hv = GCHandle.Alloc(vertices, GCHandleType.Pinned);
  try {
   D3D11_BUFFER_DESC vbd = new D3D11_BUFFER_DESC { ByteWidth = (uint)(vertices.Length * Marshal.SizeOf(typeof(PbrVertex))), Usage = D3D11_USAGE_DEFAULT, BindFlags = D3D11_BIND_VERTEX_BUFFER };
   D3D11_SUBRESOURCE_DATA vinit = new D3D11_SUBRESOURCE_DATA { pSysMem = hv.AddrOfPinnedObject() };
   IntPtr pInit = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(D3D11_SUBRESOURCE_DATA)));
   try { Marshal.StructureToPtr(vinit, pInit, false); createBuf(dev, ref vbd, pInit, out vb); } finally { Marshal.FreeHGlobal(pInit); }
  } finally { hv.Free(); }

  GCHandle hi = GCHandle.Alloc(indices, GCHandleType.Pinned);
  try {
   D3D11_BUFFER_DESC ibd = new D3D11_BUFFER_DESC { ByteWidth = (uint)(indices.Length * sizeof(uint)), Usage = D3D11_USAGE_DEFAULT, BindFlags = D3D11_BIND_INDEX_BUFFER };
   D3D11_SUBRESOURCE_DATA iinit = new D3D11_SUBRESOURCE_DATA { pSysMem = hi.AddrOfPinnedObject() };
   IntPtr pInit = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(D3D11_SUBRESOURCE_DATA)));
   try { Marshal.StructureToPtr(iinit, pInit, false); createBuf(dev, ref ibd, pInit, out ib); } finally { Marshal.FreeHGlobal(pInit); }
  } finally { hi.Free(); }
 }

 void CreateColorTarget(int w,int h,int format,out IntPtr tex,out IntPtr rtv,out IntPtr srv) {
  var td = new D3D11_TEXTURE2D_DESC { Width=(uint)w, Height=(uint)h, MipLevels=1, ArraySize=1, Format=format, SampleCount=1, BindFlags=D3D11_BIND_RENDER_TARGET|D3D11_BIND_SHADER_RESOURCE };
  Marshal.ThrowExceptionForHR(VCall<CreateTexture2DFn>(dev,5)(dev,ref td,IntPtr.Zero,out tex));
  Marshal.ThrowExceptionForHR(VCall<CreateRTVFn>(dev,9)(dev,tex,IntPtr.Zero,out rtv));
  var sd = new D3D11_SHADER_RESOURCE_VIEW_DESC { Format=format, ViewDimension=4, MipLevels=1 };
  Marshal.ThrowExceptionForHR(VCall<CreateSRVFn>(dev,7)(dev,tex,ref sd,out srv));
 }

 void EnsureRenderTargets(int w, int h) {
  if (w == curW && h == curH && rtTex != IntPtr.Zero) return;
  VCall<OMSetRTsFn>(ctx,33)(ctx,0,new IntPtr[0],IntPtr.Zero);
  SafeRelease(ref rtSrv); SafeRelease(ref rtTex); SafeRelease(ref rtView);
  SafeRelease(ref hdrSrv);SafeRelease(ref hdrRtv);SafeRelease(ref hdrTex);
  SafeRelease(ref sumSrv); SafeRelease(ref sumRtv); SafeRelease(ref sumTex);
  SafeRelease(ref opaqueSrv);SafeRelease(ref opaqueTex);
  SafeRelease(ref radianceSrv); SafeRelease(ref radianceRtv); SafeRelease(ref radianceTex);
  SafeRelease(ref msaaTex); SafeRelease(ref msaaView);
  SafeRelease(ref dsTex); SafeRelease(ref dsView);
  SafeRelease(ref gbufSrv); SafeRelease(ref gbufRtv); SafeRelease(ref gbufTex);
  SafeRelease(ref gbufDsView); SafeRelease(ref gbufDsTex);
  SafeRelease(ref stageTex);
  curW = curH = 0;
  msaaSamples = Math.Min(supportedSamples,(uint)(IsHardwareGpu ? (w*(long)h>2304000 ? 2 : 4) : 1));
  var createTex = VCall<CreateTexture2DFn>(dev, 5);
  CreateColorTarget(w,h,DXGI_FORMAT_B8G8R8A8_UNORM,out rtTex,out rtView,out rtSrv);
  CreateColorTarget(w,h,DXGI_FORMAT_R16G16B16A16_FLOAT,out hdrTex,out hdrRtv,out hdrSrv);

  if (msaaSamples > 1) {
   D3D11_TEXTURE2D_DESC mtd = new D3D11_TEXTURE2D_DESC { Width = (uint)w, Height = (uint)h, MipLevels = 1, ArraySize = 1, Format = DXGI_FORMAT_R16G16B16A16_FLOAT, SampleCount = msaaSamples, Usage = D3D11_USAGE_DEFAULT, BindFlags = D3D11_BIND_RENDER_TARGET };
   if (createTex(dev, ref mtd, IntPtr.Zero, out msaaTex) >= 0 && msaaTex != IntPtr.Zero) {
    Marshal.ThrowExceptionForHR(VCall<CreateRTVFn>(dev, 9)(dev, msaaTex, IntPtr.Zero, out msaaView));
   } else {
    msaaSamples = 1;
    SafeRelease(ref msaaTex);
   }
  }

  D3D11_TEXTURE2D_DESC dsd = new D3D11_TEXTURE2D_DESC { Width = (uint)w, Height = (uint)h, MipLevels = 1, ArraySize = 1, Format = DXGI_FORMAT_D24_UNORM_S8_UINT, SampleCount = msaaSamples, Usage = D3D11_USAGE_DEFAULT, BindFlags = D3D11_BIND_DEPTH_STENCIL };
  Marshal.ThrowExceptionForHR(createTex(dev, ref dsd, IntPtr.Zero, out dsTex));
  Marshal.ThrowExceptionForHR(VCall<CreateDSVNullFn>(dev, 10)(dev, dsTex, IntPtr.Zero, out dsView));

  // 1x Float4 G-Buffer for hardware SSAO & Screen-Space Reflections
  CreateColorTarget(w,h,DXGI_FORMAT_R16G16B16A16_FLOAT,out gbufTex,out gbufRtv,out gbufSrv);
  CreateColorTarget(w,h,DXGI_FORMAT_R11G11B10_FLOAT,out radianceTex,out radianceRtv,out radianceSrv);
  D3D11_TEXTURE2D_DESC gdd = new D3D11_TEXTURE2D_DESC { Width = (uint)w, Height = (uint)h, MipLevels = 1, ArraySize = 1, Format = DXGI_FORMAT_D24_UNORM_S8_UINT, SampleCount = 1, Usage = D3D11_USAGE_DEFAULT, BindFlags = D3D11_BIND_DEPTH_STENCIL };
  Marshal.ThrowExceptionForHR(createTex(dev, ref gdd, IntPtr.Zero, out gbufDsTex));
  Marshal.ThrowExceptionForHR(VCall<CreateDSVNullFn>(dev, 10)(dev, gbufDsTex, IntPtr.Zero, out gbufDsView));

  D3D11_TEXTURE2D_DESC stgd = new D3D11_TEXTURE2D_DESC { Width = (uint)w, Height = (uint)h, MipLevels = 1, ArraySize = 1, Format = DXGI_FORMAT_B8G8R8A8_UNORM, SampleCount = 1, Usage = D3D11_USAGE_STAGING, CPUAccessFlags = D3D11_CPU_ACCESS_READ };
  Marshal.ThrowExceptionForHR(createTex(dev, ref stgd, IntPtr.Zero, out stageTex));
  curW=w; curH=h;
 }

 static Matrix3D LookAtRH(Point3D eye, Point3D target, Vector3D up) {
  Vector3D zaxis = eye - target; zaxis.Normalize();
  Vector3D xaxis = Vector3D.CrossProduct(up, zaxis); xaxis.Normalize();
  Vector3D yaxis = Vector3D.CrossProduct(zaxis, xaxis);
  return new Matrix3D(
   xaxis.X, yaxis.X, zaxis.X, 0,
   xaxis.Y, yaxis.Y, zaxis.Y, 0,
   xaxis.Z, yaxis.Z, zaxis.Z, 0,
   -Vector3D.DotProduct(xaxis, (Vector3D)eye),
   -Vector3D.DotProduct(yaxis, (Vector3D)eye),
   -Vector3D.DotProduct(zaxis, (Vector3D)eye), 1);
 }

 static Matrix3D PerspectiveRH(double fovYRad, double aspect, double zn, double zf) {
  double yScale = 1.0 / Math.Tan(fovYRad * 0.5);
  double xScale = yScale / Math.Max(1e-4, aspect);
  return new Matrix3D(
   xScale, 0, 0, 0,
   0, yScale, 0, 0,
   0, 0, zf / (zn - zf), -1,
   0, 0, (zn * zf) / (zn - zf), 0);
 }

 static Matrix3D OrthoRH(double w, double h, double zn, double zf) {
  return new Matrix3D(
   2.0 / w, 0, 0, 0,
   0, 2.0 / h, 0, 0,
   0, 0, 1.0 / (zn - zf), 0,
   0, 0, zn / (zn - zf), 1);
 }

 public void DrawScene(int w, int h, CameraFrame cam, RenderSettings settings, Point3D sceneCenter, double sceneSize, double groundZ, Vector3D sunDir, Color sunC, Color skyTop, Color skyBot, float jitterX, float jitterY, float frameSeed, float sunSoftness, Vector3D lensOffset) {
  if (!IsInitialized || w < 1 || h < 1) throw new InvalidOperationException("Direct3D output is unavailable.");
  EnsureRenderTargets(w, h);
  var photographic=lightingProbe.Apply(ctx,settings,cam,w/(double)h);

  double aspect = w / (double)h;
  Point3D eye = cam.Position + lensOffset;
  Point3D lookTarget = (cam.Perspective && cam.TwoPointPerspective) ? (eye - cam.Radial * cam.Distance) : (cam.Target + lensOffset);
  Matrix3D view = LookAtRH(eye, lookTarget, cam.Up);
  double zn = Math.Max(0.01, cam.Distance * 0.01), zf = Math.Max(zn + 10.0, cam.Distance * 20.0);
  double fovH = cam.FieldOfView * Math.PI / 180.0;
  double fovY = 2.0 * Math.Atan(Math.Tan(fovH * 0.5) / Math.Max(0.2, aspect));
  Matrix3D proj = cam.Perspective ? PerspectiveRH(fovY, aspect, zn, zf) : OrthoRH(cam.Width, cam.Width / Math.Max(1e-4, aspect), zn, zf);
  if (cam.Perspective) {
   // Off-axis projection keeps the camera target in focus for every lens sample (+ exact Two-Point architectural shift!).
   proj.M31 -= jitterX*2.0/w + Vector3D.DotProduct(lensOffset,cam.Right)*proj.M11/cam.Distance;
   proj.M32 -= jitterY*2.0/h + Vector3D.DotProduct(lensOffset,cam.Up)*proj.M22/cam.Distance + (cam.TwoPointPerspective ? cam.VerticalShift * proj.M22 : 0.0);
  } else {
   proj.OffsetX += jitterX*2.0/w;
   proj.OffsetY += jitterY*2.0/h;
  }
  Matrix3D vp = view * proj;

  Point3D sunEye = sceneCenter + sunDir * (sceneSize * 2.5);
  Vector3D sunUp = Math.Abs(sunDir.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(0, 1, 0);
  Matrix3D shView = LookAtRH(sunEye, sceneCenter, sunUp);
  Matrix3D shProj = OrthoRH(sceneSize * 1.35, sceneSize * 1.35, 0.1, sceneSize * 6.0);
  Matrix3D shVP = shView * shProj;

  FrameConstants fc = new FrameConstants {
   m00 = (float)vp.M11, m01 = (float)vp.M12, m02 = (float)vp.M13, m03 = (float)vp.M14,
   m10 = (float)vp.M21, m11 = (float)vp.M22, m12 = (float)vp.M23, m13 = (float)vp.M24,
   m20 = (float)vp.M31, m21 = (float)vp.M32, m22 = (float)vp.M33, m23 = (float)vp.M34,
   m30 = (float)vp.OffsetX, m31 = (float)vp.OffsetY, m32 = (float)vp.OffsetZ, m33 = (float)vp.M44,

   s00 = (float)shVP.M11, s01 = (float)shVP.M12, s02 = (float)shVP.M13, s03 = (float)shVP.M14,
   s10 = (float)shVP.M21, s11 = (float)shVP.M22, s12 = (float)shVP.M23, s13 = (float)shVP.M24,
   s20 = (float)shVP.M31, s21 = (float)shVP.M32, s22 = (float)shVP.M33, s23 = (float)shVP.M34,
   s30 = (float)shVP.OffsetX, s31 = (float)shVP.OffsetY, s32 = (float)shVP.OffsetZ, s33 = (float)shVP.M44,

   camX = (float)eye.X, camY = (float)eye.Y, camZ = (float)eye.Z, exposure = (float)settings.Exposure,
   sunX = (float)sunDir.X, sunY = (float)sunDir.Y, sunZ = (float)sunDir.Z, skyMode = settings.Lighting == "Studio" ? 1.0f : 0.0f,
   sunR = sunC.R / 255.0f * (float)settings.SunIntensity * 1.45f, sunG = sunC.G / 255.0f * (float)settings.SunIntensity * 1.45f, sunB = sunC.B / 255.0f * (float)settings.SunIntensity * 1.45f, groundMode = settings.Ground && !settings.Transparent ? 1 : 0,
   skyTopR = skyTop.R / 255.0f, skyTopG = skyTop.G / 255.0f, skyTopB = skyTop.B / 255.0f, groundZ = (float)groundZ,
   skyBotR = skyBot.R / 255.0f, skyBotG = skyBot.G / 255.0f, skyBotB = skyBot.B / 255.0f, sceneSize = (float)sceneSize,
   frameSeed = frameSeed, sunSoftness = sunSoftness, analysisMode = (float)settings.AnalysisMode, ambientIntensity = (float)settings.AmbientIntensity,
   reliefScale = settings.Relief3D ? (float)settings.ReliefStrength : 0.0f, indirectScale = settings.IndirectBounces > 0 ? 1.0f : 0.0f,
   shadowMapSize = (float)shadowRes, invScreenW = 1.0f / w, invScreenH = 1.0f / h,
   ssrEnabled = settings.IndirectBounces > 0 ? 1.0f : 0.0f, ssaoEnabled = settings.AmbientIntensity > 0.05 ? 1.0f : 0.0f, emissiveStrength=(float)settings.EmissiveStrength,
   secNX = (settings.SectionPlane != null && settings.SectionPlane.Enabled) ? (float)settings.SectionPlane.Normal.X : 0.0f,
   secNY = (settings.SectionPlane != null && settings.SectionPlane.Enabled) ? (float)settings.SectionPlane.Normal.Y : 0.0f,
   secNZ = (settings.SectionPlane != null && settings.SectionPlane.Enabled) ? (float)settings.SectionPlane.Normal.Z : 0.0f,
   secD = (settings.SectionPlane != null && settings.SectionPlane.Enabled) ? (float)settings.SectionPlane.Offset : 0.0f
  };
  if(photographic!=null) {
   fc.sunR=(float)(photographic.Probe.KeyFlux.R*settings.SunIntensity);
   fc.sunG=(float)(photographic.Probe.KeyFlux.G*settings.SunIntensity);
   fc.sunB=(float)(photographic.Probe.KeyFlux.B*settings.SunIntensity);
  }

  IntPtr pFc = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(FrameConstants)));
  try { Marshal.StructureToPtr(fc, pFc, false); VCall<UpdateSubresourceFn>(ctx, 48)(ctx, cbFrame, 0, IntPtr.Zero, pFc, 0, 0); } finally { Marshal.FreeHGlobal(pFc); }

  VCall<IASetLayoutFn>(ctx, 17)(ctx, layout);
  VCall<IASetTopoFn>(ctx, 24)(ctx, D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
  if (vb != IntPtr.Zero && ib != IntPtr.Zero && batches.Count > 0) {
   uint stride = (uint)Marshal.SizeOf(typeof(PbrVertex));
   VCall<IASetVBsFn>(ctx, 18)(ctx, 0, 1, new[] { vb }, new[] { stride }, new[] { 0u });
   VCall<IASetIBFn>(ctx, 19)(ctx, ib, DXGI_FORMAT_R32_UINT, 0);
  }

  var drawIdx = VCall<DrawIndexedFn>(ctx, 12);
  var setSrvs = VCall<PSSetSRVsFn>(ctx, 8);
  var setBlend = VCall<OMSetBlendFn>(ctx, 35);

  // Pass 1: High-Res Shadow Map (skip ground plane so it never self-shadows)
  setSrvs(ctx, 0, 6, new IntPtr[6]);
  VCall<SetCBsFn>(ctx, 7)(ctx, 0, 1, new[] { cbFrame });
  if (!shadowValid || lastShadowDirection != sunDir) {
   VCall<OMSetRTsFn>(ctx, 33)(ctx, 0, new IntPtr[0], shadowDsv);
   VCall<ClearDSVFn>(ctx, 53)(ctx, shadowDsv, D3D11_CLEAR_DEPTH, 1.0f, 0);
   VCall<RSSetStateFn>(ctx, 43)(ctx, rsShadow);
   VCall<RSSetViewportsFn>(ctx, 44)(ctx, 1, new[] { new D3D11_VIEWPORT { Width = shadowRes, Height = shadowRes, MaxDepth = 1.0f } });
   VCall<SetShaderFn>(ctx, 11)(ctx, vsShadow, IntPtr.Zero, 0);
   VCall<SetShaderFn>(ctx, 9)(ctx, IntPtr.Zero, IntPtr.Zero, 0);
   foreach (DrawBatch b in batches) if (!b.IsGround && !b.Transparent) drawIdx(ctx, b.IndexCount, b.StartIndex, 0);
   lastShadowDirection=sunDir; shadowValid=true;
  }

  // Pass 2: G-Buffer Depth-Normal Pre-pass (for SSAO & Screen-Space Reflections)
  setBlend(ctx, bsOpaque, null, 0xFFFFFFFF);
  VCall<OMSetRTsFn>(ctx, 33)(ctx, 2, new[] { gbufRtv, radianceRtv }, gbufDsView);
  VCall<ClearRTVFn>(ctx, 50)(ctx, gbufRtv, new float[4]);
  VCall<ClearRTVFn>(ctx, 50)(ctx, radianceRtv, new float[4]);
  VCall<ClearDSVFn>(ctx, 53)(ctx, gbufDsView, D3D11_CLEAR_DEPTH, 1.0f, 0);
  VCall<RSSetStateFn>(ctx, 43)(ctx, rsDefault);
  VCall<RSSetViewportsFn>(ctx, 44)(ctx, 1, new[] { new D3D11_VIEWPORT { Width = w, Height = h, MaxDepth = 1.0f } });
  VCall<SetShaderFn>(ctx, 11)(ctx, vsMain, IntPtr.Zero, 0);
  VCall<SetShaderFn>(ctx, 9)(ctx, psGBuffer, IntPtr.Zero, 0);
  setSrvs(ctx,0,1,new[]{shadowSrv});
  VCall<SetCBsFn>(ctx, 16)(ctx, 0, 2, new[] { cbFrame, cbLights });
  VCall<PSSetSamplersFn>(ctx, 10)(ctx, 0, 2, new[] { sampLinear, sampClamp });
  foreach (DrawBatch b in batches) if (!b.Transparent) {
   setSrvs(ctx,1,1,new[] { b.TextureSrv != IntPtr.Zero ? b.TextureSrv : fallbackSrv });
   drawIdx(ctx, b.IndexCount, b.StartIndex, 0);
  }

  // Pass 3: Main Textured PBR + Normals + SSAO + SSR + Shadows + IBL + ACES
  IntPtr targetRtv = msaaView != IntPtr.Zero ? msaaView : hdrRtv;
  VCall<OMSetRTsFn>(ctx, 33)(ctx, 1, new[] { targetRtv }, dsView);
  float[] bg = settings.Transparent ? new float[4] : new float[] { skyBot.R / 255.0f * 0.85f, skyBot.G / 255.0f * 0.88f, skyBot.B / 255.0f * 0.92f, 1.0f };
  VCall<ClearRTVFn>(ctx, 50)(ctx, targetRtv, bg);
  VCall<ClearDSVFn>(ctx, 53)(ctx, dsView, D3D11_CLEAR_DEPTH, 1.0f, 0);
  if(!settings.Transparent) {
   VCall<IASetLayoutFn>(ctx,17)(ctx,IntPtr.Zero);
   VCall<SetShaderFn>(ctx,11)(ctx,vsScreen,IntPtr.Zero,0);
   VCall<SetShaderFn>(ctx,9)(ctx,psSky,IntPtr.Zero,0);
   VCall<DrawFn>(ctx,13)(ctx,3,0);
   VCall<ClearDSVFn>(ctx,53)(ctx,dsView,D3D11_CLEAR_DEPTH,1.0f,0);
   VCall<IASetLayoutFn>(ctx,17)(ctx,layout);
   VCall<SetShaderFn>(ctx,11)(ctx,vsMain,IntPtr.Zero,0);
  }
  VCall<SetShaderFn>(ctx, 9)(ctx, psMain, IntPtr.Zero, 0);
  setSrvs(ctx,4,1,new[] {radianceSrv});
  foreach (DrawBatch b in batches) {
   if (b.Transparent) continue;
   setSrvs(ctx, 0, 4, new[] { shadowSrv, b.TextureSrv != IntPtr.Zero ? b.TextureSrv : fallbackSrv, b.PbrSrv != IntPtr.Zero ? b.PbrSrv : fallbackPbrSrv, gbufSrv });
   drawIdx(ctx, b.IndexCount, b.StartIndex, 0);
  }
  setBlend(ctx, bsAlpha, null, 0xFFFFFFFF);
  if(transparentBatches.Count>0){
   if(settings.IndirectBounces>0 && settings.AnalysisMode==0){
    if(opaqueTex==IntPtr.Zero){
     var td=new D3D11_TEXTURE2D_DESC{Width=(uint)w,Height=(uint)h,MipLevels=1,ArraySize=1,Format=DXGI_FORMAT_R16G16B16A16_FLOAT,SampleCount=1,BindFlags=D3D11_BIND_SHADER_RESOURCE};
     Marshal.ThrowExceptionForHR(VCall<CreateTexture2DFn>(dev,5)(dev,ref td,IntPtr.Zero,out opaqueTex));
     var sd=new D3D11_SHADER_RESOURCE_VIEW_DESC{Format=td.Format,ViewDimension=4,MipLevels=1};
     Marshal.ThrowExceptionForHR(VCall<CreateSRVFn>(dev,7)(dev,opaqueTex,ref sd,out opaqueSrv));
    }
    var targets=VCall<OMSetRTsFn>(ctx,33);
    targets(ctx,0,new IntPtr[0],IntPtr.Zero);
    if(msaaTex!=IntPtr.Zero)VCall<ResolveSubresourceFn>(ctx,57)(ctx,opaqueTex,0,msaaTex,0,DXGI_FORMAT_R16G16B16A16_FLOAT);
    else VCall<CopyResourceFn>(ctx,47)(ctx,opaqueTex,hdrTex);
    targets(ctx,1,new[]{targetRtv},dsView);
    setSrvs(ctx,6,1,new[]{opaqueSrv});
   }
   var axis=cam.Radial;
   if(transparentBatches.Count>1)transparentBatches.Sort((a,b)=>Vector3D.DotProduct(a.Center-b.Center,axis).CompareTo(0.0));
   VCall<OMSetDSSFn>(ctx,36)(ctx,depthReadOnly,0);
   var setRaster=VCall<RSSetStateFn>(ctx,43);
   foreach(DrawBatch b in transparentBatches) {
    setSrvs(ctx,0,4,new[]{shadowSrv,b.TextureSrv!=IntPtr.Zero?b.TextureSrv:fallbackSrv,b.PbrSrv!=IntPtr.Zero?b.PbrSrv:fallbackPbrSrv,gbufSrv});
    setRaster(ctx,rsBackFaces);drawIdx(ctx,b.IndexCount,b.StartIndex,0);
    setRaster(ctx,rsFrontFaces);drawIdx(ctx,b.IndexCount,b.StartIndex,0);
   }
   setRaster(ctx,rsDefault);
   VCall<OMSetDSSFn>(ctx,36)(ctx,IntPtr.Zero,0);
   setSrvs(ctx,6,1,new[]{IntPtr.Zero});
  }
  setBlend(ctx, bsOpaque, null, 0xFFFFFFFF);
  setSrvs(ctx, 0, 5, new IntPtr[5]);
  VCall<OMSetRTsFn>(ctx,33)(ctx,0,new IntPtr[0],IntPtr.Zero);

  if (msaaTex != IntPtr.Zero) VCall<ResolveSubresourceFn>(ctx, 57)(ctx, hdrTex, 0, msaaTex, 0, DXGI_FORMAT_R16G16B16A16_FLOAT);
 }

 void ScreenPass(IntPtr source,IntPtr target,IntPtr shader,IntPtr blend) {
  VCall<OMSetRTsFn>(ctx,33)(ctx,1,new[]{target},IntPtr.Zero);
  VCall<OMSetBlendFn>(ctx,35)(ctx,blend,null,0xffffffff);
  VCall<IASetLayoutFn>(ctx,17)(ctx,IntPtr.Zero);
  VCall<IASetTopoFn>(ctx,24)(ctx,D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
  VCall<SetShaderFn>(ctx,11)(ctx,vsScreen,IntPtr.Zero,0);
  VCall<SetShaderFn>(ctx,9)(ctx,shader,IntPtr.Zero,0);
  var resources=VCall<PSSetSRVsFn>(ctx,8);
  resources(ctx,5,1,new[]{source});
  VCall<DrawFn>(ctx,13)(ctx,3,0);
  resources(ctx,5,1,new[]{IntPtr.Zero});
  VCall<OMSetRTsFn>(ctx,33)(ctx,0,new IntPtr[0],IntPtr.Zero);
 }

 internal void AddSample(bool first) {
  if (sumRtv == IntPtr.Zero) CreateColorTarget(curW,curH,DXGI_FORMAT_R16G16B16A16_FLOAT,out sumTex,out sumRtv,out sumSrv);
  if (first) VCall<ClearRTVFn>(ctx,50)(ctx,sumRtv,new float[4]);
  ScreenPass(hdrSrv,sumRtv,psAccumulate,bsAdd);
 }

 internal void ResolveSamples(int count,bool denoise,double bloom) {
  postParams[0]=count; postParams[1]=denoise?1:0; postParams[2]=(float)bloom;
  UpdateConstants(cbPost,postParams);
  VCall<SetCBsFn>(ctx,16)(ctx,2,1,new[]{cbPost});
  ScreenPass(sumSrv,rtView,psResolve,bsOpaque);
 }

 internal void WaitForSamples(CancellationToken token) {
  VCall<EndQueryFn>(ctx,28)(ctx,sampleFence);
  var status=VCall<QueryStatusFn>(ctx,29);
  int hr;
  while((hr=status(ctx,sampleFence,IntPtr.Zero,0,0))==1){
   token.ThrowIfCancellationRequested();
   Thread.Sleep(1);
  }
  Marshal.ThrowExceptionForHR(hr);
 }

 internal byte[] ReadFrame(byte[] reuse=null) {
  int w=curW,h=curH;
  VCall<CopyResourceFn>(ctx, 47)(ctx, stageTex, rtTex);
  D3D11_MAPPED_SUBRESOURCE mapped;
  byte[] pixels = reuse != null && reuse.Length == w*h*4 ? reuse : new byte[w*h*4];
  Marshal.ThrowExceptionForHR(VCall<MapFn>(ctx,14)(ctx,stageTex,0,D3D11_MAP_READ,0,out mapped));
  try {
   if (mapped.RowPitch==(uint)(w*4)) Marshal.Copy(mapped.pData,pixels,0,pixels.Length);
   else {
    for (int y = 0; y < h; y++) {
     IntPtr srcRow = IntPtr.Add(mapped.pData, y * (int)mapped.RowPitch);
     Marshal.Copy(srcRow, pixels, y * w * 4, w * 4);
    }
   }
  } finally { VCall<UnmapFn>(ctx,15)(ctx,stageTex,0); }
  FrameReadbacks++;
  return pixels;
 }

 public void Dispose() {
  IsInitialized=false;
  if(lightingProbe!=null){lightingProbe.Dispose();lightingProbe=null;}
  SafeRelease(ref psSky);
  SafeRelease(ref hdrSrv);SafeRelease(ref hdrRtv);SafeRelease(ref hdrTex);
  SafeRelease(ref sampleFence);
  SafeRelease(ref cbPost); SafeRelease(ref cbLights); SafeRelease(ref bsAdd);
  SafeRelease(ref psResolve); SafeRelease(ref psAccumulate); SafeRelease(ref vsScreen);
  SafeRelease(ref sumSrv); SafeRelease(ref sumRtv); SafeRelease(ref sumTex);
  SafeRelease(ref radianceSrv); SafeRelease(ref radianceRtv); SafeRelease(ref radianceTex); SafeRelease(ref rtSrv);
  SafeRelease(ref opaqueSrv);SafeRelease(ref opaqueTex);
  foreach (var kv in texSrvs) { IntPtr p = kv.Value; SafeRelease(ref p); }
  foreach (var kv in texResources) { IntPtr p = kv.Value; SafeRelease(ref p); }
  foreach (var kv in pbrSrvs) { IntPtr p = kv.Value; SafeRelease(ref p); }
  foreach (var kv in pbrResources) { IntPtr p = kv.Value; SafeRelease(ref p); }
  texSrvs.Clear(); texResources.Clear(); pbrSrvs.Clear(); pbrResources.Clear();
  SafeRelease(ref fallbackSrv); SafeRelease(ref fallbackTex);
  SafeRelease(ref fallbackPbrSrv); SafeRelease(ref fallbackPbrTex);
  SafeRelease(ref vb); SafeRelease(ref ib);
  SafeRelease(ref rtView); SafeRelease(ref rtTex);
  SafeRelease(ref msaaView); SafeRelease(ref msaaTex);
  SafeRelease(ref dsView); SafeRelease(ref dsTex);
  SafeRelease(ref gbufSrv); SafeRelease(ref gbufRtv); SafeRelease(ref gbufTex);
  SafeRelease(ref gbufDsView); SafeRelease(ref gbufDsTex);
  SafeRelease(ref stageTex);
  SafeRelease(ref shadowSrv); SafeRelease(ref shadowDsv); SafeRelease(ref shadowTex);
  SafeRelease(ref cbFrame); SafeRelease(ref sampLinear); SafeRelease(ref sampClamp);
  SafeRelease(ref bsOpaque); SafeRelease(ref bsAlpha); SafeRelease(ref dssDefault);
  SafeRelease(ref depthReadOnly);SafeRelease(ref rsBackFaces);SafeRelease(ref rsFrontFaces);
  SafeRelease(ref rsDefault); SafeRelease(ref rsShadow);
  SafeRelease(ref layout); SafeRelease(ref vsMain); SafeRelease(ref vsShadow); SafeRelease(ref psMain); SafeRelease(ref psGBuffer);
  SafeRelease(ref ctx); SafeRelease(ref dev);
 }
}
}
