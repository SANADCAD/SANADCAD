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
public static class MeshImport {
 public static List<Model> ImportFile(string path) {
  if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
   throw new Exception("File not found: " + path);
  string ext = Path.GetExtension(path).ToLowerInvariant();
  if (ext == ".stl") return ImportStl(path);
  if (ext == ".obj") return ImportObj(path);
  throw new Exception("Unsupported mesh format: " + ext + ". Supported: .obj, .stl");
 }

 static long VertexKey(Point3D p) {
  long x = (long)Math.Round(p.X * 10000.0);
  long y = (long)Math.Round(p.Y * 10000.0);
  long z = (long)Math.Round(p.Z * 10000.0);
  unchecked {
   long h = 17;
   h = h * 31 + x;
   h = h * 31 + y;
   h = h * 31 + z;
   return h;
  }
 }

 static int AddWeldedVertex(Model m, Dictionary<long, List<int>> map, Point3D p) {
  long key = VertexKey(p);
  List<int> bucket;
  if (map.TryGetValue(key, out bucket)) {
   for (int i = 0; i < bucket.Count; i++) {
    int idx = bucket[i];
    if ((m.Vertices[idx] - p).Length < 1e-4) return idx;
   }
  } else {
   bucket = new List<int>();
   map[key] = bucket;
  }
  int newIdx = m.Vertices.Count;
  m.Vertices.Add(p);
  bucket.Add(newIdx);
  return newIdx;
 }

 public static List<Model> ImportStl(string path) {
  byte[] bytes = File.ReadAllBytes(path);
  string name = Path.GetFileNameWithoutExtension(path);
  if (bytes.Length < 84) throw new Exception("Invalid STL file (too small).");

  bool looksAscii = false;
  if (bytes.Length >= 5 && Encoding.ASCII.GetString(bytes, 0, 5).Equals("solid", StringComparison.OrdinalIgnoreCase)) {
   uint triCount = BitConverter.ToUInt32(bytes, 80);
   long expectedBinaryLen = 84L + (long)triCount * 50L;
   if (expectedBinaryLen != bytes.Length) looksAscii = true;
  }

  Model m = new Model { Name = name, Color = Color.FromRgb(198, 206, 214), Finish = "Paint", SmoothAngle = 35 };
  Dictionary<long, List<int>> map = new Dictionary<long, List<int>>();

  if (looksAscii) {
   string[] lines = File.ReadAllLines(path);
   List<Point3D> tri = new List<Point3D>(3);
   foreach (string raw in lines) {
    string line = raw.Trim();
    if (line.StartsWith("vertex ", StringComparison.OrdinalIgnoreCase)) {
     string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
     if (parts.Length >= 4) {
      double x = double.Parse(parts[1], CultureInfo.InvariantCulture);
      double y = double.Parse(parts[2], CultureInfo.InvariantCulture);
      double z = double.Parse(parts[3], CultureInfo.InvariantCulture);
      tri.Add(new Point3D(x, y, z));
      if (tri.Count == 3) {
       int i0 = AddWeldedVertex(m, map, tri[0]);
       int i1 = AddWeldedVertex(m, map, tri[1]);
       int i2 = AddWeldedVertex(m, map, tri[2]);
       if (i0 != i1 && i1 != i2 && i2 != i0) m.Faces.Add(new[] { i0, i1, i2 });
       tri.Clear();
      }
     }
    }
   }
  } else {
   using (MemoryStream ms = new MemoryStream(bytes))
   using (BinaryReader br = new BinaryReader(ms)) {
    br.ReadBytes(80);
    uint count = br.ReadUInt32();
    for (uint t = 0; t < count; t++) {
     if (ms.Position + 50 > ms.Length) break;
     br.ReadSingle(); br.ReadSingle(); br.ReadSingle(); // normal
     Point3D p0 = new Point3D(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
     Point3D p1 = new Point3D(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
     Point3D p2 = new Point3D(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
     br.ReadUInt16(); // attribute byte count
     int i0 = AddWeldedVertex(m, map, p0);
     int i1 = AddWeldedVertex(m, map, p1);
     int i2 = AddWeldedVertex(m, map, p2);
     if (i0 != i1 && i1 != i2 && i2 != i0) m.Faces.Add(new[] { i0, i1, i2 });
    }
   }
  }

  if (m.Faces.Count == 0) throw new Exception("No triangles found in STL file.");
  m.InvalidateRegions();
  return new List<Model> { m };
 }

 public static List<Model> ImportObj(string path) {
  string[] lines = File.ReadAllLines(path);
  List<Point3D> globalVerts = new List<Point3D>();
  List<Model> models = new List<Model>();
  string baseName = Path.GetFileNameWithoutExtension(path);
  Model current = new Model { Name = baseName, Color = Color.FromRgb(198, 206, 214), Finish = "Paint", SmoothAngle = 35 };
  Dictionary<int, int> localMap = new Dictionary<int, int>();

  Action flushCurrent = () => {
   if (current.Faces.Count > 0) {
    current.InvalidateRegions();
    models.Add(current);
   }
  };

  foreach (string raw in lines) {
   string line = raw.Trim();
   if (line.Length == 0 || line.StartsWith("#")) continue;
   string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
   if (parts.Length == 0) continue;
   string cmd = parts[0];
   if (cmd == "v" && parts.Length >= 4) {
    double x = double.Parse(parts[1], CultureInfo.InvariantCulture);
    double y = double.Parse(parts[2], CultureInfo.InvariantCulture);
    double z = double.Parse(parts[3], CultureInfo.InvariantCulture);
    globalVerts.Add(new Point3D(x, y, z));
   } else if ((cmd == "o" || cmd == "g") && parts.Length >= 2) {
    string gname = string.Join(" ", parts.Skip(1).ToArray()).Trim();
    if (current.Faces.Count > 0) {
     flushCurrent();
     current = new Model { Name = gname.Length > 0 ? gname : baseName, Color = Color.FromRgb(198, 206, 214), Finish = "Paint", SmoothAngle = 35 };
     localMap = new Dictionary<int, int>();
    } else if (gname.Length > 0) {
     current.Name = gname;
    }
   } else if (cmd == "f" && parts.Length >= 4) {
    List<int> faceIdx = new List<int>();
    for (int i = 1; i < parts.Length; i++) {
     string tok = parts[i].Split('/')[0];
     int rawIdx;
     if (!int.TryParse(tok, NumberStyles.Integer, CultureInfo.InvariantCulture, out rawIdx)) continue;
     int gIdx = rawIdx > 0 ? rawIdx - 1 : globalVerts.Count + rawIdx;
     if (gIdx < 0 || gIdx >= globalVerts.Count) continue;
     int lIdx;
     if (!localMap.TryGetValue(gIdx, out lIdx)) {
      lIdx = current.Vertices.Count;
      current.Vertices.Add(globalVerts[gIdx]);
      localMap[gIdx] = lIdx;
     }
     if (faceIdx.Count == 0 || faceIdx[faceIdx.Count - 1] != lIdx) faceIdx.Add(lIdx);
    }
    if (faceIdx.Count >= 3) {
     int[] distinct = faceIdx.Distinct().ToArray();
     if (distinct.Length >= 3) current.Faces.Add(distinct);
    }
   }
  }
  flushCurrent();
  if (models.Count == 0) throw new Exception("No valid faces found in OBJ file.");
  return models;
 }
}

public partial class Workspace {
 List<Model> TargetModels() {
  List<Model> list = selection.Where(c => c.Model != null).Select(c => c.Model).Distinct().ToList();
  if (list.Count == 0 && Selected >= 0 && Selected < Scene.Items.Count) list.Add(Scene.Items[Selected]);
  return list;
 }

 void EnsureUnlocked(IEnumerable<Model> models) {
  foreach (Model m in models) {
   if (m.Locked || Scene.Graph.IsEffectivelyLocked(m))
    throw new Exception("'" + m.Name + "' is locked. Unlock it first before modifying or deleting.");
  }
 }

 public void SetExtendedView(string name) {
  switch (name) {
   case "Back": Perspective = false; Yaw = 90; Pitch = 0; Camera(); Rebuild(); break;
   case "Left": Perspective = false; Yaw = 180; Pitch = 0; Camera(); Rebuild(); break;
   case "Bottom": Perspective = false; Yaw = -90; Pitch = -90; Camera(); Rebuild(); break;
   default: SetView(name); break;
  }
 }

 public void ZoomSelected() {
  List<Model> targets = TargetModels();
  if (targets.Count == 0) { Fit(); return; }
  Rect3D box = Rect3D.Empty;
  if (targets.Count == 1 && Face >= 0 && Face < targets[0].Faces.Count) {
   Model m = targets[0];
   foreach (int vi in m.Faces[Face]) {
    Point3D p = m.Vertices[vi];
    Rect3D r = new Rect3D(p, new Size3D(0, 0, 0));
    box = box.IsEmpty ? r : Rect3D.Union(box, r);
   }
  } else {
   foreach (Model m in targets) {
    Rect3D b = m.Bounds();
    if (!b.IsEmpty) box = box.IsEmpty ? b : Rect3D.Union(box, b);
   }
  }
  if (box.IsEmpty) { Fit(); return; }
  Target = Geometry.Center(box);
  double diag = Math.Sqrt(box.SizeX * box.SizeX + box.SizeY * box.SizeY + box.SizeZ * box.SizeZ);
  WidthWorld = Math.Max(0.25, diag * 2.1);
  Camera();
  Rebuild();
  Report("Zoomed to selection.");
 }

 public void IsolateSelected() {
  List<Model> targets = TargetModels();
  if (targets.Count == 0) throw new Exception("Select at least one object to isolate.");
  Scene.Checkpoint();
  HashSet<Model> keep = new HashSet<Model>(targets);
  int hiddenCount = 0;
  foreach (Model m in Scene.Items) {
   bool v = keep.Contains(m);
   if (m.Visible != v) { m.Visible = v; if (!v) hiddenCount++; }
  }
  Scene.Notify();
  ZoomSelected();
  Report("Isolated " + targets.Count + " object(s) (" + hiddenCount + " hidden).");
 }

 public void ShowAllObjects() {
  int objCount = Scene.Items.Count(m => !m.Visible);
  int faceCount = Scene.Items.Sum(m => m.HiddenFaces != null ? m.HiddenFaces.Count : 0);
  if (objCount == 0 && faceCount == 0) { Report("All objects and faces are already visible."); return; }
  Scene.Checkpoint();
  foreach (Model m in Scene.Items) { m.Visible = true; if (m.HiddenFaces != null) m.HiddenFaces.Clear(); }
  Scene.Notify();
  Report("Shown all hidden objects (" + objCount + ") and faces (" + faceCount + ").");
 }

 public void InvertSelection() {
  HashSet<Model> current = new HashSet<Model>(TargetModels());
  selection.Clear();
  int firstIdx = -1;
  for (int i = 0; i < Scene.Items.Count; i++) {
   Model m = Scene.Items[i];
   if (!m.Visible || current.Contains(m)) continue;
   if (firstIdx < 0) firstIdx = i;
   selection.Add(new ComponentSelection { Model = m, Face = -1 });
  }
  Selected = firstIdx;
  Face = -1;
  Rebuild();
  if (SelectionChanged != null) SelectionChanged();
  Report("Inverted selection (" + selection.Count + " object(s)).");
 }

 public void SelectSameGroup() {
  if (Selected < 0 || Selected >= Scene.Items.Count) throw new Exception("Select an object first.");
  string gid = Scene.Items[Selected].GroupId;
  if (string.IsNullOrEmpty(gid)) throw new Exception("Selected object is not inside a Group.");
  selection.Clear();
  for (int i = 0; i < Scene.Items.Count; i++) {
   Model m = Scene.Items[i];
   if (m.Visible && m.GroupId == gid) selection.Add(new ComponentSelection { Model = m, Face = -1 });
  }
  Rebuild();
  if (SelectionChanged != null) SelectionChanged();
  Report("Selected all " + selection.Count + " object(s) in Group.");
 }

 public void ToggleLockSelected() {
  List<Model> targets = TargetModels();
  if (targets.Count == 0) throw new Exception("Select an object first.");
  bool newLocked = !targets[0].Locked;
  Scene.Checkpoint();
  foreach (Model m in targets) m.Locked = newLocked;
  Scene.Notify();
  Report((newLocked ? "Locked " : "Unlocked ") + targets.Count + " object(s).");
 }

 public void DropToGround() {
  List<Model> targets = TargetModels();
  if (targets.Count == 0) throw new Exception("Select at least one object.");
  EnsureUnlocked(targets);
  Scene.Checkpoint();
  if (targets.Count == 1) {
   HashSet<int> subV = SubMoveVertices(targets[0]);
   if (subV != null) {
    double minZ = double.MaxValue;
    foreach (int vi in subV) if (targets[0].Vertices[vi].Z < minZ) minZ = targets[0].Vertices[vi].Z;
    if (minZ < double.MaxValue) {
     Vector3D dz = new Vector3D(0, 0, -minZ);
     foreach (int vi in subV) targets[0].Vertices[vi] = targets[0].Vertices[vi] + dz;
     targets[0].InvalidateRegions();
     Scene.Notify();
     Report("Dropped selected part to Z = 0.");
     return;
    }
   }
  }
  foreach (Model m in targets) {
   Rect3D b = m.Bounds();
   if (b.IsEmpty) continue;
   Matrix3D tr = Matrix3D.Identity;
   tr.Translate(new Vector3D(0, 0, -b.Z));
   m.Transform(tr);
  }
  Scene.Notify();
  Report("Dropped " + targets.Count + " object(s) to Z = 0.");
 }

 public void CenterAtOrigin() {
  List<Model> targets = TargetModels();
  if (targets.Count == 0) throw new Exception("Select at least one object.");
  EnsureUnlocked(targets);
  if (targets.Count == 1) {
   HashSet<int> subV = SubMoveVertices(targets[0]);
   if (subV != null) {
    Rect3D sb = Rect3D.Empty;
    foreach (int vi in subV) { Rect3D r = new Rect3D(targets[0].Vertices[vi], new Size3D(0, 0, 0)); sb = sb.IsEmpty ? r : Rect3D.Union(sb, r); }
    if (!sb.IsEmpty) {
     Point3D sc = Geometry.Center(sb);
     Vector3D d = new Vector3D(-sc.X, -sc.Y, -sb.Z);
     Scene.Checkpoint();
     foreach (int vi in subV) targets[0].Vertices[vi] = targets[0].Vertices[vi] + d;
     targets[0].InvalidateRegions();
     Scene.Notify();
     Report("Centered selected part at Origin (0, 0, 0).");
     return;
    }
   }
  }
  Rect3D all = Rect3D.Empty;
  foreach (Model m in targets) {
   Rect3D b = m.Bounds();
   if (!b.IsEmpty) all = all.IsEmpty ? b : Rect3D.Union(all, b);
  }
  if (all.IsEmpty) return;
  Point3D c = Geometry.Center(all);
  Scene.Checkpoint();
  Matrix3D tr = Matrix3D.Identity;
  tr.Translate(new Vector3D(-c.X, -c.Y, -all.Z));
  foreach (Model m in targets) m.Transform(tr);
  Scene.Notify();
  Report("Centered " + targets.Count + " object(s) at Origin (0, 0, 0).");
 }

 public void TransformExact(double dx, double dy, double dz, double rx, double ry, double rz, double sx, double sy, double sz) {
  List<Model> targets = TargetModels();
  if (targets.Count == 0) throw new Exception("Select at least one object.");
  EnsureUnlocked(targets);
  if (Math.Abs(sx) < 1e-6 || Math.Abs(sy) < 1e-6 || Math.Abs(sz) < 1e-6)
   throw new Exception("Scale factors must be non-zero.");
  HashSet<int> singleSub = targets.Count == 1 ? SubMoveVertices(targets[0]) : null;
  Point3D pivot;
  if (singleSub != null) {
   pivot = SubBoundsCenter(targets[0], singleSub);
  } else {
   Rect3D all = Rect3D.Empty;
   foreach (Model m in targets) {
    Rect3D b = m.Bounds();
    if (!b.IsEmpty) all = all.IsEmpty ? b : Rect3D.Union(all, b);
   }
   pivot = all.IsEmpty ? new Point3D() : Geometry.Center(all);
  }
  Matrix3D mat = Matrix3D.Identity;
  mat.Translate(new Vector3D(-pivot.X, -pivot.Y, -pivot.Z));
  mat.Scale(new Vector3D(sx, sy, sz));
  if (Math.Abs(rx) > 1e-9) mat.Rotate(new Quaternion(new Vector3D(1, 0, 0), rx));
  if (Math.Abs(ry) > 1e-9) mat.Rotate(new Quaternion(new Vector3D(0, 1, 0), ry));
  if (Math.Abs(rz) > 1e-9) mat.Rotate(new Quaternion(new Vector3D(0, 0, 1), rz));
  mat.Translate(new Vector3D(pivot.X + dx, pivot.Y + dy, pivot.Z + dz));

  bool flipWinding = (sx * sy * sz) < 0;
  Scene.Checkpoint();
  if (singleSub != null) {
   Model m = targets[0];
   foreach (int vi in singleSub) m.Vertices[vi] = mat.Transform(m.Vertices[vi]);
   if (flipWinding) foreach (int[] f in m.Faces) if (f.All(singleSub.Contains)) Array.Reverse(f);
   m.InvalidateRegions();
   Scene.Notify();
   Report("Applied exact 3D transform to selected part only.");
   return;
  }
  foreach (Model m in targets) {
   m.Transform(mat);
   if (flipWinding) foreach (int[] f in m.Faces) Array.Reverse(f);
  }
  Scene.Notify();
  Report("Applied exact 3D transform to " + targets.Count + " object(s).");
 }

 public void MirrorAxis(string axis) {
  List<Model> targets = TargetModels();
  if (targets.Count == 0) throw new Exception("Select at least one object.");
  EnsureUnlocked(targets);
  double sx = axis == "X" ? -1 : 1;
  double sy = axis == "Y" ? -1 : 1;
  double sz = axis == "Z" ? -1 : 1;
  TransformExact(0, 0, 0, 0, 0, 0, sx, sy, sz);
  Report("Mirrored " + targets.Count + " object(s) across " + axis + ".");
 }

 public void AlignSelected(string axis, string mode) {
  List<Model> targets = TargetModels();
  if (targets.Count < 2) throw new Exception("Select at least 2 objects (Ctrl+Click or Box Select) to align.");
  EnsureUnlocked(targets);
  Rect3D all = Rect3D.Empty;
  foreach (Model m in targets) {
   Rect3D b = m.Bounds();
   if (!b.IsEmpty) all = all.IsEmpty ? b : Rect3D.Union(all, b);
  }
  if (all.IsEmpty) return;
  Scene.Checkpoint();
  if (mode == "Stack") {
   double cursor = axis == "X" ? all.X : (axis == "Y" ? all.Y : all.Z);
   foreach (Model m in targets) {
    Rect3D b = m.Bounds();
    if (b.IsEmpty) continue;
    double curMin = axis == "X" ? b.X : (axis == "Y" ? b.Y : b.Z);
    double size = axis == "X" ? b.SizeX : (axis == "Y" ? b.SizeY : b.SizeZ);
    double delta = cursor - curMin;
    Matrix3D tr = Matrix3D.Identity;
    tr.Translate(new Vector3D(axis == "X" ? delta : 0, axis == "Y" ? delta : 0, axis == "Z" ? delta : 0));
    m.Transform(tr);
    cursor += size;
   }
  } else {
   double targetVal = 0;
   if (axis == "X") targetVal = mode == "Min" ? all.X : (mode == "Max" ? all.X + all.SizeX : all.X + all.SizeX * 0.5);
   else if (axis == "Y") targetVal = mode == "Min" ? all.Y : (mode == "Max" ? all.Y + all.SizeY : all.Y + all.SizeY * 0.5);
   else targetVal = mode == "Min" ? all.Z : (mode == "Max" ? all.Z + all.SizeZ : all.Z + all.SizeZ * 0.5);

   foreach (Model m in targets) {
    Rect3D b = m.Bounds();
    if (b.IsEmpty) continue;
    double curVal = 0;
    if (axis == "X") curVal = mode == "Min" ? b.X : (mode == "Max" ? b.X + b.SizeX : b.X + b.SizeX * 0.5);
    else if (axis == "Y") curVal = mode == "Min" ? b.Y : (mode == "Max" ? b.Y + b.SizeY : b.Y + b.SizeY * 0.5);
    else curVal = mode == "Min" ? b.Z : (mode == "Max" ? b.Z + b.SizeZ : b.Z + b.SizeZ * 0.5);
    double delta = targetVal - curVal;
    Matrix3D tr = Matrix3D.Identity;
    tr.Translate(new Vector3D(axis == "X" ? delta : 0, axis == "Y" ? delta : 0, axis == "Z" ? delta : 0));
    m.Transform(tr);
   }
  }
  Scene.Notify();
  Report("Aligned " + targets.Count + " objects (" + axis + " · " + mode + ").");
 }
}
}
