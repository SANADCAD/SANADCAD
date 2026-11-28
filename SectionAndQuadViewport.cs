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
// S3: Live Interactive Section Planes, Architectural Two-Point Perspective, 4-Up Quad Viewport, & Fast Model Cache
public class SectionPlaneSpec {
 public bool Enabled = false;
 public Vector3D Normal = new Vector3D(0, 0, -1); // Default: cut top downward to reveal floor plan interior
 public double Offset = 1.6; // Keep points where dot(wPos, Normal) >= Offset -> wait: if Normal=(0,0,-1) & Offset=-1.6, -z >= -1.6 => z <= 1.6!
 public bool ShowCutLines = true;

 // Keeps points satisfying dot(p, Normal) - PlaneD >= 0
 public double PlaneD {
  get { return Offset; }
  set { Offset = value; }
 }

 public void SetPlanCutBelowZ(double maxZ) {
  Enabled = true;
  Normal = new Vector3D(0, 0, -1);
  Offset = -maxZ;
 }

 public void SetAxisCut(string axis, double coord, bool keepNegativeSide) {
  Enabled = true;
  if (axis == "X") Normal = new Vector3D(keepNegativeSide ? -1 : 1, 0, 0);
  else if (axis == "Y") Normal = new Vector3D(0, keepNegativeSide ? -1 : 1, 0);
  else Normal = new Vector3D(0, 0, keepNegativeSide ? -1 : 1);
  Offset = keepNegativeSide ? -coord : coord;
 }

 public bool IsClipped(Point3D p) {
  if (!Enabled) return false;
  return (p.X * Normal.X + p.Y * Normal.Y + p.Z * Normal.Z - Offset) < -1e-6;
 }

 public static List<Edge> ComputePlaneCutEdges(IEnumerable<Model> models, SectionPlaneSpec spec) {
  List<Edge> result = new List<Edge>();
  if (spec == null || !spec.Enabled || models == null) return result;
  Vector3D n = spec.Normal;
  if (n.LengthSquared < 1e-8) return result;
  n.Normalize();
  double d = spec.Offset;
  foreach (Model m in models) {
   if (m == null || !m.Visible) continue;
   for (int f = 0; f < m.Faces.Count; f++) {
    int[] fl = m.Faces[f];
    List<Point3D> hits = new List<Point3D>();
    for (int i = 0; i < fl.Length; i++) {
     Point3D a = m.Vertices[fl[i]], b = m.Vertices[fl[(i + 1) % fl.Length]];
     double da = a.X * n.X + a.Y * n.Y + a.Z * n.Z - d;
     double db = b.X * n.X + b.Y * n.Y + b.Z * n.Z - d;
     if (Math.Abs(da) <= 1e-6) AddUniquePt(hits, a);
     if (da * db < -1e-12) {
      double t = da / (da - db);
      AddUniquePt(hits, a + (b - a) * t);
     }
    }
    if (hits.Count >= 2) {
     Vector3D axis = hits[1] - hits[0];
     if (axis.LengthSquared > 1e-12) {
      Point3D o = hits[0];
      hits = hits.OrderBy(pt => Vector3D.DotProduct(pt - o, axis)).ToList();
      for (int k = 1; k < hits.Count; k += 2) {
       result.Add(new Edge(hits[k - 1], hits[k]));
      }
     }
    }
   }
  }
  return Geometry.UniqueEdges(result);
 }

 static void AddUniquePt(List<Point3D> list, Point3D p) {
  for (int i = 0; i < list.Count; i++) if ((list[i] - p).LengthSquared < 1e-10) return;
  list.Add(p);
 }
}

// Fast Per-Model Geometry, Frozen Mesh & Edge Cache (Incremental Partial Update: untouched models = 0ms rebuild!)
internal class CachedModelVisualData {
 public long HashKey;
 public Vector3D[][] CornerNormals;
 public List<Edge> DisplayEdges;
 public List<Edge> AllEdges;
 public Rect3D Bounds;
 public List<Tuple<int, MeshGeometry3D, double>> RegionMeshes;
 public Model3D BaseVisual;
 public long BaseVisualMatKey = -1;
 public int MeshSubdiv = -1;
 public string MeshSectionKey = "";
}

public partial class Workspace {
 public bool TwoPointPerspective = false;
 public bool QuadViewEnabled = false;
 readonly Dictionary<string, CachedModelVisualData> fastModelCache = new Dictionary<string, CachedModelVisualData>();
 internal SceneBvh sceneBvh;
 int sceneBvhBuildVersion = -1;

 internal SceneBvh GetOrBuildSceneBvh() {
  if (sceneBvh != null && sceneBvhBuildVersion == GeometryBuildCount) return sceneBvh;
  sceneBvh = SceneBvh.Build(Scene != null ? Scene.Items : null);
  sceneBvhBuildVersion = GeometryBuildCount;
  return sceneBvh;
 }

 internal CachedModelVisualData GetFastCachedModel(Model m) {
  if (m == null) return null;
  if (string.IsNullOrEmpty(m.PersistentId)) m.PersistentId = Guid.NewGuid().ToString("N");
  long key = unchecked((m.Vertices.Count * 397L) ^ (m.Faces.Count * 7919L) ^ m.GeometryVersion ^ m.SmoothAngle.GetHashCode() ^ ((long)(m.HiddenFaces != null ? m.HiddenFaces.Count : 0) << 17) ^ ((long)m.UvMode << 24) ^ m.TextureSize.GetHashCode());
  if (m.Vertices.Count > 0) {
   Point3D p0 = m.Vertices[0], pN = m.Vertices[m.Vertices.Count - 1];
   key = unchecked(key * 31 + p0.X.GetHashCode() ^ pN.Z.GetHashCode());
  }
  CachedModelVisualData cached;
  if (fastModelCache.TryGetValue(m.PersistentId, out cached) && cached.HashKey == key) {
   return cached;
  }
  cached = new CachedModelVisualData {
   HashKey = key,
   CornerNormals = m.CornerNormals(),
   DisplayEdges = m.DisplayEdges(),
   Bounds = m.Bounds()
  };
  if (fastModelCache.Count > 4096) fastModelCache.Clear();
  fastModelCache[m.PersistentId] = cached;
  return cached;
 }

 public void DrawSectionAndQuadOverlays(DrawingContext dc) {
  // 1. Draw Live Section Cut Highlight Lines (Architectural crimson section cut profile)
  if (Scene != null && Scene.SectionPlane != null && Scene.SectionPlane.Enabled && Scene.SectionPlane.ShowCutLines) {
   Pen cutPen = new Pen(new SolidColorBrush(Color.FromRgb(218, 44, 56)), 2.6);
   cutPen.Freeze();
   foreach (Edge ce in SectionPlaneSpec.ComputePlaneCutEdges(Scene.Items, Scene.SectionPlane)) {
    Point a = Project(ce.A), b = Project(ce.B);
    if (a.X > -5000 && b.X > -5000) dc.DrawLine(cutPen, a, b);
   }
  }

  // 2. Draw Synchronized 4-Up Multi-Viewport Overlay (Top / Front / Right CAD Panels + Active Perspective)
  if (QuadViewEnabled && ActualWidth >= 480 && ActualHeight >= 320) {
   DrawQuadViewportPanels(dc);
  }
 }

 void DrawQuadViewportPanels(DrawingContext dc) {
  double pw = Math.Min(250, ActualWidth * 0.27);
  double ph = Math.Min(175, (ActualHeight - 56) / 3.2);
  double leftX = 12;
  string[] titles = { "TOP  [XY]", "FRONT  [XZ]", "RIGHT  [YZ]" };
  string[] views = { "Top", "Front", "Right" };
  Rect3D bounds = Geometry.Bounds(Scene.Items);
  Point3D center = bounds.IsEmpty ? Target : Geometry.Center(bounds);
  double span = bounds.IsEmpty ? Math.Max(10, WidthWorld) : Math.Max(1.0, Math.Max(bounds.SizeX, Math.Max(bounds.SizeY, bounds.SizeZ)) * 1.35);

  Brush bgBrush = new SolidColorBrush(Color.FromArgb(228, 23, 30, 38));
  Pen borderPen = new Pen(new SolidColorBrush(Color.FromRgb(82, 108, 132)), 1.2);
  Pen wirePen = new Pen(new SolidColorBrush(Color.FromRgb(168, 198, 222)), 0.9);
  Pen selPen = new Pen(new SolidColorBrush(Color.FromRgb(56, 218, 158)), 1.7);
  Pen gridPen = new Pen(new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)), 0.6);
  bgBrush.Freeze(); borderPen.Freeze(); wirePen.Freeze(); selPen.Freeze(); gridPen.Freeze();

  for (int q = 0; q < 3; q++) {
   Rect r = new Rect(leftX, 42 + q * (ph + 8), pw, ph);
   dc.DrawRoundedRectangle(bgBrush, borderPen, r, 4, 4);
   dc.PushClip(new RectangleGeometry(r));

   double cx = r.Left + r.Width * 0.5, cy = r.Top + r.Height * 0.54;
   dc.DrawLine(gridPen, new Point(r.Left, cy), new Point(r.Right, cy));
   dc.DrawLine(gridPen, new Point(cx, r.Top), new Point(cx, r.Bottom));

   double scale = Math.Min(r.Width, r.Height) / span;
   for (int i = 0; i < Scene.Items.Count; i++) {
    Model m = Scene.Items[i];
    if (!m.Visible) continue;
    bool isSel = (i == Selected);
    CachedModelVisualData cv = GetFastCachedModel(m);
    foreach (Edge e in cv.DisplayEdges) {
     if (Scene.SectionPlane != null && Scene.SectionPlane.Enabled &&
         Scene.SectionPlane.IsClipped(e.A) && Scene.SectionPlane.IsClipped(e.B)) continue;
     Point a2 = OrthoMap(e.A, center, views[q], cx, cy, scale);
     Point b2 = OrthoMap(e.B, center, views[q], cx, cy, scale);
     dc.DrawLine(isSel ? selPen : wirePen, a2, b2);
    }
   }

   FormattedText ft = new FormattedText(titles[q] + " (Click)", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 9.5, new SolidColorBrush(Color.FromRgb(130, 205, 245)), VisualTreeHelper.GetDpi(this).PixelsPerDip);
   dc.DrawText(ft, new Point(r.Left + 7, r.Top + 4));
   dc.Pop();
  }
 }

 static Point OrthoMap(Point3D p, Point3D c, string view, double cx, double cy, double scale) {
  if (view == "Top") return new Point(cx + (p.X - c.X) * scale, cy - (p.Y - c.Y) * scale);
  if (view == "Front") return new Point(cx + (p.X - c.X) * scale, cy - (p.Z - c.Z) * scale);
  return new Point(cx + (p.Y - c.Y) * scale, cy - (p.Z - c.Z) * scale);
 }

 public bool TryClickQuadViewport(Point screen) {
  if (!QuadViewEnabled || ActualWidth < 480 || ActualHeight < 320) return false;
  double pw = Math.Min(250, ActualWidth * 0.27);
  double ph = Math.Min(175, (ActualHeight - 56) / 3.2);
  string[] views = { "Top", "Front", "Right" };
  for (int q = 0; q < 3; q++) {
   Rect r = new Rect(12, 42 + q * (ph + 8), pw, ph);
   if (r.Contains(screen)) {
    SetView(views[q]);
    Fit();
    return true;
   }
  }
  return false;
 }
}

public class SectionPlaneDialog : Window {
 public SectionPlaneDialog(Window owner, Scene scene, Workspace ws) {
  Owner = owner;
  Title = "Live Interactive Section Plane (Section View)";
  Width = 420;
  Height = 300;
  ResizeMode = ResizeMode.NoResize;
  WindowStartupLocation = WindowStartupLocation.CenterOwner;
  Background = new SolidColorBrush(Color.FromRgb(245, 247, 249));

  Rect3D b = Geometry.Bounds(scene.Items);
  double minZ = b.IsEmpty ? -5 : b.Z - 0.5;
  double maxZ = b.IsEmpty ? 10 : b.Z + b.SizeZ + 0.5;
  double minX = b.IsEmpty ? -10 : b.X - 0.5;
  double maxX = b.IsEmpty ? 10 : b.X + b.SizeX + 0.5;
  double minY = b.IsEmpty ? -10 : b.Y - 0.5;
  double maxY = b.IsEmpty ? 10 : b.Y + b.SizeY + 0.5;

  StackPanel sp = new StackPanel { Margin = new Thickness(16) };
  Content = sp;

  CheckBox enableBox = new CheckBox { Content = "Enable Live Section Cut (GPU + Modeling + Sheets)", IsChecked = scene.SectionPlane.Enabled, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) };
  sp.Children.Add(enableBox);

  StackPanel axisRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
  axisRow.Children.Add(new TextBlock { Text = "Cut Axis:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
  ComboBox axisBox = new ComboBox { Width = 140, Margin = new Thickness(0, 0, 10, 0) };
  axisBox.Items.Add("Z — Horizontal Plan Cut");
  axisBox.Items.Add("X — Cross Section");
  axisBox.Items.Add("Y — Longitudinal Section");
  axisBox.SelectedIndex = Math.Abs(scene.SectionPlane.Normal.X) > 0.5 ? 1 : (Math.Abs(scene.SectionPlane.Normal.Y) > 0.5 ? 2 : 0);
  CheckBox flipBox = new CheckBox { Content = "Flip Side", VerticalAlignment = VerticalAlignment.Center };
  axisRow.Children.Add(axisBox);
  axisRow.Children.Add(flipBox);
  sp.Children.Add(axisRow);

  TextBlock posLabel = new TextBlock { Text = "Section Position", Margin = new Thickness(0, 0, 0, 4) };
  sp.Children.Add(posLabel);
  Slider slider = new Slider { Minimum = minZ, Maximum = Math.Max(minZ + 0.5, maxZ), Value = (minZ + maxZ) * 0.5 };
  sp.Children.Add(slider);

  Action applyLive = () => {
   string ax = axisBox.SelectedIndex == 1 ? "X" : (axisBox.SelectedIndex == 2 ? "Y" : "Z");
   double lo = ax == "X" ? minX : (ax == "Y" ? minY : minZ);
   double hi = ax == "X" ? maxX : (ax == "Y" ? maxY : maxZ);
   slider.Minimum = lo;
   slider.Maximum = Math.Max(lo + 0.2, hi);
   if (enableBox.IsChecked == true) {
    scene.SectionPlane.SetAxisCut(ax, slider.Value, flipBox.IsChecked != true);
   } else {
    scene.SectionPlane.Enabled = false;
   }
   posLabel.Text = "Section Cut " + ax + " = " + slider.Value.ToString("0.###", CultureInfo.InvariantCulture) + " " + scene.Unit;
   ws.Rebuild();
  };

  enableBox.Click += (s, e) => applyLive();
  axisBox.SelectionChanged += (s, e) => applyLive();
  flipBox.Click += (s, e) => applyLive();
  slider.ValueChanged += (s, e) => applyLive();

  Button close = new Button { Content = "Close", IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(14, 5, 14, 5), Margin = new Thickness(0, 18, 0, 0) };
  close.Click += (s, e) => { DialogResult = true; };
  sp.Children.Add(close);
 }
}
}
