using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;

namespace CadSketch {
public static class ShellKernel {
 public static Model CreateShell(Model source, double thickness, int openFace = -1) {
  if (source == null || !source.IsClosed() || thickness <= 1e-5) {
   throw new Exception("Shell requires a closed watertight solid and positive wall thickness.");
  }

  Rect3D bounds = source.Bounds();
  double minDim = Math.Min(bounds.SizeX, Math.Min(bounds.SizeY, bounds.SizeZ));
  if (thickness >= minDim * 0.49) {
   throw new Exception("Wall thickness is too large for this solid's dimensions.");
  }

  // Detect simple box / prism for exact analytical shell
  if (source.Faces.Count == 6 && source.Vertices.Count == 8) {
   return BoxShell(source, thickness, openFace);
  }

  // General polyhedral shell using inward vertex offset and CSG subtraction
  return PolyhedralShell(source, thickness, openFace);
 }

 static Model BoxShell(Model source, double t, int openFace) {
  Rect3D b = source.Bounds();
  double x0 = b.X, x1 = b.X + b.SizeX;
  double y0 = b.Y, y1 = b.Y + b.SizeY;
  double z0 = b.Z, z1 = b.Z + b.SizeZ;

  Vector3D openNormal = new Vector3D(0, 0, 1);
  if (openFace >= 0 && openFace < source.Faces.Count) {
   openNormal = source.Normal(openFace);
  }

  Model m = new Model {
   Name = source.Name + " (Shelled " + t.ToString("0.#") + "mm)",
   Color = source.Color,
   Finish = source.Finish
  };

  Dictionary<string, int> welded = new Dictionary<string, int>();
  Func<double, double, double, int> addV = (x, y, z) => {
   string k = Math.Round(x, 4).ToString() + "," + Math.Round(y, 4).ToString() + "," + Math.Round(z, 4).ToString();
   int idx;
   if (!welded.TryGetValue(k, out idx)) {
    idx = m.Vertices.Count;
    welded[k] = idx;
    m.Vertices.Add(new Point3D(x, y, z));
   }
   return idx;
  };

  Action<Point3D, Point3D, Point3D, Point3D> addQuad = (p0, p1, p2, p3) => {
   int i0 = addV(p0.X, p0.Y, p0.Z);
   int i1 = addV(p1.X, p1.Y, p1.Z);
   int i2 = addV(p2.X, p2.Y, p2.Z);
   int i3 = addV(p3.X, p3.Y, p3.Z);
   m.Faces.Add(new[] { i0, i1, i2, i3 });
  };

  // If top face open (most common enclosure case: Z > 0.8)
  if (openNormal.Z > 0.8) {
   double ix0 = x0 + t, ix1 = x1 - t;
   double iy0 = y0 + t, iy1 = y1 - t;
   double iz0 = z0 + t, iz1 = z1;

   // 1. Outer Bottom (-Z)
   addQuad(new Point3D(x0, y0, z0), new Point3D(x0, y1, z0), new Point3D(x1, y1, z0), new Point3D(x1, y0, z0));
   // 2. Outer Front (-Y)
   addQuad(new Point3D(x0, y0, z0), new Point3D(x1, y0, z0), new Point3D(x1, y0, z1), new Point3D(x0, y0, z1));
   // 3. Outer Back (+Y)
   addQuad(new Point3D(x1, y1, z0), new Point3D(x0, y1, z0), new Point3D(x0, y1, z1), new Point3D(x1, y1, z1));
   // 4. Outer Left (-X)
   addQuad(new Point3D(x0, y1, z0), new Point3D(x0, y0, z0), new Point3D(x0, y0, z1), new Point3D(x0, y1, z1));
   // 5. Outer Right (+X)
   addQuad(new Point3D(x1, y0, z0), new Point3D(x1, y1, z0), new Point3D(x1, y1, z1), new Point3D(x1, y0, z1));

   // 6. Inner Bottom (+Z)
   addQuad(new Point3D(ix0, iy0, iz0), new Point3D(ix1, iy0, iz0), new Point3D(ix1, iy1, iz0), new Point3D(ix0, iy1, iz0));
   // 7. Inner Front (+Y)
   addQuad(new Point3D(ix1, iy0, iz0), new Point3D(ix0, iy0, iz0), new Point3D(ix0, iy0, iz1), new Point3D(ix1, iy0, iz1));
   // 8. Inner Back (-Y)
   addQuad(new Point3D(ix0, iy1, iz0), new Point3D(ix1, iy1, iz0), new Point3D(ix1, iy1, iz1), new Point3D(ix0, iy1, iz1));
   // 9. Inner Left (+X)
   addQuad(new Point3D(ix0, iy0, iz0), new Point3D(ix0, iy1, iz0), new Point3D(ix0, iy1, iz1), new Point3D(ix0, iy0, iz1));
   // 10. Inner Right (-X)
   addQuad(new Point3D(ix1, iy1, iz0), new Point3D(ix1, iy0, iz0), new Point3D(ix1, iy0, iz1), new Point3D(ix1, iy1, iz1));

   // Top Rim (+Z): 4 quad frames
   addQuad(new Point3D(x0, y0, z1), new Point3D(x1, y0, z1), new Point3D(ix1, iy0, z1), new Point3D(ix0, iy0, z1));
   addQuad(new Point3D(x1, y1, z1), new Point3D(x0, y1, z1), new Point3D(ix0, iy1, z1), new Point3D(ix1, iy1, z1));
   addQuad(new Point3D(x0, y1, z1), new Point3D(x0, y0, z1), new Point3D(ix0, iy0, z1), new Point3D(ix0, iy1, z1));
   addQuad(new Point3D(x1, y0, z1), new Point3D(x1, y1, z1), new Point3D(ix1, iy1, z1), new Point3D(ix1, iy0, z1));

   return m;
  }

  // Fallback for general orientations: CSG subtraction with direct welded manifold
  Point3D cMin = new Point3D(b.X + t, b.Y + t, b.Z + t);
  Point3D cMax = new Point3D(b.X + b.SizeX - t, b.Y + b.SizeY - t, b.Z + b.SizeZ - t);
  if (openFace >= 0 && openFace < source.Faces.Count) {
   Vector3D n = source.Normal(openFace);
   if (n.Z < -0.8) cMin.Z = b.Z - t;
   else if (n.Y > 0.8) cMax.Y = b.Y + b.SizeY + t;
   else if (n.Y < -0.8) cMin.Y = b.Y - t;
   else if (n.X > 0.8) cMax.X = b.X + b.SizeX + t;
   else if (n.X < -0.8) cMin.X = b.X - t;
  }
  double w = Math.Max(0.01, cMax.X - cMin.X);
  double d = Math.Max(0.01, cMax.Y - cMin.Y);
  double h = Math.Max(0.01, cMax.Z - cMin.Z);
  Model cavity = ModelIO.Box("Cavity", cMin.X, cMin.Y, cMin.Z, w, d, h, source.Color);
  Model shelled = SolidBoolean.Subtract(source, cavity);
  if (shelled != null) {
   shelled.Name = source.Name + " (Shelled " + t.ToString("0.#") + "mm)";
   shelled.Color = source.Color;
   shelled.Finish = source.Finish;
  }
  return shelled;
 }

 static Model PolyhedralShell(Model source, double t, int openFace) {
  List<Vector3D> vertNormals = new List<Vector3D>();
  for (int v = 0; v < source.Vertices.Count; v++) {
   Vector3D sum = new Vector3D();
   int count = 0;
   for (int f = 0; f < source.Faces.Count; f++) {
    if (source.Faces[f].Contains(v)) {
     sum += source.Normal(f);
     count++;
    }
   }
   if (count > 0 && sum.Length > 1e-6) sum.Normalize();
   else sum = new Vector3D(0, 0, 1);
   vertNormals.Add(sum);
  }

  Model cavity = source.Copy();
  for (int v = 0; v < cavity.Vertices.Count; v++) {
   cavity.Vertices[v] = cavity.Vertices[v] - vertNormals[v] * t;
  }

  if (openFace >= 0 && openFace < source.Faces.Count) {
   Vector3D n = source.Normal(openFace);
   int[] openLoop = cavity.Faces[openFace];
   foreach (int v in openLoop) {
    cavity.Vertices[v] = cavity.Vertices[v] + n * (t * 2.0);
   }
  }

  Model shelled = SolidBoolean.Subtract(source, cavity);
  if (shelled != null) {
   shelled.Name = source.Name + " (Shelled " + t.ToString("0.#") + "mm)";
   shelled.Color = source.Color;
   shelled.Finish = source.Finish;
  }
  return shelled;
 }
}
}
