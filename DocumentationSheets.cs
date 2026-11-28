using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
// S4: Connected BIM (Levels, Grids, Columns, Curtain Walls, Clash Detection),
// Associative 3D/2D Dimensions, Multi-View 2D Engineering Sheets (Vector PDF & SVG),
// STEP / IFC Import & Export, and 2D Laser/CNC Kerf-Compensated Sheet Nesting.

public class BimLevel {
 public string Id = "LVL-" + Guid.NewGuid().ToString("N").Substring(0, 6);
 public string Name = "Level 0";
 public double Elevation = 0.0;
}

public class BimGrid {
 public string Label = "A";
 public Point3D Start;
 public Point3D End;
}

public class BimClashResult {
 public string ObjectA;
 public string ObjectB;
 public Point3D ClashCenter;
 public double OverlapVolume;
 public string Severity;
}

public enum DimensionKind {
 Aligned = 0,
 LinearX = 1,
 LinearY = 2,
 VerticalZ = 3,
 Radial = 4,
 Angular = 5
}

public class AssociativeDimension {
 public string Id = "DIM-" + Guid.NewGuid().ToString("N").Substring(0, 6);
 public DimensionKind Kind = DimensionKind.Aligned;
 public string ModelIdA = "", ModelIdB = "";
 public int VertexA = -1, VertexB = -1;
 public Point3D FallbackA, FallbackB, PivotPoint;
 public double Offset = 0.6;
 public string Prefix = "";

 public void ResolveEndpoints(Scene scene, out Point3D a, out Point3D b) {
  a = FallbackA;
  b = FallbackB;
  if (scene == null) return;
  if (!string.IsNullOrEmpty(ModelIdA)) {
   Model ma = scene.Items.FirstOrDefault(m => m.PersistentId == ModelIdA);
   if (ma != null) {
    if (VertexA >= 0 && VertexA < ma.Vertices.Count) a = ma.Vertices[VertexA];
    else { Rect3D ba = ma.Bounds(); if (!ba.IsEmpty) a = new Point3D(ba.X, ba.Y, ba.Z); }
   }
  }
  if (!string.IsNullOrEmpty(ModelIdB)) {
   Model mb = scene.Items.FirstOrDefault(m => m.PersistentId == ModelIdB);
   if (mb != null) {
    if (VertexB >= 0 && VertexB < mb.Vertices.Count) b = mb.Vertices[VertexB];
    else { Rect3D bb = mb.Bounds(); if (!bb.IsEmpty) b = new Point3D(bb.X + bb.SizeX, bb.Y, bb.Z); }
   }
  }
 }

 public double MeasureValue(Scene scene) {
  Point3D a, b;
  ResolveEndpoints(scene, out a, out b);
  if (Kind == DimensionKind.LinearX) return Math.Abs(b.X - a.X);
  if (Kind == DimensionKind.LinearY) return Math.Abs(b.Y - a.Y);
  if (Kind == DimensionKind.VerticalZ) return Math.Abs(b.Z - a.Z);
  if (Kind == DimensionKind.Angular) {
   Vector3D va = a - PivotPoint, vb = b - PivotPoint;
   if (va.LengthSquared < 1e-10 || vb.LengthSquared < 1e-10) return 0;
   va.Normalize(); vb.Normalize();
   return Math.Acos(Math.Max(-1.0, Math.Min(1.0, Vector3D.DotProduct(va, vb)))) * 180.0 / Math.PI;
  }
  return (b - a).Length;
 }

 public string FormattedLabel(Scene scene) {
  double v = MeasureValue(scene);
  if (Kind == DimensionKind.Angular) return Prefix + v.ToString("0.#", CultureInfo.InvariantCulture) + "°";
  if (Kind == DimensionKind.Radial) return "R " + v.ToString("0.###", CultureInfo.InvariantCulture);
  return Prefix + v.ToString("0.###", CultureInfo.InvariantCulture) + " " + (scene != null ? scene.Unit : "u");
 }
}

public static class BimConnectedExtensions {
 public static void EnsureDefaultLevels(Scene scene) {
  if (scene == null || scene.Levels.Count > 0) return;
  scene.Levels.Add(new BimLevel { Id = "LVL-0", Name = "Ground Floor", Elevation = 0.0 });
  scene.Levels.Add(new BimLevel { Id = "LVL-1", Name = "First Floor", Elevation = 3.2 });
  scene.Levels.Add(new BimLevel { Id = "LVL-2", Name = "Roof Level", Elevation = 6.4 });
 }

 // Updates level elevation and stretches/moves bound BIM elements automatically!
 public static int UpdateLevelElevation(Scene scene, string levelId, double newElevation) {
  if (scene == null) return 0;
  EnsureDefaultLevels(scene);
  BimLevel lvl = scene.Levels.FirstOrDefault(l => l.Id == levelId || string.Equals(l.Name, levelId, StringComparison.OrdinalIgnoreCase));
  if (lvl == null) return 0;
  double oldElev = lvl.Elevation;
  double delta = newElevation - oldElev;
  lvl.Elevation = newElevation;
  if (Math.Abs(delta) < 1e-6) return 0;

  int updated = 0;
  foreach (Model m in scene.Items) {
   if (m == null || m.BimMetadata == null) continue;
   string baseId, topId;
   bool hasBase = m.BimMetadata.TryGetValue("BaseLevelId", out baseId) && baseId == lvl.Id;
   bool hasTop = m.BimMetadata.TryGetValue("TopLevelId", out topId) && topId == lvl.Id;
   if (!hasBase && !hasTop) continue;

   Rect3D b = m.Bounds();
   if (b.IsEmpty) continue;
   double zMin = b.Z, zMax = b.Z + b.SizeZ;
   double newZMin = hasBase ? zMin + delta : zMin;
   double newZMax = hasTop ? zMax + delta : (hasBase && string.IsNullOrEmpty(topId) ? zMax + delta : zMax);
   if (newZMax - newZMin < 0.1) newZMax = newZMin + 0.1;

   double oldH = Math.Max(1e-5, zMax - zMin);
   for (int i = 0; i < m.Vertices.Count; i++) {
    Point3D p = m.Vertices[i];
    double t = (p.Z - zMin) / oldH;
    m.Vertices[i] = new Point3D(p.X, p.Y, newZMin + t * (newZMax - newZMin));
   }
   m.TouchGeometry();
   m.InvalidateRegions();
   updated++;
  }
  scene.Notify();
  return updated;
 }

 public static Model CreateColumn(Point3D origin, double width, double depth, double height, bool circular = false) {
  Model m = circular
   ? Shapes.Cylinder(origin, width * 0.5, height, 24)
   : ModelIO.Box("Structural Column", origin.X - width * 0.5, origin.Y - depth * 0.5, origin.Z, width, depth, height, Surfaces.DefaultColor("Concrete"));
  m.Name = "Structural Column";
  m.Finish = "Concrete";
  m.Color = Surfaces.DefaultColor("Concrete");
  m.LayerName = "Structure";
  m.BimCategory = "Column";
  m.BimMetadata["Height"] = height.ToString("0.###", CultureInfo.InvariantCulture);
  return m;
 }

 public static Model CreateCurtainWall(Point3D start, Point3D end, double height, int cols, int rows) {
  Vector3D dir = end - start; dir.Z = 0;
  double len = dir.Length;
  if (len < 0.2 || height < 0.2) throw new Exception("Curtain wall length and height must be >= 0.2.");
  dir /= len;
  Vector3D right = new Vector3D(dir.Y, -dir.X, 0);
  int nx = Math.Max(1, Math.Min(24, cols)), nz = Math.Max(1, Math.Min(16, rows));
  Model cw = new Model { Name = "Curtain Wall", Finish = "Metal · Black Steel", Color = Surfaces.DefaultColor("Metal · Black Steel"), LayerName = "Architecture", BimCategory = "CurtainWall" };
  Action<Model, string> addPart = (part, fin) => {
   int off = cw.Vertices.Count;
   cw.Vertices.AddRange(part.Vertices);
   Color c = Surfaces.DefaultColor(fin);
   foreach (int[] f in part.Faces) {
    int fi = cw.Faces.Count;
    cw.Faces.Add(f.Select(v => v + off).ToArray());
    cw.FaceFinishes[fi] = fin;
    cw.FaceColors[fi] = c;
   }
  };
  double mulW = 0.06, mulD = 0.10;
  // Vertical mullions
  for (int ix = 0; ix <= nx; ix++) {
   double u = (len - mulW) * (ix / (double)nx);
   Point3D p = start + dir * u - right * (mulD * 0.5);
   addPart(OrientedBox(p, dir, right, mulW, mulD, height), "Metal · Black Steel");
  }
  // Horizontal transoms
  for (int iz = 0; iz <= nz; iz++) {
   double z = start.Z + (height - mulW) * (iz / (double)nz);
   Point3D p = new Point3D(start.X, start.Y, z) - right * (mulD * 0.5);
   addPart(OrientedBox(p, dir, right, len, mulD, mulW), "Metal · Black Steel");
  }
  // Glazing panels
  double cellW = len / nx, cellH = height / nz;
  for (int ix = 0; ix < nx; ix++) {
   for (int iz = 0; iz < nz; iz++) {
    Point3D p = start + dir * (ix * cellW + mulW * 0.5) - right * 0.012 + new Vector3D(0, 0, iz * cellH + mulW * 0.5);
    addPart(OrientedBox(p, dir, right, Math.Max(0.05, cellW - mulW), 0.024, Math.Max(0.05, cellH - mulW)), "Glass · Clear");
   }
  }
  cw.InvalidateRegions();
  return cw;
 }

 public static Model CreateRailing(Point3D start, Point3D end, double height = 1.0, double postSpacing = 1.0) {
  Vector3D dir = end - start;
  double len = dir.Length;
  if (len < 0.2) throw new Exception("Railing length must be >= 0.2.");
  Vector3D horiz = new Vector3D(dir.X, dir.Y, 0);
  double hLen = horiz.Length;
  if (hLen < 1e-4) throw new Exception("Railing requires horizontal span.");
  horiz /= hLen;
  Vector3D right = new Vector3D(horiz.Y, -horiz.X, 0);

  Model rail = new Model { Name = "Architectural Railing", Finish = "Metal · Chrome", Color = Surfaces.DefaultColor("Metal · Chrome"), LayerName = "Architecture", BimCategory = "Railing" };
  Action<Model, string> addPart = (part, fin) => {
   int off = rail.Vertices.Count;
   rail.Vertices.AddRange(part.Vertices);
   Color c = Surfaces.DefaultColor(fin);
   foreach (int[] f in part.Faces) {
    int fi = rail.Faces.Count;
    rail.Faces.Add(f.Select(v => v + off).ToArray());
    rail.FaceFinishes[fi] = fin;
    rail.FaceColors[fi] = c;
   }
  };
  int posts = Math.Max(2, (int)Math.Ceiling(hLen / Math.Max(0.3, postSpacing)) + 1);
  for (int i = 0; i < posts; i++) {
   double t = i / (double)(posts - 1);
   Point3D p = start + (end - start) * t;
   addPart(Shapes.Cylinder(p, 0.025, height, 12), "Metal · Brushed Steel");
  }
  addPart(Shapes.Tube(new[] { start + new Vector3D(0, 0, height), end + new Vector3D(0, 0, height) }, 0.03, 14), "Metal · Chrome");
  addPart(Shapes.Tube(new[] { start + new Vector3D(0, 0, height * 0.5), end + new Vector3D(0, 0, height * 0.5) }, 0.016, 12), "Metal · Brushed Steel");
  rail.InvalidateRegions();
  return rail;
 }

 static Model OrientedBox(Point3D origin, Vector3D uDir, Vector3D vDir, double w, double d, double h) {
  Model m = Model.Profile(new[] {
   origin, origin + uDir * w, origin + uDir * w + vDir * d, origin + vDir * d
  }, "Part");
  m.Extrude(0, m.Normal(0).Z < 0 ? -h : h);
  return m;
 }

 // Exact Broad-Phase (AABB) + Narrow-Phase (CSG / 3D Triangle-Triangle Intersection + Containment) Clash Detection for ALL solids regardless of face count!
 public static List<BimClashResult> DetectClashes(IList<Model> models, double minOverlapThickness = 0.02) {
  List<BimClashResult> clashes = new List<BimClashResult>();
  if (models == null) return clashes;
  List<Model> visible = models.Where(m => m != null && m.Visible && m.Faces.Count >= 4).ToList();
  Rect3D[] boxes = visible.Select(m => m.Bounds()).ToArray();
  // Item 1: Use GPU Compute Broad-Phase AABB Clash Detection when scene has >= 16 solids!
  List<Tuple<int, int>> candidatePairs = null;
  if (visible.Count >= 16 && Workspace.SharedGpuCompute != null && Workspace.SharedGpuCompute.IsAvailable) {
   candidatePairs = Workspace.SharedGpuCompute.BroadPhaseClashGpu(boxes, -minOverlapThickness);
  }
  if (candidatePairs != null) {
   for (int ci = 0; ci < candidatePairs.Count; ci++) {
    int i = candidatePairs[ci].Item1, j = candidatePairs[ci].Item2;
    if (i < 0 || j < 0 || i >= visible.Count || j >= visible.Count || i >= j) continue;
    if (boxes[i].IsEmpty || boxes[j].IsEmpty) continue;
    Model a = visible[i], b = visible[j];
    string hostA = "", hostB = "";
    if (a.BimMetadata != null) a.BimMetadata.TryGetValue("HostWallId", out hostA);
    if (b.BimMetadata != null) b.BimMetadata.TryGetValue("HostWallId", out hostB);
    if ((!string.IsNullOrEmpty(hostA) && hostA == b.PersistentId) || (!string.IsNullOrEmpty(hostB) && hostB == a.PersistentId)) continue;
    double ox0 = Math.Max(boxes[i].X, boxes[j].X), ox1 = Math.Min(boxes[i].X + boxes[i].SizeX, boxes[j].X + boxes[j].SizeX);
    double oy0 = Math.Max(boxes[i].Y, boxes[j].Y), oy1 = Math.Min(boxes[i].Y + boxes[i].SizeY, boxes[j].Y + boxes[j].SizeY);
    double oz0 = Math.Max(boxes[i].Z, boxes[j].Z), oz1 = Math.Min(boxes[i].Z + boxes[i].SizeZ, boxes[j].Z + boxes[j].SizeZ);
    double dx = ox1 - ox0, dy = oy1 - oy0, dz = oz1 - oz0;
    if (dx <= minOverlapThickness || dy <= minOverlapThickness || dz <= minOverlapThickness) continue;
    double aabbVol = dx * dy * dz;
    double realVol = 0;
    Point3D clashCenter = new Point3D((ox0 + ox1) * 0.5, (oy0 + oy1) * 0.5, (oz0 + oz1) * 0.5);
    bool confirmed = false;
    if (a.Faces.Count <= 48 && b.Faces.Count <= 48) {
     try {
      Model inter = SolidBoolean.Intersect(a, b);
      if (inter == null || inter.Faces.Count < 4) continue;
      realVol = Math.Abs(MeshHealth.Volume(inter));
      if (realVol < minOverlapThickness * minOverlapThickness * minOverlapThickness) continue;
      Rect3D ib = inter.Bounds();
      if (!ib.IsEmpty) clashCenter = Geometry.Center(ib);
      confirmed = true;
     } catch { confirmed = false; }
    }
    if (!confirmed) {
     Rect3D overlapBox = new Rect3D(ox0, oy0, oz0, dx, dy, dz);
     Point3D hitCenter; double estVol;
     if (!HasExactMeshOverlap(a, b, overlapBox, minOverlapThickness, out hitCenter, out estVol)) continue;
     realVol = estVol > 0 ? estVol : aabbVol * 0.25;
     clashCenter = hitCenter;
    }
    clashes.Add(new BimClashResult { ObjectA = a.Name, ObjectB = b.Name, ClashCenter = clashCenter, OverlapVolume = realVol, Severity = realVol > 0.25 ? "Critical" : "Warning" });
   }
   return clashes;
  }

  for (int i = 0; i < visible.Count; i++) {
   if (boxes[i].IsEmpty) continue;
   for (int j = i + 1; j < visible.Count; j++) {
    if (boxes[j].IsEmpty) continue;
    Model a = visible[i], b = visible[j];
    string hostA = "", hostB = "";
    if (a.BimMetadata != null) a.BimMetadata.TryGetValue("HostWallId", out hostA);
    if (b.BimMetadata != null) b.BimMetadata.TryGetValue("HostWallId", out hostB);
    if ((!string.IsNullOrEmpty(hostA) && hostA == b.PersistentId) || (!string.IsNullOrEmpty(hostB) && hostB == a.PersistentId)) continue;

    // 1. Broad-phase AABB overlap rejection
    double ox0 = Math.Max(boxes[i].X, boxes[j].X), ox1 = Math.Min(boxes[i].X + boxes[i].SizeX, boxes[j].X + boxes[j].SizeX);
    double oy0 = Math.Max(boxes[i].Y, boxes[j].Y), oy1 = Math.Min(boxes[i].Y + boxes[i].SizeY, boxes[j].Y + boxes[j].SizeY);
    double oz0 = Math.Max(boxes[i].Z, boxes[j].Z), oz1 = Math.Min(boxes[i].Z + boxes[i].SizeZ, boxes[j].Z + boxes[j].SizeZ);
    double dx = ox1 - ox0, dy = oy1 - oy0, dz = oz1 - oz0;
    if (dx <= minOverlapThickness || dy <= minOverlapThickness || dz <= minOverlapThickness) continue;

    double aabbVol = dx * dy * dz;
    double realVol = 0;
    Point3D clashCenter = new Point3D((ox0 + ox1) * 0.5, (oy0 + oy1) * 0.5, (oz0 + oz1) * 0.5);
    bool confirmed = false;

    // 2. Narrow-phase exact geometry verification
    if (a.Faces.Count <= 48 && b.Faces.Count <= 48) {
     try {
      Model inter = SolidBoolean.Intersect(a, b);
      if (inter == null || inter.Faces.Count < 4) continue;
      realVol = Math.Abs(MeshHealth.Volume(inter));
      if (realVol < minOverlapThickness * minOverlapThickness * minOverlapThickness) continue;
      Rect3D ib = inter.Bounds();
      if (!ib.IsEmpty) clashCenter = Geometry.Center(ib);
      confirmed = true;
     } catch {
      confirmed = false;
     }
    }

    if (!confirmed) {
     Rect3D overlapBox = new Rect3D(ox0, oy0, oz0, dx, dy, dz);
     Point3D hitCenter;
     double estVol;
     if (!HasExactMeshOverlap(a, b, overlapBox, minOverlapThickness, out hitCenter, out estVol)) continue;
     realVol = estVol > 0 ? estVol : aabbVol * 0.25;
     clashCenter = hitCenter;
    }

    clashes.Add(new BimClashResult {
     ObjectA = a.Name,
     ObjectB = b.Name,
     ClashCenter = clashCenter,
     OverlapVolume = realVol,
     Severity = realVol > 0.25 ? "Critical" : "Warning"
    });
   }
  }
  return clashes;
 }

 struct Tri3 {
  public Point3D A, B, C;
  public double MinX, MaxX, MinY, MaxY, MinZ, MaxZ;
 }

 static List<Tri3> ExtractTrianglesInBox(Model m, Rect3D box, double pad) {
  List<Tri3> tris = new List<Tri3>();
  double bx0 = box.X - pad, bx1 = box.X + box.SizeX + pad;
  double by0 = box.Y - pad, by1 = box.Y + box.SizeY + pad;
  double bz0 = box.Z - pad, bz1 = box.Z + box.SizeZ + pad;
  for (int f = 0; f < m.Faces.Count; f++) {
   int[] fl = m.Faces[f];
   if (fl.Length < 3) continue;
   Point3D p0 = m.Vertices[fl[0]];
   for (int k = 1; k + 1 < fl.Length; k++) {
    Point3D p1 = m.Vertices[fl[k]], p2 = m.Vertices[fl[k + 1]];
    double minX = Math.Min(p0.X, Math.Min(p1.X, p2.X)), maxX = Math.Max(p0.X, Math.Max(p1.X, p2.X));
    if (maxX < bx0 || minX > bx1) continue;
    double minY = Math.Min(p0.Y, Math.Min(p1.Y, p2.Y)), maxY = Math.Max(p0.Y, Math.Max(p1.Y, p2.Y));
    if (maxY < by0 || minY > by1) continue;
    double minZ = Math.Min(p0.Z, Math.Min(p1.Z, p2.Z)), maxZ = Math.Max(p0.Z, Math.Max(p1.Z, p2.Z));
    if (maxZ < bz0 || minZ > bz1) continue;
    tris.Add(new Tri3 { A = p0, B = p1, C = p2, MinX = minX, MaxX = maxX, MinY = minY, MaxY = maxY, MinZ = minZ, MaxZ = maxZ });
   }
  }
  return tris;
 }

 static bool SegmentPenetratesTriangle(Point3D s0, Point3D s1, Tri3 t, double margin, out Point3D hit) {
  hit = new Point3D();
  Vector3D dir = s1 - s0;
  double segLen = dir.Length;
  if (segLen < 1e-9) return false;
  Vector3D e1 = t.B - t.A, e2 = t.C - t.A;
  Vector3D pvec = Vector3D.CrossProduct(dir, e2);
  double det = Vector3D.DotProduct(e1, pvec);
  if (Math.Abs(det) < 1e-10) return false;
  double invDet = 1.0 / det;
  Vector3D tvec = s0 - t.A;
  double u = Vector3D.DotProduct(tvec, pvec) * invDet;
  if (u < 1e-4 || u > 1.0 - 1e-4) return false;
  Vector3D qvec = Vector3D.CrossProduct(tvec, e1);
  double v = Vector3D.DotProduct(dir, qvec) * invDet;
  if (v < 1e-4 || u + v > 1.0 - 1e-4) return false;
  double tParam = Vector3D.DotProduct(e2, qvec) * invDet;
  double tEps = Math.Min(0.15, margin / segLen);
  if (tParam <= tEps || tParam >= 1.0 - tEps) return false;
  hit = s0 + dir * tParam;
  return true;
 }

 static bool TrianglesPenetrate(Tri3 a, Tri3 b, double margin, out Point3D hit) {
  hit = new Point3D();
  if (a.MaxX < b.MinX || b.MaxX < a.MinX || a.MaxY < b.MinY || b.MaxY < a.MinY || a.MaxZ < b.MinZ || b.MaxZ < a.MinZ) return false;
  if (SegmentPenetratesTriangle(a.A, a.B, b, margin, out hit)) return true;
  if (SegmentPenetratesTriangle(a.B, a.C, b, margin, out hit)) return true;
  if (SegmentPenetratesTriangle(a.C, a.A, b, margin, out hit)) return true;
  if (SegmentPenetratesTriangle(b.A, b.B, a, margin, out hit)) return true;
  if (SegmentPenetratesTriangle(b.B, b.C, a, margin, out hit)) return true;
  if (SegmentPenetratesTriangle(b.C, b.A, a, margin, out hit)) return true;
  return false;
 }

 static bool PointStrictlyInsideMesh(Point3D p, Model m) {
  Rect3D b = m.Bounds();
  if (b.IsEmpty || p.X <= b.X || p.X >= b.X + b.SizeX || p.Y <= b.Y || p.Y >= b.Y + b.SizeY || p.Z <= b.Z || p.Z >= b.Z + b.SizeZ) return false;
  // Cast ray in non-axis-aligned direction (+1, 0.37139, 0.21821) to avoid hitting edges/vertices
  Vector3D dir = new Vector3D(1.0, 0.371390676, 0.218217890);
  int hits = 0;
  for (int f = 0; f < m.Faces.Count; f++) {
   int[] fl = m.Faces[f];
   if (fl.Length < 3) continue;
   Point3D p0 = m.Vertices[fl[0]];
   for (int k = 1; k + 1 < fl.Length; k++) {
    Point3D p1 = m.Vertices[fl[k]], p2 = m.Vertices[fl[k + 1]];
    Vector3D e1 = p1 - p0, e2 = p2 - p0;
    Vector3D pvec = Vector3D.CrossProduct(dir, e2);
    double det = Vector3D.DotProduct(e1, pvec);
    if (Math.Abs(det) < 1e-11) continue;
    double invDet = 1.0 / det;
    Vector3D tvec = p - p0;
    double u = Vector3D.DotProduct(tvec, pvec) * invDet;
    if (u < 0 || u > 1) continue;
    Vector3D qvec = Vector3D.CrossProduct(tvec, e1);
    double v = Vector3D.DotProduct(dir, qvec) * invDet;
    if (v < 0 || u + v > 1) continue;
    double t = Vector3D.DotProduct(e2, qvec) * invDet;
    if (t > 1e-6) hits++;
   }
  }
  return (hits % 2) == 1;
 }

 static bool HasExactMeshOverlap(Model a, Model b, Rect3D overlapBox, double minThickness, out Point3D center, out double estVol) {
  center = Geometry.Center(overlapBox);
  estVol = 0;
  List<Tri3> trisA = ExtractTrianglesInBox(a, overlapBox, minThickness);
  List<Tri3> trisB = ExtractTrianglesInBox(b, overlapBox, minThickness);
  double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
  double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
  double minZ = double.PositiveInfinity, maxZ = double.NegativeInfinity;
  int hitCount = 0;
  double sx = 0, sy = 0, sz = 0;

  double margin = Math.Max(1e-4, minThickness * 0.25);
  for (int i = 0; i < trisA.Count; i++) {
   Tri3 ta = trisA[i];
   for (int j = 0; j < trisB.Count; j++) {
    Point3D hp;
    if (TrianglesPenetrate(ta, trisB[j], margin, out hp)) {
     hitCount++;
     sx += hp.X; sy += hp.Y; sz += hp.Z;
     if (hp.X < minX) minX = hp.X; if (hp.X > maxX) maxX = hp.X;
     if (hp.Y < minY) minY = hp.Y; if (hp.Y > maxY) maxY = hp.Y;
     if (hp.Z < minZ) minZ = hp.Z; if (hp.Z > maxZ) maxZ = hp.Z;
    }
   }
  }
  if (hitCount > 0) {
   center = new Point3D(sx / hitCount, sy / hitCount, sz / hitCount);
   double hx = Math.Max(minThickness, maxX - minX);
   double hy = Math.Max(minThickness, maxY - minY);
   double hz = Math.Max(minThickness, maxZ - minZ);
   estVol = Math.Min(overlapBox.SizeX * overlapBox.SizeY * overlapBox.SizeZ, hx * hy * hz);
   return true;
  }

  // Fallback containment check (one solid completely inside the other)
  Rect3D ba = a.Bounds(), bb = b.Bounds();
  if (PointStrictlyInsideMesh(Geometry.Center(ba), b)) {
   center = Geometry.Center(ba);
   estVol = Math.Abs(MeshHealth.Volume(a));
   return estVol >= minThickness * minThickness * minThickness;
  }
  if (PointStrictlyInsideMesh(Geometry.Center(bb), a)) {
   center = Geometry.Center(bb);
   estVol = Math.Abs(MeshHealth.Volume(b));
   return estVol >= minThickness * minThickness * minThickness;
  }
  return false;
 }
}

// Multi-View 2D Construction Documentation Sheets -> Pure Native Vector SVG & Vector PDF Exporters!
public static class DocumentationSheets {
 struct Line2 {
  public double X1, Y1, X2, Y2, Weight;
  public string ColorHex;
  public bool Dashed;
 }
 struct Label2 {
  public double X, Y, Size;
  public string Text, ColorHex;
 }

 static void BuildSheetPrimitives(Scene scene, string projectTitle, string sheetNumber, double sectionZ, out double pageW, out double pageH, out List<Line2> lines, out List<Label2> labels) {
  // A3 Landscape in points (1190 x 842 pt)
  pageW = 1190;
  pageH = 842;
  lines = new List<Line2>();
  labels = new List<Label2>();

  // Outer border & architectural title block
  AddRect(lines, 24, 24, pageW - 48, pageH - 48, 1.6, "#1E293B");
  AddRect(lines, 24, 24, pageW - 48, 64, 1.2, "#1E293B");
  lines.Add(new Line2 { X1 = 760, Y1 = 24, X2 = 760, Y2 = 88, Weight = 1.0, ColorHex = "#1E293B" });
  lines.Add(new Line2 { X1 = 980, Y1 = 24, X2 = 980, Y2 = 88, Weight = 1.0, ColorHex = "#1E293B" });

  labels.Add(new Label2 { X = 40, Y = 52, Size = 15, Text = string.IsNullOrWhiteSpace(projectTitle) ? "CADSKETCH STUDIO — CONSTRUCTION SHEET" : projectTitle, ColorHex = "#0F172A" });
  labels.Add(new Label2 { X = 40, Y = 72, Size = 10, Text = "Units: " + (scene != null ? scene.Unit : "m") + "  |  Objects: " + (scene != null ? scene.Items.Count(m => m.Visible) : 0) + "  |  Section Z = " + sectionZ.ToString("0.##", CultureInfo.InvariantCulture), ColorHex = "#475569" });
  labels.Add(new Label2 { X = 774, Y = 50, Size = 10, Text = "DATE: " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ColorHex = "#334155" });
  labels.Add(new Label2 { X = 774, Y = 70, Size = 10, Text = "GENERATED BY CADSKETCH PRO", ColorHex = "#334155" });
  labels.Add(new Label2 { X = 996, Y = 62, Size = 20, Text = string.IsNullOrWhiteSpace(sheetNumber) ? "A-101" : sheetNumber, ColorHex = "#0284C7" });

  if (scene == null || scene.Items.Count == 0) return;
  List<Model> visible = scene.Items.Where(m => m != null && m.Visible).ToList();
  Rect3D bounds = Geometry.Bounds(visible);
  if (bounds.IsEmpty) return;

  // 4 Engineering Viewports:
  // [0] Top Floor Plan + Section Cut   [1] Front South Elevation
  // [2] Horizontal Section Detail      [3] Right East Elevation
  Rect[] boxes = {
   new Rect(42, 108, 535, 340),
   new Rect(605, 108, 540, 340),
   new Rect(42, 472, 535, 330),
   new Rect(605, 472, 540, 330)
  };
  string[] titles = {
   "1 · FLOOR PLAN & SECTION OVERLAY (TOP XY)",
   "2 · FRONT ELEVATION (XZ)",
   "3 · HORIZONTAL SECTION CUT (Z = " + sectionZ.ToString("0.##", CultureInfo.InvariantCulture) + ")",
   "4 · RIGHT SIDE ELEVATION (YZ)"
  };
  string[] modes = { "Top", "Front", "Section", "Right" };

  Point3D center = Geometry.Center(bounds);
  double maxSpan = Math.Max(0.5, Math.Max(bounds.SizeX, Math.Max(bounds.SizeY, bounds.SizeZ)) * 1.25);

  for (int v = 0; v < 4; v++) {
   Rect r = boxes[v];
   AddRect(lines, r.X, r.Y, r.Width, r.Height, 0.75, "#94A3B8");
   labels.Add(new Label2 { X = r.X + 10, Y = r.Y + 18, Size = 10.5, Text = titles[v], ColorHex = "#0F172A" });

   double scale = Math.Min((r.Width - 60) / Math.Max(0.5, v == 3 ? bounds.SizeY : bounds.SizeX),
                            (r.Height - 65) / Math.Max(0.5, (v == 0 || v == 2) ? bounds.SizeY : bounds.SizeZ));
   scale = Math.Min(scale, Math.Min(r.Width, r.Height) / maxSpan * 1.15);
   double cx = r.X + r.Width * 0.5, cy = r.Y + r.Height * 0.54;

   if (modes[v] == "Section") {
    foreach (Edge se in Geometry.Section(visible, sectionZ)) {
     Point a2 = MapSheetPt(se.A, center, "Top", cx, cy, scale);
     Point b2 = MapSheetPt(se.B, center, "Top", cx, cy, scale);
     lines.Add(new Line2 { X1 = a2.X, Y1 = a2.Y, X2 = b2.X, Y2 = b2.Y, Weight = 1.8, ColorHex = "#B91C1C" });
    }
   } else {
    foreach (Model m in visible) {
     foreach (Edge e in m.DisplayEdges()) {
      Point a2 = MapSheetPt(e.A, center, modes[v], cx, cy, scale);
      Point b2 = MapSheetPt(e.B, center, modes[v], cx, cy, scale);
      lines.Add(new Line2 { X1 = a2.X, Y1 = a2.Y, X2 = b2.X, Y2 = b2.Y, Weight = 0.75, ColorHex = "#1E293B" });
     }
    }
    if (modes[v] == "Top") {
     foreach (Edge se in Geometry.Section(visible, sectionZ)) {
      Point a2 = MapSheetPt(se.A, center, "Top", cx, cy, scale);
      Point b2 = MapSheetPt(se.B, center, "Top", cx, cy, scale);
      lines.Add(new Line2 { X1 = a2.X, Y1 = a2.Y, X2 = b2.X, Y2 = b2.Y, Weight = 1.5, ColorHex = "#DC2626" });
     }
    }
   }

   // Overall Bounding Dimensions on Top & Front Views
   if (v == 0) {
    Point pMin = MapSheetPt(new Point3D(bounds.X, bounds.Y, 0), center, "Top", cx, cy, scale);
    Point pMax = MapSheetPt(new Point3D(bounds.X + bounds.SizeX, bounds.Y + bounds.SizeY, 0), center, "Top", cx, cy, scale);
    double dimY = Math.Min(r.Bottom - 14, Math.Max(pMin.Y, pMax.Y) + 18);
    lines.Add(new Line2 { X1 = pMin.X, Y1 = dimY, X2 = pMax.X, Y2 = dimY, Weight = 0.8, ColorHex = "#0284C7" });
    labels.Add(new Label2 { X = (pMin.X + pMax.X) * 0.5 - 24, Y = dimY - 4, Size = 9, Text = bounds.SizeX.ToString("0.###", CultureInfo.InvariantCulture) + " " + scene.Unit, ColorHex = "#0284C7" });

    // Associative user dimensions
    foreach (AssociativeDimension ad in scene.Dimensions) {
     Point3D da, db; ad.ResolveEndpoints(scene, out da, out db);
     Point sa = MapSheetPt(da, center, "Top", cx, cy, scale);
     Point sb = MapSheetPt(db, center, "Top", cx, cy, scale);
     lines.Add(new Line2 { X1 = sa.X, Y1 = sa.Y, X2 = sb.X, Y2 = sb.Y, Weight = 0.9, ColorHex = "#0D9488", Dashed = true });
     labels.Add(new Label2 { X = (sa.X + sb.X) * 0.5, Y = (sa.Y + sb.Y) * 0.5 - 4, Size = 8.5, Text = ad.FormattedLabel(scene), ColorHex = "#0F766E" });
    }
   } else if (v == 1) {
    Point pBot = MapSheetPt(new Point3D(bounds.X + bounds.SizeX, 0, bounds.Z), center, "Front", cx, cy, scale);
    Point pTop = MapSheetPt(new Point3D(bounds.X + bounds.SizeX, 0, bounds.Z + bounds.SizeZ), center, "Front", cx, cy, scale);
    double dimX = Math.Min(r.Right - 46, pBot.X + 18);
    lines.Add(new Line2 { X1 = dimX, Y1 = pBot.Y, X2 = dimX, Y2 = pTop.Y, Weight = 0.8, ColorHex = "#0284C7" });
    labels.Add(new Label2 { X = dimX + 5, Y = (pBot.Y + pTop.Y) * 0.5, Size = 9, Text = "H " + bounds.SizeZ.ToString("0.###", CultureInfo.InvariantCulture), ColorHex = "#0284C7" });
   }
  }
 }

 static void AddRect(List<Line2> lines, double x, double y, double w, double h, double weight, string col) {
  lines.Add(new Line2 { X1 = x, Y1 = y, X2 = x + w, Y2 = y, Weight = weight, ColorHex = col });
  lines.Add(new Line2 { X1 = x + w, Y1 = y, X2 = x + w, Y2 = y + h, Weight = weight, ColorHex = col });
  lines.Add(new Line2 { X1 = x + w, Y1 = y + h, X2 = x, Y2 = y + h, Weight = weight, ColorHex = col });
  lines.Add(new Line2 { X1 = x, Y1 = y + h, X2 = x, Y2 = y, Weight = weight, ColorHex = col });
 }

 static Point MapSheetPt(Point3D p, Point3D c, string mode, double cx, double cy, double scale) {
  if (mode == "Top") return new Point(cx + (p.X - c.X) * scale, cy - (p.Y - c.Y) * scale);
  if (mode == "Front") return new Point(cx + (p.X - c.X) * scale, cy - (p.Z - c.Z) * scale);
  return new Point(cx + (p.Y - c.Y) * scale, cy - (p.Z - c.Z) * scale);
 }

 // 1. Export Pure Vector SVG Sheet
 public static void ExportSheetSvg(string path, Scene scene, string projectTitle = null, string sheetNo = "A-101", double sectionZ = 1.2) {
  double pw, ph; List<Line2> lines; List<Label2> labels;
  BuildSheetPrimitives(scene, projectTitle, sheetNo, sectionZ, out pw, out ph, out lines, out labels);
  StringBuilder sb = new StringBuilder();
  sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
  sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{0}\" height=\"{1}\" viewBox=\"0 0 {0} {1}\">", pw, ph));
  sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  <rect width=\"{0}\" height=\"{1}\" fill=\"#FFFFFF\"/>", pw, ph));
  foreach (Line2 l in lines) {
   string dash = l.Dashed ? " stroke-dasharray=\"4,3\"" : "";
   sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  <line x1=\"{0:0.##}\" y1=\"{1:0.##}\" x2=\"{2:0.##}\" y2=\"{3:0.##}\" stroke=\"{4}\" stroke-width=\"{5:0.##}\" stroke-linecap=\"round\"{6}/>",
    l.X1, l.Y1, l.X2, l.Y2, l.ColorHex, l.Weight, dash));
  }
  foreach (Label2 lb in labels) {
   string esc = (lb.Text ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
   sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  <text x=\"{0:0.##}\" y=\"{1:0.##}\" font-family=\"Segoe UI, Arial, sans-serif\" font-size=\"{2:0.#}\" fill=\"{3}\">{4}</text>",
    lb.X, lb.Y, lb.Size, lb.ColorHex, esc));
  }
  sb.AppendLine("</svg>");
  File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
 }

 // 2. Export Pure ISO-32000 Vector PDF Sheet (Zero external dependencies!)
 public static void ExportSheetPdf(string path, Scene scene, string projectTitle = null, string sheetNo = "A-101", double sectionZ = 1.2) {
  double pw, ph; List<Line2> lines; List<Label2> labels;
  BuildSheetPrimitives(scene, projectTitle, sheetNo, sectionZ, out pw, out ph, out lines, out labels);

  StringBuilder stream = new StringBuilder();
  stream.AppendLine("1 J 1 j"); // round caps & joins
  foreach (Line2 l in lines) {
   double r, g, b; ParseHexRgb(l.ColorHex, out r, out g, out b);
   stream.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:0.###} {1:0.###} {2:0.###} RG {3:0.##} w {4}",
    r, g, b, l.Weight, l.Dashed ? "[4 3] 0 d" : "[] 0 d"));
   stream.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:0.##} {1:0.##} m {2:0.##} {3:0.##} l S",
    l.X1, ph - l.Y1, l.X2, ph - l.Y2));
  }
  foreach (Label2 lb in labels) {
   double r, g, b; ParseHexRgb(lb.ColorHex, out r, out g, out b);
   string asciiSafe = SanitizePdfText(lb.Text);
   stream.AppendLine(string.Format(CultureInfo.InvariantCulture, "BT /F1 {0:0.#} Tf {1:0.###} {2:0.###} {3:0.###} rg {4:0.##} {5:0.##} Td ({6}) Tj ET",
    lb.Size, r, g, b, lb.X, ph - lb.Y, asciiSafe));
  }

  byte[] contentBytes = Encoding.ASCII.GetBytes(stream.ToString());
  using (MemoryStream ms = new MemoryStream()) {
   Action<string> writeStr = s => { byte[] b = Encoding.ASCII.GetBytes(s); ms.Write(b, 0, b.Length); };
   List<long> offsets = new List<long>();
   writeStr("%PDF-1.4\n");
   offsets.Add(ms.Position);
   writeStr("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
   offsets.Add(ms.Position);
   writeStr("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
   offsets.Add(ms.Position);
   writeStr(string.Format(CultureInfo.InvariantCulture, "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {0:0.##} {1:0.##}] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>\nendobj\n", pw, ph));
   offsets.Add(ms.Position);
   writeStr("4 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>\nendobj\n");
   offsets.Add(ms.Position);
   writeStr("5 0 obj\n<< /Length " + contentBytes.Length + " >>\nstream\n");
   ms.Write(contentBytes, 0, contentBytes.Length);
   writeStr("\nendstream\nendobj\n");

   long xrefPos = ms.Position;
   writeStr("xref\n0 6\n0000000000 65535 f \n");
   for (int i = 0; i < offsets.Count; i++) {
    writeStr(offsets[i].ToString("0000000000", CultureInfo.InvariantCulture) + " 00000 n \n");
   }
   writeStr("trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n" + xrefPos.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n");
   File.WriteAllBytes(path, ms.ToArray());
  }
 }

 static void ParseHexRgb(string hex, out double r, out double g, out double b) {
  r = g = b = 0.1;
  if (string.IsNullOrEmpty(hex) || hex.Length < 7) return;
  r = int.Parse(hex.Substring(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
  g = int.Parse(hex.Substring(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
  b = int.Parse(hex.Substring(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
 }

 static string SanitizePdfText(string s) {
  if (string.IsNullOrEmpty(s)) return "";
  StringBuilder sb = new StringBuilder();
  foreach (char c in s) {
   if (c == '(' || c == ')' || c == '\\') sb.Append('\\').Append(c);
   else if (c >= 32 && c <= 126) sb.Append(c);
   else if (c == '·' || c == '—') sb.Append('-');
   else if (c == '°') sb.Append(" deg");
   else sb.Append('?');
  }
  return sb.ToString();
 }
}

public class StepIfcImportReport {
 public List<Model> Models = new List<Model>();
 public List<string> Warnings = new List<string>();
 public List<string> SkippedElements = new List<string>();
}

// STEP (ISO 10303-21 AP214 Manifold Solid B-Rep) Import/Export & Strict Real-Geometry IFC Import
public static class StepAndIfcExchange {
 public static void ExportStep(string path, IEnumerable<Model> models) {
  List<Model> visible = models.Where(m => m != null && m.Visible && m.Faces.Count > 0).ToList();
  if (visible.Count == 0) throw new Exception("No visible solids/surfaces to export to STEP.");

  StringBuilder sb = new StringBuilder();
  sb.AppendLine("ISO-10303-21;");
  sb.AppendLine("HEADER;");
  sb.AppendLine("FILE_DESCRIPTION(('CadSketch Studio AP214 Solid Model'),'2;1');");
  sb.AppendLine("FILE_NAME('" + Path.GetFileName(path) + "','" + DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + "',('CadSketch'),('CadSketch Pro'),'','','');");
  sb.AppendLine("FILE_SCHEMA(('AUTOMOTIVE_DESIGN'));");
  sb.AppendLine("ENDSEC;");
  sb.AppendLine("DATA;");

  int id = 1;
  List<int> solidIds = new List<int>();
  foreach (Model m in visible) {
   int[] vPtIds = new int[m.Vertices.Count];
   int[] vTopoIds = new int[m.Vertices.Count];
   for (int v = 0; v < m.Vertices.Count; v++) {
    Point3D p = m.Vertices[v];
    int cp = id++;
    sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "#{0}=CARTESIAN_POINT('',({1:0.######},{2:0.######},{3:0.######}));", cp, p.X, p.Y, p.Z));
    int vp = id++;
    sb.AppendLine("#" + vp + "=VERTEX_POINT('',#" + cp + ");");
    vPtIds[v] = cp;
    vTopoIds[v] = vp;
   }
   List<int> advFaces = new List<int>();
   for (int f = 0; f < m.Faces.Count; f++) {
    int[] fl = m.Faces[f];
    if (fl.Length < 3) continue;
    Vector3D n = m.Normal(f);
    int dirN = id++;
    sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "#{0}=DIRECTION('',({1:0.######},{2:0.######},{3:0.######}));", dirN, n.X, n.Y, n.Z));
    Vector3D refX = m.Vertices[fl[1]] - m.Vertices[fl[0]];
    if (refX.LengthSquared < 1e-12) refX = new Vector3D(1, 0, 0); else refX.Normalize();
    int dirX = id++;
    sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "#{0}=DIRECTION('',({1:0.######},{2:0.######},{3:0.######}));", dirX, refX.X, refX.Y, refX.Z));
    int ax2 = id++;
    sb.AppendLine("#" + ax2 + "=AXIS2_PLACEMENT_3D('',#" + vPtIds[fl[0]] + ",#" + dirN + ",#" + dirX + ");");
    int pln = id++;
    sb.AppendLine("#" + pln + "=PLANE('',#" + ax2 + ");");
    int poly = id++;
    sb.AppendLine("#" + poly + "=POLY_LOOP('',(" + string.Join(",", fl.Select(vi => "#" + vPtIds[vi])) + "));");
    int fob = id++;
    sb.AppendLine("#" + fob + "=FACE_OUTER_BOUND('',#" + poly + ",.T.);");
    int af = id++;
    sb.AppendLine("#" + af + "=ADVANCED_FACE('',(#" + fob + "),#" + pln + ",.T.);");
    advFaces.Add(af);
   }
   if (advFaces.Count > 0) {
    int shell = id++;
    sb.AppendLine("#" + shell + "=CLOSED_SHELL('" + (m.Name ?? "Solid").Replace("'", "") + "',(" + string.Join(",", advFaces.Select(x => "#" + x)) + "));");
    int brep = id++;
    sb.AppendLine("#" + brep + "=MANIFOLD_SOLID_BREP('" + (m.Name ?? "Solid").Replace("'", "") + "',#" + shell + ");");
    solidIds.Add(brep);
   }
  }
  sb.AppendLine("ENDSEC;");
  sb.AppendLine("END-ISO-10303-21;");
  File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
 }

 // Imports STEP (.step/.stp) and IFC (.ifc) files with STRICT real-geometry parsing (ZERO silent fallback dimensions!).
 public static List<Model> ImportStepOrIfc(string path) {
  return ImportStepOrIfcWithReport(path).Models;
 }

 public static StepIfcImportReport ImportStepOrIfcWithReport(string path) {
  StepIfcImportReport report = new StepIfcImportReport();
  string[] rawLines = File.ReadAllLines(path);
  Dictionary<int, string> entities = new Dictionary<int, string>();
  StringBuilder cur = new StringBuilder();
  foreach (string raw in rawLines) {
   string t = raw.Trim();
   if (t.Length == 0 || t.StartsWith("/*")) continue;
   cur.Append(t);
   if (t.EndsWith(";")) {
    string rec = cur.ToString();
    cur.Clear();
    if (rec.StartsWith("#")) {
     int eq = rec.IndexOf('=');
     int id;
     if (eq > 1 && int.TryParse(rec.Substring(1, eq - 1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out id)) {
      entities[id] = rec.Substring(eq + 1, rec.Length - eq - 2).Trim();
     }
    }
   }
  }

  Dictionary<int, Point3D> points = new Dictionary<int, Point3D>();
  Dictionary<int, Vector3D> directions = new Dictionary<int, Vector3D>();
  Dictionary<int, int[]> polyLoops = new Dictionary<int, int[]>();
  foreach (var kv in entities) {
   string v = kv.Value;
   if (v.StartsWith("CARTESIAN_POINT", StringComparison.OrdinalIgnoreCase) ||
       v.StartsWith("IFCCARTESIANPOINT", StringComparison.OrdinalIgnoreCase)) {
    int lp = v.LastIndexOf('('), rp = v.IndexOf(')', lp + 1);
    if (lp >= 0 && rp > lp) {
     string[] coords = v.Substring(lp + 1, rp - lp - 1).Split(',');
     double x = coords.Length > 0 ? ParseStepNum(coords[0]) : 0;
     double y = coords.Length > 1 ? ParseStepNum(coords[1]) : 0;
     double z = coords.Length > 2 ? ParseStepNum(coords[2]) : 0;
     points[kv.Key] = new Point3D(x, y, z);
    }
   } else if (v.StartsWith("DIRECTION", StringComparison.OrdinalIgnoreCase) ||
              v.StartsWith("IFCDIRECTION", StringComparison.OrdinalIgnoreCase)) {
    int lp = v.LastIndexOf('('), rp = v.IndexOf(')', lp + 1);
    if (lp >= 0 && rp > lp) {
     string[] coords = v.Substring(lp + 1, rp - lp - 1).Split(',');
     double x = coords.Length > 0 ? ParseStepNum(coords[0]) : 0;
     double y = coords.Length > 1 ? ParseStepNum(coords[1]) : 0;
     double z = coords.Length > 2 ? ParseStepNum(coords[2]) : 0;
     Vector3D dir = new Vector3D(x, y, z);
     if (dir.LengthSquared > 1e-12) dir.Normalize();
     directions[kv.Key] = dir;
    }
   } else if (v.StartsWith("POLY_LOOP", StringComparison.OrdinalIgnoreCase) ||
              v.StartsWith("IFCPOLYLOOP", StringComparison.OrdinalIgnoreCase)) {
    polyLoops[kv.Key] = ExtractRefIds(v);
   }
  }

  // 1. Check for IFC building elements first so geometry is linked to real BIM names, categories & placements!
  List<KeyValuePair<int, string>> ifcElements = new List<KeyValuePair<int, string>>();
  foreach (var kv in entities) {
   string u = kv.Value.ToUpperInvariant();
   if (u.StartsWith("IFCWALL") || u.StartsWith("IFCSLAB") || u.StartsWith("IFCCOLUMN") ||
       u.StartsWith("IFCDOOR") || u.StartsWith("IFCWINDOW") || u.StartsWith("IFCROOF") ||
       u.StartsWith("IFCBEAM") || u.StartsWith("IFCSTAIR") || u.StartsWith("IFCBUILDINGELEMENTPROXY")) {
    ifcElements.Add(kv);
   }
  }

  if (ifcElements.Count > 0) {
   foreach (var kv in ifcElements) {
    string u = kv.Value.ToUpperInvariant();
    string name = ExtractQuotedName(kv.Value, "IFC Element #" + kv.Key);
    string cat = u.StartsWith("IFCWALL") ? "Wall"
     : u.StartsWith("IFCSLAB") ? "Slab"
     : u.StartsWith("IFCCOLUMN") ? "Column"
     : u.StartsWith("IFCDOOR") ? "Door"
     : u.StartsWith("IFCWINDOW") ? "Window"
     : u.StartsWith("IFCROOF") ? "Roof"
     : u.StartsWith("IFCBEAM") ? "Beam"
     : u.StartsWith("IFCSTAIR") ? "Stair"
     : "Generic";

    string[] args = SplitTopLevelStepArgs(kv.Value);
    // Standard IFC2x3/IFC4 IfcProduct layout: (Guid, OwnerHistory, Name, Description, ObjectType, ObjectPlacement, Representation, Tag)
    int placementRef = args.Length > 5 ? ParseSingleRefId(args[5]) : -1;
    int repRef = args.Length > 6 ? ParseSingleRefId(args[6]) : -1;
    Matrix3D worldXform = placementRef > 0 ? ResolveIfcLocalPlacementMatrix(placementRef, entities, points, directions, 0) : Matrix3D.Identity;

    List<Model> built = repRef > 0
     ? BuildIfcProductGeometry(name, cat, repRef, entities, points, directions, polyLoops)
     : new List<Model>();

    if (built.Count == 0) {
     // STRICT ENGINEERING RULE: Never silently fabricate default fallback dimensions!
     report.SkippedElements.Add(name + " (#" + kv.Key + ", " + cat + ")");
     report.Warnings.Add("Skipped IFC " + cat + " '" + name + "' (#" + kv.Key + "): no resolvable IFCFACETEDBREP or IFCEXTRUDEDAREASOLID geometry found (no default dimensions fabricated).");
     continue;
    }

    foreach (Model bm in built) {
     if (!worldXform.IsIdentity) bm.Transform(worldXform);
     bm.Name = name;
     bm.BimCategory = cat;
     bm.LayerName = cat == "Column" || cat == "Beam" ? "Structure" : "Architecture";
     bm.InvalidateRegions();
     report.Models.Add(bm);
    }
   }
   return report;
  }

  // 2. Pure STEP AP214 / Standalone Shell geometry (CLOSED_SHELL / POLY_LOOP)
  if (polyLoops.Count > 0) {
   bool foundShell = false;
   foreach (var kv in entities) {
    if (kv.Value.StartsWith("CLOSED_SHELL", StringComparison.OrdinalIgnoreCase) ||
        kv.Value.StartsWith("IFCCLOSEDSHELL", StringComparison.OrdinalIgnoreCase)) {
     int[] faceRefs = ExtractRefIds(kv.Value);
     Model m = BuildModelFromStepFaces(ExtractQuotedName(kv.Value, "STEP Solid"), faceRefs, entities, polyLoops, points);
     if (m != null && m.Faces.Count > 0) { report.Models.Add(m); foundShell = true; }
    }
   }
   if (!foundShell) {
    Model m = new Model { Name = Path.GetFileNameWithoutExtension(path), Finish = "Metal · Brushed Steel", Color = Surfaces.DefaultColor("Metal · Brushed Steel") };
    foreach (var pl in polyLoops.Values) AddStepLoopToModel(m, pl, points);
    if (m.Faces.Count > 0) { m.InvalidateRegions(); report.Models.Add(m); }
   }
  } else {
   report.Warnings.Add("No supported STEP (CLOSED_SHELL/POLY_LOOP) or IFC geometry representations found in '" + Path.GetFileName(path) + "'.");
  }
  return report;
 }

 static List<Model> BuildIfcProductGeometry(string name, string cat, int pdsId, Dictionary<int, string> entities,
  Dictionary<int, Point3D> points, Dictionary<int, Vector3D> directions, Dictionary<int, int[]> polyLoops) {
  List<Model> results = new List<Model>();
  string pdsRec;
  if (!entities.TryGetValue(pdsId, out pdsRec)) return results;

  // Walk IFCPRODUCTDEFINITIONSHAPE -> IFCSHAPEREPRESENTATION -> geometry items
  foreach (int repId in ExtractRefIds(pdsRec)) {
   string repRec;
   if (!entities.TryGetValue(repId, out repRec)) continue;
   if (!repRec.StartsWith("IFCSHAPEREPRESENTATION", StringComparison.OrdinalIgnoreCase)) continue;
   foreach (int itemId in ExtractRefIds(repRec)) {
    Model itemModel = BuildIfcRepresentationItem(name, cat, itemId, entities, points, directions, polyLoops);
    if (itemModel != null && itemModel.Faces.Count > 0) results.Add(itemModel);
   }
  }
  return results;
 }

 static Model BuildIfcRepresentationItem(string name, string cat, int itemId, Dictionary<int, string> entities,
  Dictionary<int, Point3D> points, Dictionary<int, Vector3D> directions, Dictionary<int, int[]> polyLoops) {
  string rec;
  if (!entities.TryGetValue(itemId, out rec)) return null;
  string u = rec.ToUpperInvariant();

  // Case A: IFCFACETEDBREP(#shell)
  if (u.StartsWith("IFCFACETEDBREP")) {
   int[] refs = ExtractRefIds(rec);
   if (refs.Length > 0) {
    string shellRec;
    if (entities.TryGetValue(refs[0], out shellRec)) {
     Model m = BuildModelFromStepFaces(name, ExtractRefIds(shellRec), entities, polyLoops, points);
     if (m != null && m.Faces.Count > 0) {
      ApplyIfcDefaultFinish(m, cat);
      return m;
     }
    }
   }
  }

  // Case B: IFCEXTRUDEDAREASOLID(SweptArea, Position, ExtrudedDirection, Depth)
  if (u.StartsWith("IFCEXTRUDEDAREASOLID")) {
   string[] args = SplitTopLevelStepArgs(rec);
   if (args.Length >= 4) {
    int profId = ParseSingleRefId(args[0]);
    int posId = ParseSingleRefId(args[1]);
    int dirId = ParseSingleRefId(args[2]);
    double depth = ParseStepNum(args[3]);
    if (profId > 0 && depth > 1e-6) {
     List<Point> profile2D = ResolveIfcProfile2D(profId, entities, points);
     if (profile2D != null && profile2D.Count >= 3) {
      Vector3D extDir = new Vector3D(0, 0, 1);
      if (dirId > 0 && directions.ContainsKey(dirId)) extDir = directions[dirId];
      Model m = ExtrudeIfcProfile2D(name, profile2D, extDir, depth);
      if (m != null && m.Faces.Count > 0) {
       if (posId > 0) {
        Matrix3D posM = ResolveIfcAxis2Placement3D(posId, entities, points, directions);
        if (!posM.IsIdentity) m.Transform(posM);
       }
       ApplyIfcDefaultFinish(m, cat);
       return m;
      }
     }
    }
   }
  }

  // Case C: IFCBOOLEANCLIPPINGRESULT -> resolve FirstOperand solid
  if (u.StartsWith("IFCBOOLEANCLIPPINGRESULT") || u.StartsWith("IFCBOOLEANRESULT")) {
   string[] args = SplitTopLevelStepArgs(rec);
   if (args.Length >= 2) {
    int firstOp = ParseSingleRefId(args[1]);
    if (firstOp > 0) return BuildIfcRepresentationItem(name, cat, firstOp, entities, points, directions, polyLoops);
   }
  }

  return null;
 }

 static List<Point> ResolveIfcProfile2D(int profId, Dictionary<int, string> entities, Dictionary<int, Point3D> points) {
  string rec;
  if (!entities.TryGetValue(profId, out rec)) return null;
  string u = rec.ToUpperInvariant();
  string[] args = SplitTopLevelStepArgs(rec);

  // IFCRECTANGLEPROFILEDEF(ProfileType, ProfileName, Position, XDim, YDim)
  if (u.StartsWith("IFCRECTANGLEPROFILEDEF") && args.Length >= 5) {
   double xDim = ParseStepNum(args[3]);
   double yDim = ParseStepNum(args[4]);
   if (xDim <= 1e-6 || yDim <= 1e-6) return null;
   double hx = xDim * 0.5, hy = yDim * 0.5;
   Point offset = new Point(0, 0);
   int pos2dId = ParseSingleRefId(args[2]);
   if (pos2dId > 0) {
    string posRec;
    if (entities.TryGetValue(pos2dId, out posRec)) {
     int[] pRefs = ExtractRefIds(posRec);
     Point3D p0;
     if (pRefs.Length > 0 && points.TryGetValue(pRefs[0], out p0)) offset = new Point(p0.X, p0.Y);
    }
   }
   return new List<Point> {
    new Point(offset.X - hx, offset.Y - hy),
    new Point(offset.X + hx, offset.Y - hy),
    new Point(offset.X + hx, offset.Y + hy),
    new Point(offset.X - hx, offset.Y + hy)
   };
  }

  // IFCCIRCLEPROFILEDEF(ProfileType, ProfileName, Position, Radius)
  if (u.StartsWith("IFCCIRCLEPROFILEDEF") && args.Length >= 4) {
   double rad = ParseStepNum(args[3]);
   if (rad <= 1e-6) return null;
   List<Point> ring = new List<Point>();
   int segs = 20;
   for (int i = 0; i < segs; i++) {
    double a = i * Math.PI * 2.0 / segs;
    ring.Add(new Point(Math.Cos(a) * rad, Math.Sin(a) * rad));
   }
   return ring;
  }

  // IFCARBITRARYCLOSEDPROFILEDEF(ProfileType, ProfileName, OuterCurve) -> IFCPOLYLINE
  if (u.StartsWith("IFCARBITRARYCLOSEDPROFILEDEF") && args.Length >= 3) {
   int curveId = ParseSingleRefId(args[2]);
   string curveRec;
   if (curveId > 0 && entities.TryGetValue(curveId, out curveRec)) {
    List<Point> pts = new List<Point>();
    foreach (int ptId in ExtractRefIds(curveRec)) {
     Point3D p3;
     if (points.TryGetValue(ptId, out p3)) {
      Point p2 = new Point(p3.X, p3.Y);
      if (pts.Count == 0 || (pts[pts.Count - 1] - p2).LengthSquared > 1e-10) pts.Add(p2);
     }
    }
    if (pts.Count >= 2 && (pts[0] - pts[pts.Count - 1]).LengthSquared < 1e-10) pts.RemoveAt(pts.Count - 1);
    if (pts.Count >= 3) return pts;
   }
  }
  return null;
 }

 static Model ExtrudeIfcProfile2D(string name, List<Point> profile2D, Vector3D extDir, double depth) {
  if (extDir.LengthSquared < 1e-12) extDir = new Vector3D(0, 0, 1);
  extDir.Normalize();
  List<Point3D> basePts = profile2D.Select(p => new Point3D(p.X, p.Y, 0)).ToList();
  Model m = Model.Profile(basePts, name);
  Vector3D n0 = m.Normal(0);
  double sign = Vector3D.DotProduct(n0, extDir) >= 0 ? 1.0 : -1.0;
  m.Extrude(0, depth * sign);
  return m;
 }

 static void ApplyIfcDefaultFinish(Model m, string cat) {
  string fin = cat == "Column" || cat == "Slab" || cat == "Beam" ? "Concrete"
   : cat == "Window" ? "Glass · Clear"
   : cat == "Door" ? "Wood · Oak"
   : "Plaster";
  m.Finish = fin;
  m.Color = Surfaces.DefaultColor(fin);
 }

 static Matrix3D ResolveIfcAxis2Placement3D(int id, Dictionary<int, string> entities, Dictionary<int, Point3D> points, Dictionary<int, Vector3D> directions) {
  string rec;
  if (!entities.TryGetValue(id, out rec)) return Matrix3D.Identity;
  string[] args = SplitTopLevelStepArgs(rec);
  Point3D loc = new Point3D(0, 0, 0);
  if (args.Length > 0) {
   int locId = ParseSingleRefId(args[0]);
   if (locId > 0 && points.ContainsKey(locId)) loc = points[locId];
  }
  Vector3D zAxis = new Vector3D(0, 0, 1);
  if (args.Length > 1) {
   int zId = ParseSingleRefId(args[1]);
   if (zId > 0 && directions.ContainsKey(zId)) zAxis = directions[zId];
  }
  Vector3D xAxis = new Vector3D(1, 0, 0);
  if (args.Length > 2) {
   int xId = ParseSingleRefId(args[2]);
   if (xId > 0 && directions.ContainsKey(xId)) xAxis = directions[xId];
  }
  if (zAxis.LengthSquared < 1e-12) zAxis = new Vector3D(0, 0, 1); else zAxis.Normalize();
  xAxis = xAxis - zAxis * Vector3D.DotProduct(xAxis, zAxis);
  if (xAxis.LengthSquared < 1e-12) xAxis = Math.Abs(zAxis.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0);
  xAxis.Normalize();
  Vector3D yAxis = Vector3D.CrossProduct(zAxis, xAxis);
  yAxis.Normalize();
  return new Matrix3D(
   xAxis.X, xAxis.Y, xAxis.Z, 0,
   yAxis.X, yAxis.Y, yAxis.Z, 0,
   zAxis.X, zAxis.Y, zAxis.Z, 0,
   loc.X, loc.Y, loc.Z, 1);
 }

 static Matrix3D ResolveIfcLocalPlacementMatrix(int lpId, Dictionary<int, string> entities, Dictionary<int, Point3D> points, Dictionary<int, Vector3D> directions, int depth) {
  if (depth > 16) return Matrix3D.Identity;
  string rec;
  if (!entities.TryGetValue(lpId, out rec) || !rec.StartsWith("IFCLOCALPLACEMENT", StringComparison.OrdinalIgnoreCase)) return Matrix3D.Identity;
  string[] args = SplitTopLevelStepArgs(rec);
  Matrix3D parentM = Matrix3D.Identity;
  if (args.Length > 0) {
   int parentId = ParseSingleRefId(args[0]);
   if (parentId > 0) parentM = ResolveIfcLocalPlacementMatrix(parentId, entities, points, directions, depth + 1);
  }
  Matrix3D relM = Matrix3D.Identity;
  if (args.Length > 1) {
   int relId = ParseSingleRefId(args[1]);
   if (relId > 0) relM = ResolveIfcAxis2Placement3D(relId, entities, points, directions);
  }
  return Matrix3D.Multiply(relM, parentM);
 }

 static string[] SplitTopLevelStepArgs(string rec) {
  int lp = rec.IndexOf('(');
  int rp = rec.LastIndexOf(')');
  if (lp < 0 || rp <= lp) return new string[0];
  string inner = rec.Substring(lp + 1, rp - lp - 1);
  List<string> args = new List<string>();
  int depth = 0;
  bool inStr = false;
  int start = 0;
  for (int i = 0; i < inner.Length; i++) {
   char c = inner[i];
   if (c == '\'') inStr = !inStr;
   else if (!inStr) {
    if (c == '(') depth++;
    else if (c == ')') depth--;
    else if (c == ',' && depth == 0) {
     args.Add(inner.Substring(start, i - start).Trim());
     start = i + 1;
    }
   }
  }
  args.Add(inner.Substring(start).Trim());
  return args.ToArray();
 }

 static int ParseSingleRefId(string token) {
  if (string.IsNullOrWhiteSpace(token)) return -1;
  string t = token.Trim();
  if (!t.StartsWith("#")) return -1;
  int val;
  return int.TryParse(t.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out val) ? val : -1;
 }

 static Model BuildModelFromStepFaces(string name, int[] faceRefs, Dictionary<int, string> entities, Dictionary<int, int[]> polyLoops, Dictionary<int, Point3D> points) {
  Model m = new Model { Name = name, Finish = "Metal · Brushed Steel", Color = Surfaces.DefaultColor("Metal · Brushed Steel") };
  foreach (int fId in faceRefs) {
   string fRec;
   if (!entities.TryGetValue(fId, out fRec)) continue;
   foreach (int bId in ExtractRefIds(fRec)) {
    string bRec;
    if (!entities.TryGetValue(bId, out bRec)) continue;
    foreach (int lId in ExtractRefIds(bRec)) {
     int[] ptRefs;
     if (polyLoops.TryGetValue(lId, out ptRefs)) AddStepLoopToModel(m, ptRefs, points);
    }
   }
  }
  m.CompactVertices();
  m.InvalidateRegions();
  return m;
 }

 static void AddStepLoopToModel(Model m, int[] ptRefs, Dictionary<int, Point3D> points) {
  List<int> loop = new List<int>();
  foreach (int pid in ptRefs) {
   Point3D pt;
   if (!points.TryGetValue(pid, out pt)) continue;
   int idx = -1;
   for (int i = 0; i < m.Vertices.Count; i++) if ((m.Vertices[i] - pt).LengthSquared < 1e-10) { idx = i; break; }
   if (idx < 0) { idx = m.Vertices.Count; m.Vertices.Add(pt); }
   if (loop.Count == 0 || loop[loop.Count - 1] != idx) loop.Add(idx);
  }
  if (loop.Count >= 3) m.Faces.Add(loop.ToArray());
 }

 static Point3D ResolveIfcPlacement(string rec, Dictionary<int, string> entities, Dictionary<int, Point3D> points) {
  foreach (int r1 in ExtractRefIds(rec)) {
   string lp;
   if (entities.TryGetValue(r1, out lp) && lp.StartsWith("IFCLOCALPLACEMENT", StringComparison.OrdinalIgnoreCase)) {
    int[] r2s = ExtractRefIds(lp);
    if (r2s.Length > 0) {
     string ax;
     if (entities.TryGetValue(r2s[r2s.Length - 1], out ax)) {
      int[] pIds = ExtractRefIds(ax);
      Point3D pt;
      if (pIds.Length > 0 && points.TryGetValue(pIds[0], out pt)) return pt;
     }
    }
   }
  }
  return new Point3D();
 }

 static int[] ExtractRefIds(string s) {
  List<int> ids = new List<int>();
  for (int i = 0; i < s.Length; i++) {
   if (s[i] == '#') {
    int j = i + 1;
    while (j < s.Length && char.IsDigit(s[j])) j++;
    int val;
    if (j > i + 1 && int.TryParse(s.Substring(i + 1, j - i - 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out val)) ids.Add(val);
    i = j - 1;
   }
  }
  return ids.ToArray();
 }

 static string ExtractQuotedName(string s, string fallback) {
  int q1 = s.IndexOf('\'');
  if (q1 < 0) return fallback;
  int q2 = s.IndexOf('\'', q1 + 1);
  if (q2 <= q1 + 1) return fallback;
  string cand = s.Substring(q1 + 1, q2 - q1 - 1).Trim();
  // Skip 22-char IFC GUID if first string is GUID
  if (cand.Length == 22 && !cand.Contains(" ")) {
   int q3 = s.IndexOf('\'', q2 + 1);
   int q4 = q3 >= 0 ? s.IndexOf('\'', q3 + 1) : -1;
   if (q4 > q3 + 1) return s.Substring(q3 + 1, q4 - q3 - 1);
  }
  return cand;
 }

 static double ParseStepNum(string s) {
  double v;
  return double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0;
 }
}

// 2D Laser Cutting / CNC Sheet Nesting with Kerf Compensation & Cut List
public class NestedPartPlacement {
 public string PartName;
 public double Width, Height;
 public double SheetX, SheetY;
 public List<Point> Outline2D = new List<Point>();
}

public class NestingReport {
 public double SheetWidth, SheetHeight, Kerf, UtilizationPercent;
 public List<NestedPartPlacement> Placements = new List<NestedPartPlacement>();
 public string CutListSummary;
}

public static class SheetNester {
 public static NestingReport NestParts(IEnumerable<Model> models, double sheetW, double sheetH, double kerf = 0.2, double partGap = 2.0) {
  if (sheetW <= 1 || sheetH <= 1) throw new Exception("Sheet dimensions must be positive.");
  NestingReport rep = new NestingReport { SheetWidth = sheetW, SheetHeight = sheetH, Kerf = kerf };

  // Extract largest flat face footprint from each visible object
  List<NestedPartPlacement> rawParts = new List<NestedPartPlacement>();
  foreach (Model m in models.Where(it => it != null && it.Visible && it.Faces.Count > 0)) {
   int bestF = 0; double bestA = -1;
   for (int f = 0; f < m.Faces.Count; f++) {
    double a = m.FaceArea(f);
    if (a > bestA) { bestA = a; bestF = f; }
   }
   List<Point3D> loop3 = m.RegionOuterLoop(bestF).Select(vi => m.Vertices[vi]).ToList();
   if (kerf > 1e-5 && loop3.Count >= 3) {
    try { loop3 = m.OffsetPolygon(bestF, -kerf * 0.5); } catch { }
   }
   Vector3D n = m.Normal(bestF);
   Point3D o = loop3[0];
   Vector3D u = loop3[Math.Min(1, loop3.Count - 1)] - o;
   if (u.LengthSquared < 1e-10) u = new Vector3D(1, 0, 0); else u.Normalize();
   Vector3D v = Vector3D.CrossProduct(n, u);
   List<Point> pts2 = loop3.Select(p => new Point(Vector3D.DotProduct(p - o, u), Vector3D.DotProduct(p - o, v))).ToList();
   double minX = pts2.Min(p => p.X), maxX = pts2.Max(p => p.X);
   double minY = pts2.Min(p => p.Y), maxY = pts2.Max(p => p.Y);
   List<Point> normPts = pts2.Select(p => new Point(p.X - minX, p.Y - minY)).ToList();
   rawParts.Add(new NestedPartPlacement {
    PartName = m.Name,
    Width = Math.Max(0.01, maxX - minX),
    Height = Math.Max(0.01, maxY - minY),
    Outline2D = normPts
   });
  }

  // Sort tallest first (Shelf First-Fit Decreasing Height)
  rawParts = rawParts.OrderByDescending(p => p.Height).ToList();
  double curX = partGap, curY = partGap, rowH = 0, usedArea = 0;
  StringBuilder cutSb = new StringBuilder();
  foreach (NestedPartPlacement part in rawParts) {
   // Auto-rotate 90 deg if wider than sheet but fits rotated
   if (part.Width + partGap * 2 > sheetW && part.Height + partGap * 2 <= sheetW) {
    double tmp = part.Width; part.Width = part.Height; part.Height = tmp;
    part.Outline2D = part.Outline2D.Select(pt => new Point(pt.Y, part.Height - pt.X)).ToList();
   }
   if (curX + part.Width + partGap > sheetW) {
    curX = partGap;
    curY += rowH + partGap;
    rowH = 0;
   }
   part.SheetX = curX;
   part.SheetY = curY;
   curX += part.Width + partGap;
   rowH = Math.Max(rowH, part.Height);
   usedArea += part.Width * part.Height;
   rep.Placements.Add(part);
   cutSb.AppendLine(string.Format(CultureInfo.InvariantCulture, "• {0}: {1:0.##} x {2:0.##} @ ({3:0.##}, {4:0.##})", part.PartName, part.Width, part.Height, part.SheetX, part.SheetY));
  }
  rep.UtilizationPercent = Math.Min(100.0, (usedArea / (sheetW * sheetH)) * 100.0);
  rep.CutListSummary = cutSb.ToString();
  return rep;
 }

 public static void ExportNestedDxf(string path, NestingReport rep) {
  List<Model> flatModels = new List<Model>();
  Model border = Model.Profile(new[] {
   new Point3D(0, 0, 0), new Point3D(rep.SheetWidth, 0, 0),
   new Point3D(rep.SheetWidth, rep.SheetHeight, 0), new Point3D(0, rep.SheetHeight, 0)
  }, "SheetBorder");
  flatModels.Add(border);
  foreach (NestedPartPlacement p in rep.Placements) {
   if (p.Outline2D.Count < 3) continue;
   List<Point3D> pts = p.Outline2D.Select(q => new Point3D(p.SheetX + q.X, p.SheetY + q.Y, 0)).ToList();
   try { flatModels.Add(Model.Profile(pts, p.PartName)); } catch { }
  }
  File.WriteAllText(path, CadExchange.Dxf(flatModels, "Top", 0), new UTF8Encoding(false));
 }
}
}
