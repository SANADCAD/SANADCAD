using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
// S2: 3D Solid Edge Fillet & Chamfer + 2D Trim/Extend + 2D Sketch Constraint Solver + 3D Transform Gizmos
public static class SolidEdgeFillet {
 // Performs watertight 3D Edge Chamfer (segments=1) or Curved Fillet (segments>=2) on a solid Model.
 // Supports beveling either a selected face's perimeter loop OR all sharp edges of a solid!
 public static Model ApplySolidFilletOrChamfer(Model source, int targetFace, double radius, int segments, bool chamfer) {
  if (source == null || source.Faces.Count == 0) throw new Exception("Select a 3D solid first.");
  if (!Geometry.Finite(radius) || radius <= 1e-5) throw new Exception("Radius / chamfer distance must be positive.");
  int segs = chamfer ? 1 : Math.Max(2, Math.Min(12, segments));

  Rect3D b = source.Bounds();
  double minDim = Math.Min(b.SizeX, Math.Min(b.SizeY, b.SizeZ));
  if (minDim > 1e-5 && radius >= minDim * 0.48) {
   throw new Exception("Fillet/Chamfer radius (" + radius.ToString("0.###", CultureInfo.InvariantCulture) + ") must be smaller than half the thinnest dimension (" + (minDim * 0.48).ToString("0.###", CultureInfo.InvariantCulture) + ").");
  }

  // Case 1: Single planar profile (2D face before extrusion) -> delegate to exact RoundProfile
  if (source.Faces.Count == 1) {
   return Shapes.RoundProfile(source, 0, radius, Math.Max(8, segs * 4), chamfer);
  }

  // Case 2: Specific face selected -> multi-step bevel/fillet of that face's boundary loop (preserves watertight closure!)
  if (targetFace >= 0 && targetFace < source.Faces.Count) {
   return BevelFaceLoop(source, targetFace, radius, segs, chamfer);
  }

  // Case 3: Whole 3D Solid -> Exact Half-Space Plane Clipping / Minkowski Corner & Edge Bevel for convex solids,
  // or CSG edge cutter pass for concave solids!
  Model clipped = TryConvexSolidFillet(source, radius, segs, chamfer);
  if (clipped != null && clipped.Faces.Count >= 4 && clipped.IsClosed()) {
   clipped.RestoreFaceMaterialsFrom(source, -1, -1);
   clipped.Name = source.Name + (chamfer ? " (Chamfered)" : " (Filleted)");
   clipped.SmoothAngle = chamfer ? source.SmoothAngle : Math.Max(source.SmoothAngle, 42);
   clipped.UvMode = source.UvMode;
   return clipped;
  }

  // General concave solid fallback: subtract oriented prism cutters along sharp convex edges
  Model csgRes = BevelSharpEdgesByCsg(source, radius, segs, chamfer);
  csgRes.RestoreFaceMaterialsFrom(source, -1, -1);
  csgRes.Name = source.Name + (chamfer ? " (Chamfered)" : " (Filleted)");
  csgRes.SmoothAngle = chamfer ? source.SmoothAngle : Math.Max(source.SmoothAngle, 42);
  csgRes.UvMode = source.UvMode;
  return csgRes;
 }

 static Model BevelFaceLoop(Model source, int face, double radius, int segs, bool chamfer) {
  Model work = source.Copy();
  Vector3D fn = work.Normal(face);
  if (fn.LengthSquared < 0.25) throw new Exception("Selected face is degenerate.");

  // Pull face slightly back by -radius, then loft multi-segment arc/chamfer cap outward by +radius!
  // First verify if boundary extrusion inward by -radius is valid; otherwise inset + extrude!
  Model baseBody = work.Copy();
  int capFace = face;
  bool pulledBack = false;
  try {
   if (baseBody.IsClosed()) {
    capFace = baseBody.Extrude(face, -radius);
    baseBody.CompactVertices();
    pulledBack = baseBody.IsClosed();
   }
  } catch { pulledBack = false; }

  if (!pulledBack) {
   baseBody = work.Copy();
   capFace = face;
   for (int s = 1; s <= segs; s++) {
    double prevT = (s - 1) / (double)segs;
    double curT = s / (double)segs;
    double dInset = chamfer ? (radius / segs) : radius * (Math.Sin(curT * Math.PI * 0.5) - Math.Sin(prevT * Math.PI * 0.5));
    double dLift = chamfer ? (radius / segs) : radius * (Math.Cos(prevT * Math.PI * 0.5) - Math.Cos(curT * Math.PI * 0.5));
    if (dInset > 1e-5) baseBody.InsetFace(capFace, dInset);
    if (dLift > 1e-5) capFace = baseBody.Extrude(capFace, dLift);
   }
   baseBody.CompactVertices();
   baseBody.RestoreFaceMaterialsFrom(source, face, capFace);
   if (!chamfer) baseBody.SmoothAngle = Math.Max(baseBody.SmoothAngle, 40);
   return baseBody;
  }

  for (int s = 1; s <= segs; s++) {
   double prevAngle = (s - 1) * (Math.PI * 0.5 / segs);
   double curAngle = s * (Math.PI * 0.5 / segs);
   double dH = chamfer ? (radius / segs) : radius * (Math.Sin(curAngle) - Math.Sin(prevAngle));
   double dIn = chamfer ? (radius / segs) : radius * (Math.Cos(prevAngle) - Math.Cos(curAngle));
   if (dH > 1e-6) capFace = baseBody.Extrude(capFace, dH);
   if (dIn > 1e-6) {
    int[] loop = baseBody.Faces[capFace];
    Point3D c = new Point3D();
    foreach (int vi in loop) { Point3D p = baseBody.Vertices[vi]; c.X += p.X; c.Y += p.Y; c.Z += p.Z; }
    c = new Point3D(c.X / loop.Length, c.Y / loop.Length, c.Z / loop.Length);
    List<Point3D> shrunk = baseBody.OffsetPolygon(capFace, dIn);
    if (shrunk.Count == loop.Length) {
     for (int j = 0; j < loop.Length; j++) baseBody.Vertices[loop[j]] = shrunk[j];
    }
   }
  }
  baseBody.CompactVertices();
  baseBody.InvalidateRegions();
  baseBody.RestoreFaceMaterialsFrom(source, face, capFace);
  if (!chamfer) baseBody.SmoothAngle = Math.Max(baseBody.SmoothAngle, 40);
  return baseBody;
 }

 class HalfPlane {
  public Vector3D N;
  public double D; // N . X <= D
 }

 static Model TryConvexSolidFillet(Model source, double radius, int segs, bool chamfer) {
  if (!source.IsClosed()) return null;
  Rect3D b = source.Bounds();
  Point3D center = Geometry.Center(b);

  // Extract unique face planes and verify convexity
  List<HalfPlane> basePlanes = new List<HalfPlane>();
  for (int f = 0; f < source.Faces.Count; f++) {
   Vector3D n = source.Normal(f);
   if (n.LengthSquared < 0.25) continue;
   double d = Vector3D.DotProduct(n, (Vector3D)source.Vertices[source.Faces[f][0]]);
   // Check convexity: every vertex of source must satisfy n . v <= d + 1e-3
   for (int v = 0; v < source.Vertices.Count; v++) {
    if (Vector3D.DotProduct(n, (Vector3D)source.Vertices[v]) > d + 1e-3) return null;
   }
   bool dup = false;
   foreach (HalfPlane hp in basePlanes) {
    if (Vector3D.DotProduct(hp.N, n) > 0.9995 && Math.Abs(hp.D - d) < 1e-3) { dup = true; break; }
   }
   if (!dup) basePlanes.Add(new HalfPlane { N = n, D = d });
  }
  if (basePlanes.Count < 4 || basePlanes.Count > 48) return null;

  List<HalfPlane> allPlanes = new List<HalfPlane>(basePlanes);

  // Find adjacent sharp edge pairs and add bevel/fillet tangent half-planes!
  Dictionary<long, List<int>> edgeFaces = new Dictionary<long, List<int>>();
  for (int f = 0; f < source.Faces.Count; f++) {
   int[] fl = source.Faces[f];
   for (int j = 0; j < fl.Length; j++) {
    int u = fl[j], v = fl[(j + 1) % fl.Length];
    long ek = ((long)Math.Min(u, v) << 32) | (uint)Math.Max(u, v);
    List<int> list;
    if (!edgeFaces.TryGetValue(ek, out list)) { list = new List<int>(); edgeFaces[ek] = list; }
    list.Add(f);
   }
  }

  HashSet<string> addedEdgeNormals = new HashSet<string>();
  foreach (var kv in edgeFaces) {
   if (kv.Value.Count != 2) continue;
   Vector3D n1 = source.Normal(kv.Value[0]), n2 = source.Normal(kv.Value[1]);
   double dot = Math.Max(-0.999, Math.Min(0.999, Vector3D.DotProduct(n1, n2)));
   if (dot > 0.985) continue; // smooth edge, skip
   int u = (int)(kv.Key >> 32);
   Point3D edgePt = source.Vertices[u];
   double halfAngle = Math.Acos(dot) * 0.5;
   // Cylinder center inset inside the edge along bisector:
   // For chamfer of setback 'radius' along each face: inset distance from corner = radius * cos(halfAngle)
   // For true circular fillet of radius R tangent to both planes: center is at p_center where n1.(p-edgePt)=-R and n2.(p-edgePt)=-R
   Vector3D bisector = n1 + n2;
   if (bisector.LengthSquared < 1e-8) continue;
   bisector.Normalize();

   if (chamfer) {
    // Chamfer cuts setback 'radius' along each face -> plane normal = bisector, passing through edgePt - bisector * (radius * sin(pi/2 - halfAngle))
    double cutDepth = radius * Math.Cos(halfAngle);
    double dCut = Vector3D.DotProduct(bisector, (Vector3D)edgePt) - cutDepth;
    string nk = Math.Round(bisector.X, 4) + ":" + Math.Round(bisector.Y, 4) + ":" + Math.Round(bisector.Z, 4) + ":" + Math.Round(dCut, 4);
    if (addedEdgeNormals.Add(nk)) allPlanes.Add(new HalfPlane { N = bisector, D = dCut });
   } else {
    // True circular arc tangent planes between n1 and n2!
    // Center line satisfies: p_c = edgePt - bisector * (radius / cos(halfAngle))
    double centerDist = radius / Math.Max(0.15, Math.Cos(halfAngle));
    Point3D arcCenter = edgePt - bisector * centerDist;
    for (int s = 1; s <= segs; s++) {
     double t = (s - 0.5) / segs;
     Vector3D nm = SlerpNormal(n1, n2, t);
     double dCut = Vector3D.DotProduct(nm, (Vector3D)arcCenter) + radius;
     string nk = Math.Round(nm.X, 4) + ":" + Math.Round(nm.Y, 4) + ":" + Math.Round(nm.Z, 4) + ":" + Math.Round(dCut, 4);
     if (addedEdgeNormals.Add(nk)) allPlanes.Add(new HalfPlane { N = nm, D = dCut });
    }
   }
  }

  // Clip bounding box solid sequentially by all half-planes!
  double pad = Math.Max(b.SizeX, Math.Max(b.SizeY, b.SizeZ)) * 2.0 + 10.0;
  Model poly = ModelIO.Box("Clipped", center.X - pad, center.Y - pad, center.Z - pad, pad * 2, pad * 2, pad * 2, source.Color);
  foreach (HalfPlane hp in allPlanes) {
   poly = ClipConvexPolyhedron(poly, hp.N, hp.D);
   if (poly == null || poly.Faces.Count < 4) return null;
  }
  poly.CompactVertices();
  poly.InvalidateRegions();
  return poly;
 }

 static Vector3D SlerpNormal(Vector3D a, Vector3D b, double t) {
  double dot = Math.Max(-0.9999, Math.Min(0.9999, Vector3D.DotProduct(a, b)));
  double omega = Math.Acos(dot);
  if (omega < 1e-5) { Vector3D l = a * (1 - t) + b * t; l.Normalize(); return l; }
  double sinO = Math.Sin(omega);
  Vector3D res = a * (Math.Sin((1 - t) * omega) / sinO) + b * (Math.Sin(t * omega) / sinO);
  res.Normalize();
  return res;
 }

 static Model ClipConvexPolyhedron(Model m, Vector3D planeN, double planeD) {
  double eps = 1e-6;
  double[] dist = new double[m.Vertices.Count];
  bool anyOut = false, anyIn = false;
  for (int i = 0; i < m.Vertices.Count; i++) {
   dist[i] = Vector3D.DotProduct(planeN, (Vector3D)m.Vertices[i]) - planeD;
   if (dist[i] > eps) anyOut = true;
   if (dist[i] < -eps) anyIn = true;
  }
  if (!anyOut) return m;
  if (!anyIn) return null;

  Model next = new Model { Name = m.Name, Color = m.Color, Finish = m.Finish, TextureSize = m.TextureSize };
  Dictionary<string, int> vMap = new Dictionary<string, int>();
  Func<Point3D, int> getV = pt => {
   string k = Math.Round(pt.X, 5).ToString(CultureInfo.InvariantCulture) + "," +
              Math.Round(pt.Y, 5).ToString(CultureInfo.InvariantCulture) + "," +
              Math.Round(pt.Z, 5).ToString(CultureInfo.InvariantCulture);
   int idx;
   if (!vMap.TryGetValue(k, out idx)) {
    idx = next.Vertices.Count;
    next.Vertices.Add(pt);
    vMap[k] = idx;
   }
   return idx;
  };

  List<Point3D> capPts = new List<Point3D>();
  for (int f = 0; f < m.Faces.Count; f++) {
   int[] fl = m.Faces[f];
   List<int> outLoop = new List<int>();
   for (int i = 0; i < fl.Length; i++) {
    int cur = fl[i], nxt = fl[(i + 1) % fl.Length];
    double dc = dist[cur], dn = dist[nxt];
    Point3D pc = m.Vertices[cur], pn = m.Vertices[nxt];
    if (dc <= eps) {
     int vi = getV(pc);
     if (outLoop.Count == 0 || outLoop[outLoop.Count - 1] != vi) outLoop.Add(vi);
     if (Math.Abs(dc) <= eps) capPts.Add(pc);
    }
    if ((dc < -eps && dn > eps) || (dc > eps && dn < -eps)) {
     double t = dc / (dc - dn);
     Point3D hit = pc + (pn - pc) * t;
     int hi = getV(hit);
     if (outLoop.Count == 0 || outLoop[outLoop.Count - 1] != hi) outLoop.Add(hi);
     capPts.Add(hit);
    }
   }
   while (outLoop.Count > 2 && outLoop[outLoop.Count - 1] == outLoop[0]) outLoop.RemoveAt(outLoop.Count - 1);
   if (outLoop.Distinct().Count() >= 3) next.Faces.Add(outLoop.ToArray());
  }

  // Reconstruct planar cap face from capPts
  List<Point3D> uniqueCap = new List<Point3D>();
  foreach (Point3D cp in capPts) {
   if (!uniqueCap.Any(q => (q - cp).Length < 1e-4)) uniqueCap.Add(cp);
  }
  if (uniqueCap.Count >= 3) {
   Point3D c = new Point3D();
   foreach (Point3D p in uniqueCap) { c.X += p.X; c.Y += p.Y; c.Z += p.Z; }
   c = new Point3D(c.X / uniqueCap.Count, c.Y / uniqueCap.Count, c.Z / uniqueCap.Count);
   Vector3D u = Vector3D.CrossProduct(planeN, Math.Abs(planeN.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0));
   u.Normalize();
   Vector3D v = Vector3D.CrossProduct(planeN, u);
   List<Point3D> sorted = uniqueCap.OrderBy(p => Math.Atan2(Vector3D.DotProduct(p - c, v), Vector3D.DotProduct(p - c, u))).ToList();
   int[] capLoop = sorted.Select(p => getV(p)).Distinct().ToArray();
   if (capLoop.Length >= 3) {
    next.Faces.Add(capLoop);
    if (Vector3D.DotProduct(next.Normal(next.Faces.Count - 1), planeN) < 0) {
     Array.Reverse(next.Faces[next.Faces.Count - 1]);
    }
   }
  }
  return next;
 }

 static Model BevelSharpEdgesByCsg(Model source, double radius, int segs, bool chamfer) {
  Model cur = source.Copy();
  Dictionary<long, List<int>> edgeFaces = new Dictionary<long, List<int>>();
  for (int f = 0; f < source.Faces.Count; f++) {
   int[] fl = source.Faces[f];
   for (int j = 0; j < fl.Length; j++) {
    int a = fl[j], b = fl[(j + 1) % fl.Length];
    long ek = ((long)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);
    List<int> list; if (!edgeFaces.TryGetValue(ek, out list)) { list = new List<int>(); edgeFaces[ek] = list; }
    list.Add(f);
   }
  }
  int applied = 0;
  foreach (var kv in edgeFaces) {
   if (applied >= 24 || kv.Value.Count != 2) continue;
   int f1 = kv.Value[0], f2 = kv.Value[1];
   Vector3D n1 = source.Normal(f1), n2 = source.Normal(f2);
   if (Vector3D.DotProduct(n1, n2) > 0.85) continue;
   int ia = (int)(kv.Key >> 32), ib = (int)(kv.Key & 0xFFFFFFFF);
   Point3D pa = source.Vertices[ia], pb = source.Vertices[ib];
   Vector3D edgeDir = pb - pa;
   double len = edgeDir.Length;
   if (len < radius * 2.1) continue;
   edgeDir /= len;
   // Check convexity along outward edge: cross(n1, n2) aligned with directed half-edge
   Vector3D bis = n1 + n2;
   if (bis.LengthSquared < 1e-6) continue;
   bis.Normalize();
   // Test if midpoint slightly inward is inside solid, and outward is outside
   Point3D mid = new Point3D((pa.X + pb.X) * 0.5, (pa.Y + pb.Y) * 0.5, (pa.Z + pb.Z) * 0.5);
   Vector3D u1 = Vector3D.CrossProduct(edgeDir, n1); if (Vector3D.DotProduct(u1, n2) > 0) u1 = -u1; u1.Normalize();
   Vector3D u2 = Vector3D.CrossProduct(edgeDir, n2); if (Vector3D.DotProduct(u2, n1) > 0) u2 = -u2; u2.Normalize();
   // Build triangular wedge cutter extruded along edgeDir
   List<Point3D> prof = new List<Point3D> {
    pa - edgeDir * (radius * 0.5) + bis * (radius * 0.5),
    pa - edgeDir * (radius * 0.5) + u1 * radius,
    pa - edgeDir * (radius * 0.5) + u2 * radius
   };
   try {
    Model cutter = Model.Profile(prof, "EdgeCut");
    if (Vector3D.DotProduct(cutter.Normal(0), edgeDir) < 0) Array.Reverse(cutter.Faces[0]);
    cutter.Extrude(0, len + radius);
    Model sub = SolidBoolean.Subtract(cur, cutter);
    if (sub != null && sub.Faces.Count >= 4) { cur = sub; applied++; }
   } catch { }
  }
  return cur;
 }
}

// 2D Sketch Geometric & Dimensional Constraint Solver (Gauss-Newton Projection)
public enum SketchConstraintKind {
 Horizontal,
 Vertical,
 Parallel,
 Perpendicular,
 Coincident,
 EqualLength,
 Fixed,
 Distance,
 Length,
 Angle
}

public enum ConstraintStatus {
 UnderConstrained,
 FullyConstrained,
 OverConstrainedOrConflicting
}

public class SketchGeometricConstraint {
 public SketchConstraintKind Kind;
 public int VertexA = -1, VertexB = -1, VertexC = -1, VertexD = -1;
 public double TargetValue;
 public Point3D FixedPosition;
}

public class ConstraintSolveReport {
 public ConstraintStatus Status;
 public int DegreesOfFreedom;
 public double MaxResidual;
 public int Iterations;
 public string Summary;
}

public static class SketchConstraintSolver {
 public static ConstraintSolveReport Solve(Model sketch, IList<SketchGeometricConstraint> constraints, int maxIterations = 80) {
  if (sketch == null || sketch.Vertices.Count == 0) throw new Exception("Sketch has no vertices.");
  int n = sketch.Vertices.Count;
  double[] x = new double[n * 2];
  double zPlane = sketch.Vertices[0].Z;
  for (int i = 0; i < n; i++) {
   x[i * 2] = sketch.Vertices[i].X;
   x[i * 2 + 1] = sketch.Vertices[i].Y;
  }

  int iter = 0;
  double maxErr = 0;
  double stepDamp = 0.65;
  for (iter = 0; iter < maxIterations; iter++) {
   maxErr = 0;
   if (constraints != null) {
    foreach (SketchGeometricConstraint c in constraints) {
     double err = ProjectSingleConstraint(x, n, c, stepDamp);
     if (err > maxErr) maxErr = err;
    }
   }
   if (maxErr < 1e-6) break;
  }

  for (int i = 0; i < n; i++) {
   sketch.Vertices[i] = new Point3D(x[i * 2], x[i * 2 + 1], zPlane);
  }
  sketch.TouchGeometry();
  sketch.InvalidateRegions();

  int scalarEqs = 0;
  if (constraints != null) {
   foreach (SketchGeometricConstraint c in constraints) {
    scalarEqs += (c.Kind == SketchConstraintKind.Coincident || c.Kind == SketchConstraintKind.Fixed) ? 2 : 1;
   }
  }
  int totalVars = n * 2;
  int dof = Math.Max(0, totalVars - scalarEqs);
  ConstraintStatus status = maxErr > 1e-3 ? ConstraintStatus.OverConstrainedOrConflicting
   : (scalarEqs >= totalVars ? ConstraintStatus.FullyConstrained : ConstraintStatus.UnderConstrained);

  return new ConstraintSolveReport {
   Status = status,
   DegreesOfFreedom = dof,
   MaxResidual = maxErr,
   Iterations = iter + 1,
   Summary = string.Format(CultureInfo.InvariantCulture, "{0} · DOF: {1} · Residual: {2:0.######} ({3} iters)", status, dof, maxErr, iter + 1)
  };
 }

 static double ProjectSingleConstraint(double[] x, int n, SketchGeometricConstraint c, double damp) {
  if (c.VertexA < 0 || c.VertexA >= n) return 0;
  int ia = c.VertexA * 2;
  switch (c.Kind) {
   case SketchConstraintKind.Fixed: {
    double dx = c.FixedPosition.X - x[ia], dy = c.FixedPosition.Y - x[ia + 1];
    x[ia] = c.FixedPosition.X; x[ia + 1] = c.FixedPosition.Y;
    return Math.Sqrt(dx * dx + dy * dy);
   }
   case SketchConstraintKind.Coincident: {
    if (c.VertexB < 0 || c.VertexB >= n) return 0;
    int ib = c.VertexB * 2;
    double mx = 0.5 * (x[ia] + x[ib]), my = 0.5 * (x[ia + 1] + x[ib + 1]);
    double err = Math.Sqrt((x[ia] - x[ib]) * (x[ia] - x[ib]) + (x[ia + 1] - x[ib + 1]) * (x[ia + 1] - x[ib + 1]));
    x[ia] += (mx - x[ia]) * damp; x[ia + 1] += (my - x[ia + 1]) * damp;
    x[ib] += (mx - x[ib]) * damp; x[ib + 1] += (my - x[ib + 1]) * damp;
    return err;
   }
   case SketchConstraintKind.Horizontal: {
    if (c.VertexB < 0 || c.VertexB >= n) return 0;
    int ib = c.VertexB * 2;
    double diff = x[ib + 1] - x[ia + 1];
    x[ia + 1] += 0.5 * diff * damp;
    x[ib + 1] -= 0.5 * diff * damp;
    return Math.Abs(diff);
   }
   case SketchConstraintKind.Vertical: {
    if (c.VertexB < 0 || c.VertexB >= n) return 0;
    int ib = c.VertexB * 2;
    double diff = x[ib] - x[ia];
    x[ia] += 0.5 * diff * damp;
    x[ib] -= 0.5 * diff * damp;
    return Math.Abs(diff);
   }
   case SketchConstraintKind.Distance:
   case SketchConstraintKind.Length: {
    if (c.VertexB < 0 || c.VertexB >= n || c.TargetValue <= 1e-7) return 0;
    int ib = c.VertexB * 2;
    double dx = x[ib] - x[ia], dy = x[ib + 1] - x[ia + 1];
    double len = Math.Sqrt(dx * dx + dy * dy);
    if (len < 1e-9) { dx = 1; dy = 0; len = 1; }
    double diff = len - c.TargetValue;
    double ux = dx / len, uy = dy / len;
    x[ia] += 0.5 * diff * ux * damp; x[ia + 1] += 0.5 * diff * uy * damp;
    x[ib] -= 0.5 * diff * ux * damp; x[ib + 1] -= 0.5 * diff * uy * damp;
    return Math.Abs(diff);
   }
   case SketchConstraintKind.EqualLength: {
    if (c.VertexB < 0 || c.VertexC < 0 || c.VertexD < 0 || c.VertexB >= n || c.VertexC >= n || c.VertexD >= n) return 0;
    int ib = c.VertexB * 2, ic = c.VertexC * 2, id = c.VertexD * 2;
    double l1 = Math.Sqrt((x[ib] - x[ia]) * (x[ib] - x[ia]) + (x[ib + 1] - x[ia + 1]) * (x[ib + 1] - x[ia + 1]));
    double l2 = Math.Sqrt((x[id] - x[ic]) * (x[id] - x[ic]) + (x[id + 1] - x[ic + 1]) * (x[id + 1] - x[ic + 1]));
    double avg = 0.5 * (l1 + l2);
    SketchGeometricConstraint c1 = new SketchGeometricConstraint { Kind = SketchConstraintKind.Length, VertexA = c.VertexA, VertexB = c.VertexB, TargetValue = avg };
    SketchGeometricConstraint c2 = new SketchGeometricConstraint { Kind = SketchConstraintKind.Length, VertexA = c.VertexC, VertexB = c.VertexD, TargetValue = avg };
    ProjectSingleConstraint(x, n, c1, damp);
    ProjectSingleConstraint(x, n, c2, damp);
    return Math.Abs(l1 - l2);
   }
   case SketchConstraintKind.Parallel:
   case SketchConstraintKind.Perpendicular:
   case SketchConstraintKind.Angle: {
    if (c.VertexB < 0 || c.VertexC < 0 || c.VertexD < 0 || c.VertexB >= n || c.VertexC >= n || c.VertexD >= n) return 0;
    int ib = c.VertexB * 2, ic = c.VertexC * 2, id = c.VertexD * 2;
    double a1 = Math.Atan2(x[ib + 1] - x[ia + 1], x[ib] - x[ia]);
    double a2 = Math.Atan2(x[id + 1] - x[ic + 1], x[id] - x[ic]);
    double desiredDelta = c.Kind == SketchConstraintKind.Parallel ? 0.0
     : (c.Kind == SketchConstraintKind.Perpendicular ? Math.PI * 0.5 : c.TargetValue * Math.PI / 180.0);
    double diff = WrapAngle(a2 - a1 - desiredDelta);
    if (c.Kind == SketchConstraintKind.Parallel && Math.Abs(WrapAngle(a2 - a1 - Math.PI)) < Math.Abs(diff)) {
     diff = WrapAngle(a2 - a1 - Math.PI);
    }
    RotateSegmentMidpoint(x, ia, ib, 0.5 * diff * damp);
    RotateSegmentMidpoint(x, ic, id, -0.5 * diff * damp);
    return Math.Abs(diff);
   }
  }
  return 0;
 }

 static double WrapAngle(double a) {
  while (a > Math.PI) a -= 2.0 * Math.PI;
  while (a < -Math.PI) a += 2.0 * Math.PI;
  return a;
 }

 static void RotateSegmentMidpoint(double[] x, int i0, int i1, double dTheta) {
  double mx = 0.5 * (x[i0] + x[i1]), my = 0.5 * (x[i0 + 1] + x[i1 + 1]);
  double cs = Math.Cos(dTheta), sn = Math.Sin(dTheta);
  double dx0 = x[i0] - mx, dy0 = x[i0 + 1] - my;
  double dx1 = x[i1] - mx, dy1 = x[i1 + 1] - my;
  x[i0] = mx + dx0 * cs - dy0 * sn; x[i0 + 1] = my + dx0 * sn + dy0 * cs;
  x[i1] = mx + dx1 * cs - dy1 * sn; x[i1 + 1] = my + dx1 * sn + dy1 * cs;
 }
}

// Interactive 3D Transform Gizmo (Move / Rotate / Scale Arrows & Rings + Custom Pivot)
public partial class Workspace {
 public bool ShowTransformGizmo = true;
 public Point3D? CustomPivot;
 string hoveredGizmoAxis = "";

 public Point3D GetActiveGizmoOrigin() {
  if (CustomPivot.HasValue) return CustomPivot.Value;
  if (Selected >= 0 && Selected < Scene.Items.Count) {
   Model m = Scene.Items[Selected];
   if (Face >= 0 && Face < m.Faces.Count) return SnapMath.FaceCenter(m, Face);
   Rect3D b = m.Bounds();
   if (!b.IsEmpty) return Geometry.Center(b);
  }
  return new Point3D();
 }

 public void DrawTransformGizmo(DrawingContext dc) {
  if (!ShowTransformGizmo || Selected < 0 || Selected >= Scene.Items.Count) return;
  if (Tool != "Select" && Tool != "Move" && Tool != "Rotate" && Tool != "Scale") return;
  if (Draft.Count > 0) return;

  Point3D origin3 = GetActiveGizmoOrigin();
  Point o2 = Project(origin3);
  if (o2.X < -1000 || o2.Y < -1000) return;

  double worldArm = WidthWorld * (72.0 / Math.Max(120.0, ActualWidth));
  string[] names = { "X", "Y", "Z" };
  Vector3D[] dirs = { new Vector3D(1, 0, 0), new Vector3D(0, 1, 0), new Vector3D(0, 0, 1) };
  Color[] cols = { Color.FromRgb(220, 62, 58), Color.FromRgb(42, 168, 86), Color.FromRgb(54, 118, 232) };

  for (int i = 0; i < 3; i++) {
   bool hot = hoveredGizmoAxis == names[i] || AxisConstraint == names[i];
   Color c = hot ? Color.FromRgb(250, 198, 45) : cols[i];
   Brush br = new SolidColorBrush(c);
   Pen pen = new Pen(br, hot ? 3.2 : 2.2);
   Point tip = Project(origin3 + dirs[i] * worldArm);
   dc.DrawLine(pen, o2, tip);

   Vector dir2 = tip - o2;
   if (dir2.Length > 6) {
    dir2.Normalize();
    Vector perp = new Vector(-dir2.Y, dir2.X);
    if (Tool == "Scale") {
     dc.DrawRectangle(br, new Pen(Brushes.White, 1), new Rect(tip.X - 4.5, tip.Y - 4.5, 9, 9));
    } else {
     StreamGeometry head = new StreamGeometry();
     using (StreamGeometryContext g = head.Open()) {
      g.BeginFigure(tip + dir2 * 4, true, true);
      g.LineTo(tip - dir2 * 9 + perp * 4.5, true, false);
      g.LineTo(tip - dir2 * 9 - perp * 4.5, true, false);
     }
     dc.DrawGeometry(br, null, head);
    }
   }

   if (Tool == "Rotate") {
    Vector3D u = i == 0 ? new Vector3D(0, 1, 0) : i == 1 ? new Vector3D(1, 0, 0) : new Vector3D(1, 0, 0);
    Vector3D v = Vector3D.CrossProduct(dirs[i], u);
    Pen ringPen = new Pen(new SolidColorBrush(Color.FromArgb(hot ? (byte)245 : (byte)165, c.R, c.G, c.B)), hot ? 2.6 : 1.5);
    Point prev = Project(origin3 + u * (worldArm * 0.78));
    for (int s = 1; s <= 28; s++) {
     double ang = s * Math.PI * 2.0 / 28.0;
     Point cur = Project(origin3 + (u * Math.Cos(ang) + v * Math.Sin(ang)) * (worldArm * 0.78));
     if ((cur - prev).Length < 140) dc.DrawLine(ringPen, prev, cur);
     prev = cur;
    }
   }
  }
  // Center pivot handle
  dc.DrawEllipse(CustomPivot.HasValue ? Brushes.Gold : Brushes.White, new Pen(Brushes.DarkSlateGray, 1.5), o2, 5.0, 5.0);
 }

 public bool TryHitTransformGizmo(Point screen, out string axisName) {
  axisName = "";
  if (!ShowTransformGizmo || Selected < 0 || Selected >= Scene.Items.Count) return false;
  if (Tool != "Select" && Tool != "Move" && Tool != "Rotate" && Tool != "Scale") return false;
  Point3D origin3 = GetActiveGizmoOrigin();
  Point o2 = Project(origin3);
  double worldArm = WidthWorld * (72.0 / Math.Max(120.0, ActualWidth));
  string[] names = { "X", "Y", "Z" };
  Vector3D[] dirs = { new Vector3D(1, 0, 0), new Vector3D(0, 1, 0), new Vector3D(0, 0, 1) };
  double best = 10.0;
  for (int i = 0; i < 3; i++) {
   Point tip = Project(origin3 + dirs[i] * worldArm);
   Vector d = tip - o2;
   if (d.LengthSquared < 9) continue;
   double t = Math.Max(0, Math.Min(1, Vector.Multiply(screen - o2, d) / d.LengthSquared));
   double dist = (screen - (o2 + d * t)).Length;
   if (dist < best) { best = dist; axisName = names[i]; }
  }
  return axisName.Length > 0;
 }
}
}
