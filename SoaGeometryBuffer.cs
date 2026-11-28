using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading.Tasks;
using System.Windows.Media.Media3D;

namespace CadSketch {
// Sections 5 & 8: Contiguous Structure-of-Arrays (SoA) Geometry Buffer with Floating Origin (FP64 -> FP32)
// Eliminates GC pressure, preserves sub-millimeter precision at huge world coordinates (e.g. X=500,000m),
// and dispatches automatically via ComputeScheduler (CPU Sequential / CPU Multi-Core / GPU Compute cs_5_0)!
public sealed class SoaPointCloud {
 public double[] X;
 public double[] Y;
 public double[] Z;
 public double OriginX, OriginY, OriginZ; // Floating Origin anchor for jitter-free FP32 GPU operations!
 public int Count { get { return X != null ? X.Length : 0; } }

 public SoaPointCloud(int count) {
  X = new double[count];
  Y = new double[count];
  Z = new double[count];
 }

 public static SoaPointCloud FromModel(Model m) {
  if (m == null) return new SoaPointCloud(0);
  int n = m.Vertices.Count;
  SoaPointCloud soa = new SoaPointCloud(n);
  double sx = 0, sy = 0, sz = 0;
  for (int i = 0; i < n; i++) {
   Point3D p = m.Vertices[i];
   soa.X[i] = p.X; soa.Y[i] = p.Y; soa.Z[i] = p.Z;
   sx += p.X; sy += p.Y; sz += p.Z;
  }
  if (n > 0) { soa.OriginX = sx / n; soa.OriginY = sy / n; soa.OriginZ = sz / n; }
  return soa;
 }

 // Packs FP64 coordinates relative to Floating Origin into contiguous float4 buffer for GPU Compute / Rendering!
 public float[] PackRelativeToFloatingOrigin() {
  int n = Count;
  float[] xyzw = new float[n * 4];
  double ox = OriginX, oy = OriginY, oz = OriginZ;
  for (int i = 0; i < n; i++) {
   xyzw[i * 4 + 0] = (float)(X[i] - ox);
   xyzw[i * 4 + 1] = (float)(Y[i] - oy);
   xyzw[i * 4 + 2] = (float)(Z[i] - oz);
   xyzw[i * 4 + 3] = 1.0f;
  }
  return xyzw;
 }

 // Unpacks GPU FP32 results back into FP64 world coordinates by re-adding Floating Origin
 public void UnpackRelativeFromGpu(float[] xyzw, double newOriginX, double newOriginY, double newOriginZ) {
  if (xyzw == null) return;
  int n = Math.Min(Count, xyzw.Length / 4);
  OriginX = newOriginX; OriginY = newOriginY; OriginZ = newOriginZ;
  for (int i = 0; i < n; i++) {
   X[i] = newOriginX + xyzw[i * 4 + 0];
   Y[i] = newOriginY + xyzw[i * 4 + 1];
   Z[i] = newOriginZ + xyzw[i * 4 + 2];
  }
 }

 // Hybrid Scheduled Transform: routes to CPU Sequential, CPU Multi-Core Parallel.For, or GPU Compute (Floating-Origin FP32)!
 public ExecutionTarget TransformHybrid(Matrix3D m, bool requireFp64Exact, GpuGeometryCompute gpuOpt = null) {
  ExecutionTarget route = ComputeScheduler.ChooseRoute(ComputeWorkloadKind.VertexTransform, Count, requireFp64Exact);
  Stopwatch sw = Stopwatch.StartNew();

  if (route == ExecutionTarget.GpuCompute) {
   GpuGeometryCompute gpu = gpuOpt;
   bool owned = false;
   if (gpu == null) { gpu = new GpuGeometryCompute(); owned = true; }
   try {
    if (gpu.IsAvailable) {
     // Transform relative to Floating Origin so large coordinates (e.g. 500,000m) NEVER lose FP32 mantissa bits!
     float[] rel = PackRelativeToFloatingOrigin();
     Point3D newOrigin = m.Transform(new Point3D(OriginX, OriginY, OriginZ));
     Matrix3D linearOnly = new Matrix3D(m.M11, m.M12, m.M13, 0, m.M21, m.M22, m.M23, 0, m.M31, m.M32, m.M33, 0, 0, 0, 0, 1);
     float[] outRel = gpu.TransformVerticesGpu(rel, linearOnly);
     UnpackRelativeFromGpu(outRel, newOrigin.X, newOrigin.Y, newOrigin.Z);
     sw.Stop();
     ComputeScheduler.GpuComputeDispatches++;
     ComputeScheduler.LastGpuComputeMs = sw.Elapsed.TotalMilliseconds;
     return ExecutionTarget.GpuCompute;
    }
   } finally { if (owned) gpu.Dispose(); }
   route = ExecutionTarget.CpuMultiCore;
  }

  double m11 = m.M11, m12 = m.M12, m13 = m.M13;
  double m21 = m.M21, m22 = m.M22, m23 = m.M23;
  double m31 = m.M31, m32 = m.M32, m33 = m.M33;
  double ox = m.OffsetX, oy = m.OffsetY, oz = m.OffsetZ;

  if (route == ExecutionTarget.CpuMultiCore) {
   // .NET 8 Hardware SIMD (AVX2 256-bit Vector<double>) + Multi-Core Parallel Partitioning!
   int vecW = Vector<double>.Count;
   int chunkCount = Math.Max(1, Environment.ProcessorCount * 2);
   int chunkSize = ((Count + chunkCount - 1) / chunkCount);
   chunkSize = Math.Max(vecW, (chunkSize + vecW - 1) / vecW * vecW);
   Vector<double> vm11 = new Vector<double>(m11), vm12 = new Vector<double>(m12), vm13 = new Vector<double>(m13);
   Vector<double> vm21 = new Vector<double>(m21), vm22 = new Vector<double>(m22), vm23 = new Vector<double>(m23);
   Vector<double> vm31 = new Vector<double>(m31), vm32 = new Vector<double>(m32), vm33 = new Vector<double>(m33);
   Vector<double> vox = new Vector<double>(ox), voy = new Vector<double>(oy), voz = new Vector<double>(oz);
   Parallel.For(0, chunkCount, c => {
    int start = c * chunkSize;
    int end = Math.Min(Count, start + chunkSize);
    int i = start;
    for (; i <= end - vecW; i += vecW) {
     Vector<double> vx = new Vector<double>(X, i);
     Vector<double> vy = new Vector<double>(Y, i);
     Vector<double> vz = new Vector<double>(Z, i);
     (vx * vm11 + vy * vm21 + vz * vm31 + vox).CopyTo(X, i);
     (vx * vm12 + vy * vm22 + vz * vm32 + voy).CopyTo(Y, i);
     (vx * vm13 + vy * vm23 + vz * vm33 + voz).CopyTo(Z, i);
    }
    for (; i < end; i++) {
     double px = X[i], py = Y[i], pz = Z[i];
     X[i] = px * m11 + py * m21 + pz * m31 + ox;
     Y[i] = px * m12 + py * m22 + pz * m32 + oy;
     Z[i] = px * m13 + py * m23 + pz * m33 + oz;
    }
   });
  } else {
   for (int i = 0; i < Count; i++) {
    double px = X[i], py = Y[i], pz = Z[i];
    X[i] = px * m11 + py * m21 + pz * m31 + ox;
    Y[i] = px * m12 + py * m22 + pz * m32 + oy;
    Z[i] = px * m13 + py * m23 + pz * m33 + oz;
   }
  }
  Point3D nOrg = m.Transform(new Point3D(OriginX, OriginY, OriginZ));
  OriginX = nOrg.X; OriginY = nOrg.Y; OriginZ = nOrg.Z;
  sw.Stop();
  ComputeScheduler.CpuComputeDispatches++;
  ComputeScheduler.LastCpuComputeMs = sw.Elapsed.TotalMilliseconds;
  return route;
 }

 public static double ScaleAwareEpsilon(Rect3D bounds) {
  if (bounds.IsEmpty) return 1e-6;
  double span = Math.Max(bounds.SizeX, Math.Max(bounds.SizeY, bounds.SizeZ));
  return Math.Max(1e-7, span * 1e-7);
 }
}
}
