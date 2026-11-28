using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
 // Ported geometric solid-modeling algorithms from Reference projects/solidcraft-main:
 // - Loft between arbitrary planar profiles (crates/kernel/src/build.rs: loft_with_rails)
 // - Sweep arbitrary 2D cross-section along 3D path with rotation-minimizing Bishop frames (sweep_with)
 // - Parametric architectural & mechanical solids (Arch, Frustum, Pyramid, Spur Gear, Structural I-Beam)
 public static class SolidCraftModeling {
  static List<Point3D> ResampleLoop(IList<Point3D> loop, int count) {
   List<Point3D> pts = new List<Point3D>(loop);
   if (pts.Count > 1 && (pts[0] - pts[pts.Count - 1]).Length < 1e-6) pts.RemoveAt(pts.Count - 1);
   if (pts.Count < 3) throw new Exception("Profile loop needs at least 3 points.");
   double total = 0;
   double[] segLen = new double[pts.Count];
   for (int i = 0; i < pts.Count; i++) {
    segLen[i] = (pts[(i + 1) % pts.Count] - pts[i]).Length;
    total += segLen[i];
   }
   if (total < 1e-9) throw new Exception("Degenerate zero-length profile.");
   List<Point3D> outPts = new List<Point3D>(count);
   for (int k = 0; k < count; k++) {
    double target = total * k / count;
    double acc = 0;
    for (int i = 0; i < pts.Count; i++) {
     double nextAcc = acc + segLen[i];
     if (target <= nextAcc + 1e-9 || i == pts.Count - 1) {
      double t = segLen[i] > 1e-12 ? Math.Max(0, Math.Min(1, (target - acc) / segLen[i])) : 0;
      Point3D a = pts[i], b = pts[(i + 1) % pts.Count];
      outPts.Add(a + (b - a) * t);
      break;
     }
     acc = nextAcc;
    }
   }
   return outPts;
  }

  static Vector3D LoopNormal(IList<Point3D> pts) {
   Vector3D n = new Vector3D();
   for (int i = 0; i < pts.Count; i++) {
    Point3D a = pts[i], b = pts[(i + 1) % pts.Count];
    n.X += (a.Y - b.Y) * (a.Z + b.Z);
    n.Y += (a.Z - b.Z) * (a.X + b.X);
    n.Z += (a.X - b.X) * (a.Y + b.Y);
   }
   if (n.Length > 1e-9) n.Normalize();
   return n;
  }

  static List<Point3D> AlignLoop(IList<Point3D> prev, List<Point3D> curr) {
   Vector3D nPrev = LoopNormal(prev), nCurr = LoopNormal(curr);
   if (Vector3D.DotProduct(nPrev, nCurr) < 0) curr.Reverse();
   int bestShift = 0;
   double bestDist = double.PositiveInfinity;
   int n = curr.Count;
   for (int shift = 0; shift < n; shift++) {
    double sum = 0;
    for (int i = 0; i < n; i += Math.Max(1, n / 16)) {
     sum += (prev[i] - curr[(i + shift) % n]).LengthSquared;
    }
    if (sum < bestDist) { bestDist = sum; bestShift = shift; }
   }
   if (bestShift == 0) return curr;
   List<Point3D> aligned = new List<Point3D>(n);
   for (int i = 0; i < n; i++) aligned.Add(curr[(i + bestShift) % n]);
   return aligned;
  }

  public static Model LoftProfiles(IList<IList<Point3D>> rawProfiles, int intermediateSteps) {
   if (rawProfiles == null || rawProfiles.Count < 2) throw new Exception("Loft requires at least 2 profiles.");
   int segs = 48;
   foreach (var rp in rawProfiles) if (rp.Count > segs) segs = Math.Min(96, rp.Count);

   List<List<Point3D>> rings = new List<List<Point3D>>();
   List<Point3D> first = ResampleLoop(rawProfiles[0], segs);
   rings.Add(first);
   for (int i = 1; i < rawProfiles.Count; i++) {
    List<Point3D> next = AlignLoop(rings[rings.Count - 1], ResampleLoop(rawProfiles[i], segs));
    if (intermediateSteps > 1) {
     List<Point3D> prev = rings[rings.Count - 1];
     for (int s = 1; s < intermediateSteps; s++) {
      double t = s / (double)intermediateSteps;
      double smoothT = t * t * (3.0 - 2.0 * t);
      List<Point3D> interp = new List<Point3D>(segs);
      for (int k = 0; k < segs; k++) interp.Add(prev[k] + (next[k] - prev[k]) * smoothT);
      rings.Add(interp);
     }
    }
    rings.Add(next);
   }

   Model m = new Model { Name = "Loft Solid", SmoothAngle = 45 };
   for (int r = 0; r < rings.Count; r++) m.Vertices.AddRange(rings[r]);
   for (int r = 0; r < rings.Count - 1; r++) {
    int b0 = r * segs, b1 = (r + 1) * segs;
    for (int i = 0; i < segs; i++) {
     int j = (i + 1) % segs;
     m.Faces.Add(new[] { b0 + i, b0 + j, b1 + j, b1 + i });
    }
   }
   m.Faces.Add(Enumerable.Range(0, segs).Reverse().ToArray());
   m.Faces.Add(Enumerable.Range((rings.Count - 1) * segs, segs).ToArray());
   return MeshHealth.Repair(m);
  }

  public static Model SweepProfileAlongPath(IList<Point> profile2D, IList<Point3D> path3D, bool closedPath) {
   if (profile2D == null || profile2D.Count < 3) throw new Exception("Cross-section needs at least 3 points.");
   if (path3D == null || path3D.Count < 2) throw new Exception("Sweep path needs at least 2 points.");
   int segs = profile2D.Count;
   int rows = path3D.Count;
   Model m = new Model { Name = "Swept Solid", SmoothAngle = 40 };

   Vector3D u = new Vector3D();
   for (int i = 0; i < rows; i++) {
    Vector3D tangent = closedPath
     ? path3D[(i + 1) % rows] - path3D[(i + rows - 1) % rows]
     : path3D[Math.Min(rows - 1, i + 1)] - path3D[Math.Max(0, i - 1)];
    if (tangent.Length < 1e-9) tangent = new Vector3D(0, 0, 1);
    tangent.Normalize();
    if (i == 0) u = Vector3D.CrossProduct(tangent, Math.Abs(tangent.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(0, 1, 0));
    else u -= tangent * Vector3D.DotProduct(u, tangent);
    if (u.Length < 1e-6) u = Vector3D.CrossProduct(tangent, new Vector3D(0, 1, 0));
    u.Normalize();
    Vector3D v = Vector3D.CrossProduct(tangent, u);
    for (int j = 0; j < segs; j++) {
     m.Vertices.Add(path3D[i] + u * profile2D[j].X + v * profile2D[j].Y);
    }
   }

   int conn = closedPath ? rows : rows - 1;
   for (int i = 0; i < conn; i++) {
    int next = (i + 1) % rows;
    for (int j = 0; j < segs; j++) {
     int k = (j + 1) % segs;
     m.Faces.Add(new[] { i * segs + j, i * segs + k, next * segs + k, next * segs + j });
    }
   }
   if (!closedPath) {
    m.Faces.Add(Enumerable.Range(0, segs).Reverse().ToArray());
    m.Faces.Add(Enumerable.Range((rows - 1) * segs, segs).ToArray());
   }
   return MeshHealth.Repair(m);
  }

  public static Model CreateFrustum(Point3D center, double bottomRadius, double topRadius, double height, int segments) {
   if (bottomRadius <= 1e-6 || topRadius <= 1e-6 || height <= 1e-6) throw new Exception("Dimensions must be positive.");
   int n = Math.Max(12, segments);
   List<Point3D> bot = new List<Point3D>(n), top = new List<Point3D>(n);
   for (int i = 0; i < n; i++) {
    double t = 2.0 * Math.PI * i / n;
    bot.Add(center + new Vector3D(bottomRadius * Math.Cos(t), bottomRadius * Math.Sin(t), 0));
    top.Add(center + new Vector3D(topRadius * Math.Cos(t), topRadius * Math.Sin(t), height));
   }
   Model m = LoftProfiles(new IList<Point3D>[] { bot, top }, 1);
   m.Name = "Tapered Column / Frustum";
   return m;
  }

  public static Model CreatePyramid(Point3D center, double radius, double height, int sides) {
   if (radius <= 1e-6 || height <= 1e-6) throw new Exception("Dimensions must be positive.");
   int n = Math.Max(3, sides);
   Model m = new Model { Name = "Pyramid", SmoothAngle = 0 };
   for (int i = 0; i < n; i++) {
    double t = 2.0 * Math.PI * i / n;
    m.Vertices.Add(center + new Vector3D(radius * Math.Cos(t), radius * Math.Sin(t), 0));
   }
   int apex = m.Vertices.Count;
   m.Vertices.Add(center + new Vector3D(0, 0, height));
   m.Faces.Add(Enumerable.Range(0, n).Reverse().ToArray());
   for (int i = 0; i < n; i++) m.Faces.Add(new[] { i, (i + 1) % n, apex });
   return MeshHealth.Repair(m);
  }

  public static Model CreateArch(Point3D center, double span, double height, double depth, double thickness, int segments) {
   if (span <= 1e-4 || height <= 1e-4 || depth <= 1e-4 || thickness <= 1e-4 || thickness * 2 >= span)
    throw new Exception("Invalid arch dimensions.");
   int n = Math.Max(12, segments);
   double rxOut = span * 0.5, rxIn = rxOut - thickness;
   double ryOut = height, ryIn = Math.Max(1e-4, height - thickness);
   List<Point3D> pts = new List<Point3D>();
   for (int i = 0; i <= n; i++) {
    double t = Math.PI * i / n;
    pts.Add(center + new Vector3D(rxOut * Math.Cos(t), 0, ryOut * Math.Sin(t)));
   }
   for (int i = n; i >= 0; i--) {
    double t = Math.PI * i / n;
    pts.Add(center + new Vector3D(rxIn * Math.Cos(t), 0, ryIn * Math.Sin(t)));
   }
   Model m = Model.Profile(pts, "Architectural Arch");
   m.SmoothAngle = 35;
   m.Extrude(0, depth);
   return MeshHealth.Repair(m);
  }

  public static Model CreateGear(Point3D center, double pitchRadius, double toothDepth, int teeth, double thickness) {
   if (pitchRadius <= 1e-4 || toothDepth <= 1e-5 || teeth < 6 || thickness <= 1e-4)
    throw new Exception("Invalid gear parameters.");
   double rIn = Math.Max(1e-4, pitchRadius - toothDepth * 0.5);
   double rOut = pitchRadius + toothDepth * 0.5;
   List<Point3D> pts = new List<Point3D>(teeth * 4);
   for (int i = 0; i < teeth; i++) {
    double a0 = 2.0 * Math.PI * i / teeth;
    double step = 2.0 * Math.PI / teeth;
    pts.Add(center + new Vector3D(rIn * Math.Cos(a0), rIn * Math.Sin(a0), 0));
    pts.Add(center + new Vector3D(rOut * Math.Cos(a0 + step * 0.18), rOut * Math.Sin(a0 + step * 0.18), 0));
    pts.Add(center + new Vector3D(rOut * Math.Cos(a0 + step * 0.45), rOut * Math.Sin(a0 + step * 0.45), 0));
    pts.Add(center + new Vector3D(rIn * Math.Cos(a0 + step * 0.63), rIn * Math.Sin(a0 + step * 0.63), 0));
   }
   Model m = Model.Profile(pts, "Spur Gear (" + teeth + "T)");
   m.Extrude(0, thickness);
   return MeshHealth.Repair(m);
  }

  public static Model CreateIBeam(Point3D center, double width, double height, double webThick, double flangeThick, double length) {
   if (width <= 1e-4 || height <= 1e-4 || length <= 1e-4 || webThick >= width || flangeThick * 2 >= height)
    throw new Exception("Invalid I-Beam dimensions.");
   double hw = width * 0.5, hh = height * 0.5, hwt = webThick * 0.5, ft = flangeThick;
   List<Point> sec = new List<Point> {
    new Point(-hw, -hh), new Point(hw, -hh), new Point(hw, -hh + ft), new Point(hwt, -hh + ft),
    new Point(hwt, hh - ft), new Point(hw, hh - ft), new Point(hw, hh), new Point(-hw, hh),
    new Point(-hw, hh - ft), new Point(-hwt, hh - ft), new Point(-hwt, -hh + ft), new Point(-hw, -hh + ft)
   };
   List<Point3D> path = new List<Point3D> { center, center + new Vector3D(length, 0, 0) };
   Model m = SweepProfileAlongPath(sec, path, false);
   m.Name = "Structural I-Beam";
   m.SmoothAngle = 0;
   return m;
  }

  public static Model CreateDome(Point3D center, double radius, int segments) {
   if (radius <= 1e-4) throw new Exception("Radius must be positive.");
   int n = Math.Max(12, segments);
   int rings = Math.Max(6, n / 4);
   List<Point3D> prof = new List<Point3D>();
   prof.Add(new Point3D(0, 0, 0));
   for (int i = 0; i <= rings; i++) {
    double a = (Math.PI * 0.5) * i / rings;
    prof.Add(new Point3D(radius * Math.Cos(a), 0, radius * Math.Sin(a)));
   }
   Model m = Shapes.Revolve(prof, new Point3D(), new Vector3D(0, 0, 1), n);
   Matrix3D tr = Matrix3D.Identity; tr.Translate((Vector3D)center); m.Transform(tr);
   m.Name = "Architectural Dome"; m.SmoothAngle = 55;
   return m;
  }

  public static Model CreateHollowTube(Point3D center, double outerRadius, double innerRadius, double height, int segments) {
   if (outerRadius <= innerRadius + 1e-4 || innerRadius <= 1e-4 || height <= 1e-4) throw new Exception("Outer radius must exceed inner radius.");
   int n = Math.Max(12, segments);
   List<Point3D> prof = new List<Point3D> {
    new Point3D(innerRadius, 0, 0), new Point3D(outerRadius, 0, 0),
    new Point3D(outerRadius, 0, height), new Point3D(innerRadius, 0, height), new Point3D(innerRadius, 0, 0)
   };
   Model m = Shapes.Revolve(prof, new Point3D(), new Vector3D(0, 0, 1), n);
   Matrix3D tr = Matrix3D.Identity; tr.Translate((Vector3D)center); m.Transform(tr);
   m.Name = "Hollow Pipe / Tube"; m.SmoothAngle = 35;
   return m;
  }

  public static Model CreateHexNut(Point3D center, double outerRadius, double boreRadius, double height) {
   if (outerRadius <= boreRadius + 1e-4 || boreRadius <= 1e-4 || height <= 1e-4) throw new Exception("Outer radius must exceed bore radius.");
   Model m = new Model { Name = "Hex Nut", SmoothAngle = 0 };
   for (int i = 0; i < 6; i++) {
    double a = 2.0 * Math.PI * i / 6.0;
    double c = Math.Cos(a), s = Math.Sin(a);
    m.Vertices.Add(center + new Vector3D(outerRadius * c, outerRadius * s, 0));
    m.Vertices.Add(center + new Vector3D(boreRadius * c, boreRadius * s, 0));
    m.Vertices.Add(center + new Vector3D(outerRadius * c, outerRadius * s, height));
    m.Vertices.Add(center + new Vector3D(boreRadius * c, boreRadius * s, height));
   }
   for (int i = 0; i < 6; i++) {
    int j = (i + 1) % 6;
    int bo = i * 4, bi = i * 4 + 1, to = i * 4 + 2, ti = i * 4 + 3;
    int bno = j * 4, bni = j * 4 + 1, tno = j * 4 + 2, tni = j * 4 + 3;
    m.Faces.Add(new[] { bo, bno, tno, to });
    m.Faces.Add(new[] { bni, bi, ti, tni });
    m.Faces.Add(new[] { to, tno, tni, ti });
    m.Faces.Add(new[] { bi, bni, bno, bo });
   }
   return MeshHealth.Repair(m);
  }

  public static Model CreateCapsule(Point3D center, double radius, double cylinderHeight, int segments) {
   if (radius <= 1e-4 || cylinderHeight < 0) throw new Exception("Radius must be positive.");
   int n = Math.Max(12, segments);
   int rings = Math.Max(5, n / 4);
   List<Point3D> prof = new List<Point3D>();
   for (int i = 0; i <= rings; i++) {
    double a = -Math.PI * 0.5 + (Math.PI * 0.5) * i / rings;
    prof.Add(new Point3D(radius * Math.Cos(a), 0, radius + radius * Math.Sin(a)));
   }
   for (int i = 0; i <= rings; i++) {
    double a = (Math.PI * 0.5) * i / rings;
    prof.Add(new Point3D(radius * Math.Cos(a), 0, radius + cylinderHeight + radius * Math.Sin(a)));
   }
   Model m = Shapes.Revolve(prof, new Point3D(), new Vector3D(0, 0, 1), n);
   Matrix3D tr = Matrix3D.Identity; tr.Translate((Vector3D)center); m.Transform(tr);
   m.Name = "Capsule"; m.SmoothAngle = 60;
   return m;
  }

  public static Model CreateSpring(Point3D center, double coilRadius, double wireRadius, double pitch, double turns, int segments) {
   if (coilRadius <= 1e-4 || wireRadius <= 1e-5 || pitch <= 1e-4 || turns <= 0.25) throw new Exception("Invalid spring parameters.");
   int seg = Math.Max(12, Math.Min(32, segments));
   Model hx = Shapes.Helix(center, coilRadius, pitch, turns, seg);
   List<Point3D> path = hx.Wires[0].Select(i => hx.Vertices[i]).ToList();
   Model m = Shapes.Tube(path, wireRadius, Math.Min(16, seg));
   m.Name = "Helical Spring"; m.SmoothAngle = 55;
   return m;
  }

  public static Model CreateWedge(Point3D center, double width, double depth, double height) {
   if (width <= 1e-4 || depth <= 1e-4 || height <= 1e-4) throw new Exception("Dimensions must be positive.");
   List<Point3D> pts = new List<Point3D> {
    center, center + new Vector3D(width, 0, 0), center + new Vector3D(width, 0, height)
   };
   Model m = Model.Profile(pts, "Wedge / Ramp");
   m.Extrude(0, depth);
   return MeshHealth.Repair(m);
  }

  public static Model CreateStarPrism(Point3D center, double outerRadius, double innerRadius, int points, double height) {
   if (outerRadius <= innerRadius + 1e-5 || innerRadius <= 1e-5 || points < 3 || height <= 1e-4) throw new Exception("Invalid star parameters.");
   int n = points * 2;
   List<Point3D> pts = new List<Point3D>(n);
   for (int i = 0; i < n; i++) {
    double r = (i % 2 == 0) ? outerRadius : innerRadius;
    double a = 2.0 * Math.PI * i / n;
    pts.Add(center + new Vector3D(r * Math.Cos(a), r * Math.Sin(a), 0));
   }
   Model m = Model.Profile(pts, "Star Prism (" + points + "pt)");
   m.Extrude(0, height);
   return MeshHealth.Repair(m);
  }

  public static Model CreateLBracket(Point3D center, double width, double height, double thickness, double length) {
   if (width <= thickness + 1e-4 || height <= thickness + 1e-4 || thickness <= 1e-4 || length <= 1e-4) throw new Exception("Invalid L-Bracket dimensions.");
   List<Point> sec = new List<Point> {
    new Point(0, 0), new Point(width, 0), new Point(width, thickness),
    new Point(thickness, thickness), new Point(thickness, height), new Point(0, height)
   };
   Model m = SweepProfileAlongPath(sec, new List<Point3D> { center, center + new Vector3D(length, 0, 0) }, false);
   m.Name = "Structural L-Angle"; m.SmoothAngle = 0;
   return m;
  }

  public static Model CreateCChannel(Point3D center, double width, double height, double thickness, double length) {
   if (width <= thickness + 1e-4 || height <= thickness * 2 + 1e-4 || thickness <= 1e-4 || length <= 1e-4) throw new Exception("Invalid C-Channel dimensions.");
   double hh = height * 0.5;
   List<Point> sec = new List<Point> {
    new Point(0, -hh), new Point(width, -hh), new Point(width, -hh + thickness),
    new Point(thickness, -hh + thickness), new Point(thickness, hh - thickness),
    new Point(width, hh - thickness), new Point(width, hh), new Point(0, hh)
   };
   Model m = SweepProfileAlongPath(sec, new List<Point3D> { center, center + new Vector3D(length, 0, 0) }, false);
   m.Name = "Structural C-Channel"; m.SmoothAngle = 0;
   return m;
  }

  public static Model CreateTruss(Point3D center, double span, double height, double depth) {
   if (span <= 1e-4 || height <= 1e-4 || depth <= 1e-4) throw new Exception("Dimensions must be positive.");
   List<Point3D> pts = new List<Point3D> {
    center + new Vector3D(-span * 0.5, 0, 0),
    center + new Vector3D(span * 0.5, 0, 0),
    center + new Vector3D(0, 0, height)
   };
   Model m = Model.Profile(pts, "Roof Truss / Prism");
   m.Extrude(0, depth);
   return MeshHealth.Repair(m);
  }
 }
}
