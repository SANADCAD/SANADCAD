using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
// P0 #4: Half-Edge Topological Kernel, Multi-Shell Decomposition, Boundary/Hole Detection,
// Manifold & Orientation Validation, Automatic Topology Healing, and Persistent Topological Naming.

public class TopoVertex {
 public int Index;
 public Point3D Position;
 public int OutgoingHalfEdge = -1;
 public List<int> IncidentHalfEdges = new List<int>();
}

public class TopoHalfEdge {
 public int Index;
 public int OriginVertex;
 public int TargetVertex;
 public int FaceIndex;
 public int Next = -1;
 public int Prev = -1;
 public int Twin = -1;
 public string PersistentEdgeId = "";
}

public class TopoFace {
 public int Index;
 public string PersistentFaceId = "";
 public int FirstHalfEdge = -1;
 public int EdgeCount;
 public Vector3D Normal;
 public Point3D Centroid;
 public double Area;
}

public class TopoShell {
 public int ShellIndex;
 public List<int> FaceIndices = new List<int>();
 public bool IsClosed;
 public double SignedVolume;
 public bool IsOutwardOriented { get { return SignedVolume >= 0; } }
}

public class TopologyValidationReport {
 public int VertexCount;
 public int FaceCount;
 public int UniqueEdgeCount;
 public int HalfEdgeCount;
 public int BoundaryEdgeCount;
 public int BoundaryLoopCount;
 public int NonManifoldEdgeCount;
 public int OrientationConflictCount;
 public int ShellCount;
 public int EulerCharacteristic;
 public bool IsWatertightManifold;
 public List<string> Issues = new List<string>();
}

public class TopologyHealReport {
 public int WeldedVertices;
 public int RemovedDegenerateFaces;
 public int FlippedFaces;
 public bool IsManifoldAfter;
}

public class HalfEdgeMesh {
 public readonly List<TopoVertex> Vertices = new List<TopoVertex>();
 public readonly List<TopoHalfEdge> HalfEdges = new List<TopoHalfEdge>();
 public readonly List<TopoFace> Faces = new List<TopoFace>();
 public readonly List<Tuple<int, int>> NonManifoldEdges = new List<Tuple<int, int>>();
 public readonly List<Tuple<int, int>> OrientationConflictEdges = new List<Tuple<int, int>>();
 public int UniqueEdgeCount;

 static long DirectedEdgeKey(int a, int b) {
  return ((long)(uint)a << 32) | (uint)b;
 }

 static long UndirectedEdgeKey(int a, int b) {
  int lo = Math.Min(a, b), hi = Math.Max(a, b);
  return ((long)(uint)lo << 32) | (uint)hi;
 }

 public static HalfEdgeMesh BuildFrom(Model m) {
  HalfEdgeMesh hem = new HalfEdgeMesh();
  if (m == null) return hem;
  m.EnsurePersistentTopologyIds();

  for (int v = 0; v < m.Vertices.Count; v++) {
   hem.Vertices.Add(new TopoVertex { Index = v, Position = m.Vertices[v] });
  }

  Dictionary<long, List<int>> directedMap = new Dictionary<long, List<int>>();
  Dictionary<long, List<int>> undirectedMap = new Dictionary<long, List<int>>();

  for (int f = 0; f < m.Faces.Count; f++) {
   int[] loop = m.Faces[f];
   if (loop == null || loop.Length < 3) continue;
   int fi = hem.Faces.Count;
   Point3D c = new Point3D();
   for (int k = 0; k < loop.Length; k++) {
    Point3D p = m.Vertices[loop[k]];
    c.X += p.X; c.Y += p.Y; c.Z += p.Z;
   }
   c = new Point3D(c.X / loop.Length, c.Y / loop.Length, c.Z / loop.Length);

   TopoFace tf = new TopoFace {
    Index = fi,
    PersistentFaceId = m.GetFaceId(f),
    EdgeCount = loop.Length,
    Normal = m.Normal(f),
    Centroid = c,
    Area = m.FaceArea(f)
   };

   int firstHe = hem.HalfEdges.Count;
   tf.FirstHalfEdge = firstHe;
   for (int k = 0; k < loop.Length; k++) {
    int a = loop[k], b = loop[(k + 1) % loop.Length];
    int heIdx = hem.HalfEdges.Count;
    TopoHalfEdge he = new TopoHalfEdge {
     Index = heIdx,
     OriginVertex = a,
     TargetVertex = b,
     FaceIndex = fi,
     Next = firstHe + ((k + 1) % loop.Length),
     Prev = firstHe + ((k + loop.Length - 1) % loop.Length),
     PersistentEdgeId = m.GetEdgeId(a, b)
    };
    hem.HalfEdges.Add(he);

    if (a >= 0 && a < hem.Vertices.Count) {
     if (hem.Vertices[a].OutgoingHalfEdge < 0) hem.Vertices[a].OutgoingHalfEdge = heIdx;
     hem.Vertices[a].IncidentHalfEdges.Add(heIdx);
    }

    long dk = DirectedEdgeKey(a, b);
    List<int> dList;
    if (!directedMap.TryGetValue(dk, out dList)) { dList = new List<int>(); directedMap[dk] = dList; }
    dList.Add(heIdx);

    long uk = UndirectedEdgeKey(a, b);
    List<int> uList;
    if (!undirectedMap.TryGetValue(uk, out uList)) { uList = new List<int>(); undirectedMap[uk] = uList; }
    uList.Add(heIdx);
   }
   hem.Faces.Add(tf);
  }

  hem.UniqueEdgeCount = undirectedMap.Count;

  // Link twin half-edges and detect non-manifold / orientation conflicts
  foreach (var kv in undirectedMap) {
   List<int> list = kv.Value;
   if (list.Count == 2) {
    TopoHalfEdge h0 = hem.HalfEdges[list[0]];
    TopoHalfEdge h1 = hem.HalfEdges[list[1]];
    if (h0.OriginVertex == h1.TargetVertex && h0.TargetVertex == h1.OriginVertex) {
     h0.Twin = h1.Index;
     h1.Twin = h0.Index;
    } else {
     // Same direction on both faces -> inconsistent winding orientation!
     hem.OrientationConflictEdges.Add(Tuple.Create(h0.OriginVertex, h0.TargetVertex));
    }
   } else if (list.Count > 2) {
    TopoHalfEdge h0 = hem.HalfEdges[list[0]];
    hem.NonManifoldEdges.Add(Tuple.Create(h0.OriginVertex, h0.TargetVertex));
   }
  }
  return hem;
 }

 public List<int> AdjacentFaces(int faceIndex) {
  List<int> adj = new List<int>();
  if (faceIndex < 0 || faceIndex >= Faces.Count) return adj;
  TopoFace f = Faces[faceIndex];
  int start = f.FirstHalfEdge;
  if (start < 0) return adj;
  int cur = start;
  int guard = 0;
  do {
   TopoHalfEdge he = HalfEdges[cur];
   if (he.Twin >= 0) {
    int nf = HalfEdges[he.Twin].FaceIndex;
    if (nf != faceIndex && !adj.Contains(nf)) adj.Add(nf);
   }
   cur = he.Next;
  } while (cur >= 0 && cur != start && ++guard <= f.EdgeCount + 2);
  return adj;
 }

 public List<int> VertexRingFaces(int vertexIndex) {
  List<int> res = new List<int>();
  if (vertexIndex < 0 || vertexIndex >= Vertices.Count) return res;
  foreach (int heIdx in Vertices[vertexIndex].IncidentHalfEdges) {
   int f = HalfEdges[heIdx].FaceIndex;
   if (!res.Contains(f)) res.Add(f);
  }
  return res;
 }

 public List<int> VertexNeighbors(int vertexIndex) {
  List<int> res = new List<int>();
  if (vertexIndex < 0 || vertexIndex >= Vertices.Count) return res;
  foreach (int heIdx in Vertices[vertexIndex].IncidentHalfEdges) {
   int tv = HalfEdges[heIdx].TargetVertex;
   if (!res.Contains(tv)) res.Add(tv);
   int pv = HalfEdges[HalfEdges[heIdx].Prev].OriginVertex;
   if (!res.Contains(pv)) res.Add(pv);
  }
  return res;
 }

 // Extracts ordered closed boundary loops (open holes in the mesh)
 public List<List<int>> BoundaryLoops() {
  List<List<int>> loops = new List<List<int>>();
  Dictionary<int, List<int>> outBoundary = new Dictionary<int, List<int>>();
  HashSet<int> unvisited = new HashSet<int>();
  for (int i = 0; i < HalfEdges.Count; i++) {
   if (HalfEdges[i].Twin < 0) {
    unvisited.Add(i);
    int ov = HalfEdges[i].OriginVertex;
    List<int> lst;
    if (!outBoundary.TryGetValue(ov, out lst)) { lst = new List<int>(); outBoundary[ov] = lst; }
    lst.Add(i);
   }
  }
  while (unvisited.Count > 0) {
   int startHe = unvisited.First();
   unvisited.Remove(startHe);
   List<int> loop = new List<int> { HalfEdges[startHe].OriginVertex };
   int curV = HalfEdges[startHe].TargetVertex;
   int startV = HalfEdges[startHe].OriginVertex;
   int guard = 0;
   while (curV != startV && ++guard < HalfEdges.Count + 4) {
    loop.Add(curV);
    List<int> cands;
    if (!outBoundary.TryGetValue(curV, out cands)) break;
    int nextHe = -1;
    foreach (int ch in cands) {
     if (unvisited.Contains(ch)) { nextHe = ch; break; }
    }
    if (nextHe < 0) break;
    unvisited.Remove(nextHe);
    curV = HalfEdges[nextHe].TargetVertex;
   }
   loops.Add(loop);
  }
  return loops;
 }

 // Decomposes mesh into connected topological shells with per-shell closedness & signed volume
 public List<TopoShell> ConnectedShells() {
  List<TopoShell> shells = new List<TopoShell>();
  bool[] visited = new bool[Faces.Count];
  for (int f = 0; f < Faces.Count; f++) {
   if (visited[f]) continue;
   TopoShell sh = new TopoShell { ShellIndex = shells.Count, IsClosed = true };
   Queue<int> q = new Queue<int>();
   q.Enqueue(f);
   visited[f] = true;
   double vol6 = 0;
   while (q.Count > 0) {
    int curF = q.Dequeue();
    sh.FaceIndices.Add(curF);
    TopoFace tf = Faces[curF];
    int start = tf.FirstHalfEdge;
    if (start >= 0) {
     int cur = start;
     int guard = 0;
     List<Point3D> poly = new List<Point3D>();
     do {
      TopoHalfEdge he = HalfEdges[cur];
      poly.Add(Vertices[he.OriginVertex].Position);
      if (he.Twin < 0) sh.IsClosed = false;
      else {
       int nf = HalfEdges[he.Twin].FaceIndex;
       if (!visited[nf]) { visited[nf] = true; q.Enqueue(nf); }
      }
      cur = he.Next;
     } while (cur >= 0 && cur != start && ++guard <= tf.EdgeCount + 2);
     if (poly.Count >= 3) {
      Point3D p0 = poly[0];
      for (int k = 1; k + 1 < poly.Count; k++) {
       Vector3D v0 = new Vector3D(p0.X, p0.Y, p0.Z);
       Vector3D v1 = new Vector3D(poly[k].X, poly[k].Y, poly[k].Z);
       Vector3D v2 = new Vector3D(poly[k + 1].X, poly[k + 1].Y, poly[k + 1].Z);
       vol6 += Vector3D.DotProduct(v0, Vector3D.CrossProduct(v1, v2));
      }
     }
    }
   }
   sh.SignedVolume = vol6 / 6.0;
   shells.Add(sh);
  }
  return shells;
 }

 public TopologyValidationReport ValidateTopology() {
  List<List<int>> bLoops = BoundaryLoops();
  List<TopoShell> shells = ConnectedShells();
  int boundaryEdges = 0;
  for (int i = 0; i < HalfEdges.Count; i++) if (HalfEdges[i].Twin < 0) boundaryEdges++;

  TopologyValidationReport rep = new TopologyValidationReport {
   VertexCount = Vertices.Count,
   FaceCount = Faces.Count,
   UniqueEdgeCount = UniqueEdgeCount,
   HalfEdgeCount = HalfEdges.Count,
   BoundaryEdgeCount = boundaryEdges,
   BoundaryLoopCount = bLoops.Count,
   NonManifoldEdgeCount = NonManifoldEdges.Count,
   OrientationConflictCount = OrientationConflictEdges.Count,
   ShellCount = shells.Count,
   EulerCharacteristic = Vertices.Count - UniqueEdgeCount + Faces.Count,
   IsWatertightManifold = Faces.Count >= 4 && boundaryEdges == 0 && NonManifoldEdges.Count == 0 && OrientationConflictEdges.Count == 0
  };
  if (boundaryEdges > 0) rep.Issues.Add(boundaryEdges + " open boundary half-edge(s) forming " + bLoops.Count + " hole loop(s).");
  if (NonManifoldEdges.Count > 0) rep.Issues.Add(NonManifoldEdges.Count + " non-manifold edge(s) shared by >2 faces.");
  if (OrientationConflictEdges.Count > 0) rep.Issues.Add(OrientationConflictEdges.Count + " edge(s) with inverted adjacent face winding.");
  return rep;
 }

 // Automatic Topology Healing: welds duplicate vertices, removes degenerate faces, unifies consistent face winding!
 public static TopologyHealReport HealModel(Model m, double weldTolerance = 1e-6) {
  TopologyHealReport rep = new TopologyHealReport();
  if (m == null || m.Faces.Count == 0) return rep;

  // 1. Weld near-duplicate vertices
  double tol2 = weldTolerance * weldTolerance;
  List<Point3D> newVerts = new List<Point3D>();
  int[] remap = new int[m.Vertices.Count];
  for (int i = 0; i < m.Vertices.Count; i++) {
   Point3D p = m.Vertices[i];
   int found = -1;
   for (int j = 0; j < newVerts.Count; j++) {
    if ((newVerts[j] - p).LengthSquared <= tol2) { found = j; break; }
   }
   if (found >= 0) { remap[i] = found; rep.WeldedVertices++; }
   else { remap[i] = newVerts.Count; newVerts.Add(p); }
  }
  m.Vertices = newVerts;

  // 2. Remap faces & remove degenerate (<3 unique vertices or zero area) faces
  List<int[]> cleanFaces = new List<int[]>();
  Dictionary<int, string> newFin = new Dictionary<int, string>();
  Dictionary<int, Color> newCol = new Dictionary<int, Color>();
  Dictionary<int, string> newIds = new Dictionary<int, string>();
  for (int f = 0; f < m.Faces.Count; f++) {
   List<int> loop = new List<int>();
   foreach (int vi in m.Faces[f]) {
    int nv = remap[vi];
    if (loop.Count == 0 || loop[loop.Count - 1] != nv) loop.Add(nv);
   }
   if (loop.Count >= 2 && loop[0] == loop[loop.Count - 1]) loop.RemoveAt(loop.Count - 1);
   if (loop.Count < 3 || loop.Distinct().Count() < 3) { rep.RemovedDegenerateFaces++; continue; }
   // Quick area check
   Vector3D nSum = new Vector3D();
   Point3D p0 = m.Vertices[loop[0]];
   for (int k = 1; k + 1 < loop.Count; k++) nSum += Vector3D.CrossProduct(m.Vertices[loop[k]] - p0, m.Vertices[loop[k + 1]] - p0);
   if (nSum.Length < 1e-10) { rep.RemovedDegenerateFaces++; continue; }

   int nf = cleanFaces.Count;
   cleanFaces.Add(loop.ToArray());
   string fn; if (m.FaceFinishes.TryGetValue(f, out fn)) newFin[nf] = fn;
   Color fc; if (m.FaceColors.TryGetValue(f, out fc)) newCol[nf] = fc;
   string fid; if (m.FaceIds != null && m.FaceIds.TryGetValue(f, out fid)) newIds[nf] = fid;
  }
  m.Faces = cleanFaces;
  m.FaceFinishes = newFin;
  m.FaceColors = newCol;
  m.FaceIds = newIds;

  // 3. Harmonize face orientation via BFS over undirected edges (inspecting live face winding)
  Dictionary<long, List<int>> edgeFaces = new Dictionary<long, List<int>>();
  for (int f = 0; f < m.Faces.Count; f++) {
   int[] loop = m.Faces[f];
   for (int k = 0; k < loop.Length; k++) {
    long uk = UndirectedEdgeKey(loop[k], loop[(k + 1) % loop.Length]);
    List<int> lst;
    if (!edgeFaces.TryGetValue(uk, out lst)) { lst = new List<int>(); edgeFaces[uk] = lst; }
    if (!lst.Contains(f)) lst.Add(f);
   }
  }
  bool[] visited = new bool[m.Faces.Count];
  for (int start = 0; start < m.Faces.Count; start++) {
   if (visited[start]) continue;
   Queue<int> q = new Queue<int>();
   q.Enqueue(start);
   visited[start] = true;
   while (q.Count > 0) {
    int cf = q.Dequeue();
    int[] loop = m.Faces[cf];
    for (int k = 0; k < loop.Length; k++) {
     int a = loop[k], b = loop[(k + 1) % loop.Length];
     List<int> adj;
     if (!edgeFaces.TryGetValue(UndirectedEdgeKey(a, b), out adj) || adj.Count != 2) continue;
     foreach (int nf in adj) {
      if (nf == cf || visited[nf]) continue;
      // Adjacent face MUST traverse (b -> a). If live face currently traverses (a -> b), flip it!
      if (FaceHasDirectedEdge(m.Faces[nf], a, b)) {
       Array.Reverse(m.Faces[nf]);
       rep.FlippedFaces++;
      }
      visited[nf] = true;
      q.Enqueue(nf);
     }
    }
   }
  }

  // 4. Ensure closed shells have positive outward signed volume
  HalfEdgeMesh after = BuildFrom(m);
  foreach (TopoShell sh in after.ConnectedShells()) {
   if (sh.IsClosed && sh.SignedVolume < -1e-9) {
    foreach (int fi in sh.FaceIndices) { Array.Reverse(m.Faces[fi]); rep.FlippedFaces++; }
   }
  }

  m.TouchGeometry();
  m.InvalidateRegions();
  rep.IsManifoldAfter = BuildFrom(m).ValidateTopology().IsWatertightManifold;
  return rep;
 }

 static bool FaceHasDirectedEdge(int[] loop, int a, int b) {
  for (int i = 0; i < loop.Length; i++) {
   if (loop[i] == a && loop[(i + 1) % loop.Length] == b) return true;
  }
  return false;
 }
}

public partial class Model {
 public Dictionary<string, string> EdgeIds = new Dictionary<string, string>();

 static string CanonicalUndirectedEdgeKey(int a, int b) {
  return Math.Min(a, b).ToString(CultureInfo.InvariantCulture) + ":" + Math.Max(a, b).ToString(CultureInfo.InvariantCulture);
 }

 public string GetEdgeId(int vA, int vB) {
  if (EdgeIds == null) EdgeIds = new Dictionary<string, string>();
  string key = CanonicalUndirectedEdgeKey(vA, vB);
  string id;
  if (EdgeIds.TryGetValue(key, out id) && !string.IsNullOrEmpty(id)) return id;
  id = PersistentId + ":E" + key;
  EdgeIds[key] = id;
  return id;
 }

 public void EnsurePersistentTopologyIds() {
  if (string.IsNullOrEmpty(PersistentId)) PersistentId = Guid.NewGuid().ToString("N");
  if (FaceIds == null) FaceIds = new Dictionary<int, string>();
  if (EdgeIds == null) EdgeIds = new Dictionary<string, string>();
  for (int f = 0; f < Faces.Count; f++) {
   GetFaceId(f);
   int[] fl = Faces[f];
   for (int k = 0; k < fl.Length; k++) GetEdgeId(fl[k], fl[(k + 1) % fl.Length]);
  }
 }

 public int FindFaceByPersistentId(string faceId) {
  if (string.IsNullOrEmpty(faceId) || FaceIds == null) return -1;
  foreach (var kv in FaceIds) {
   if (kv.Value == faceId && kv.Key >= 0 && kv.Key < Faces.Count) return kv.Key;
  }
  return -1;
 }

 public HalfEdgeMesh BuildHalfEdgeTopology() {
  return HalfEdgeMesh.BuildFrom(this);
 }

 // Propagates Persistent Face IDs, Materials, UVs, and Face Names from an ancestor Model after modeling edits,
 // and explicitly reports any broken/lost persistent face references instead of silently binding to the wrong face!
 public void PropagatePersistentTopologyFrom(Model source, out List<string> brokenFaceIds) {
  brokenFaceIds = new List<string>();
  if (source == null) return;
  source.EnsurePersistentTopologyIds();
  if (FaceIds == null) FaceIds = new Dictionary<int, string>();
  FaceIds.Clear();

  int sc = source.Faces.Count;
  Point3D[] srcC = new Point3D[sc];
  Vector3D[] srcN = new Vector3D[sc];
  for (int i = 0; i < sc; i++) {
   int[] fv = source.Faces[i];
   Point3D sum = new Point3D();
   foreach (int vi in fv) { Point3D p = source.Vertices[vi]; sum.X += p.X; sum.Y += p.Y; sum.Z += p.Z; }
   srcC[i] = new Point3D(sum.X / fv.Length, sum.Y / fv.Length, sum.Z / fv.Length);
   srcN[i] = source.Normal(i);
  }

  HashSet<int> matchedSrc = new HashSet<int>();
  for (int f = 0; f < Faces.Count; f++) {
   int[] fv = Faces[f];
   Point3D sum = new Point3D();
   foreach (int vi in fv) { Point3D p = Vertices[vi]; sum.X += p.X; sum.Y += p.Y; sum.Z += p.Z; }
   Point3D c = new Point3D(sum.X / fv.Length, sum.Y / fv.Length, sum.Z / fv.Length);
   Vector3D n = Normal(f);

   int best = -1;
   double bestD2 = double.PositiveInfinity;
   for (int si = 0; si < sc; si++) {
    if (Vector3D.DotProduct(n, srcN[si]) > 0.985 && Math.Abs(Vector3D.DotProduct(c - srcC[si], srcN[si])) < 0.025) {
     double d2 = (c - srcC[si]).LengthSquared;
     if (d2 < bestD2) { bestD2 = d2; best = si; }
    }
   }
   if (best >= 0) {
    matchedSrc.Add(best);
    FaceIds[f] = source.GetFaceId(best);
    string fn = source.GetFaceFinish(best);
    Color fc = source.GetFaceColor(best);
    if (fn != Finish) FaceFinishes[f] = fn;
    if (fc != Color) FaceColors[f] = fc;
    FaceUvOverride uv;
    if (source.FaceUvs != null && source.FaceUvs.TryGetValue(best, out uv) && uv != null) SetFaceUv(f, uv.Copy());
    string faceName = source.GetFaceName(best);
    if (!string.IsNullOrEmpty(faceName)) SetFaceName(f, faceName);
   } else {
    FaceIds[f] = PersistentId + ":Fnew:" + f;
   }
  }

  // Report every source PersistentFaceId that no longer exists in the modified solid
  for (int si = 0; si < sc; si++) {
   if (!matchedSrc.Contains(si)) brokenFaceIds.Add(source.GetFaceId(si));
  }
 }
}
}
