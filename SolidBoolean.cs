using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media.Media3D;

namespace CadSketch {
public static class SolidBoolean {
 const double EPSILON = 1e-5;

 public class Polygon {
  public List<Point3D> Vertices;
  public Vector3D Normal;
  public double W;

  public Polygon(List<Point3D> vertices) {
   Vertices = vertices;
   Normal = CalculateNormal(vertices);
   W = Vector3D.DotProduct(Normal, (Vector3D)vertices[0]);
  }

  public Polygon(List<Point3D> vertices, Vector3D normal, double w) {
   Vertices = vertices;
   Normal = normal;
   W = w;
  }

  public Polygon Clone() {
   return new Polygon(new List<Point3D>(Vertices), Normal, W);
  }

  public void Flip() {
   Vertices.Reverse();
   Normal = -Normal;
   W = -W;
  }

  static Vector3D CalculateNormal(List<Point3D> v) {
   Vector3D n = new Vector3D();
   for (int i = 0; i < v.Count; i++) {
    Point3D a = v[i], b = v[(i + 1) % v.Count];
    n.X += (a.Y - b.Y) * (a.Z + b.Z);
    n.Y += (a.Z - b.Z) * (a.X + b.X);
    n.Z += (a.X - b.X) * (a.Y + b.Y);
   }
   if (n.Length > 1e-9) n.Normalize();
   return n;
  }
 }

 public class Node {
  public Vector3D Normal;
  public double W;
  public List<Polygon> Polygons = new List<Polygon>();
  public Node Front;
  public Node Back;

  public Node(List<Polygon> list = null) {
   if (list != null && list.Count > 0) Build(list);
  }

  public Node Clone() {
   Node n = new Node();
   n.Normal = Normal;
   n.W = W;
   n.Polygons = Polygons.Select(p => p.Clone()).ToList();
   if (Front != null) n.Front = Front.Clone();
   if (Back != null) n.Back = Back.Clone();
   return n;
  }

  public void Invert() {
   for (int i = 0; i < Polygons.Count; i++) Polygons[i].Flip();
   Normal = -Normal;
   W = -W;
   if (Front != null) Front.Invert();
   if (Back != null) Back.Invert();
   Node temp = Front;
   Front = Back;
   Back = temp;
  }

  public List<Polygon> ClipPolygons(List<Polygon> list) {
   if (Normal.Length < 0.5) return new List<Polygon>(list);
   List<Polygon> fList = new List<Polygon>(), bList = new List<Polygon>();
   for (int i = 0; i < list.Count; i++) {
    SplitPolygon(list[i], Normal, W, fList, bList, fList, bList);
   }
   if (Front != null) fList = Front.ClipPolygons(fList);
   if (Back != null) bList = Back.ClipPolygons(bList);
   else bList.Clear();
   fList.AddRange(bList);
   return fList;
  }

  public void ClipTo(Node bsp) {
   Polygons = bsp.ClipPolygons(Polygons);
   if (Front != null) Front.ClipTo(bsp);
   if (Back != null) Back.ClipTo(bsp);
  }

  public List<Polygon> AllPolygons() {
   List<Polygon> list = new List<Polygon>(Polygons);
   if (Front != null) list.AddRange(Front.AllPolygons());
   if (Back != null) list.AddRange(Back.AllPolygons());
   return list;
  }

  public void Build(List<Polygon> list) {
   if (list.Count == 0) return;
   if (Normal.Length < 0.5) {
    Normal = list[0].Normal;
    W = list[0].W;
   }
   List<Polygon> fList = new List<Polygon>(), bList = new List<Polygon>();
   for (int i = 0; i < list.Count; i++) {
    SplitPolygon(list[i], Normal, W, Polygons, Polygons, fList, bList);
   }
   if (fList.Count > 0) {
    if (Front == null) Front = new Node();
    Front.Build(fList);
   }
   if (bList.Count > 0) {
    if (Back == null) Back = new Node();
    Back.Build(bList);
   }
  }

  static void SplitPolygon(Polygon poly, Vector3D normal, double w,
   List<Polygon> coplanarFront, List<Polygon> coplanarBack,
   List<Polygon> front, List<Polygon> back) {
   const int COPLANAR = 0, FRONT = 1, BACK = 2, SPANNING = 3;
   int polygonType = 0;
   List<int> types = new List<int>();

   for (int i = 0; i < poly.Vertices.Count; i++) {
    double t = Vector3D.DotProduct(normal, (Vector3D)poly.Vertices[i]) - w;
    int type = (t < -EPSILON) ? BACK : (t > EPSILON) ? FRONT : COPLANAR;
    polygonType |= type;
    types.Add(type);
   }

   switch (polygonType) {
    case COPLANAR:
     double dot = Vector3D.DotProduct(normal, poly.Normal);
     if (dot > 0) coplanarFront.Add(poly);
     else coplanarBack.Add(poly);
     break;
    case FRONT:
     front.Add(poly);
     break;
    case BACK:
     back.Add(poly);
     break;
    case SPANNING:
     List<Point3D> f = new List<Point3D>(), b = new List<Point3D>();
     for (int i = 0; i < poly.Vertices.Count; i++) {
      int j = (i + 1) % poly.Vertices.Count;
      int ti = types[i], tj = types[j];
      Point3D vi = poly.Vertices[i], vj = poly.Vertices[j];
      if (ti != BACK) f.Add(vi);
      if (ti != FRONT) b.Add(vi);
      if ((ti | tj) == SPANNING) {
       double denom = Vector3D.DotProduct(normal, vj - vi);
       double t = Math.Abs(denom) > 1e-12 ? (w - Vector3D.DotProduct(normal, (Vector3D)vi)) / denom : 0.5;
       t = Math.Max(0.0, Math.Min(1.0, t));
       Point3D v = vi + (vj - vi) * t;
       f.Add(v);
       b.Add(v);
      }
     }
     if (f.Count >= 3) front.Add(new Polygon(f, poly.Normal, poly.W));
     if (b.Count >= 3) back.Add(new Polygon(b, poly.Normal, poly.W));
     break;
   }
  }
 }

 public static List<Polygon> ModelToPolygons(Model m) {
  List<Polygon> list = new List<Polygon>();
  for (int f = 0; f < m.Faces.Count; f++) {
   int[] face = m.Faces[f];
   if (face.Length < 3) continue;
   List<int[]> tris = m.Triangles(f);
   foreach (int[] t in tris) {
    list.Add(new Polygon(new List<Point3D> { m.Vertices[t[0]], m.Vertices[t[1]], m.Vertices[t[2]] }));
   }
  }
  return list;
 }

 public static Model PolygonsToModel(List<Polygon> polys, string name) {
  Model m = new Model { Name = name };
  Dictionary<string, int> welded = new Dictionary<string, int>();

  foreach (Polygon poly in polys) {
   if (poly.Vertices.Count < 3) continue;
   List<int> faceIndices = new List<int>();
   for (int i = 0; i < poly.Vertices.Count; i++) {
    Point3D p = poly.Vertices[i];
    string key = Math.Round(p.X, 4).ToString(CultureInfo.InvariantCulture) + "," +
                 Math.Round(p.Y, 4).ToString(CultureInfo.InvariantCulture) + "," +
                 Math.Round(p.Z, 4).ToString(CultureInfo.InvariantCulture);
    int idx;
    if (!welded.TryGetValue(key, out idx)) {
     idx = m.Vertices.Count;
     welded[key] = idx;
     m.Vertices.Add(p);
    }
    if (faceIndices.Count == 0 || faceIndices[faceIndices.Count - 1] != idx) {
     faceIndices.Add(idx);
    }
   }
   if (faceIndices.Count > 1 && faceIndices[0] == faceIndices[faceIndices.Count - 1]) {
    faceIndices.RemoveAt(faceIndices.Count - 1);
   }
   if (faceIndices.Count >= 3 && faceIndices.Distinct().Count() >= 3) {
    m.Faces.Add(faceIndices.ToArray());
   }
  }

  if (m.Faces.Count == 0) return null;
  Model repaired = MeshHealth.Repair(m);
  FaceSubdivision.ConformBorders(repaired);
  FaceSubdivision.SimplifyGeometry(repaired);
  repaired.Name = name;
  return repaired;
 }

 public static Model Union(Model a, Model b) {
  if (a == null || b == null) return a ?? b;
  Node aNode = new Node(ModelToPolygons(a));
  Node bNode = new Node(ModelToPolygons(b));

  aNode.ClipTo(bNode);
  bNode.ClipTo(aNode);
  bNode.Invert();
  bNode.ClipTo(aNode);
  bNode.Invert();

  aNode.Build(bNode.AllPolygons());
  List<Polygon> resultPolys = aNode.AllPolygons();
  return PolygonsToModel(resultPolys, a.Name + " ∪ " + b.Name);
 }

 public static Model Subtract(Model a, Model b) {
  if (a == null) return null;
  if (b == null) return a.Copy();
  Node aNode = new Node(ModelToPolygons(a));
  Node bNode = new Node(ModelToPolygons(b));

  aNode.Invert();
  aNode.ClipTo(bNode);
  bNode.ClipTo(aNode);
  bNode.Invert();
  bNode.ClipTo(aNode);
  bNode.Invert();

  aNode.Build(bNode.AllPolygons());
  aNode.Invert();
  List<Polygon> resultPolys = aNode.AllPolygons();
  return PolygonsToModel(resultPolys, a.Name + " − " + b.Name);
 }

 public static Model Intersect(Model a, Model b) {
  if (a == null || b == null) return null;
  Node aNode = new Node(ModelToPolygons(a));
  Node bNode = new Node(ModelToPolygons(b));

  aNode.Invert();
  bNode.ClipTo(aNode);
  bNode.Invert();
  aNode.ClipTo(bNode);
  bNode.ClipTo(aNode);

  aNode.Build(bNode.AllPolygons());
  aNode.Invert();
  List<Polygon> resultPolys = aNode.AllPolygons();
  return PolygonsToModel(resultPolys, a.Name + " ∩ " + b.Name);
 }
}
}
