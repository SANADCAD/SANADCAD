using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
public class ParametricSpec {
 public string Kind = ""; // Box, Cylinder, Sphere, RoundedBox, Cone, Torus, Wall, Slab, Stair, Roof
 public Point3D Origin = new Point3D();
 public Dictionary<string, double> Params = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
 public Dictionary<string, string> Formulas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

 public double Get(string key, double fallback) {
  double v;
  return Params.TryGetValue(key, out v) ? v : fallback;
 }
 public void Set(string key, double value) {
  Params[key] = value;
  EvaluateFormulas();
 }
 public void SetFormula(string key, string expression) {
  Formulas[key] = expression ?? "";
  EvaluateFormulas();
 }
 // Evaluates dependent parametric formulas (e.g. Height = Width * 0.5 + 0.4) up to 4 dependency passes
 public void EvaluateFormulas() {
  if (Formulas == null || Formulas.Count == 0) return;
  for (int pass = 0; pass < 4; pass++) {
   foreach (var kv in Formulas) {
    if (string.IsNullOrWhiteSpace(kv.Value)) continue;
    double val;
    if (ParametricExpressionEngine.TryEvaluate(kv.Value, Params, out val) && !double.IsNaN(val) && !double.IsInfinity(val)) {
     Params[kv.Key] = val;
    }
   }
  }
 }
}

// P1 #9: Pure C# 5.0 Recursive-Descent Parametric Formula Evaluator (+, -, *, /, parentheses, named variables)
public static class ParametricExpressionEngine {
 public static bool TryEvaluate(string expr, IDictionary<string, double> vars, out double result) {
  result = 0;
  if (string.IsNullOrWhiteSpace(expr)) return false;
  try {
   int pos = 0;
   result = ParseAddSub(expr, ref pos, vars);
   SkipWs(expr, ref pos);
   return pos == expr.Length && !double.IsNaN(result) && !double.IsInfinity(result);
  } catch { return false; }
 }
 static void SkipWs(string s, ref int p) { while (p < s.Length && char.IsWhiteSpace(s[p])) p++; }
 static double ParseAddSub(string s, ref int p, IDictionary<string, double> vars) {
  double v = ParseMulDiv(s, ref p, vars);
  while (true) {
   SkipWs(s, ref p);
   if (p >= s.Length) break;
   char c = s[p];
   if (c == '+') { p++; v += ParseMulDiv(s, ref p, vars); }
   else if (c == '-') { p++; v -= ParseMulDiv(s, ref p, vars); }
   else break;
  }
  return v;
 }
 static double ParseMulDiv(string s, ref int p, IDictionary<string, double> vars) {
  double v = ParseUnary(s, ref p, vars);
  while (true) {
   SkipWs(s, ref p);
   if (p >= s.Length) break;
   char c = s[p];
   if (c == '*') { p++; v *= ParseUnary(s, ref p, vars); }
   else if (c == '/') { p++; double d = ParseUnary(s, ref p, vars); if (Math.Abs(d) < 1e-12) throw new DivideByZeroException(); v /= d; }
   else break;
  }
  return v;
 }
 static double ParseUnary(string s, ref int p, IDictionary<string, double> vars) {
  SkipWs(s, ref p);
  if (p < s.Length && s[p] == '-') { p++; return -ParseUnary(s, ref p, vars); }
  if (p < s.Length && s[p] == '+') { p++; return ParseUnary(s, ref p, vars); }
  return ParsePrimary(s, ref p, vars);
 }
 static double ParsePrimary(string s, ref int p, IDictionary<string, double> vars) {
  SkipWs(s, ref p);
  if (p >= s.Length) throw new FormatException();
  if (s[p] == '(') {
   p++;
   double v = ParseAddSub(s, ref p, vars);
   SkipWs(s, ref p);
   if (p >= s.Length || s[p] != ')') throw new FormatException();
   p++;
   return v;
  }
  if (char.IsDigit(s[p]) || s[p] == '.') {
   int start = p;
   while (p < s.Length && (char.IsDigit(s[p]) || s[p] == '.')) p++;
   return double.Parse(s.Substring(start, p - start), System.Globalization.CultureInfo.InvariantCulture);
  }
  if (char.IsLetter(s[p]) || s[p] == '_') {
   int start = p;
   while (p < s.Length && (char.IsLetterOrDigit(s[p]) || s[p] == '_')) p++;
   string ident = s.Substring(start, p - start);
   double val;
   if (vars != null && vars.TryGetValue(ident, out val)) return val;
   throw new KeyNotFoundException("Unknown parameter: " + ident);
  }
  throw new FormatException();
 }
}

// P1 #9: Persistent Parametric Feature History Tree Node (Suppressible & Non-Destructive!)
public class ParametricFeatureNode {
 public string Id = "FEAT-" + Guid.NewGuid().ToString("N").Substring(0, 6);
 public string Kind = "Fillet"; // Fillet, Chamfer, Shell, ExtrudeTop, SolveConstraints
 public bool Enabled = true;
 public Dictionary<string, double> Params = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
 public Dictionary<string, string> Formulas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}

public partial class Model {
 public ParametricSpec Parametric;
 public List<SketchGeometricConstraint> PersistentConstraints = new List<SketchGeometricConstraint>();
 public List<ParametricFeatureNode> FeatureHistory = new List<ParametricFeatureNode>();

 public void UpdateParametric(string key, double value) {
  if (Parametric == null) throw new Exception("This object does not have parametric dimensions.");
  Parametric.Set(key, value);
  RegenerateParametric();
 }

 public void RegenerateParametric() {
  if (Parametric == null) return;
  Parametric.EvaluateFormulas();
  Model rebuilt = null;
  Point3D o = Parametric.Origin;
  string k = Parametric.Kind;
  if (k == "Box") {
   rebuilt = ModelIO.Box(Name, o.X, o.Y, o.Z, Parametric.Get("Width", 2), Parametric.Get("Depth", 2), Parametric.Get("Height", 2), Color);
  } else if (k == "Cylinder") {
   rebuilt = Shapes.Cylinder(o, Parametric.Get("Radius", 1), Parametric.Get("Height", 2), (int)Math.Round(Parametric.Get("Segments", 48)));
  } else if (k == "Sphere") {
   double r = Parametric.Get("Radius", 1);
   rebuilt = Shapes.Sphere(o + new Vector3D(0, 0, r), r, (int)Math.Round(Parametric.Get("Segments", 48)));
  } else if (k == "Cone") {
   rebuilt = Shapes.Cone(o, Parametric.Get("Radius", 1), Parametric.Get("Height", 2), (int)Math.Round(Parametric.Get("Segments", 48)));
  } else if (k == "RoundedBox") {
   double h = Parametric.Get("Height", 2);
   rebuilt = Shapes.RoundedBox(o + new Vector3D(0, 0, h * 0.5), Parametric.Get("Width", 2), Parametric.Get("Depth", 2), h, Parametric.Get("CornerRadius", 0.2), 16);
  } else if (k == "Torus") {
   double tr = Parametric.Get("TubeRadius", 0.25);
   rebuilt = Shapes.Torus(o + new Vector3D(0, 0, tr), Parametric.Get("MajorRadius", 1), tr, (int)Math.Round(Parametric.Get("Segments", 48)));
  } else if (k == "Wall") {
   rebuilt = BimArchitecture.CreateWall(o, o + new Vector3D(Parametric.Get("Length", 4), 0, 0), Parametric.Get("Thickness", 0.2), Parametric.Get("Height", 3));
  } else if (k == "Slab") {
   rebuilt = BimArchitecture.CreateFloorSlab(o, Parametric.Get("Width", 5), Parametric.Get("Depth", 4), Parametric.Get("Thickness", 0.25));
  } else if (k == "Stair") {
   rebuilt = BimArchitecture.CreateStaircase(o, Parametric.Get("Width", 1.2), Parametric.Get("StepRise", 0.18), Parametric.Get("StepRun", 0.28), (int)Math.Round(Parametric.Get("Steps", 10)));
  } else if (k == "Roof") {
   rebuilt = BimArchitecture.CreateGableRoof(o, Parametric.Get("Width", 5), Parametric.Get("Depth", 4), Parametric.Get("PitchDeg", 25), Parametric.Get("Overhang", 0.3));
  }
  if (rebuilt != null) {
   // Apply Persistent Sketch Constraints if attached
   if (PersistentConstraints != null && PersistentConstraints.Count > 0) {
    SketchConstraintSolver.Solve(rebuilt, PersistentConstraints, 80);
   }
   // Replay enabled FeatureHistory nodes non-destructively (with formula evaluation against Parametric.Params!)
   if (FeatureHistory != null && FeatureHistory.Count > 0) {
    foreach (ParametricFeatureNode feat in FeatureHistory) {
     if (feat == null || !feat.Enabled) continue;
     foreach (var fkv in feat.Formulas) {
      double fv;
      if (ParametricExpressionEngine.TryEvaluate(fkv.Value, Parametric.Params, out fv)) feat.Params[fkv.Key] = fv;
     }
     if (feat.Kind == "Chamfer" || feat.Kind == "Fillet") {
      double rad; if (!feat.Params.TryGetValue("Radius", out rad)) rad = 0.15;
      double segD; int segs = feat.Params.TryGetValue("Segments", out segD) ? (int)Math.Round(segD) : (feat.Kind == "Chamfer" ? 1 : 3);
      Model prev = rebuilt;
      rebuilt = SolidEdgeFillet.ApplySolidFilletOrChamfer(rebuilt, -1, rad, segs, feat.Kind == "Chamfer");
      List<string> broken;
      rebuilt.PropagatePersistentTopologyFrom(prev, out broken);
     } else if (feat.Kind == "Shell") {
      double thk; if (!feat.Params.TryGetValue("Thickness", out thk)) thk = 0.1;
      Model sh = ShellKernel.CreateShell(rebuilt, thk, -1);
      if (sh != null && sh.Faces.Count > 0) rebuilt = sh;
     }
    }
   }
   Vertices = rebuilt.Vertices;
   Faces = rebuilt.Faces;
   Wires = rebuilt.Wires;
   SmoothAngle = rebuilt.SmoothAngle;
   if (rebuilt.FaceIds != null && rebuilt.FaceIds.Count > 0) FaceIds = rebuilt.FaceIds;
   if (BaseSnapshot != null) BaseSnapshot = CopyGeometrySnapshot();
   if (Modifiers != null && Modifiers.Count > 0) EvaluateModifiers();
   TouchGeometry();
   InvalidateRegions();
  }
 }
}

public enum ConstraintKind { Horizontal, Vertical, Parallel, Perpendicular, EqualLength, FixedLength }

public class SketchConstraint {
 public ConstraintKind Kind;
 public int A0, A1; // First segment vertex indices
 public int B0, B1; // Second segment vertex indices (for Parallel, Perpendicular, EqualLength)
 public double Value; // Target length for FixedLength
}

public static class ConstraintSolver {
 public static void Solve(IList<Point3D> points, IList<SketchConstraint> constraints, int iterations = 40) {
  if (points == null || constraints == null || constraints.Count == 0) return;
  for (int iter = 0; iter < iterations; iter++) {
   foreach (SketchConstraint c in constraints) {
    if (c.A0 < 0 || c.A1 < 0 || c.A0 >= points.Count || c.A1 >= points.Count) continue;
    Point3D p0 = points[c.A0], p1 = points[c.A1];
    if (c.Kind == ConstraintKind.Horizontal) {
     double midY = (p0.Y + p1.Y) * 0.5;
     double midZ = (p0.Z + p1.Z) * 0.5;
     points[c.A0] = new Point3D(p0.X, midY, midZ);
     points[c.A1] = new Point3D(p1.X, midY, midZ);
    } else if (c.Kind == ConstraintKind.Vertical) {
     double midX = (p0.X + p1.X) * 0.5;
     double midZ = (p0.Z + p1.Z) * 0.5;
     points[c.A0] = new Point3D(midX, p0.Y, midZ);
     points[c.A1] = new Point3D(midX, p1.Y, midZ);
    } else if (c.Kind == ConstraintKind.FixedLength && c.Value > 1e-6) {
     Vector3D d = p1 - p0;
     double len = d.Length;
     if (len > 1e-8) {
      Vector3D adj = d / len * ((len - c.Value) * 0.5);
      points[c.A0] = p0 + adj;
      points[c.A1] = p1 - adj;
     }
    } else if (c.Kind == ConstraintKind.EqualLength || c.Kind == ConstraintKind.Parallel || c.Kind == ConstraintKind.Perpendicular) {
     if (c.B0 < 0 || c.B1 < 0 || c.B0 >= points.Count || c.B1 >= points.Count) continue;
     Point3D q0 = points[c.B0], q1 = points[c.B1];
     Vector3D u = p1 - p0, v = q1 - q0;
     double lu = u.Length, lv = v.Length;
     if (lu < 1e-8 || lv < 1e-8) continue;
     if (c.Kind == ConstraintKind.EqualLength) {
      double target = (lu + lv) * 0.5;
      Vector3D au = (u / lu) * ((lu - target) * 0.25);
      Vector3D av = (v / lv) * ((lv - target) * 0.25);
      points[c.A0] = p0 + au; points[c.A1] = p1 - au;
      points[c.B0] = q0 + av; points[c.B1] = q1 - av;
     } else if (c.Kind == ConstraintKind.Parallel) {
      Vector3D du = u / lu, dv = v / lv;
      if (Vector3D.DotProduct(du, dv) < 0) dv = -dv;
      Vector3D avg = du + dv;
      if (avg.Length > 1e-8) {
       avg.Normalize();
       Point3D midB = q0 + v * 0.5;
       double sign = Vector3D.DotProduct(v, avg) >= 0 ? 1 : -1;
       points[c.B0] = midB - avg * (lv * 0.5 * sign);
       points[c.B1] = midB + avg * (lv * 0.5 * sign);
      }
     } else if (c.Kind == ConstraintKind.Perpendicular) {
      Vector3D du = u / lu;
      Vector3D perp = new Vector3D(-du.Y, du.X, 0);
      if (perp.Length < 1e-8) perp = new Vector3D(0, -du.Z, du.Y);
      perp.Normalize();
      if (Vector3D.DotProduct(v, perp) < 0) perp = -perp;
      Point3D midB = q0 + v * 0.5;
      points[c.B0] = midB - perp * (lv * 0.5);
      points[c.B1] = midB + perp * (lv * 0.5);
     }
    }
   }
  }
 }
}

// Item 10: Procedural Geometry Nodes DAG (Non-Destructive Composable Modeling Graph)
public abstract class GeometryNode {
 public string Id = Guid.NewGuid().ToString("N").Substring(0, 8);
 public string Name = "Node";
 public bool Enabled = true;
 public readonly List<GeometryNode> Inputs = new List<GeometryNode>();
 public abstract Model Evaluate(Dictionary<string, Model> cache);
}

public sealed class PrimitiveBoxNode : GeometryNode {
 public double Width = 2, Depth = 2, Height = 2;
 public Point3D Origin;
 public PrimitiveBoxNode() { Name = "Box"; }
 public override Model Evaluate(Dictionary<string, Model> cache) {
  Model m = ModelIO.Box(Name, Origin.X, Origin.Y, Origin.Z, Width, Depth, Height, System.Windows.Media.Colors.LightSteelBlue);
  return m;
 }
}

public sealed class TransformNode : GeometryNode {
 public Vector3D Translate, RotateEulerDeg;
 public double UniformScale = 1.0;
 public TransformNode() { Name = "Transform"; }
 public override Model Evaluate(Dictionary<string, Model> cache) {
  if (Inputs.Count == 0 || Inputs[0] == null) return new Model { Name = Name };
  Model src = Inputs[0].Evaluate(cache);
  if (!Enabled) return src;
  Model m = src.Copy();
  Matrix3D tr = Matrix3D.Identity;
  if (Math.Abs(UniformScale - 1.0) > 1e-6) tr.Scale(new Vector3D(UniformScale, UniformScale, UniformScale));
  if (Math.Abs(RotateEulerDeg.Z) > 1e-6) tr.Rotate(new Quaternion(new Vector3D(0, 0, 1), RotateEulerDeg.Z));
  if (Translate.LengthSquared > 1e-12) tr.Translate(Translate);
  m.Transform(tr);
  return m;
 }
}

public sealed class ArrayNode : GeometryNode {
 public int Count = 3;
 public Vector3D Step = new Vector3D(3, 0, 0);
 public ArrayNode() { Name = "Array"; }
 public override Model Evaluate(Dictionary<string, Model> cache) {
  if (Inputs.Count == 0 || Inputs[0] == null) return new Model { Name = Name };
  Model baseM = Inputs[0].Evaluate(cache);
  if (!Enabled || Count <= 1) return baseM;
  var mod = new ArrayModifier { Count = Count, OffsetX = Step.X, OffsetY = Step.Y, OffsetZ = Step.Z };
  return mod.Apply(baseM);
 }
}

public sealed class FilletNode : GeometryNode {
 public double Radius = 0.15;
 public bool Chamfer = false;
 public FilletNode() { Name = "Fillet"; }
 public override Model Evaluate(Dictionary<string, Model> cache) {
  if (Inputs.Count == 0 || Inputs[0] == null) return new Model { Name = Name };
  Model src = Inputs[0].Evaluate(cache);
  if (!Enabled) return src;
  return SolidEdgeFillet.ApplySolidFilletOrChamfer(src, -1, Radius, Chamfer ? 1 : 3, Chamfer);
 }
}

public sealed class GeometryNodeGraph {
 public string Name = "ProceduralPart";
 public GeometryNode OutputNode;
 public Model Evaluate() {
  if (OutputNode == null) return null;
  var cache = new Dictionary<string, Model>();
  Model res = OutputNode.Evaluate(cache);
  if (res != null) res.Name = Name;
  return res;
 }
}
}
