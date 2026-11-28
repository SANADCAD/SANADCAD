using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
// Unified Geometry/Display/Render Memory, Shared Geometry Instancing,
// Persistent Scene Cache, and VRAM + Out-of-Core Budget Manager.

public sealed class UnifiedModelMesh {
 public string PersistentId;
 public long GeometryKey;
 public Point3D[] Positions;
 public Vector3D[] CornerNormals;
 public Point[] Uvs;
 public int[] TriangleIndices;
 public int[] TriangleFaceIndices;
 public float[] GpuFloat4Triangles; // Packed (Ax,Ay,Az,1, Bx,By,Bz,1, Cx,Cy,Cz,1) for GPU BatchRayPick!
 public Rect3D Bounds;
 public long EstimatedBytes {
  get {
   long p = Positions != null ? Positions.Length * 24L : 0;
   long n = CornerNormals != null ? CornerNormals.Length * 24L : 0;
   long u = Uvs != null ? Uvs.Length * 16L : 0;
   long i = TriangleIndices != null ? TriangleIndices.Length * 4L : 0;
   long g = GpuFloat4Triangles != null ? GpuFloat4Triangles.Length * 4L : 0;
   return p + n + u + i + g;
  }
 }
}

public sealed class InstancedPrototypeGroup {
 public string PrototypeKey;
 public UnifiedModelMesh PrototypeMesh;
 public readonly List<int> SceneIndices = new List<int>();
 public readonly List<Matrix3D> InstanceTransforms = new List<Matrix3D>();
}

public static class UnifiedSceneBufferCache {
 static readonly Dictionary<string, UnifiedModelMesh> cache = new Dictionary<string, UnifiedModelMesh>();
 static readonly object cacheLock = new object();

 public static long BuildHits { get; private set; }
 public static long CacheHits { get; private set; }

 static long ComputeGeometryKey(Model m) {
  long k = unchecked((m.Vertices.Count * 397L) ^ (m.Faces.Count * 7919L) ^ m.GeometryVersion ^
   m.SmoothAngle.GetHashCode() ^ ((long)(m.HiddenFaces != null ? m.HiddenFaces.Count : 0) << 17) ^
   ((long)m.UvMode << 24) ^ m.TextureSize.GetHashCode() ^ m.UvScaleU.GetHashCode() ^ m.UvScaleV.GetHashCode());
  if (m.Vertices.Count > 0) {
   Point3D p0 = m.Vertices[0], pN = m.Vertices[m.Vertices.Count - 1];
   k = unchecked(k * 31L + p0.X.GetHashCode() ^ pN.Z.GetHashCode());
  }
  return k;
 }

 public static UnifiedModelMesh GetOrBuild(Model m, bool buildGpuRayBuffer = false) {
  if (m == null) return null;
  if (string.IsNullOrEmpty(m.PersistentId)) m.PersistentId = Guid.NewGuid().ToString("N");
  long key = ComputeGeometryKey(m);
  lock (cacheLock) {
   UnifiedModelMesh existing;
   if (cache.TryGetValue(m.PersistentId, out existing) && existing.GeometryKey == key) {
    if (buildGpuRayBuffer && existing.GpuFloat4Triangles == null && existing.TriangleIndices.Length > 0) {
     existing.GpuFloat4Triangles = BuildGpuRayBuffer(existing.Positions, existing.TriangleIndices);
    }
    CacheHits++;
    return existing;
   }
  }

  Vector3D[][] cn = m.CornerNormals();
  List<Point3D> pos = new List<Point3D>(m.Faces.Count * 4);
  List<Vector3D> nrm = new List<Vector3D>(m.Faces.Count * 4);
  List<Point> uvs = new List<Point>(m.Faces.Count * 4);
  List<int> idx = new List<int>(m.Faces.Count * 6);
  List<int> triFaces = new List<int>(m.Faces.Count * 2);

  for (int f = 0; f < m.Faces.Count; f++) {
   if (m.IsFaceHidden(f)) continue;
   int[] fl = m.Faces[f];
   if (fl.Length < 3) continue;
   int baseOff = pos.Count;
   Vector3D fn = m.Normal(f);
   Dictionary<int, int> local = fl.Length > 8 ? new Dictionary<int, int>(fl.Length) : null;
   for (int j = 0; j < fl.Length; j++) {
    int vi = fl[j];
    if (local != null) local[vi] = baseOff + j;
    Point3D p = m.Vertices[vi];
    pos.Add(p);
    nrm.Add(cn[f][j]);
    uvs.Add(Surfaces.UV(p, fn, m, f));
   }
   List<int[]> tris = m.Triangles(f);
   for (int ti = 0; ti < tris.Count; ti++) {
    int[] t = tris[ti];
    for (int k = 0; k < 3; k++) {
     int vi = t[k];
     if (local != null) { idx.Add(local[vi]); }
     else {
      int found = baseOff;
      for (int j = 0; j < fl.Length; j++) if (fl[j] == vi) { found = baseOff + j; break; }
      idx.Add(found);
     }
    }
    triFaces.Add(f);
   }
  }

  Point3D[] posArr = pos.ToArray();
  int[] idxArr = idx.ToArray();
  UnifiedModelMesh built = new UnifiedModelMesh {
   PersistentId = m.PersistentId,
   GeometryKey = key,
   Positions = posArr,
   CornerNormals = nrm.ToArray(),
   Uvs = uvs.ToArray(),
   TriangleIndices = idxArr,
   TriangleFaceIndices = triFaces.ToArray(),
   GpuFloat4Triangles = buildGpuRayBuffer && idxArr.Length > 0 ? BuildGpuRayBuffer(posArr, idxArr) : null,
   Bounds = m.Bounds()
  };

  lock (cacheLock) {
   if (cache.Count > 4096) cache.Clear();
   cache[m.PersistentId] = built;
   BuildHits++;
  }
  return built;
 }

 static float[] BuildGpuRayBuffer(Point3D[] pos, int[] idx) {
  float[] buf = new float[idx.Length * 4];
  for (int i = 0; i < idx.Length; i++) {
   Point3D p = pos[idx[i]];
   buf[i * 4 + 0] = (float)p.X;
   buf[i * 4 + 1] = (float)p.Y;
   buf[i * 4 + 2] = (float)p.Z;
   buf[i * 4 + 3] = 1.0f;
  }
  return buf;
 }

 // Item 4: Shared Geometry Instancing — groups models with identical ComponentId + vertex/face topology
 // so 100 component instances share 1 prototype mesh + 100 4x4 transforms!
 public static List<InstancedPrototypeGroup> BuildInstancedGroups(IList<Model> models) {
  List<InstancedPrototypeGroup> groups = new List<InstancedPrototypeGroup>();
  if (models == null || models.Count == 0) return groups;
  Dictionary<string, InstancedPrototypeGroup> byProto = new Dictionary<string, InstancedPrototypeGroup>();

  for (int i = 0; i < models.Count; i++) {
   Model m = models[i];
   if (m == null || !m.Visible || m.Faces.Count == 0) continue;
   string protoKey = !string.IsNullOrEmpty(m.ComponentId)
    ? ("COMP:" + m.ComponentId + "|V" + m.Vertices.Count + "|F" + m.Faces.Count)
    : ("UNIQ:" + (string.IsNullOrEmpty(m.PersistentId) ? i.ToString() : m.PersistentId));

   InstancedPrototypeGroup grp;
   if (!byProto.TryGetValue(protoKey, out grp)) {
    grp = new InstancedPrototypeGroup {
     PrototypeKey = protoKey,
     PrototypeMesh = GetOrBuild(m, false)
    };
    byProto[protoKey] = grp;
    groups.Add(grp);
    grp.SceneIndices.Add(i);
    grp.InstanceTransforms.Add(Matrix3D.Identity);
   } else {
    // Compute relative translation from prototype bounds center to this instance bounds center
    Rect3D pb = grp.PrototypeMesh.Bounds;
    Rect3D ib = m.Bounds();
    Matrix3D tr = Matrix3D.Identity;
    if (!pb.IsEmpty && !ib.IsEmpty) {
     Point3D pc = Geometry.Center(pb), ic = Geometry.Center(ib);
     tr.Translate(new Vector3D(ic.X - pc.X, ic.Y - pc.Y, ic.Z - pc.Z));
    }
    grp.SceneIndices.Add(i);
    grp.InstanceTransforms.Add(tr);
   }
  }
  return groups;
 }
}

// Item 7: VRAM & Out-of-Core Streaming Budget Manager
public sealed class VramMemoryManager {
 readonly object gate = new object();
 readonly Dictionary<string, long> allocations = new Dictionary<string, long>();
 readonly LinkedList<string> lruOrder = new LinkedList<string>();
 readonly Dictionary<string, LinkedListNode<string>> lruNodes = new Dictionary<string, LinkedListNode<string>>();

 public ulong HardwareVramBytes { get; private set; }
 public ulong BudgetBytes { get; private set; }
 public long AllocatedBytes { get; private set; }
 public int EvictionCount { get; private set; }
 public int OutOfCorePagedCount { get; private set; }

 public VramMemoryManager() {
  HardwareCapabilities caps = ComputeScheduler.ProbeHardware();
  HardwareVramBytes = caps.DedicatedVramBytes > 0 ? caps.DedicatedVramBytes : (2UL * 1024UL * 1024UL * 1024UL);
  BudgetBytes = (ulong)(HardwareVramBytes * 0.80);
 }

 public void SetCustomBudgetForTest(ulong budgetBytes) {
  lock (gate) { BudgetBytes = Math.Max(1024UL, budgetBytes); }
 }

 public List<string> TrackAllocation(string resourceKey, long bytes, Action<string> onEvict = null) {
  List<string> evicted = new List<string>();
  if (string.IsNullOrEmpty(resourceKey) || bytes < 0) return evicted;
  lock (gate) {
   long old;
   if (allocations.TryGetValue(resourceKey, out old)) {
    AllocatedBytes -= old;
    LinkedListNode<string> node;
    if (lruNodes.TryGetValue(resourceKey, out node)) { lruOrder.Remove(node); lruNodes.Remove(resourceKey); }
   }
   allocations[resourceKey] = bytes;
   AllocatedBytes += bytes;
   var newNode = lruOrder.AddLast(resourceKey);
   lruNodes[resourceKey] = newNode;

   while ((ulong)AllocatedBytes > BudgetBytes && lruOrder.Count > 1) {
    string victim = lruOrder.First.Value;
    if (victim == resourceKey) break;
    lruOrder.RemoveFirst();
    lruNodes.Remove(victim);
    long vBytes;
    if (allocations.TryGetValue(victim, out vBytes)) {
     AllocatedBytes -= vBytes;
     allocations.Remove(victim);
    }
    EvictionCount++;
    OutOfCorePagedCount++;
    evicted.Add(victim);
    if (onEvict != null) onEvict(victim);
   }
  }
  return evicted;
 }

 public void ReleaseAllocation(string resourceKey) {
  if (string.IsNullOrEmpty(resourceKey)) return;
  lock (gate) {
   long old;
   if (allocations.TryGetValue(resourceKey, out old)) {
    AllocatedBytes -= old;
    allocations.Remove(resourceKey);
   }
   LinkedListNode<string> node;
   if (lruNodes.TryGetValue(resourceKey, out node)) { lruOrder.Remove(node); lruNodes.Remove(resourceKey); }
  }
 }
}
}
