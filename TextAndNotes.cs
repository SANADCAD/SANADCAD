using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
public class SceneNote {
 public string Id = Guid.NewGuid().ToString("N").Substring(0, 8);
 public string Text = "";
 public Point3D Anchor = new Point3D();
 public string FontFamily = "Segoe UI";
 public double FontSize = 13;
 public bool Bold = false;
 public bool Italic = false;
 public Color Color = Color.FromRgb(24, 38, 52);
 public bool Visible = true;
}

public partial class Scene {
 public readonly List<SceneNote> Notes = new List<SceneNote>();
}

public static class Text3DBuilder {
 public static bool ContainsArabic(string text) {
  if (string.IsNullOrEmpty(text)) return false;
  foreach (char c in text) {
   if ((c >= '\u0600' && c <= '\u06FF') || (c >= '\u0750' && c <= '\u077F') || (c >= '\uFB50' && c <= '\uFDFF') || (c >= '\uFE70' && c <= '\uFEFF'))
    return true;
  }
  return false;
 }

 static double SignedArea2D(IList<Point> pts) {
  double a = 0;
  for (int i = 0; i < pts.Count; i++) {
   Point p = pts[i], q = pts[(i + 1) % pts.Count];
   a += p.X * q.Y - q.X * p.Y;
  }
  return a * 0.5;
 }

 static bool PointInPoly2D(Point pt, IList<Point> poly) {
  bool inside = false;
  for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++) {
   if (((poly[i].Y > pt.Y) != (poly[j].Y > pt.Y)) &&
       (pt.X < (poly[j].X - poly[i].X) * (pt.Y - poly[i].Y) / (poly[j].Y - poly[i].Y + 1e-12) + poly[i].X))
    inside = !inside;
  }
  return inside;
 }

 static bool PointInTriangle2D(Point p, Point a, Point b, Point c) {
  double d1 = (p.X - b.X) * (a.Y - b.Y) - (a.X - b.X) * (p.Y - b.Y);
  double d2 = (p.X - c.X) * (b.Y - c.Y) - (b.X - c.X) * (p.Y - c.Y);
  double d3 = (p.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (p.Y - a.Y);
  bool hasNeg = (d1 < 0) || (d2 < 0) || (d3 < 0);
  bool hasPos = (d1 > 0) || (d2 > 0) || (d3 > 0);
  return !(hasNeg && hasPos);
 }

 static List<Point> BridgeHole(List<Point> outer, List<Point> hole) {
  if (hole.Count < 3 || outer.Count < 3) return outer;
  // Ensure outer is CCW and hole is CW for clean bridging
  if (SignedArea2D(outer) < 0) outer.Reverse();
  if (SignedArea2D(hole) > 0) hole.Reverse();

  // 1. Find rightmost vertex in hole
  int hIdx = 0;
  for (int i = 1; i < hole.Count; i++) {
   if (hole[i].X > hole[hIdx].X) hIdx = i;
  }
  Point hm = hole[hIdx];

  // 2. Ray-cast +X from hm to find closest intersection I on outer
  double bestX = double.MaxValue;
  int hitEdge = -1;
  for (int i = 0; i < outer.Count; i++) {
   Point a = outer[i], b = outer[(i + 1) % outer.Count];
   if ((a.Y <= hm.Y && b.Y > hm.Y) || (b.Y <= hm.Y && a.Y > hm.Y)) {
    double ix = a.X + (hm.Y - a.Y) * (b.X - a.X) / (b.Y - a.Y);
    if (ix >= hm.X - 1e-6 && ix < bestX) {
     bestX = ix;
     hitEdge = i;
    }
   }
  }

  int oIdx = 0;
  if (hitEdge >= 0) {
   Point ea = outer[hitEdge], eb = outer[(hitEdge + 1) % outer.Count];
   int pIdx = ea.X >= eb.X ? hitEdge : (hitEdge + 1) % outer.Count;
   Point pPt = outer[pIdx];
   Point iPt = new Point(bestX, hm.Y);

   // 3. Check for reflex vertices of outer inside triangle (hm, iPt, pPt)
   int bestReflex = -1;
   double bestCos = -2.0;
   double bestDist = double.MaxValue;
   for (int i = 0; i < outer.Count; i++) {
    if (i == pIdx) continue;
    Point prev = outer[(i - 1 + outer.Count) % outer.Count];
    Point curr = outer[i];
    Point next = outer[(i + 1) % outer.Count];
    // Reflex in CCW polygon has cross < 0
    double cross = (curr.X - prev.X) * (next.Y - curr.Y) - (curr.Y - prev.Y) * (next.X - curr.X);
    if (cross >= 0) continue;
    if (curr.X < hm.X - 1e-6) continue;
    if (!PointInTriangle2D(curr, hm, iPt, pPt)) continue;
    Vector dir = curr - hm;
    double len = dir.Length;
    if (len < 1e-9) continue;
    double cosAng = dir.X / len;
    if (cosAng > bestCos + 1e-9 || (Math.Abs(cosAng - bestCos) <= 1e-9 && len < bestDist)) {
     bestCos = cosAng;
     bestDist = len;
     bestReflex = i;
    }
   }
   oIdx = bestReflex >= 0 ? bestReflex : pIdx;
  } else {
   double bestDist = double.MaxValue;
   for (int i = 0; i < outer.Count; i++) {
    double d = (outer[i] - hm).LengthSquared;
    if (d < bestDist) { bestDist = d; oIdx = i; }
   }
  }

  List<Point> merged = new List<Point>(outer.Count + hole.Count + 2);
  for (int i = 0; i <= oIdx; i++) merged.Add(outer[i]);
  for (int i = 0; i <= hole.Count; i++) merged.Add(hole[(hIdx + i) % hole.Count]);
  for (int i = oIdx; i < outer.Count; i++) merged.Add(outer[i]);
  return merged;
 }

 static void AppendContour(Model target, List<Point> poly2d, double depthUnits) {
  if (poly2d.Count < 3) return;
  if (SignedArea2D(poly2d) < 0) poly2d.Reverse();
  int baseV = target.Vertices.Count;
  for (int i = 0; i < poly2d.Count; i++) {
   target.Vertices.Add(new Point3D(poly2d[i].X, poly2d[i].Y, 0));
  }
  int n = poly2d.Count;
  // Detect zero-width keyhole bridge edges (A->B and B->A both in poly2d) so we don't emit internal side walls
  HashSet<int> bridgeSegs = new HashSet<int>();
  for (int i = 0; i < n; i++) {
   Point a1 = poly2d[i], b1 = poly2d[(i + 1) % n];
   for (int j = i + 1; j < n; j++) {
    Point a2 = poly2d[j], b2 = poly2d[(j + 1) % n];
    if ((a1 - b2).Length < 1e-6 && (b1 - a2).Length < 1e-6) {
     bridgeSegs.Add(i);
     bridgeSegs.Add(j);
    }
   }
  }
  if (depthUnits > 1e-6) {
   for (int i = 0; i < n; i++) {
    target.Vertices.Add(new Point3D(poly2d[i].X, poly2d[i].Y, depthUnits));
   }
   // Bottom face (flipped so normal points -Z)
   int[] bot = new int[n];
   for (int i = 0; i < n; i++) bot[i] = baseV + (n - 1 - i);
   target.Faces.Add(bot);
   // Top face (+Z)
   int[] top = new int[n];
   for (int i = 0; i < n; i++) top[i] = baseV + n + i;
   target.Faces.Add(top);
   // Side walls (skip internal keyhole bridge edges)
   for (int i = 0; i < n; i++) {
    if (bridgeSegs.Contains(i)) continue;
    int nxt = (i + 1) % n;
    target.Faces.Add(new[] { baseV + i, baseV + nxt, baseV + n + nxt, baseV + n + i });
   }
  } else {
   int[] face = new int[poly2d.Count];
   for (int i = 0; i < poly2d.Count; i++) face[i] = baseV + i;
   target.Faces.Add(face);
  }
 }

 public static Model Build(string text, string fontFamily, bool bold, bool italic, double heightUnits, double depthUnits, bool weldLetters = true) {
  if (string.IsNullOrWhiteSpace(text)) throw new Exception("Enter text to create 3D text.");
  if (heightUnits <= 1e-4) throw new Exception("Text height must be positive.");
  if (depthUnits < 0) depthUnits = 0;
  if (string.IsNullOrWhiteSpace(fontFamily)) fontFamily = "Segoe UI";

  bool rtl = ContainsArabic(text);
  Typeface tf = new Typeface(
   new FontFamily(fontFamily),
   italic ? FontStyles.Italic : FontStyles.Normal,
   bold ? FontWeights.Bold : FontWeights.Normal,
   FontStretches.Normal);

  FormattedText ft = new FormattedText(
   text,
   CultureInfo.CurrentCulture,
   rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
   tf,
   100.0,
   Brushes.Black,
   1.0);

  System.Windows.Media.Geometry geo = ft.BuildGeometry(new Point(0, 0));
  if (weldLetters) {
   try {
    PathGeometry unified = System.Windows.Media.Geometry.Combine(geo, System.Windows.Media.Geometry.Empty, GeometryCombineMode.Union, null);
    if (unified != null && unified.Figures.Count > 0) geo = unified;
   } catch { }
  }
  PathGeometry flat = geo.GetFlattenedPathGeometry(0.18, ToleranceType.Absolute);
  Rect bounds = flat.Bounds;
  if (bounds.IsEmpty || bounds.Height <= 1e-6)
   throw new Exception("Could not generate outline geometry for this text/font.");

  double scale = heightUnits / bounds.Height;
  double minSeg = heightUnits * 0.0025;
  List<List<Point>> contours = new List<List<Point>>();

  foreach (PathFigure fig in flat.Figures) {
   List<Point> pts = new List<Point>();
   Action<Point> addPt = p => {
    Point sp = new Point((p.X - bounds.X) * scale, (bounds.Bottom - p.Y) * scale);
    if (pts.Count == 0 || (pts[pts.Count - 1] - sp).Length > minSeg)
     pts.Add(sp);
   };
   addPt(fig.StartPoint);
   foreach (PathSegment seg in fig.Segments) {
    PolyLineSegment pls = seg as PolyLineSegment;
    if (pls != null) {
     foreach (Point p in pls.Points) addPt(p);
     continue;
    }
    LineSegment ls = seg as LineSegment;
    if (ls != null) addPt(ls.Point);
   }
   if (pts.Count >= 3 && (pts[pts.Count - 1] - pts[0]).Length <= minSeg)
    pts.RemoveAt(pts.Count - 1);
   // Simplify nearly-collinear points to keep mesh lightweight and fast
   for (int pass = 0; pass < 2 && pts.Count > 4; pass++) {
    List<Point> simp = new List<Point>(pts.Count);
    for (int k = 0; k < pts.Count; k++) {
     Point a = pts[(k - 1 + pts.Count) % pts.Count], b = pts[k], c = pts[(k + 1) % pts.Count];
     Vector ab = b - a, bc = c - b;
     double la = ab.Length, lb = bc.Length;
     if (la > 1e-9 && lb > 1e-9) {
      double cross = Math.Abs(ab.X * bc.Y - ab.Y * bc.X) / (la * lb);
      if (cross < 0.008) continue;
     }
     simp.Add(b);
    }
    if (simp.Count >= 3) pts = simp;
   }
   if (pts.Count >= 3 && Math.Abs(SignedArea2D(pts)) > heightUnits * heightUnits * 1e-6)
    contours.Add(pts);
  }

  if (contours.Count == 0)
   throw new Exception("No closed glyph contours were generated for this text.");

  // Determine nesting depth of each contour to pair holes with their enclosing outer contour
  int count = contours.Count;
  int[] parent = new int[count];
  int[] depth = new int[count];
  for (int i = 0; i < count; i++) {
   parent[i] = -1;
   double bestArea = double.MaxValue;
   Point probe = contours[i][0];
   for (int j = 0; j < count; j++) {
    if (i == j) continue;
    double aj = Math.Abs(SignedArea2D(contours[j]));
    if (aj <= Math.Abs(SignedArea2D(contours[i]))) continue;
    if (PointInPoly2D(probe, contours[j])) {
     depth[i]++;
     if (aj < bestArea) { bestArea = aj; parent[i] = j; }
    }
   }
  }

  Model m = new Model {
   Name = "Text: " + (text.Length > 24 ? text.Substring(0, 24) + "…" : text),
   Color = Color.FromRgb(215, 178, 92),
   Finish = "Metal",
   SmoothAngle = 65
  };
  m.BimMetadata["Text3D:Text"] = text;
  m.BimMetadata["Text3D:Font"] = fontFamily;
  m.BimMetadata["Text3D:Size"] = heightUnits.ToString(CultureInfo.InvariantCulture);
  m.BimMetadata["Text3D:Depth"] = depthUnits.ToString(CultureInfo.InvariantCulture);
  m.BimMetadata["Text3D:Bold"] = bold ? "1" : "0";
  m.BimMetadata["Text3D:Italic"] = italic ? "1" : "0";
  m.BimMetadata["Text3D:Weld"] = weldLetters ? "1" : "0";

  for (int i = 0; i < count; i++) {
   if (depth[i] % 2 != 0) continue; // handled as hole of its parent
   List<Point> poly = new List<Point>(contours[i]);
   List<int> holes = new List<int>();
   for (int h = 0; h < count; h++) {
    if (parent[h] == i && (depth[h] % 2 == 1)) holes.Add(h);
   }
   // Bridge holes from rightmost to leftmost for clean non-intersecting bridges
   holes.Sort((a, b) => contours[b].Max(p => p.X).CompareTo(contours[a].Max(p => p.X)));
   foreach (int h in holes) {
    poly = BridgeHole(poly, contours[h]);
   }
   AppendContour(m, poly, depthUnits);
  }

  m.InvalidateRegions();
  return m;
 }
}

public partial class Workspace {
 public void WeldAndUnifySelected() {
  if (Selected < 0 || Selected >= Scene.Items.Count) throw new Exception("Select a 3D Text or object first.");
  Model m = Scene.Items[Selected];
  if (m.BimMetadata != null && m.BimMetadata.ContainsKey("Text3D:Text")) {
   string text = m.BimMetadata["Text3D:Text"];
   string font = m.BimMetadata.ContainsKey("Text3D:Font") ? m.BimMetadata["Text3D:Font"] : "Segoe UI";
   double sz = 200;
   if (m.BimMetadata.ContainsKey("Text3D:Size")) double.TryParse(m.BimMetadata["Text3D:Size"], NumberStyles.Any, CultureInfo.InvariantCulture, out sz);
   double dep = 30;
   if (m.BimMetadata.ContainsKey("Text3D:Depth")) double.TryParse(m.BimMetadata["Text3D:Depth"], NumberStyles.Any, CultureInfo.InvariantCulture, out dep);
   bool b = m.BimMetadata.ContainsKey("Text3D:Bold") && m.BimMetadata["Text3D:Bold"] == "1";
   bool it = m.BimMetadata.ContainsKey("Text3D:Italic") && m.BimMetadata["Text3D:Italic"] == "1";
   Model rebuilt = Text3DBuilder.Build(text, font, b, it, sz, dep, true);
   Rect3D oldB = m.Bounds();
   if (!oldB.IsEmpty) {
    Matrix3D tr = Matrix3D.Identity;
    tr.Translate(new Vector3D(oldB.X, oldB.Y, oldB.Z));
    rebuilt.Transform(tr);
   }
   rebuilt.Color = m.Color; rebuilt.Finish = m.Finish; rebuilt.GroupId = m.GroupId; rebuilt.LayerName = m.LayerName;
   Scene.Checkpoint();
   Scene.Items[Selected] = rebuilt;
   Select(Selected, -1);
   Scene.Notify();
   Report("Welded & unified connected letters for '" + rebuilt.Name + "'.");
   return;
  }
  // General full-object coplanar face unification across EVERY plane in the selected object
  if (m.Faces.Count < 2) { Report("Object already has a single face."); return; }
  Scene.Checkpoint();
  Model copy = m.Copy();
  Dictionary<string, List<int>> planes = new Dictionary<string, List<int>>();
  Dictionary<string, Vector3D> planeNormals = new Dictionary<string, Vector3D>();
  for (int fi = 0; fi < copy.Faces.Count; fi++) {
   Vector3D fn = copy.Normal(fi);
   if (fn.Length < 1e-6) continue;
   fn.Normalize();
   double fd = Vector3D.DotProduct(copy.Vertices[copy.Faces[fi][0]] - new Point3D(), fn);
   string pk = Math.Round(fn.X, 3) + "," + Math.Round(fn.Y, 3) + "," + Math.Round(fn.Z, 3) + "|" + Math.Round(fd, 2);
   List<int> list;
   if (!planes.TryGetValue(pk, out list)) { list = new List<int>(); planes[pk] = list; planeNormals[pk] = fn; }
   list.Add(fi);
  }
  int mergedPlanes = 0, removedFaces = 0, addedFaces = 0;
  HashSet<int> toRemove = new HashSet<int>();
  List<int[]> newFaces = new List<int[]>();
  foreach (var kv in planes) {
   List<int> group = kv.Value;
   if (group.Count < 2) continue;
   Vector3D n = planeNormals[kv.Key];
   Vector3D u = Vector3D.CrossProduct(Math.Abs(n.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0), n);
   u.Normalize();
   Vector3D v = Vector3D.CrossProduct(n, u);
   Point3D origin = copy.Vertices[copy.Faces[group[0]][0]];

   PathGeometry acc = null;
   foreach (int fi in group) {
    int[] f = copy.Faces[fi];
    if (f.Length < 3) continue;
    PathFigure fig = new PathFigure { IsClosed = true, IsFilled = true };
    for (int j = 0; j < f.Length; j++) {
     Vector3D d = copy.Vertices[f[j]] - origin;
     Point pt = new Point(Vector3D.DotProduct(d, u), Vector3D.DotProduct(d, v));
     if (j == 0) fig.StartPoint = pt;
     else fig.Segments.Add(new LineSegment(pt, true));
    }
    PathGeometry single = new PathGeometry();
    single.Figures.Add(fig);
    acc = (acc == null) ? single : System.Windows.Media.Geometry.Combine(acc, single, GeometryCombineMode.Union, null);
   }
   if (acc == null) continue;
   PathGeometry flat = acc.GetFlattenedPathGeometry(0.15, ToleranceType.Absolute);
   if (flat.Figures.Count >= group.Count) continue; // didn't reduce face count
   foreach (int fi in group) toRemove.Add(fi);
   removedFaces += group.Count;
   mergedPlanes++;
   foreach (PathFigure fig in flat.Figures) {
    List<Point> pts2d = new List<Point>();
    Action<Point> add2 = pt => { if (pts2d.Count == 0 || (pts2d[pts2d.Count - 1] - pt).Length > 1e-4) pts2d.Add(pt); };
    add2(fig.StartPoint);
    foreach (PathSegment seg in fig.Segments) {
     PolyLineSegment pls = seg as PolyLineSegment;
     if (pls != null) { foreach (Point pt in pls.Points) add2(pt); }
     else if (seg is LineSegment) add2(((LineSegment)seg).Point);
    }
    if (pts2d.Count >= 3 && (pts2d[pts2d.Count - 1] - pts2d[0]).Length <= 1e-4) pts2d.RemoveAt(pts2d.Count - 1);
    // Simplify collinear points
    if (pts2d.Count > 4) {
     List<Point> simp = new List<Point>(pts2d.Count);
     for (int k = 0; k < pts2d.Count; k++) {
      Point a = pts2d[(k - 1 + pts2d.Count) % pts2d.Count], b = pts2d[k], c = pts2d[(k + 1) % pts2d.Count];
      Vector ab = b - a, bc = c - b;
      double la = ab.Length, lb = bc.Length;
      if (la > 1e-9 && lb > 1e-9 && Math.Abs(ab.X * bc.Y - ab.Y * bc.X) / (la * lb) < 0.01) continue;
      simp.Add(b);
     }
     if (simp.Count >= 3) pts2d = simp;
    }
    if (pts2d.Count < 3) continue;
    List<int> nf = new List<int>(pts2d.Count);
    foreach (Point pt in pts2d) {
     int vi = copy.Vertices.Count;
     copy.Vertices.Add(origin + u * pt.X + v * pt.Y);
     nf.Add(vi);
    }
    newFaces.Add(nf.ToArray());
    addedFaces++;
   }
  }
  if (mergedPlanes == 0) { Report("All coplanar faces on this object are already unified."); return; }
  copy.Faces = copy.Faces.Where((f, idx) => !toRemove.Contains(idx)).ToList();
  copy.Faces.AddRange(newFaces);
  copy.CompactVertices();
  copy.InvalidateRegions();
  Scene.Items[Selected] = copy;
  Select(Selected, -1);
  Scene.Notify();
  Report("Unified " + removedFaces + " coplanar faces across " + mergedPlanes + " plane(s) into " + addedFaces + " clean face(s).");
 }

 public void DrawNotes(DrawingContext dc) {
  if (Scene == null || Scene.Notes == null || Scene.Notes.Count == 0) return;
  double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
  foreach (SceneNote note in Scene.Notes) {
   if (!note.Visible || string.IsNullOrEmpty(note.Text)) continue;
   Point p = Project(note.Anchor);
   if (double.IsNaN(p.X) || double.IsNaN(p.Y) || p.X < -200 || p.Y < -200 || p.X > ActualWidth + 200 || p.Y > ActualHeight + 200)
    continue;

   bool rtl = Text3DBuilder.ContainsArabic(note.Text);
   Typeface tf = new Typeface(
    new FontFamily(string.IsNullOrWhiteSpace(note.FontFamily) ? "Segoe UI" : note.FontFamily),
    note.Italic ? FontStyles.Italic : FontStyles.Normal,
    note.Bold ? FontWeights.Bold : FontWeights.Normal,
    FontStretches.Normal);
   Brush textBrush = new SolidColorBrush(note.Color);
   FormattedText ft = new FormattedText(
    note.Text,
    CultureInfo.CurrentCulture,
    rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
    tf,
    Math.Max(9, Math.Min(72, note.FontSize)),
    textBrush,
    dpi);

   Point boxOrigin = new Point(p.X + 18, p.Y - 18 - ft.Height);
   if (boxOrigin.Y < 8) boxOrigin.Y = p.Y + 14;
   Rect card = new Rect(boxOrigin.X - 6, boxOrigin.Y - 4, ft.Width + 14, ft.Height + 8);

   Pen stemPen = new Pen(new SolidColorBrush(Color.FromRgb(0, 122, 153)), 1.4);
   dc.DrawLine(stemPen, p, new Point(card.Left, card.Bottom));
   dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0, 122, 153)), new Pen(Brushes.White, 1.5), p, 4.5, 4.5);
   dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(236, 255, 255, 252)), new Pen(new SolidColorBrush(Color.FromRgb(0, 122, 153)), 1.1), card, 4, 4);
   dc.DrawText(ft, new Point(boxOrigin.X + (rtl ? ft.Width : 0), boxOrigin.Y));
  }
 }
}

public partial class MainWindow {
 static readonly string[] PreferredFonts = new[] { "Segoe UI", "Tahoma", "Arial", "Calibri", "Times New Roman", "Consolas", "Simplified Arabic", "Traditional Arabic", "Amiri", "Cairo" };

 List<string> AllInstalledFontNames() {
  var sys = Fonts.SystemFontFamilies.Select(f => f.Source).Distinct().OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
  return sys;
 }

 void Create3DTextDialog(Model editTarget) {
  bool isEdit = editTarget != null && editTarget.BimMetadata != null && editTarget.BimMetadata.ContainsKey("Text3D:Text");
  string initText = isEdit ? editTarget.BimMetadata["Text3D:Text"] : "مرحبا CadSketch";
  string initFont = isEdit && editTarget.BimMetadata.ContainsKey("Text3D:Font") ? editTarget.BimMetadata["Text3D:Font"] : "Segoe UI";
  double initSize = 200;
  if (isEdit && editTarget.BimMetadata.ContainsKey("Text3D:Size")) double.TryParse(editTarget.BimMetadata["Text3D:Size"], NumberStyles.Any, CultureInfo.InvariantCulture, out initSize);
  double initDepth = 30;
  if (isEdit && editTarget.BimMetadata.ContainsKey("Text3D:Depth")) double.TryParse(editTarget.BimMetadata["Text3D:Depth"], NumberStyles.Any, CultureInfo.InvariantCulture, out initDepth);
  bool initBold = isEdit && editTarget.BimMetadata.ContainsKey("Text3D:Bold") && editTarget.BimMetadata["Text3D:Bold"] == "1";
  bool initItalic = isEdit && editTarget.BimMetadata.ContainsKey("Text3D:Italic") && editTarget.BimMetadata["Text3D:Italic"] == "1";
  bool initWeld = !isEdit || !editTarget.BimMetadata.ContainsKey("Text3D:Weld") || editTarget.BimMetadata["Text3D:Weld"] != "0";

  Window d = new Window { Owner = this, Title = isEdit ? "Edit 3D Text & Font" : "Create 3D Text (Arabic / English)", Width = 500, Height = 540, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner };
  StackPanel root = new StackPanel { Margin = new Thickness(18) }; d.Content = root;

  root.Children.Add(new TextBlock { Text = "Text (Arabic & English supported):", Foreground = Muted, Margin = new Thickness(0, 0, 0, 4) });
  TextBox textBox = new TextBox { Text = initText, FontSize = 15, Padding = new Thickness(6), AcceptsReturn = true, Height = 64, TextWrapping = TextWrapping.Wrap };
  root.Children.Add(textBox);

  root.Children.Add(new TextBlock { Text = "Font Family:", Foreground = Muted, Margin = new Thickness(0, 10, 0, 4) });
  ComboBox fontDrop = new ComboBox { IsEditable = true, MaxDropDownHeight = 240 };
  foreach (string fn in AllInstalledFontNames()) fontDrop.Items.Add(fn);
  fontDrop.SelectedItem = fontDrop.Items.Contains(initFont) ? initFont : "Segoe UI";
  if (fontDrop.SelectedItem == null && fontDrop.Items.Count > 0) fontDrop.SelectedIndex = 0;
  root.Children.Add(fontDrop);

  StackPanel styleRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 6) };
  CheckBox boldCb = new CheckBox { Content = "Bold", IsChecked = initBold, Margin = new Thickness(0, 0, 14, 0) };
  CheckBox italicCb = new CheckBox { Content = "Italic", IsChecked = initItalic, Margin = new Thickness(0, 0, 14, 0) };
  CheckBox weldCb = new CheckBox { Content = "Connect / Weld Letters (Arabic)", IsChecked = initWeld, ToolTip = "Union overlapping glyph outlines so connected Arabic letters have no internal seam lines" };
  styleRow.Children.Add(boldCb); styleRow.Children.Add(italicCb); styleRow.Children.Add(weldCb);
  root.Children.Add(styleRow);

  Grid dims = new Grid { Margin = new Thickness(0, 4, 0, 6) };
  dims.ColumnDefinitions.Add(new ColumnDefinition()); dims.ColumnDefinitions.Add(new ColumnDefinition());
  StackPanel p1 = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
  p1.Children.Add(new TextBlock { Text = "Height (" + Document.Unit + "):", Foreground = Muted, Margin = new Thickness(0, 0, 0, 3) });
  TextBox sizeBox = new TextBox { Text = initSize.ToString("0.##", CultureInfo.InvariantCulture) };
  p1.Children.Add(sizeBox); Grid.SetColumn(p1, 0); dims.Children.Add(p1);

  StackPanel p2 = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
  p2.Children.Add(new TextBlock { Text = "Extrusion Depth (0 = Flat):", Foreground = Muted, Margin = new Thickness(0, 0, 0, 3) });
  TextBox depthBox = new TextBox { Text = initDepth.ToString("0.##", CultureInfo.InvariantCulture) };
  p2.Children.Add(depthBox); Grid.SetColumn(p2, 1); dims.Children.Add(p2);
  root.Children.Add(dims);

  Border previewBox = new Border { Height = 120, Margin = new Thickness(0, 8, 0, 6), Background = new SolidColorBrush(Color.FromRgb(24, 31, 40)), BorderBrush = new SolidColorBrush(Color.FromRgb(64, 82, 102)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(10) };
  TextBlock previewText = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Color.FromRgb(235, 200, 110)), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
  previewBox.Child = previewText;
  root.Children.Add(previewBox);

  Action updatePreview = () => {
   string f = (fontDrop.SelectedItem as string) ?? fontDrop.Text ?? "Segoe UI";
   try { previewText.FontFamily = new FontFamily(f); } catch { }
   previewText.FontWeight = boldCb.IsChecked == true ? FontWeights.Bold : FontWeights.Normal;
   previewText.FontStyle = italicCb.IsChecked == true ? FontStyles.Italic : FontStyles.Normal;
   previewText.FontSize = 26;
   previewText.FlowDirection = Text3DBuilder.ContainsArabic(textBox.Text) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
   previewText.Text = string.IsNullOrEmpty(textBox.Text) ? "(Preview)" : textBox.Text;
  };
  textBox.TextChanged += (s, e) => updatePreview();
  fontDrop.SelectionChanged += (s, e) => updatePreview();
  fontDrop.KeyUp += (s, e) => updatePreview();
  boldCb.Click += (s, e) => updatePreview();
  italicCb.Click += (s, e) => updatePreview();
  updatePreview();

  Button apply = new Button { Content = isEdit ? "Update 3D Text" : "Create & Place 3D Text", IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 140, Margin = new Thickness(0, 10, 0, 0) };
  root.Children.Add(apply);

  apply.Click += (s, e) => {
   try {
    string fn = (fontDrop.SelectedItem as string) ?? fontDrop.Text ?? "Segoe UI";
    double h = Geometry.Parse(Workspace.NormalizeNumber(sizeBox.Text));
    double dep = Geometry.Parse(Workspace.NormalizeNumber(depthBox.Text));
    Model m = Text3DBuilder.Build(textBox.Text, fn, boldCb.IsChecked == true, italicCb.IsChecked == true, h, dep, weldCb.IsChecked == true);
    if (isEdit) {
     Rect3D oldB = editTarget.Bounds();
     if (!oldB.IsEmpty) {
      Matrix3D tr = Matrix3D.Identity;
      tr.Translate(new Vector3D(oldB.X, oldB.Y, oldB.Z));
      m.Transform(tr);
     }
     m.Color = editTarget.Color; m.Finish = editTarget.Finish; m.GroupId = editTarget.GroupId; m.LayerName = editTarget.LayerName;
     int idx = Document.Items.IndexOf(editTarget);
     if (idx >= 0) {
      Document.Checkpoint();
      Document.Items[idx] = m;
      Workspace.Select(idx, -1);
      Document.Notify();
      Workspace.Report("Updated 3D Text font/properties.");
     }
    } else {
     d.DialogResult = true;
     Workspace.BeginInteractivePlacement(m, new Point3D(0, 0, 0));
     return;
    }
    d.DialogResult = true;
   } catch (Exception ex) {
    MessageBox.Show(d, ex.Message, "3D Text");
   }
  };
  d.ShowDialog();
 }

 void AddOrEditNoteDialog(SceneNote existing) {
  bool isEdit = existing != null;
  Point3D anchor = isEdit ? existing.Anchor : (Workspace.Selected >= 0 && Workspace.Selected < Document.Items.Count ? Geometry.Center(Document.Items[Workspace.Selected].Bounds()) : Workspace.WorldCursor);
  Window d = new Window { Owner = this, Title = isEdit ? "Edit 3D Note / Annotation" : "Add 3D Note / Annotation", Width = 460, Height = 410, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner };
  StackPanel root = new StackPanel { Margin = new Thickness(18) }; d.Content = root;

  root.Children.Add(new TextBlock { Text = "Note Text (Arabic / English):", Foreground = Muted, Margin = new Thickness(0, 0, 0, 4) });
  TextBox tb = new TextBox { Text = isEdit ? existing.Text : "ملاحظة: ", FontSize = 14, AcceptsReturn = true, Height = 85, TextWrapping = TextWrapping.Wrap };
  root.Children.Add(tb);

  root.Children.Add(new TextBlock { Text = "Font Family:", Foreground = Muted, Margin = new Thickness(0, 10, 0, 4) });
  ComboBox fontDrop = new ComboBox { IsEditable = true, MaxDropDownHeight = 220 };
  foreach (string fn in AllInstalledFontNames()) fontDrop.Items.Add(fn);
  string defFont = isEdit ? existing.FontFamily : "Segoe UI";
  fontDrop.SelectedItem = fontDrop.Items.Contains(defFont) ? defFont : "Segoe UI";
  root.Children.Add(fontDrop);

  StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 6) };
  row.Children.Add(new TextBlock { Text = "Size (pt):", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), Foreground = Muted });
  TextBox sizeBox = new TextBox { Text = (isEdit ? existing.FontSize : 14).ToString("0.#", CultureInfo.InvariantCulture), Width = 54, Margin = new Thickness(0, 0, 14, 0) };
  row.Children.Add(sizeBox);
  CheckBox boldCb = new CheckBox { Content = "Bold", IsChecked = isEdit && existing.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
  CheckBox italicCb = new CheckBox { Content = "Italic", IsChecked = isEdit && existing.Italic, VerticalAlignment = VerticalAlignment.Center };
  row.Children.Add(boldCb); row.Children.Add(italicCb);
  root.Children.Add(row);

  Color chosenColor = isEdit ? existing.Color : Color.FromRgb(24, 38, 52);
  WrapPanel colors = new WrapPanel { Margin = new Thickness(0, 6, 0, 10) };
  Color[] notePalette = { Color.FromRgb(24, 38, 52), Color.FromRgb(0, 102, 138), Color.FromRgb(185, 45, 45), Color.FromRgb(36, 128, 64), Color.FromRgb(145, 82, 18), Color.FromRgb(108, 52, 142) };
  foreach (Color c in notePalette) {
   Color cc = c;
   Button b = new Button { Width = 28, Height = 22, Margin = new Thickness(0, 0, 5, 0), Background = new SolidColorBrush(cc), BorderBrush = Brushes.Gray };
   b.Click += (s, e) => { chosenColor = cc; };
   colors.Children.Add(b);
  }
  root.Children.Add(colors);

  Button saveBtn = new Button { Content = isEdit ? "Save Note" : "Place Note at Selection", IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 140 };
  root.Children.Add(saveBtn);
  saveBtn.Click += (s, e) => {
   try {
    if (string.IsNullOrWhiteSpace(tb.Text)) throw new Exception("Note text cannot be empty.");
    double sz = Geometry.Parse(Workspace.NormalizeNumber(sizeBox.Text));
    string fn = (fontDrop.SelectedItem as string) ?? fontDrop.Text ?? "Segoe UI";
    if (isEdit) {
     existing.Text = tb.Text; existing.FontFamily = fn; existing.FontSize = Math.Max(8, Math.Min(72, sz));
     existing.Bold = boldCb.IsChecked == true; existing.Italic = italicCb.IsChecked == true; existing.Color = chosenColor;
    } else {
     Document.Notes.Add(new SceneNote { Text = tb.Text, Anchor = anchor, FontFamily = fn, FontSize = Math.Max(8, Math.Min(72, sz)), Bold = boldCb.IsChecked == true, Italic = italicCb.IsChecked == true, Color = chosenColor, Visible = true });
    }
    Document.Dirty = true;
    Document.Notify();
    Workspace.Report((isEdit ? "Updated" : "Added") + " 3D note.");
    d.DialogResult = true;
   } catch (Exception ex) {
    MessageBox.Show(d, ex.Message, "3D Note");
   }
  };
  d.ShowDialog();
 }

 void ManageNotesDialog() {
  Window d = new Window { Owner = this, Title = "Scene Notes & Annotations", Width = 480, Height = 380, WindowStartupLocation = WindowStartupLocation.CenterOwner };
  DockPanel dp = new DockPanel { Margin = new Thickness(14) }; d.Content = dp;
  StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
  DockPanel.SetDock(btns, Dock.Bottom); dp.Children.Add(btns);
  ListBox lb = new ListBox(); dp.Children.Add(lb);

  Action refresh = () => {
   lb.Items.Clear();
   foreach (SceneNote n in Document.Notes) {
    lb.Items.Add(new ListBoxItem { Tag = n, Content = (n.Visible ? "📌 " : "○ ") + n.Text.Replace("\n", " ") + "  [" + n.FontFamily + " " + n.FontSize + "pt]" });
   }
  };
  refresh();

  Button addB = new Button { Content = "+ Add Note", Margin = new Thickness(0, 0, 6, 0) };
  addB.Click += (s, e) => { AddOrEditNoteDialog(null); refresh(); };
  Button editB = new Button { Content = "Edit / Font…", Margin = new Thickness(0, 0, 6, 0) };
  editB.Click += (s, e) => { var li = lb.SelectedItem as ListBoxItem; if (li != null && li.Tag is SceneNote) { AddOrEditNoteDialog((SceneNote)li.Tag); refresh(); } };
  Button toggleB = new Button { Content = "Hide / Show", Margin = new Thickness(0, 0, 6, 0) };
  toggleB.Click += (s, e) => { var li = lb.SelectedItem as ListBoxItem; if (li != null && li.Tag is SceneNote) { SceneNote n = (SceneNote)li.Tag; n.Visible = !n.Visible; Document.Notify(); refresh(); } };
  Button delB = new Button { Content = "Delete" };
  delB.Click += (s, e) => { var li = lb.SelectedItem as ListBoxItem; if (li != null && li.Tag is SceneNote) { Document.Notes.Remove((SceneNote)li.Tag); Document.Notify(); refresh(); } };
  btns.Children.Add(addB); btns.Children.Add(editB); btns.Children.Add(toggleB); btns.Children.Add(delB);
  d.ShowDialog();
 }
}
}
