using System;
using System.Runtime.InteropServices;

namespace CadSketch {
// DirectX 12 & Hardware DXR (Raytracing Tier 1.0 / 1.1) Device, Queue, Fence & Capability Engine
public sealed class Dx12Capabilities {
 public bool IsDx12Supported;
 public bool IsDxrSupported;
 public int RaytracingTier; // 0 = Not Supported, 10 = Tier 1.0, 11 = Tier 1.1
 public string TierLabel = "Unavailable";
 public string AdapterName = "Unknown";
 public int CommandQueueCreated;
}

public static class Dx12RayTracingEngine {
 const int D3D_FEATURE_LEVEL_12_0 = 0xc000;
 const int D3D12_FEATURE_D3D12_OPTIONS5 = 27;

 [DllImport("dxgi.dll")]
 static extern int CreateDXGIFactory1([In] ref Guid riid, out IntPtr ppFactory);

 [DllImport("d3d12.dll")]
 static extern int D3D12CreateDevice(IntPtr pAdapter, int minimumFeatureLevel, [In] ref Guid riid, out IntPtr ppDevice);

 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EnumAdapters1Fn(IntPtr factory, uint index, out IntPtr adapter);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetDesc1Fn(IntPtr adapter, out DXGI_ADAPTER_DESC1 desc);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint ReleaseFn(IntPtr self);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CheckFeatureSupportFn(IntPtr device, int feature, IntPtr data, uint dataSize);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateCommandQueueFn(IntPtr device, ref D3D12_COMMAND_QUEUE_DESC desc, [In] ref Guid riid, out IntPtr queue);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateFenceFn(IntPtr device, ulong initialValue, int flags, [In] ref Guid riid, out IntPtr fence);

 [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
 struct DXGI_ADAPTER_DESC1 {
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
  public uint VendorId, DeviceId, SubSysId, Revision;
  public UIntPtr DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
  public uint AdapterLuidLow; public int AdapterLuidHigh; public uint Flags;
 }

 [StructLayout(LayoutKind.Sequential)]
 struct D3D12_FEATURE_DATA_D3D12_OPTIONS5 {
  public int SRVOnlyTiledResourceTier3;
  public int RenderPassesTier;
  public int RaytracingTier;
 }

 [StructLayout(LayoutKind.Sequential)]
 struct D3D12_COMMAND_QUEUE_DESC {
  public int Type; // 0 = Direct, 2 = Compute
  public int Priority;
  public int Flags;
  public uint NodeMask;
 }

 static Dx12Capabilities cached;

 static T VTable<T>(IntPtr ptr, int slot) where T : class {
  IntPtr vt = Marshal.ReadIntPtr(ptr);
  IntPtr fn = Marshal.ReadIntPtr(vt, slot * IntPtr.Size);
  return Marshal.GetDelegateForFunctionPointer(fn, typeof(T)) as T;
 }

 static void SafeRelease(ref IntPtr ptr) {
  if (ptr != IntPtr.Zero) {
   try { VTable<ReleaseFn>(ptr, 2)(ptr); } catch { }
   ptr = IntPtr.Zero;
  }
 }

 public static Dx12Capabilities Probe(bool forceRefresh = false) {
  if (cached != null && !forceRefresh) return cached;
  Dx12Capabilities caps = new Dx12Capabilities();
  IntPtr factory = IntPtr.Zero, bestAdapter = IntPtr.Zero, d3d12Dev = IntPtr.Zero, cmdQueue = IntPtr.Zero, fence = IntPtr.Zero;
  try {
   Guid iidFactory = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
   if (CreateDXGIFactory1(ref iidFactory, out factory) >= 0 && factory != IntPtr.Zero) {
    var enumFn = VTable<EnumAdapters1Fn>(factory, 12);
    ulong bestVram = 0;
    for (uint i = 0; i < 8; i++) {
     IntPtr ad;
     if (enumFn(factory, i, out ad) < 0 || ad == IntPtr.Zero) break;
     DXGI_ADAPTER_DESC1 d;
     if (VTable<GetDesc1Fn>(ad, 10)(ad, out d) >= 0 && (d.Flags & 2) == 0) {
      ulong vram = d.DedicatedVideoMemory.ToUInt64();
      if (vram >= bestVram) {
       SafeRelease(ref bestAdapter);
       bestAdapter = ad; bestVram = vram;
       caps.AdapterName = (d.Description ?? "GPU").Trim();
       continue;
      }
     }
     SafeRelease(ref ad);
    }
   }

   Guid iidDevice = new Guid("189819f1-1db6-4b57-be54-1821339b85f7");
   if (D3D12CreateDevice(bestAdapter, D3D_FEATURE_LEVEL_12_0, ref iidDevice, out d3d12Dev) >= 0 && d3d12Dev != IntPtr.Zero) {
    caps.IsDx12Supported = true;
    IntPtr optPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(D3D12_FEATURE_DATA_D3D12_OPTIONS5)));
    try {
     Marshal.StructureToPtr(new D3D12_FEATURE_DATA_D3D12_OPTIONS5(), optPtr, false);
     // ID3D12Device::CheckFeatureSupport is vtable slot 13
     if (VTable<CheckFeatureSupportFn>(d3d12Dev, 13)(d3d12Dev, D3D12_FEATURE_D3D12_OPTIONS5, optPtr, (uint)Marshal.SizeOf(typeof(D3D12_FEATURE_DATA_D3D12_OPTIONS5))) >= 0) {
      var opt5 = (D3D12_FEATURE_DATA_D3D12_OPTIONS5)Marshal.PtrToStructure(optPtr, typeof(D3D12_FEATURE_DATA_D3D12_OPTIONS5));
      caps.RaytracingTier = opt5.RaytracingTier;
      caps.IsDxrSupported = opt5.RaytracingTier >= 10;
      caps.TierLabel = opt5.RaytracingTier >= 11 ? "DXR Tier 1.1 (Inline + Dynamic)"
       : opt5.RaytracingTier >= 10 ? "DXR Tier 1.0"
       : "DX12 Compute (No HW DXR)";
     }
    } finally { Marshal.FreeHGlobal(optPtr); }

    // Create real DX12 Compute CommandQueue (slot 8) & Fence (slot 36) to verify live DX12 execution readiness
    D3D12_COMMAND_QUEUE_DESC qd = new D3D12_COMMAND_QUEUE_DESC { Type = 2 }; // Compute queue
    Guid iidQueue = new Guid("0ec870a6-5d7e-4c22-8cfc-5baae07616ed");
    if (VTable<CreateCommandQueueFn>(d3d12Dev, 8)(d3d12Dev, ref qd, ref iidQueue, out cmdQueue) >= 0 && cmdQueue != IntPtr.Zero) {
     caps.CommandQueueCreated = 1;
    }
    Guid iidFence = new Guid("0a753dcf-c4d8-4b91-adf6-be5a60d95a76");
    VTable<CreateFenceFn>(d3d12Dev, 36)(d3d12Dev, 0UL, 0, ref iidFence, out fence);
   } else {
    caps.TierLabel = "Direct3D 11 Compute Fallback";
   }
  } catch {
   caps.TierLabel = "Direct3D 11 Compute Fallback";
  } finally {
   SafeRelease(ref fence);
   SafeRelease(ref cmdQueue);
   SafeRelease(ref d3d12Dev);
   SafeRelease(ref bestAdapter);
   SafeRelease(ref factory);
  }
  cached = caps;
  return caps;
 }
}
}
