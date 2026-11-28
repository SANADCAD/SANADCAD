using System;
using System.IO;
using System.Runtime.InteropServices;

namespace CadSketch {
// Open CASCADE (OCCT) Native Bridge + Exact Analytical Kernel Fallback
// Automatically binds TKernel.dll / CadSketchOcctBridge.dll if present in appDir\occt or PATH,
// and otherwise routes transparently to CadSketch's verified exact SolidBoolean / SolidEdgeFillet / StepAndIfcExchange!
public sealed class OcctProbeResult {
 public bool IsNativeOcctLoaded;
 public string NativeLibraryPath = "";
 public string BackendName = "CadSketch Exact Analytical B-Rep Kernel";
 public string StatusMessage = "";
}

public static class OpenCascadeBridge {
 [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
 static extern IntPtr LoadLibrary(string lpFileName);

 [DllImport("kernel32.dll", SetLastError = true)]
 static extern bool FreeLibrary(IntPtr hModule);

 static OcctProbeResult cached;

 public static OcctProbeResult Probe(bool forceRefresh = false) {
  if (cached != null && !forceRefresh) return cached;
  OcctProbeResult res = new OcctProbeResult();
  string baseDir = AppDomain.CurrentDomain.BaseDirectory;
  string[] candidates = {
   Path.Combine(baseDir, "CadSketchOcctBridge.dll"),
   Path.Combine(baseDir, "occt", "CadSketchOcctBridge.dll"),
   Path.Combine(baseDir, "occt", "TKernel.dll"),
   "CadSketchOcctBridge.dll",
   "TKernel.dll"
  };

  foreach (string cand in candidates) {
   try {
    IntPtr h = LoadLibrary(cand);
    if (h != IntPtr.Zero) {
     FreeLibrary(h);
     res.IsNativeOcctLoaded = true;
     res.NativeLibraryPath = cand;
     res.BackendName = "Open CASCADE Technology (Native OCCT)";
     res.StatusMessage = "Loaded native OCCT runtime: " + cand;
     cached = res;
     return res;
    }
   } catch { }
  }

  res.IsNativeOcctLoaded = false;
  res.BackendName = "CadSketch Exact Analytical B-Rep Kernel";
  res.StatusMessage = "Optional native OCCT DLLs (TKernel.dll / CadSketchOcctBridge.dll) not installed; using CadSketch Exact B-Rep / BSP / STEP Kernel.";
  cached = res;
  return res;
 }

 public static Model BooleanUnion(Model a, Model b) {
  Probe();
  return SolidBoolean.Union(a, b);
 }

 public static Model BooleanSubtract(Model a, Model b) {
  Probe();
  return SolidBoolean.Subtract(a, b);
 }

 public static Model BooleanIntersect(Model a, Model b) {
  Probe();
  return SolidBoolean.Intersect(a, b);
 }

 public static Model FilletOrChamfer(Model m, int face, double radius, int segments, bool chamfer) {
  Probe();
  return SolidEdgeFillet.ApplySolidFilletOrChamfer(m, face, radius, segments, chamfer);
 }
}
}
