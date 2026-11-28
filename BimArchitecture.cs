using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
public class BimScheduleRow {
 public string Category;
 public string Name;
 public string Material;
 public int Count;
 public double Length;
 public double Area;
 public double Volume;
}

public static class BimArchitecture {
 public static Model CreateWall(Point3D start, Point3D end, double thickness, double height) {
  Vector3D dir = end - start;
  dir.Z = 0;
  double len = dir.Length;
  if (len < 1e-4) throw new Exception("Wall length must be positive.");
  if (thickness <= 1e-4 || height <= 1e-4) throw new Exception("Wall thickness and height must be positive.");
  dir /= len;
  Vector3D right = new Vector3D(dir.Y, -dir.X, 0) * (thickness * 0.5);
  Model m = Model.Profile(new[] {
   start - right, end - right, end + right, start + right
  }, "Wall");
  m.Extrude(0, m.Normal(0).Z < 0 ? -height : height);
  m.Finish = "Brick · White";
  m.Color = Surfaces.DefaultColor(m.Finish);
  m.LayerName = "Architecture";
  m.BimCategory = "Wall";
  m.BimMetadata["Length"] = len.ToString("0.###", CultureInfo.InvariantCulture);
  m.BimMetadata["Thickness"] = thickness.ToString("0.###", CultureInfo.InvariantCulture);
  m.BimMetadata["Height"] = height.ToString("0.###", CultureInfo.InvariantCulture);
  m.Parametric = new ParametricSpec { Kind = "Wall", Origin = start };
  m.Parametric.Set("Length", len);
  m.Parametric.Set("Thickness", thickness);
  m.Parametric.Set("Height", height);
  return m;
 }

 public static Model CreateFloorSlab(Point3D origin, double width, double depth, double thickness) {
  if (width <= 1e-4 || depth <= 1e-4 || thickness <= 1e-4) throw new Exception("Slab dimensions must be positive.");
  Model m = ModelIO.Box("Floor Slab", origin.X, origin.Y, origin.Z - thickness, width, depth, thickness, Surfaces.DefaultColor("Concrete"));
  m.Finish = "Concrete";
  m.LayerName = "Structure";
  m.BimCategory = "Slab";
  m.BimMetadata["Area"] = (width * depth).ToString("0.###", CultureInfo.InvariantCulture);
  m.BimMetadata["Thickness"] = thickness.ToString("0.###", CultureInfo.InvariantCulture);
  m.Parametric = new ParametricSpec { Kind = "Slab", Origin = origin };
  m.Parametric.Set("Width", width);
  m.Parametric.Set("Depth", depth);
  m.Parametric.Set("Thickness", thickness);
  return m;
 }

 public static Model CreateStaircase(Point3D origin, double width, double stepRise, double stepRun, int steps) {
  if (width <= 1e-4 || stepRise <= 1e-4 || stepRun <= 1e-4 || steps < 1) throw new Exception("Invalid stair dimensions.");
  Model combined = new Model { Name = "Staircase", Finish = "Wood · Oak", Color = Surfaces.DefaultColor("Wood · Oak"), LayerName = "Architecture", BimCategory = "Stair" };
  for (int i = 0; i < steps; i++) {
   double z0 = origin.Z + i * stepRise;
   double x0 = origin.X + i * stepRun;
   Model step = ModelIO.Box("Step", x0, origin.Y, origin.Z, stepRun, width, (i + 1) * stepRise, combined.Color);
   int off = combined.Vertices.Count;
   combined.Vertices.AddRange(step.Vertices);
   foreach (int[] f in step.Faces) combined.Faces.Add(f.Select(v => v + off).ToArray());
  }
  combined.InvalidateRegions();
  combined.BimMetadata["Steps"] = steps.ToString(CultureInfo.InvariantCulture);
  combined.BimMetadata["TotalRise"] = (steps * stepRise).ToString("0.###", CultureInfo.InvariantCulture);
  combined.BimMetadata["TotalRun"] = (steps * stepRun).ToString("0.###", CultureInfo.InvariantCulture);
  combined.Parametric = new ParametricSpec { Kind = "Stair", Origin = origin };
  combined.Parametric.Set("Width", width);
  combined.Parametric.Set("StepRise", stepRise);
  combined.Parametric.Set("StepRun", stepRun);
  combined.Parametric.Set("Steps", steps);
  return combined;
 }

 public static Model CreateGableRoof(Point3D origin, double width, double depth, double pitchDeg, double overhang) {
  if (width <= 1e-4 || depth <= 1e-4) throw new Exception("Roof dimensions must be positive.");
  double ridgeH = Math.Tan(Math.Max(5, Math.Min(65, pitchDeg)) * Math.PI / 180.0) * (depth * 0.5 + overhang);
  double x0 = origin.X - overhang, x1 = origin.X + width + overhang;
  double y0 = origin.Y - overhang, y1 = origin.Y + depth + overhang;
  double ym = (y0 + y1) * 0.5, z0 = origin.Z, zr = origin.Z + ridgeH;
  Model m = new Model { Name = "Gable Roof", Finish = "Brick", Color = Color.FromRgb(148, 68, 52), LayerName = "Architecture", BimCategory = "Roof" };
  m.Vertices.AddRange(new[] {
   new Point3D(x0, y0, z0), new Point3D(x1, y0, z0),
   new Point3D(x1, ym, zr), new Point3D(x0, ym, zr),
   new Point3D(x1, y1, z0), new Point3D(x0, y1, z0)
  });
  m.Faces.Add(new[] { 0, 1, 2, 3 }); // front slope
  m.Faces.Add(new[] { 4, 5, 3, 2 }); // back slope
  m.Faces.Add(new[] { 0, 5, 4, 1 }); // soffit bottom
  m.Faces.Add(new[] { 0, 3, 5 });    // left gable
  m.Faces.Add(new[] { 1, 4, 2 });    // right gable
  m.InvalidateRegions();
  m.BimMetadata["Area"] = ((width + 2 * overhang) * (depth + 2 * overhang)).ToString("0.###", CultureInfo.InvariantCulture);
  m.Parametric = new ParametricSpec { Kind = "Roof", Origin = origin };
  m.Parametric.Set("Width", width);
  m.Parametric.Set("Depth", depth);
  m.Parametric.Set("PitchDeg", pitchDeg);
  m.Parametric.Set("Overhang", overhang);
  return m;
 }

 public static Model InsertLinkedOpening(Model wall, string kind, double width, double height, double offsetU, double sillHeight, out Model updatedWall) {
  if (wall == null || wall.Faces.Count < 4) throw new Exception("Select a wall box first.");
  updatedWall = wall.Copy();
  int targetFace = -1;
  double bestArea = -1;
  for (int f = 0; f < updatedWall.Faces.Count; f++) {
   Vector3D n = updatedWall.Normal(f);
   if (Math.Abs(n.Z) < 0.25 && updatedWall.Faces[f].Length == 4) {
    double a = updatedWall.FaceArea(f);
    if (a > bestArea) { bestArea = a; targetFace = f; }
   }
  }
  if (targetFace < 0) throw new Exception("Could not locate a rectangular side face on this wall.");
  int[] fv = updatedWall.Faces[targetFace];
  Point3D p0 = updatedWall.Vertices[fv[0]], p1 = updatedWall.Vertices[fv[1]], p3 = updatedWall.Vertices[fv[3]];
  Vector3D uVec = p1 - p0, vVec = p3 - p0;
  double uLen = uVec.Length, vLen = vVec.Length;
  if (uLen < 1e-4 || vLen < 1e-4) throw new Exception("Invalid wall face dimensions.");
  Vector3D uDir = uVec / uLen, vDir = vVec / vLen;
  bool horizontalIsU = Math.Abs(uDir.Z) < Math.Abs(vDir.Z);
  double w = horizontalIsU ? width : height;
  double h = horizontalIsU ? height : width;
  double ou = horizontalIsU ? offsetU : sillHeight;
  double ov = horizontalIsU ? sillHeight : offsetU;
  Vector3D wallN = wall.Normal(targetFace);
  Rect3D wb = wall.Bounds();
  double frameDepth = Math.Min(wb.SizeX, wb.SizeY);
  if (frameDepth < 0.05 || frameDepth > 1.0) frameDepth = 0.2;
  Point3D baseCorner = p0 + uDir * ou + vDir * ov - wallN * (frameDepth * 0.5);
  Vector3D hDir = horizontalIsU ? uDir : vDir;
  Vector3D zDir = horizontalIsU ? vDir : uDir;
  if (zDir.Z < 0) zDir = -zDir;

  if (updatedWall.Faces.Count == 6 && updatedWall.Vertices.Count == 8) {
   updatedWall.Opening(targetFace, w, h, ou, ov);
  } else {
   double cx = Math.Abs(hDir.X) * width + Math.Abs(wallN.X) * (frameDepth + 0.2);
   double cy = Math.Abs(hDir.Y) * width + Math.Abs(wallN.Y) * (frameDepth + 0.2);
   double oxC = Math.Min(baseCorner.X, baseCorner.X + hDir.X * width) - Math.Abs(wallN.X) * 0.1;
   double oyC = Math.Min(baseCorner.Y, baseCorner.Y + hDir.Y * width) - Math.Abs(wallN.Y) * 0.1;
   double ozC = Math.Min(baseCorner.Z, baseCorner.Z + zDir.Z * height);
   Model cutter = ModelIO.Box("OpeningCut", oxC, oyC, ozC, Math.Max(0.1, cx), Math.Max(0.1, cy), height, Colors.Gray);
   Model cutRes = SolidBoolean.Subtract(updatedWall, cutter);
   if (cutRes != null && cutRes.Faces.Count > 0) {
    cutRes.Name = updatedWall.Name; cutRes.Finish = updatedWall.Finish; cutRes.Color = updatedWall.Color;
    cutRes.LayerName = updatedWall.LayerName; cutRes.BimCategory = updatedWall.BimCategory;
    updatedWall = cutRes;
   }
  }
  updatedWall.BimMetadata[kind + "Count"] = (updatedWall.BimMetadata.ContainsKey(kind + "Count") ? (int.Parse(updatedWall.BimMetadata[kind + "Count"]) + 1) : 1).ToString();

  // Build matching Window / Door component
  Point3D minPt = baseCorner;
  double gx = Math.Abs(hDir.X) * width + Math.Abs(wallN.X) * 0.05;
  double gy = Math.Abs(hDir.Y) * width + Math.Abs(wallN.Y) * 0.05;
  double ox = Math.Min(minPt.X, minPt.X + hDir.X * width) - Math.Abs(wallN.X) * 0.025;
  double oy = Math.Min(minPt.Y, minPt.Y + hDir.Y * width) - Math.Abs(wallN.Y) * 0.025;
  double oz = Math.Min(minPt.Z, minPt.Z + zDir.Z * height);
  Model insert = ModelIO.Box(kind == "Door" ? "Door Panel" : "Window Glass", ox, oy, oz, Math.Max(0.04, gx), Math.Max(0.04, gy), height, Surfaces.DefaultColor(kind == "Door" ? "Wood · Walnut" : "Glass · Clear"));
  insert.Finish = kind == "Door" ? "Wood · Walnut" : "Glass · Clear";
  insert.LayerName = "Architecture";
  insert.BimCategory = kind;
  insert.BimMetadata["HostWallId"] = updatedWall.PersistentId;
  insert.BimMetadata["Width"] = width.ToString("0.###", CultureInfo.InvariantCulture);
  insert.BimMetadata["Height"] = height.ToString("0.###", CultureInfo.InvariantCulture);
  return insert;
 }

 public static List<BimScheduleRow> GenerateSchedule(IEnumerable<Model> models) {
  List<BimScheduleRow> rows = new List<BimScheduleRow>();
  if (models == null) return rows;
  foreach (var g in models.Where(m => m.Visible).GroupBy(m => (string.IsNullOrEmpty(m.BimCategory) ? "Generic" : m.BimCategory) + "|" + m.Finish)) {
   Model first = g.First();
   string cat = string.IsNullOrEmpty(first.BimCategory) ? "Generic" : first.BimCategory;
   double totalLen = 0, totalArea = 0, totalVol = 0;
   foreach (Model m in g) {
    Rect3D b = m.Bounds();
    totalLen += Math.Max(b.SizeX, b.SizeY);
    for (int f = 0; f < m.Faces.Count; f++) totalArea += m.FaceArea(f);
    if (m.IsClosed()) totalVol += Math.Abs(MeshHealth.Volume(m));
   }
   rows.Add(new BimScheduleRow {
    Category = cat,
    Name = first.Name,
    Material = first.Finish,
    Count = g.Count(),
    Length = totalLen,
    Area = totalArea,
    Volume = totalVol
   });
  }
  return rows;
 }

 public static string ScheduleCsv(IEnumerable<Model> models) {
  List<BimScheduleRow> rows = GenerateSchedule(models);
  StringBuilder sb = new StringBuilder();
  sb.AppendLine("Category,Material,Count,Length,SurfaceArea,Volume");
  foreach (BimScheduleRow r in rows) {
   sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3:0.###},{4:0.###},{5:0.###}",
    r.Category, r.Material.Replace(",", " "), r.Count, r.Length, r.Area, r.Volume));
  }
  return sb.ToString();
 }
}

// Items 12 & 14: BIM Parametric Families & Architectural Asset Library
public static class BimFamilyLibrary {
 public static Model CreateColumn(Point3D baseCenter, double width, double depth, double height, string material = "Concrete") {
  if (width <= 1e-4 || depth <= 1e-4 || height <= 1e-4) throw new Exception("Column dimensions must be positive.");
  Model m = ModelIO.Box("Structural Column", baseCenter.X - width * 0.5, baseCenter.Y - depth * 0.5, baseCenter.Z, width, depth, height, Surfaces.DefaultColor(material));
  m.Finish = material; m.LayerName = "Structure"; m.BimCategory = "Column";
  m.BimMetadata["Family"] = "RectangularColumn";
  m.Parametric = new ParametricSpec { Kind = "Column", Origin = baseCenter };
  m.Parametric.Set("Width", width); m.Parametric.Set("Depth", depth); m.Parametric.Set("Height", height);
  return m;
 }

 public static Model CreateBeam(Point3D start, Point3D end, double width, double depth, string material = "Metal · Black Steel") {
  Vector3D dir = end - start; double len = dir.Length;
  if (len < 1e-4 || width <= 1e-4 || depth <= 1e-4) throw new Exception("Invalid beam dimensions.");
  Model m = ModelIO.Box("Structural Beam", 0, -width * 0.5, -depth, len, width, depth, Surfaces.DefaultColor(material));
  double yaw = Math.Atan2(dir.Y, dir.X) * 180.0 / Math.PI;
  Matrix3D tr = Matrix3D.Identity;
  tr.Rotate(new Quaternion(new Vector3D(0, 0, 1), yaw));
  tr.Translate(new Vector3D(start.X, start.Y, start.Z));
  m.Transform(tr);
  m.Finish = material; m.LayerName = "Structure"; m.BimCategory = "Beam";
  m.BimMetadata["Family"] = "WideFlangeBeam";
  m.BimMetadata["Length"] = len.ToString("0.###", CultureInfo.InvariantCulture);
  return m;
 }

 public static Model CreateCurtainWall(Point3D start, Point3D end, double height, int bays = 4, int levels = 2) {
  Vector3D dir = end - start; dir.Z = 0; double len = dir.Length;
  if (len < 0.2 || height < 0.2) throw new Exception("Curtain wall dimensions too small.");
  Model glass = CreateWallFacadeCore(start, end, 0.04, height, "Curtain Glass", "Glass · Clear", "Architecture", "CurtainWall");
  glass.BimMetadata["Bays"] = bays.ToString(CultureInfo.InvariantCulture);
  glass.BimMetadata["VerticalDivisions"] = levels.ToString(CultureInfo.InvariantCulture);
  return glass;
 }

 static Model CreateWallFacadeCore(Point3D start, Point3D end, double thickness, double height, string name, string finish, string layer, string cat) {
  Vector3D dir = end - start; dir.Z = 0; dir.Normalize();
  Vector3D right = new Vector3D(dir.Y, -dir.X, 0) * (thickness * 0.5);
  Model m = Model.Profile(new[] { start - right, end - right, end + right, start + right }, name);
  m.Extrude(0, m.Normal(0).Z < 0 ? -height : height);
  m.Finish = finish; m.Color = Surfaces.DefaultColor(finish); m.LayerName = layer; m.BimCategory = cat;
  return m;
 }
}
}
