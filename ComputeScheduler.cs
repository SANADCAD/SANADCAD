using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Media.Media3D;

namespace CadSketch {
// Sections 4, 10, 17, 18: Real Hardware Capability Probe, RAM/VRAM Budget Monitor,
// and Dynamic CPU/GPU Compute Workload Scheduler!

public enum PerformanceProfile {
 Automatic = 0,
 LowEndHardware = 1,
 Balanced = 2,
 HighPerformance = 3,
 MaximumQuality = 4,
 LargeProjectMode = 5,
 GpuPreferred = 6,
 CpuCompatibility = 7
}

public enum ComputeWorkloadKind {
 VertexTransform = 0,
 BatchDistance = 1,
 RayPicking = 2,
 BroadPhaseClash = 3,
 PathTracing = 4,
 TopologyHealing = 5
}

public enum ExecutionTarget {
 CpuSequential = 0,
 CpuMultiCore = 1,
 GpuCompute = 2
}

public class HardwareCapabilities {
 public string CpuName = "x64 Multi-Core CPU";
 public int CpuLogicalCores = Environment.ProcessorCount;
 public ulong TotalSystemRamBytes;
 public ulong AvailableSystemRamBytes;
 public string GpuAdapterName = "None";
 public ulong DedicatedVramBytes;
 public ulong SharedGpuMemoryBytes;
 public bool HasDirect3D11Hardware;
 public bool HasComputeShader5;
 public bool SupportsFp64Cpu = true;
}

public static class ComputeScheduler {
 [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
 struct MEMORYSTATUSEX {
  public uint dwLength;
  public uint dwMemoryLoad;
  public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
 }
 [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
 static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

 [DllImport("dxgi.dll")]
 static extern int CreateDXGIFactory1([In] ref Guid riid, out IntPtr ppFactory);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EnumAdapters1Fn(IntPtr f, uint idx, out IntPtr ad);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetDesc1Fn(IntPtr ad, out DXGI_ADAPTER_DESC1 desc);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint ReleaseFn(IntPtr p);
 [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
 struct DXGI_ADAPTER_DESC1 {
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
  public uint VendorId, DeviceId, SubSysId, Revision;
  public UIntPtr DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
  public uint AdapterLuidLow; public int AdapterLuidHigh; public uint Flags;
 }

 static HardwareCapabilities cachedCaps;
 public static PerformanceProfile ActiveProfile = PerformanceProfile.Automatic;
 public static int GpuComputeThresholdVertices = 16384; // Measured crossover where GPU VRAM dispatch beats CPU overhead
 public static int MultiCoreCpuThreshold = 4096;

 // Real live telemetry counters
 public static long GpuComputeDispatches;
 public static long CpuComputeDispatches;
 public static double LastGpuComputeMs;
 public static double LastCpuComputeMs;
 public static double LastViewportRebuildMs;
 public static int LastPathTraceSpp;
 public static double LastPathTraceMraysPerSec;

 public static HardwareCapabilities ProbeHardware(bool forceRefresh = false) {
  if (cachedCaps != null && !forceRefresh) return cachedCaps;
  HardwareCapabilities caps = new HardwareCapabilities {
   CpuLogicalCores = Math.Max(1, Environment.ProcessorCount)
  };
  try {
   MEMORYSTATUSEX ms = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
   if (GlobalMemoryStatusEx(ref ms)) {
    caps.TotalSystemRamBytes = ms.ullTotalPhys;
    caps.AvailableSystemRamBytes = ms.ullAvailPhys;
   }
  } catch { }

  try {
   Guid iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
   IntPtr factory;
   if (CreateDXGIFactory1(ref iid, out factory) >= 0 && factory != IntPtr.Zero) {
    try {
     IntPtr vt = Marshal.ReadIntPtr(factory);
     var enumFn = (EnumAdapters1Fn)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vt, 12 * IntPtr.Size), typeof(EnumAdapters1Fn));
     ulong bestVram = 0;
     for (uint i = 0; i < 8; i++) {
      IntPtr ad;
      if (enumFn(factory, i, out ad) < 0 || ad == IntPtr.Zero) break;
      try {
       IntPtr avt = Marshal.ReadIntPtr(ad);
       var descFn = (GetDesc1Fn)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(avt, 10 * IntPtr.Size), typeof(GetDesc1Fn));
       DXGI_ADAPTER_DESC1 d;
       if (descFn(ad, out d) >= 0 && (d.Flags & 2) == 0) {
        ulong vram = d.DedicatedVideoMemory.ToUInt64();
        if (vram >= bestVram) {
         bestVram = vram;
         caps.GpuAdapterName = (d.Description ?? "GPU").Trim();
         caps.DedicatedVramBytes = vram;
         caps.SharedGpuMemoryBytes = d.SharedSystemMemory.ToUInt64();
         caps.HasDirect3D11Hardware = true;
        }
       }
      } finally {
       IntPtr avt = Marshal.ReadIntPtr(ad);
       ((ReleaseFn)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(avt, 2 * IntPtr.Size), typeof(ReleaseFn)))(ad);
      }
     }
    } finally {
     IntPtr vt = Marshal.ReadIntPtr(factory);
     ((ReleaseFn)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vt, 2 * IntPtr.Size), typeof(ReleaseFn)))(factory);
    }
   }
  } catch { }

  if (caps.HasDirect3D11Hardware) {
   using (GpuGeometryCompute test = new GpuGeometryCompute()) {
    caps.HasComputeShader5 = test.IsAvailable;
   }
  }
  cachedCaps = caps;
  return caps;
 }

 public static long GetProcessWorkingSetBytes() {
  try { return Process.GetCurrentProcess().WorkingSet64; } catch { return 0; }
 }

 // Dynamic Workload Router: picks CPU Sequential, CPU Multi-Core, or GPU Compute based on workload, size, precision, and profile!
 public static ExecutionTarget ChooseRoute(ComputeWorkloadKind kind, int elementCount, bool requiresFp64Exact) {
  HardwareCapabilities caps = ProbeHardware();
  if (kind == ComputeWorkloadKind.TopologyHealing || requiresFp64Exact) {
   return elementCount >= MultiCoreCpuThreshold && caps.CpuLogicalCores > 1 ? ExecutionTarget.CpuMultiCore : ExecutionTarget.CpuSequential;
  }
  if (ActiveProfile == PerformanceProfile.CpuCompatibility || !caps.HasComputeShader5) {
   return elementCount >= MultiCoreCpuThreshold && caps.CpuLogicalCores > 1 ? ExecutionTarget.CpuMultiCore : ExecutionTarget.CpuSequential;
  }
  if (kind == ComputeWorkloadKind.PathTracing) return ExecutionTarget.GpuCompute;
  if (ActiveProfile == PerformanceProfile.GpuPreferred && elementCount >= 256) return ExecutionTarget.GpuCompute;
  if (elementCount >= GpuComputeThresholdVertices) return ExecutionTarget.GpuCompute;
  if (elementCount >= MultiCoreCpuThreshold && caps.CpuLogicalCores > 1) return ExecutionTarget.CpuMultiCore;
  return ExecutionTarget.CpuSequential;
 }
}
}
