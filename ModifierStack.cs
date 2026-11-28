using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media.Media3D;

namespace CadSketch {
public abstract class MeshModifier {
 public string Id = Guid.NewGuid().ToString("N").Substring(0, 8);
 public string Name = "Modifier";
 public bool Enabled = true;
 public abstract Model Apply(Model input);
 public abstract string Describe();
}

public class ExtrudeModifier : MeshModifier {
 public int FaceIndex = 0;
 public double Distance = 1.0;
 public ExtrudeModifier() { Name = "Extrude"; }
 public override Model Apply(Model input) {
  if (input == null || input.Faces.Count == 0 || Math.Abs(Distance) < 1e-6) return input;
  Model m = input.Copy();
  int f = Math.Max(0, Math.Min(m.Faces.Count - 1, FaceIndex));
  try { m.Extrude(f, Distance); } catch { }
  return m;
 }
 public override string Describe() { return "Extrude(face=" + FaceIndex + ", d=" + Distance.ToString("0.##", CultureInfo.InvariantCulture) + ")"; }
}

public class BevelModifier : MeshModifier {
 public double Inset = 0.08;
 public double Height = 0.06;
 public BevelModifier() { Name = "Bevel"; }
 public override Model Apply(Model input) {
  if (input == null || input.Faces.Count == 0 || Inset <= 1e-6) return input;
  Model m = input.Copy();
  int count = m.Faces.Count;
  for (int f = 0; f < count; f++) {
   try {
    m.InsetFace(f, Inset);
    if (Math.Abs(Height) > 1e-6) m.Extrude(f, Height);
   } catch { }
  }
  return m;
 }
 public override string Describe() { return "Bevel(inset=" + Inset.ToString("0.##", CultureInfo.InvariantCulture) + ", h=" + Height.ToString("0.##", CultureInfo.InvariantCulture) + ")"; }
}

public class ArrayModifier : MeshModifier {
 public int Count = 3;
 public double OffsetX = 2.0, OffsetY = 0.0, OffsetZ = 0.0;
 public ArrayModifier() { Name = "Array"; }
 public override Model Apply(Model input) {
  if (input == null || Count <= 1) return input;
  Model res = input.Copy();
  int n = Math.Max(1, Math.Min(50, Count));
  for (int i = 1; i < n; i++) {
   Model copy = input.Copy();
   Matrix3D tr = Matrix3D.Identity;
   tr.Translate(new Vector3D(OffsetX * i, OffsetY * i, OffsetZ * i));
   copy.Transform(tr);
   int off = res.Vertices.Count;
   res.Vertices.AddRange(copy.Vertices);
   foreach (int[] face in copy.Faces) res.Faces.Add(face.Select(v => v + off).ToArray());
   foreach (int[] wire in copy.Wires) res.Wires.Add(wire.Select(v => v + off).ToArray());
  }
  res.InvalidateRegions();
  return res;
 }
 public override string Describe() { return "Array(count=" + Count + ", dx=" + OffsetX.ToString("0.##", CultureInfo.InvariantCulture) + ")"; }
}

public class MirrorModifier : MeshModifier {
 public string Axis = "X";
 public bool KeepOriginal = true;
 public MirrorModifier() { Name = "Mirror"; }
 public override Model Apply(Model input) {
  if (input == null) return input;
  Model mirrored = BlenderTools.Mirror(input, Axis, false);
  if (!KeepOriginal) return mirrored;
  Rect3D b = input.Bounds();
  Matrix3D tr = Matrix3D.Identity;
  if (Axis == "X") tr.Translate(new Vector3D(b.SizeX * 1.05, 0, 0));
  else if (Axis == "Y") tr.Translate(new Vector3D(0, b.SizeY * 1.05, 0));
  else tr.Translate(new Vector3D(0, 0, b.SizeZ * 1.05));
  mirrored.Transform(tr);
  Model combined = input.Copy();
  int off = combined.Vertices.Count;
  combined.Vertices.AddRange(mirrored.Vertices);
  foreach (int[] f in mirrored.Faces) combined.Faces.Add(f.Select(v => v + off).ToArray());
  combined.InvalidateRegions();
  return combined;
 }
 public override string Describe() { return "Mirror(axis=" + Axis + ", keep=" + KeepOriginal + ")"; }
}

public class SubdivideModifier : MeshModifier {
 public int Levels = 1;
 public SubdivideModifier() { Name = "Subdivide"; }
 public override Model Apply(Model input) {
  if (input == null || input.Faces.Count == 0) return input;
  Model m = input.Copy();
  int lv = Math.Max(1, Math.Min(3, Levels));
  for (int i = 0; i < lv; i++) m = BlenderTools.Subdivide(m);
  m.Name = input.Name;
  return m;
 }
 public override string Describe() { return "Subdivide(levels=" + Levels + ")"; }
}

public class ShellModifier : MeshModifier {
 public double Thickness = 0.15;
 public int OpenFace = -1;
 public ShellModifier() { Name = "Shell"; }
 public override Model Apply(Model input) {
  if (input == null || !input.IsClosed() || Thickness <= 1e-6) return input;
  try { return ShellKernel.CreateShell(input, Thickness, OpenFace); } catch { return input; }
 }
 public override string Describe() { return "Shell(t=" + Thickness.ToString("0.##", CultureInfo.InvariantCulture) + ")"; }
}

public class SmoothModifier : MeshModifier {
 public double Angle = 45.0;
 public SmoothModifier() { Name = "Smooth"; }
 public override Model Apply(Model input) {
  if (input == null) return input;
  Model m = input.Copy();
  m.SmoothAngle = Angle;
  return m;
 }
 public override string Describe() { return "Smooth(" + Angle.ToString("0.#", CultureInfo.InvariantCulture) + " deg)"; }
}

public partial class Model {
 public Model BaseSnapshot;
 public readonly List<MeshModifier> Modifiers = new List<MeshModifier>();

 public void AddModifier(MeshModifier mod) {
  if (mod == null) return;
  if (BaseSnapshot == null) BaseSnapshot = CopyGeometrySnapshot();
  Modifiers.Add(mod);
  EvaluateModifiers();
 }

 public Model CopyGeometrySnapshot() {
  Model snap = new Model {
   Name = Name, Finish = Finish, Color = Color, Visible = Visible,
   SmoothAngle = SmoothAngle, TextureSize = TextureSize
  };
  snap.Vertices.AddRange(Vertices);
  foreach (int[] f in Faces) snap.Faces.Add((int[])f.Clone());
  foreach (int[] w in Wires) snap.Wires.Add((int[])w.Clone());
  foreach (var kv in FaceFinishes) snap.FaceFinishes[kv.Key] = kv.Value;
  foreach (var kv in FaceColors) snap.FaceColors[kv.Key] = kv.Value;
  return snap;
 }

 public void EvaluateModifiers() {
  if (BaseSnapshot == null) return;
  Model current = BaseSnapshot.CopyGeometrySnapshot();
  foreach (MeshModifier mod in Modifiers) {
   if (mod != null && mod.Enabled) {
    current = mod.Apply(current);
   }
  }
  Vertices = current.Vertices;
  Faces = current.Faces;
  Wires = current.Wires;
  SmoothAngle = current.SmoothAngle;
  InvalidateRegions();
 }

 public void CollapseModifiers() {
  BaseSnapshot = null;
  Modifiers.Clear();
 }
}
}
