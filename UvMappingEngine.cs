using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace CadSketch {
public enum UvMappingMode {
 Planar = 0,
 Box = 1,
 Triplanar = 2,
 Cylindrical = 3,
 Spherical = 4
}

public class FaceUvOverride {
 public UvMappingMode Mode = UvMappingMode.Box;
 public double ScaleU = 1.0;
 public double ScaleV = 1.0;
 public double OffsetU = 0.0;
 public double OffsetV = 0.0;
 public double RotationDeg = 0.0;

 public FaceUvOverride Copy() {
  return new FaceUvOverride {
   Mode = Mode,
   ScaleU = ScaleU,
   ScaleV = ScaleV,
   OffsetU = OffsetU,
   OffsetV = OffsetV,
   RotationDeg = RotationDeg
  };
 }
}

public partial class Model {
 public UvMappingMode UvMode = UvMappingMode.Planar;
 public double UvScaleU = 1.0;
 public double UvScaleV = 1.0;
 public double UvOffsetU = 0.0;
 public double UvOffsetV = 0.0;
 public double UvRotationDeg = 0.0;
 public Dictionary<int, FaceUvOverride> FaceUvs = new Dictionary<int, FaceUvOverride>();
 public long GeometryVersion = 1;
 public long MaterialVersion = 1;

 public void TouchGeometry() { unchecked { GeometryVersion++; } }
 public void TouchMaterial() { unchecked { MaterialVersion++; } }

 public UvMappingMode EffectiveUvMode(int face) {
  FaceUvOverride ov;
  if (face >= 0 && FaceUvs != null) {
   if (FaceUvs.TryGetValue(face, out ov) && ov != null) return ov.Mode;
   if (face < Faces.Count && FaceUvs.TryGetValue(RegionFace(face), out ov) && ov != null) return ov.Mode;
  }
  return UvMode;
 }

 public void SetFaceUv(int face, FaceUvOverride uv) {
  if (face < 0 || face >= Faces.Count) return;
  if (FaceUvs == null) FaceUvs = new Dictionary<int, FaceUvOverride>();
  foreach (int rf in RegionFaces(face)) {
   if (uv == null) FaceUvs.Remove(rf);
   else FaceUvs[rf] = uv.Copy();
  }
  TouchMaterial();
 }
}

public static class UvMappingEngine {
 public static readonly string[] ModeNames = { "Planar", "Box", "Triplanar", "Cylindrical", "Spherical" };

 public static UvMappingMode ParseMode(string text) {
  if (string.IsNullOrWhiteSpace(text)) return UvMappingMode.Planar;
  string s = text.Trim();
  if (string.Equals(s, "Box", StringComparison.OrdinalIgnoreCase)) return UvMappingMode.Box;
  if (string.Equals(s, "Triplanar", StringComparison.OrdinalIgnoreCase)) return UvMappingMode.Triplanar;
  if (string.Equals(s, "Cylindrical", StringComparison.OrdinalIgnoreCase)) return UvMappingMode.Cylindrical;
  if (string.Equals(s, "Spherical", StringComparison.OrdinalIgnoreCase)) return UvMappingMode.Spherical;
  return UvMappingMode.Planar;
 }

 public static Point ProjectPoint(Point3D p, Vector3D normal, Model model, int face) {
  if (model == null) {
   Point q = Geometry.Flat(p, normal);
   return new Point(q.X / 1000.0, q.Y / 1000.0);
  }
  double repeat = Math.Max(1e-6, model.TextureSize);
  UvMappingMode mode = model.UvMode;
  double su = model.UvScaleU, sv = model.UvScaleV;
  double ou = model.UvOffsetU, ov = model.UvOffsetV;
  double rot = model.UvRotationDeg;

  FaceUvOverride fov;
  if (face >= 0 && model.FaceUvs != null) {
   if (!model.FaceUvs.TryGetValue(face, out fov) && face < model.Faces.Count) {
    model.FaceUvs.TryGetValue(model.RegionFace(face), out fov);
   }
   if (fov != null) {
    mode = fov.Mode;
    su = fov.ScaleU;
    sv = fov.ScaleV;
    ou = fov.OffsetU;
    ov = fov.OffsetV;
    rot = fov.RotationDeg;
   }
  }

  double rawU = 0, rawV = 0;
  if (mode == UvMappingMode.Planar) {
   Point flat = Geometry.Flat(p, normal);
   rawU = flat.X / repeat;
   rawV = flat.Y / repeat;
  } else if (mode == UvMappingMode.Box || mode == UvMappingMode.Triplanar) {
   // Orthonormal tangent frame aligned with surface slope so angled roofs/ramps never stretch!
   Vector3D n = normal;
   if (n.LengthSquared < 1e-12) n = new Vector3D(0, 0, 1);
   else n.Normalize();
   if (Math.Abs(n.Z) > 0.999) {
    rawU = p.X / repeat;
    rawV = p.Y / repeat;
   } else {
    Vector3D horiz = Vector3D.CrossProduct(new Vector3D(0, 0, 1), n);
    if (horiz.LengthSquared < 1e-10) horiz = new Vector3D(1, 0, 0);
    else horiz.Normalize();
    Vector3D upSlope = Vector3D.CrossProduct(n, horiz);
    if (upSlope.LengthSquared > 1e-10) upSlope.Normalize();
    rawU = Vector3D.DotProduct((Vector3D)p, horiz) / repeat;
    rawV = Vector3D.DotProduct((Vector3D)p, upSlope) / repeat;
   }
  } else if (mode == UvMappingMode.Cylindrical) {
   Rect3D b = model.Bounds();
   Point3D c = b.IsEmpty ? new Point3D() : Geometry.Center(b);
   double dx = p.X - c.X, dy = p.Y - c.Y;
   double radius = Math.Max(0.25, Math.Max(b.SizeX, b.SizeY) * 0.5);
   double angle = Math.Atan2(dy, dx); // -pi..pi
   double arc = (angle / (2.0 * Math.PI) + 0.5) * (2.0 * Math.PI * radius);
   rawU = arc / repeat;
   rawV = (p.Z - b.Z) / repeat;
  } else if (mode == UvMappingMode.Spherical) {
   Rect3D b = model.Bounds();
   Point3D c = b.IsEmpty ? new Point3D() : Geometry.Center(b);
   Vector3D d = p - c;
   double r = Math.Max(1e-6, d.Length);
   double radius = Math.Max(0.25, Math.Max(b.SizeX, Math.Max(b.SizeY, b.SizeZ)) * 0.5);
   double theta = Math.Atan2(d.Y, d.X) / (2.0 * Math.PI) + 0.5;
   double phi = Math.Acos(Math.Max(-1.0, Math.Min(1.0, d.Z / r))) / Math.PI;
   rawU = (theta * 2.0 * Math.PI * radius) / repeat;
   rawV = ((1.0 - phi) * Math.PI * radius) / repeat;
  }

  double u = rawU * (Math.Abs(su) < 1e-6 ? 1.0 : su);
  double v = rawV * (Math.Abs(sv) < 1e-6 ? 1.0 : sv);
  if (Math.Abs(rot) > 1e-6) {
   double rad = rot * Math.PI / 180.0;
   double cs = Math.Cos(rad), sn = Math.Sin(rad);
   double ru = u * cs - v * sn;
   double rv = u * sn + v * cs;
   u = ru;
   v = rv;
  }
  return new Point(u + ou, v + ov);
 }

 // Seamless 3-axis blended Triplanar color sampling for CPU Raytracer & Previews
 public static Color SampleTriplanarTexel(string finish, Color tint, Point3D worldPos, Vector3D normal, Model model, int face) {
  double repeat = model != null ? Math.Max(1e-6, model.TextureSize) : Surfaces.TileSize(finish);
  double su = model != null && Math.Abs(model.UvScaleU) > 1e-6 ? model.UvScaleU : 1.0;
  double sv = model != null && Math.Abs(model.UvScaleV) > 1e-6 ? model.UvScaleV : 1.0;
  double ou = model != null ? model.UvOffsetU : 0.0;
  double ov = model != null ? model.UvOffsetV : 0.0;
  double rot = model != null ? model.UvRotationDeg : 0.0;
  if (model != null && face >= 0 && model.FaceUvs != null) {
   FaceUvOverride fov;
   if (model.FaceUvs.TryGetValue(face, out fov) && fov != null) {
    su = Math.Abs(fov.ScaleU) > 1e-6 ? fov.ScaleU : 1.0;
    sv = Math.Abs(fov.ScaleV) > 1e-6 ? fov.ScaleV : 1.0;
    ou = fov.OffsetU; ov = fov.OffsetV; rot = fov.RotationDeg;
   }
  }
  double wx = Math.Pow(Math.Abs(normal.X), 4.0);
  double wy = Math.Pow(Math.Abs(normal.Y), 4.0);
  double wz = Math.Pow(Math.Abs(normal.Z), 4.0);
  double wSum = Math.Max(1e-8, wx + wy + wz);
  wx /= wSum; wy /= wSum; wz /= wSum;

  Point uvX = Transform2D(worldPos.Y / repeat, worldPos.Z / repeat, su, sv, rot, ou, ov);
  Point uvY = Transform2D(worldPos.X / repeat, worldPos.Z / repeat, su, sv, rot, ou, ov);
  Point uvZ = Transform2D(worldPos.X / repeat, worldPos.Y / repeat, su, sv, rot, ou, ov);

  Color cx = Surfaces.Texel(finish, tint, uvX.X, uvX.Y);
  Color cy = Surfaces.Texel(finish, tint, uvY.X, uvY.Y);
  Color cz = Surfaces.Texel(finish, tint, uvZ.X, uvZ.Y);

  byte r = (byte)Math.Max(0, Math.Min(255, Math.Round(cx.R * wx + cy.R * wy + cz.R * wz)));
  byte g = (byte)Math.Max(0, Math.Min(255, Math.Round(cx.G * wx + cy.G * wy + cz.G * wz)));
  byte b = (byte)Math.Max(0, Math.Min(255, Math.Round(cx.B * wx + cy.B * wy + cz.B * wz)));
  return Color.FromRgb(r, g, b);
 }

 public static double SampleTriplanarHeight(string finish, Point3D worldPos, Vector3D normal, Model model) {
  double repeat = model != null ? Math.Max(1e-6, model.TextureSize) : Surfaces.TileSize(finish);
  double wx = Math.Pow(Math.Abs(normal.X), 4.0);
  double wy = Math.Pow(Math.Abs(normal.Y), 4.0);
  double wz = Math.Pow(Math.Abs(normal.Z), 4.0);
  double wSum = Math.Max(1e-8, wx + wy + wz);
  wx /= wSum; wy /= wSum; wz /= wSum;
  double hx = Surfaces.Height(finish, worldPos.Y / repeat, worldPos.Z / repeat);
  double hy = Surfaces.Height(finish, worldPos.X / repeat, worldPos.Z / repeat);
  double hz = Surfaces.Height(finish, worldPos.X / repeat, worldPos.Y / repeat);
  return hx * wx + hy * wy + hz * wz;
 }

 static Point Transform2D(double u, double v, double su, double sv, double rotDeg, double ou, double ov) {
  u *= su; v *= sv;
  if (Math.Abs(rotDeg) > 1e-6) {
   double rad = rotDeg * Math.PI / 180.0;
   double cs = Math.Cos(rad), sn = Math.Sin(rad);
   double ru = u * cs - v * sn, rv = u * sn + v * cs;
   u = ru; v = rv;
  }
  return new Point(u + ou, v + ov);
 }
}

// Interactive 2D UV Inspector & Editor Dialog
public class UvInspectorWindow : Window {
 readonly Model model;
 readonly int selectedFace;
 readonly Scene scene;
 readonly Canvas uvCanvas = new Canvas { Width = 380, Height = 380, ClipToBounds = true, Background = new SolidColorBrush(Color.FromRgb(30, 36, 44)) };
 readonly ComboBox modeBox = new ComboBox();
 readonly Slider scaleUSlider = new Slider { Minimum = 0.1, Maximum = 5.0, Value = 1.0 };
 readonly Slider scaleVSlider = new Slider { Minimum = 0.1, Maximum = 5.0, Value = 1.0 };
 readonly Slider rotSlider = new Slider { Minimum = 0.0, Maximum = 360.0, Value = 0.0 };
 readonly Slider offUSlider = new Slider { Minimum = -2.0, Maximum = 2.0, Value = 0.0 };
 readonly Slider offVSlider = new Slider { Minimum = -2.0, Maximum = 2.0, Value = 0.0 };
 readonly CheckBox faceOnlyBox = new CheckBox { Content = "Apply to Selected Face only" };
 bool initializing = true;

 public UvInspectorWindow(Window owner, Scene doc, Model target, int face) {
  Owner = owner;
  scene = doc;
  model = target;
  selectedFace = face;
  Title = "2D UV Mapping Editor — " + target.Name + (face >= 0 ? " (Face " + face + ")" : "");
  Width = 680;
  Height = 460;
  ResizeMode = ResizeMode.NoResize;
  WindowStartupLocation = WindowStartupLocation.CenterOwner;
  Background = new SolidColorBrush(Color.FromRgb(244, 246, 248));

  Grid root = new Grid { Margin = new Thickness(14) };
  root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(392) });
  root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
  Content = root;

  Border canvasBorder = new Border { BorderBrush = new SolidColorBrush(Color.FromRgb(160, 172, 184)), BorderThickness = new Thickness(1), Child = uvCanvas };
  Grid.SetColumn(canvasBorder, 0);
  root.Children.Add(canvasBorder);

  StackPanel right = new StackPanel { Margin = new Thickness(14, 0, 0, 0) };
  Grid.SetColumn(right, 1);
  root.Children.Add(right);

  right.Children.Add(new TextBlock { Text = "Projection Mode", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
  foreach (string m in UvMappingEngine.ModeNames) modeBox.Items.Add(m);

  UvMappingMode initMode = target.EffectiveUvMode(face);
  double initSU = target.UvScaleU, initSV = target.UvScaleV, initRot = target.UvRotationDeg, initOU = target.UvOffsetU, initOV = target.UvOffsetV;
  FaceUvOverride fov;
  bool hasFaceOv = face >= 0 && target.FaceUvs != null && target.FaceUvs.TryGetValue(face, out fov) && fov != null;
  if (hasFaceOv && target.FaceUvs.TryGetValue(face, out fov)) {
   initSU = fov.ScaleU; initSV = fov.ScaleV; initRot = fov.RotationDeg; initOU = fov.OffsetU; initOV = fov.OffsetV;
  }

  modeBox.SelectedIndex = (int)initMode;
  right.Children.Add(modeBox);

  faceOnlyBox.IsEnabled = face >= 0;
  faceOnlyBox.IsChecked = hasFaceOv;
  faceOnlyBox.Margin = new Thickness(0, 8, 0, 8);
  right.Children.Add(faceOnlyBox);

  scaleUSlider.Value = initSU;
  scaleVSlider.Value = initSV;
  rotSlider.Value = initRot;
  offUSlider.Value = initOU;
  offVSlider.Value = initOV;

  AddSliderRow(right, "Scale U", scaleUSlider);
  AddSliderRow(right, "Scale V", scaleVSlider);
  AddSliderRow(right, "Rotation (°)", rotSlider);
  AddSliderRow(right, "Offset U", offUSlider);
  AddSliderRow(right, "Offset V", offVSlider);

  StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
  Button resetBtn = new Button { Content = "Reset UVs", Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(10, 5, 10, 5) };
  Button closeBtn = new Button { Content = "Done", IsDefault = true, Padding = new Thickness(14, 5, 14, 5) };
  resetBtn.Click += (s, e) => {
   initializing = true;
   modeBox.SelectedIndex = 0; scaleUSlider.Value = 1.0; scaleVSlider.Value = 1.0; rotSlider.Value = 0.0; offUSlider.Value = 0.0; offVSlider.Value = 0.0;
   if (selectedFace >= 0) model.SetFaceUv(selectedFace, null);
   initializing = false;
   CommitAndRedraw();
  };
  closeBtn.Click += (s, e) => { DialogResult = true; };
  btns.Children.Add(resetBtn);
  btns.Children.Add(closeBtn);
  right.Children.Add(btns);

  scene.Checkpoint("Edit UV Mapping");
  initializing = false;

  modeBox.SelectionChanged += (s, e) => CommitAndRedraw();
  faceOnlyBox.Click += (s, e) => CommitAndRedraw();
  scaleUSlider.ValueChanged += (s, e) => CommitAndRedraw();
  scaleVSlider.ValueChanged += (s, e) => CommitAndRedraw();
  rotSlider.ValueChanged += (s, e) => CommitAndRedraw();
  offUSlider.ValueChanged += (s, e) => CommitAndRedraw();
  offVSlider.ValueChanged += (s, e) => CommitAndRedraw();

  Loaded += (s, e) => RedrawUvIslands();
 }

 static void AddSliderRow(Panel parent, string title, Slider slider) {
  DockPanel row = new DockPanel { Margin = new Thickness(0, 3, 0, 1) };
  TextBlock lbl = new TextBlock { Text = title, FontSize = 11 };
  TextBlock val = new TextBlock { Text = slider.Value.ToString("0.##", CultureInfo.InvariantCulture), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Right };
  DockPanel.SetDock(val, Dock.Right);
  slider.ValueChanged += (s, e) => { val.Text = slider.Value.ToString("0.##", CultureInfo.InvariantCulture); };
  row.Children.Add(val);
  row.Children.Add(lbl);
  parent.Children.Add(row);
  parent.Children.Add(slider);
 }

 void CommitAndRedraw() {
  if (initializing) return;
  UvMappingMode m = (UvMappingMode)Math.Max(0, modeBox.SelectedIndex);
  if (faceOnlyBox.IsChecked == true && selectedFace >= 0) {
   model.SetFaceUv(selectedFace, new FaceUvOverride {
    Mode = m,
    ScaleU = scaleUSlider.Value,
    ScaleV = scaleVSlider.Value,
    RotationDeg = rotSlider.Value,
    OffsetU = offUSlider.Value,
    OffsetV = offVSlider.Value
   });
  } else {
   model.UvMode = m;
   model.UvScaleU = scaleUSlider.Value;
   model.UvScaleV = scaleVSlider.Value;
   model.UvRotationDeg = rotSlider.Value;
   model.UvOffsetU = offUSlider.Value;
   model.UvOffsetV = offVSlider.Value;
   model.TouchMaterial();
  }
  scene.Notify();
  RedrawUvIslands();
 }

 void RedrawUvIslands() {
  uvCanvas.Children.Clear();
  double w = 380, h = 380;
  string fin = selectedFace >= 0 ? model.GetFaceFinish(selectedFace) : model.Finish;
  Color col = selectedFace >= 0 ? model.GetFaceColor(selectedFace) : model.Color;
  if (Surfaces.Textured(fin)) {
   BitmapSource bmp = Surfaces.Texture(fin, col, 256);
   ImageBrush ib = new ImageBrush(bmp) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, w / 2.0, h / 2.0), Opacity = 0.65 };
   System.Windows.Shapes.Rectangle bg = new System.Windows.Shapes.Rectangle { Width = w, Height = h, Fill = ib };
   uvCanvas.Children.Add(bg);
  }
  // Draw UV [0..1] grid
  for (int i = 0; i <= 4; i++) {
   double pos = i * (w / 4.0);
   Brush gb = i == 2 ? Brushes.Gray : new SolidColorBrush(Color.FromArgb(90, 255, 255, 255));
   uvCanvas.Children.Add(new System.Windows.Shapes.Line { X1 = pos, Y1 = 0, X2 = pos, Y2 = h, Stroke = gb, StrokeThickness = i == 2 ? 1.3 : 0.6 });
   uvCanvas.Children.Add(new System.Windows.Shapes.Line { X1 = 0, Y1 = pos, X2 = w, Y2 = pos, Stroke = gb, StrokeThickness = i == 2 ? 1.3 : 0.6 });
  }
  // Draw unwrapped triangles in UV space (2x2 tile window centered at 0..2)
  Brush activeStroke = new SolidColorBrush(Color.FromRgb(56, 224, 168));
  Brush otherStroke = new SolidColorBrush(Color.FromArgb(145, 180, 215, 255));
  for (int f = 0; f < model.Faces.Count; f++) {
   Vector3D fn = model.Normal(f);
   bool isSel = (selectedFace < 0 || model.RegionFace(f) == model.RegionFace(selectedFace));
   Brush stroke = isSel ? activeStroke : otherStroke;
   foreach (int[] tri in model.Triangles(f)) {
    Point[] pts = new Point[3];
    for (int k = 0; k < 3; k++) {
     Point uv = Surfaces.UV(model.Vertices[tri[k]], fn, model, f);
     double sx = ((uv.X % 2.0 + 2.0) % 2.0) * (w / 2.0);
     double sy = h - ((uv.Y % 2.0 + 2.0) % 2.0) * (h / 2.0);
     pts[k] = new Point(sx, sy);
    }
    for (int k = 0; k < 3; k++) {
     Point a = pts[k], b = pts[(k + 1) % 3];
     if ((a - b).Length > w * 0.65) continue; // skip wrap-around seam jump
     uvCanvas.Children.Add(new System.Windows.Shapes.Line { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Stroke = stroke, StrokeThickness = isSel ? 1.4 : 0.7 });
    }
   }
  }
 }
}
}
