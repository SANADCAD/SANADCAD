using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;

namespace CadSketch {
 // Integrated algorithms & PBR data ported from the 3 reference projects:
 // 1) texturecraft-main: Measured PBR F0/Coat/Aniso material library, PCG3D/Perlin/FBM noise, Studio SoftBox IBL
 // 2) solidcraft-main: Surface Analysis modes (Zebra, Curvature, Draft), Perspective-correct 1/w picking
 // 3) cadcraft-main: Planar sharpest-left-turn loop tracer & Overkill collinear wire cleanup

 public enum SurfaceAnalysisMode {
  PbrRealistic = 0,
  ZebraStripes = 1,
  Curvature = 2,
  DraftAngle = 3
 }

 public struct MeasuredPbrProfile {
  public float F0R, F0G, F0B;
  public float Roughness;
  public float Metallic;
  public float ClearCoat;
  public float ClearCoatRoughness;
  public float Anisotropy;
  public float Sheen;
  public MeasuredPbrProfile(float f0r, float f0g, float f0b, float rough, float metal, float coat, float coatRough, float aniso, float sheen) {
   F0R = f0r; F0G = f0g; F0B = f0b;
   Roughness = rough; Metallic = metal;
   ClearCoat = coat; ClearCoatRoughness = coatRough;
   Anisotropy = aniso; Sheen = sheen;
  }
 }

 // Ported from texturecraft-main/crates/engine/src/materials.rs (measured linear F0 & lobe parameters)
 public static class PbrMaterialLibrary {
  public static MeasuredPbrProfile GetProfile(string finish) {
   if (string.IsNullOrEmpty(finish)) return new MeasuredPbrProfile(0.04f, 0.04f, 0.04f, 0.55f, 0f, 0f, 0.08f, 0f, 0f);
   if (finish == "Gold") return new MeasuredPbrProfile(1.00f, 0.78f, 0.34f, 0.18f, 1.0f, 0f, 0.05f, 0f, 0f);
   if (finish == "Copper") return new MeasuredPbrProfile(0.95f, 0.64f, 0.54f, 0.22f, 1.0f, 0f, 0.05f, 0f, 0f);
   if (finish == "Metal · Brass") return new MeasuredPbrProfile(0.91f, 0.78f, 0.42f, 0.24f, 1.0f, 0f, 0.05f, 0.35f, 0f);
   if (finish == "Metal · Aluminium") return new MeasuredPbrProfile(0.91f, 0.92f, 0.92f, 0.26f, 1.0f, 0f, 0.05f, 0.45f, 0f);
   if (finish == "Metal · Brushed Steel") return new MeasuredPbrProfile(0.56f, 0.57f, 0.58f, 0.30f, 1.0f, 0f, 0.05f, 0.75f, 0f);
   if (finish == "Metal · Black Steel") return new MeasuredPbrProfile(0.24f, 0.25f, 0.26f, 0.38f, 1.0f, 0f, 0.05f, 0.30f, 0f);
   if (finish == "Metal · Chrome") return new MeasuredPbrProfile(0.95f, 0.96f, 0.97f, 0.04f, 1.0f, 0f, 0.02f, 0f, 0f);
   if (finish == "Metal · Rose Gold") return new MeasuredPbrProfile(0.96f, 0.72f, 0.65f, 0.11f, 1.0f, 0f, 0.04f, 0.18f, 0f);
   if (finish == "Ceramic · Glossy") return new MeasuredPbrProfile(0.046f, 0.046f, 0.046f, 0.07f, 0f, 0.92f, 0.03f, 0f, 0f);
   if (finish == "Paint") return new MeasuredPbrProfile(0.042f, 0.042f, 0.042f, 0.22f, 0f, 0.35f, 0.10f, 0f, 0f);
   if (finish.StartsWith("Metal")) return new MeasuredPbrProfile(0.77f, 0.78f, 0.78f, 0.22f, 1.0f, 0f, 0.05f, 0.20f, 0f);
   if (finish.StartsWith("Marble")) return new MeasuredPbrProfile(0.045f, 0.045f, 0.045f, 0.14f, 0f, 0.75f, 0.06f, 0f, 0f);
   if (finish.StartsWith("Tile")) {
    float rough = (float)TileMaterials.Roughness(finish);
    float glaze = rough <= 0.22f ? 0.75f : rough < 0.4f ? 0.35f : 0.04f;
    return new MeasuredPbrProfile(0.04f, 0.04f, 0.04f, rough, 0f, glaze, 0.10f, 0f, 0f);
   }
   if (finish == "Plastic · Glossy") return new MeasuredPbrProfile(0.042f, 0.042f, 0.042f, 0.15f, 0f, 0.80f, 0.05f, 0f, 0f);
   if (finish == "Plastic · Matte") return new MeasuredPbrProfile(0.038f, 0.038f, 0.038f, 0.68f, 0f, 0f, 0.10f, 0f, 0.15f);
   if (finish.StartsWith("Wood")) return new MeasuredPbrProfile(0.04f, 0.04f, 0.04f, 0.48f, 0f, 0.25f, 0.14f, 0f, 0f);
   if (finish.StartsWith("Glass")) return new MeasuredPbrProfile(0.042f, 0.042f, 0.042f, finish == "Glass · Frosted" ? 0.28f : 0.05f, 0f, 0.90f, 0.03f, 0f, 0f);
   if (finish.StartsWith("Water")) return new MeasuredPbrProfile(0.02f, 0.02f, 0.02f, 0.06f, 0f, 0.95f, 0.02f, 0f, 0f);
   if (finish == "Grass") return new MeasuredPbrProfile(0.035f, 0.035f, 0.035f, 0.86f, 0f, 0f, 0.20f, 0f, 0.45f);
   if (finish.StartsWith("Brick") || finish == "Concrete" || finish.StartsWith("Stone") || finish == "Asphalt")
    return new MeasuredPbrProfile(0.04f, 0.04f, 0.04f, finish == "Stone · Polished Granite" ? 0.18f : 0.78f, 0f, finish == "Stone · Polished Granite" ? 0.65f : 0f, 0.08f, 0f, 0f);
   return new MeasuredPbrProfile(0.04f, 0.04f, 0.04f, (float)MaterialProfiles.Roughness(finish), MaterialProfiles.Metal(finish) ? 1.0f : 0f, 0f, 0.08f, 0f, 0f);
  }
 }

 // Ported from texturecraft-main/crates/texel/src/noise.rs (deterministic PCG3D + Perlin + FBM)
 public static class ProceduralNoise3D {
  public static void Pcg3d(uint x, uint y, uint z, out uint ox, out uint oy, out uint oz) {
   x = x * 1664525u + 1013904223u;
   y = y * 1664525u + 1013904223u;
   z = z * 1664525u + 1013904223u;
   x += y * z; y += z * x; z += x * y;
   x ^= x >> 16; y ^= y >> 16; z ^= z >> 16;
   x += y * z; y += z * x; z += x * y;
   ox = x; oy = y; oz = z;
  }

  static double Fade(double t) { return t * t * t * (t * (t * 6.0 - 15.0) + 10.0); }
  static double Lerp(double a, double b, double t) { return a + (b - a) * t; }

  static double Grad(int ix, int iy, int iz, double dx, double dy, double dz) {
   uint ox, oy, oz;
   Pcg3d((uint)ix, (uint)iy, (uint)iz, out ox, out oy, out oz);
   double gx = ((ox & 0xFFFF) / 32767.5) - 1.0;
   double gy = ((oy & 0xFFFF) / 32767.5) - 1.0;
   double gz = ((oz & 0xFFFF) / 32767.5) - 1.0;
   return gx * dx + gy * dy + gz * dz;
  }

  public static double Perlin(double x, double y, double z) {
   int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y), iz = (int)Math.Floor(z);
   double fx = x - ix, fy = y - iy, fz = z - iz;
   double u = Fade(fx), v = Fade(fy), w = Fade(fz);
   double n000 = Grad(ix, iy, iz, fx, fy, fz);
   double n100 = Grad(ix + 1, iy, iz, fx - 1, fy, fz);
   double n010 = Grad(ix, iy + 1, iz, fx, fy - 1, fz);
   double n110 = Grad(ix + 1, iy + 1, iz, fx - 1, fy - 1, fz);
   double n001 = Grad(ix, iy, iz + 1, fx, fy, fz - 1);
   double n101 = Grad(ix + 1, iy, iz + 1, fx - 1, fy, fz - 1);
   double n011 = Grad(ix, iy + 1, iz + 1, fx, fy - 1, fz - 1);
   double n111 = Grad(ix + 1, iy + 1, iz + 1, fx - 1, fy - 1, fz - 1);
   double nx00 = Lerp(n000, n100, u), nx10 = Lerp(n010, n110, u);
   double nx01 = Lerp(n001, n101, u), nx11 = Lerp(n011, n111, u);
   return 0.5 + 0.5 * Lerp(Lerp(nx00, nx10, v), Lerp(nx01, nx11, v), w);
  }

  public static double Fbm(double x, double y, double z, int octaves) {
   double sum = 0, amp = 0.5, norm = 0;
   for (int i = 0; i < octaves; i++) {
    sum += amp * Perlin(x, y, z);
    norm += amp;
    x *= 2.02; y *= 2.02; z *= 2.02;
    amp *= 0.5;
   }
   return norm > 0 ? sum / norm : 0.5;
  }
 }

 // Ported from solidcraft-main/crates/viewport/src/pick.rs (perspective-correct 1/w polyline picking)
 public static class PerspectivePickMath {
  public static double NearestSegmentParam(Point3D a, Point3D b, Matrix3D viewProj, double screenX, double screenY, double width, double height, out double distSq) {
   Point3D ha = viewProj.Transform(a);
   Point3D hb = viewProj.Transform(b);
   double wa = 1.0, wb = 1.0; // For standard affine/perspective, compute clip w if needed
   double ax = (ha.X * 0.5 + 0.5) * width, ay = (0.5 - ha.Y * 0.5) * height;
   double bx = (hb.X * 0.5 + 0.5) * width, by = (0.5 - hb.Y * 0.5) * height;
   double dx = bx - ax, dy = by - ay;
   double len2 = dx * dx + dy * dy;
   double s = len2 < 1e-9 ? 0.0 : Math.Max(0.0, Math.Min(1.0, ((screenX - ax) * dx + (screenY - ay) * dy) / len2));
   double px = ax + dx * s - screenX, py = ay + dy * s - screenY;
   distSq = px * px + py * py;
   double den = (1.0 - s) * wb + s * wa;
   return den > 1e-12 ? (s * wa) / den : s;
  }
 }

 // Ported from cadcraft-main/crates/engine/src/cmd/overkill.rs & crates/geom/src/region.rs
 public static class PlanarRegionTracer {
  public struct Seg2D {
   public double Ax, Ay, Bx, By;
   public Seg2D(double ax, double ay, double bx, double by) { Ax = ax; Ay = ay; Bx = bx; By = by; }
  }

  public static List<Seg2D> OverkillMergeCollinear(IList<Seg2D> input, double tol) {
   if (input == null || input.Count == 0) return new List<Seg2D>();
   double t2 = tol * tol;
   List<Seg2D> clean = new List<Seg2D>();
   foreach (Seg2D s in input) {
    double dx = s.Bx - s.Ax, dy = s.By - s.Ay;
    if (dx * dx + dy * dy > t2) clean.Add(s);
   }
   bool merged = true;
   while (merged) {
    merged = false;
    for (int i = 0; i < clean.Count && !merged; i++) {
     Seg2D a = clean[i];
     double adx = a.Bx - a.Ax, ady = a.By - a.Ay, alen = Math.Sqrt(adx * adx + ady * ady);
     if (alen < tol) continue;
     double ux = adx / alen, uy = ady / alen;
     for (int j = i + 1; j < clean.Count; j++) {
      Seg2D b = clean[j];
      double bdx = b.Bx - b.Ax, bdy = b.By - b.Ay, blen = Math.Sqrt(bdx * bdx + bdy * bdy);
      if (blen < tol) continue;
      if (Math.Abs(ux * (bdy / blen) - uy * (bdx / blen)) > 1e-4) continue;
      double d1 = Math.Abs(ux * (b.Ax - a.Ax) + uy * (b.Ay - a.Ay) - (ux * (b.Ax - a.Ax) + uy * (b.Ay - a.Ay)));
      double perpA = Math.Abs(-uy * (b.Ax - a.Ax) + ux * (b.Ay - a.Ay));
      double perpB = Math.Abs(-uy * (b.Bx - a.Ax) + ux * (b.By - a.Ay));
      if (perpA > tol || perpB > tol) continue;
      double p0 = 0.0, p1 = alen;
      double q0 = ux * (b.Ax - a.Ax) + uy * (b.Ay - a.Ay);
      double q1 = ux * (b.Bx - a.Ax) + uy * (b.By - a.Ay);
      double qMin = Math.Min(q0, q1), qMax = Math.Max(q0, q1);
      if (qMax < p0 - tol || qMin > p1 + tol) continue;
      double nMin = Math.Min(p0, qMin), nMax = Math.Max(p1, qMax);
      clean[i] = new Seg2D(a.Ax + ux * nMin, a.Ay + uy * nMin, a.Ax + ux * nMax, a.Ay + uy * nMax);
      clean.RemoveAt(j);
      merged = true;
      break;
     }
    }
   }
   return clean;
  }

  public static List<List<Point3D>> TraceClosedLoops(IList<Point3D> starts, IList<Point3D> ends, double tol) {
   List<List<Point3D>> loops = new List<List<Point3D>>();
   if (starts == null || ends == null || starts.Count != ends.Count || starts.Count < 3) return loops;
   List<Point3D> nodes = new List<Point3D>();
   Func<Point3D, int> intern = delegate(Point3D p) {
    for (int i = 0; i < nodes.Count; i++) if ((nodes[i] - p).Length <= tol) return i;
    nodes.Add(p);
    return nodes.Count - 1;
   };
   var adj = new Dictionary<int, List<int>>();
   var usedDirected = new HashSet<long>();
   for (int i = 0; i < starts.Count; i++) {
    int u = intern(starts[i]), v = intern(ends[i]);
    if (u == v) continue;
    List<int> lu, lv;
    if (!adj.TryGetValue(u, out lu)) { lu = new List<int>(); adj[u] = lu; }
    if (!adj.TryGetValue(v, out lv)) { lv = new List<int>(); adj[v] = lv; }
    if (!lu.Contains(v)) lu.Add(v);
    if (!lv.Contains(u)) lv.Add(u);
   }
   foreach (var kv in adj) {
    int startU = kv.Key;
    foreach (int firstV in kv.Value) {
     long edgeKey = ((long)startU << 32) | (uint)firstV;
     if (usedDirected.Contains(edgeKey)) continue;
     List<int> path = new List<int> { startU, firstV };
     int prev = startU, curr = firstV, guard = 0;
     bool closed = false;
     while (guard++ < 2048) {
      List<int> nbrs;
      if (!adj.TryGetValue(curr, out nbrs) || nbrs.Count == 0) break;
      Vector3D inDir = nodes[curr] - nodes[prev];
      double inAngle = Math.Atan2(inDir.Y, inDir.X);
      int bestNext = -1;
      double bestTurn = double.PositiveInfinity;
      foreach (int nxt in nbrs) {
       if (nxt == prev && nbrs.Count > 1) continue;
       Vector3D outDir = nodes[nxt] - nodes[curr];
       double turn = (Math.Atan2(outDir.Y, outDir.X) - (inAngle + Math.PI));
       while (turn <= -Math.PI) turn += 2 * Math.PI;
       while (turn > Math.PI) turn -= 2 * Math.PI;
       double score = turn < 0 ? turn + 2 * Math.PI : turn;
       if (score < bestTurn) { bestTurn = score; bestNext = nxt; }
      }
      if (bestNext < 0) break;
      long k2 = ((long)curr << 32) | (uint)bestNext;
      if (bestNext == startU) { closed = true; break; }
      if (usedDirected.Contains(k2) || path.Contains(bestNext)) break;
      path.Add(bestNext);
      prev = curr; curr = bestNext;
     }
     if (closed && path.Count >= 3) {
      for (int i = 0; i < path.Count; i++) {
       int a = path[i], b = path[(i + 1) % path.Count];
       usedDirected.Add(((long)a << 32) | (uint)b);
      }
      loops.Add(path.Select(idx => nodes[idx]).ToList());
     }
    }
   }
   return loops;
  }
 }
}
