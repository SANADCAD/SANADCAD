using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace CadSketch {
public class SlicerWindow : Window {
 Model model;
 SlicerSettings settings = new SlicerSettings();
 SlicerResult result;
 Canvas canvas = new Canvas();
 Slider layerSlider = new Slider();
 TextBlock statsText = new TextBlock();
 TextBlock layerInfoText = new TextBlock();
 ComboBox heightCombo = new ComboBox();
 ComboBox infillCombo = new ComboBox();
 Button exportBtn = new Button();

 public SlicerWindow(Window owner, Model targetModel) {
  if (owner != null && owner.IsLoaded && owner.IsVisible) {
   Owner = owner;
  }
  model = targetModel;
  Title = "CadSketch Pro Slicer — " + (model != null ? model.Name : "3D Print Preparation");
  Width = 840;
  Height = 640;
  WindowStartupLocation = WindowStartupLocation.CenterOwner;

  Grid root = new Grid();
  root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) });
  root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
  root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(60) });
  Content = root;

  // Top Bar: Settings & Action
  Border topBar = new Border {
   Background = new SolidColorBrush(Color.FromRgb(245, 247, 249)),
   BorderBrush = new SolidColorBrush(Color.FromRgb(215, 222, 228)),
   BorderThickness = new Thickness(0, 0, 0, 1),
   Padding = new Thickness(12, 8, 12, 8)
  };
  Grid.SetRow(topBar, 0);
  root.Children.Add(topBar);

  StackPanel topPanel = new StackPanel { Orientation = Orientation.Horizontal };
  topBar.Child = topPanel;

  topPanel.Children.Add(new TextBlock { Text = "Layer Height: ", VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold });
  foreach (double h in new[] { 0.12, 0.16, 0.20, 0.28, 0.30 }) heightCombo.Items.Add(h);
  heightCombo.SelectedItem = 0.20;
  heightCombo.Width = 65;
  topPanel.Children.Add(heightCombo);

  topPanel.Children.Add(new TextBlock { Text = "  Infill: ", VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold });
  foreach (int inf in new[] { 10, 15, 20, 30, 40, 50, 80, 100 }) infillCombo.Items.Add(inf + "%");
  infillCombo.SelectedItem = "20%";
  infillCombo.Width = 70;
  topPanel.Children.Add(infillCombo);

  Button sliceBtn = new Button {
   Content = "Slice Model",
   Background = new SolidColorBrush(Color.FromRgb(0, 122, 180)),
   Foreground = Brushes.White,
   Padding = new Thickness(14, 5, 14, 5),
   Margin = new Thickness(18, 0, 0, 0),
   FontWeight = FontWeights.SemiBold
  };
  sliceBtn.Click += (s, e) => PerformSlice();
  topPanel.Children.Add(sliceBtn);

  exportBtn.Content = "Export G-Code…";
  exportBtn.Padding = new Thickness(14, 5, 14, 5);
  exportBtn.Margin = new Thickness(10, 0, 0, 0);
  exportBtn.IsEnabled = false;
  exportBtn.Click += (s, e) => SaveGCode();
  topPanel.Children.Add(exportBtn);

  // Center: Toolpath Canvas
  Border canvasBorder = new Border {
   Background = new SolidColorBrush(Color.FromRgb(30, 34, 40)),
   ClipToBounds = true
  };
  Grid.SetRow(canvasBorder, 1);
  canvasBorder.Child = canvas;
  root.Children.Add(canvasBorder);

  // Bottom Bar: Slider & Stats
  Border bottomBar = new Border {
   Background = new SolidColorBrush(Color.FromRgb(245, 247, 249)),
   BorderBrush = new SolidColorBrush(Color.FromRgb(215, 222, 228)),
   BorderThickness = new Thickness(0, 1, 0, 0),
   Padding = new Thickness(15, 6, 15, 6)
  };
  Grid.SetRow(bottomBar, 2);
  root.Children.Add(bottomBar);

  DockPanel bottomDock = new DockPanel();
  bottomBar.Child = bottomDock;

  statsText.Text = "Click 'Slice Model' to compute print layers and toolpaths.";
  statsText.Foreground = new SolidColorBrush(Color.FromRgb(80, 95, 105));
  statsText.FontSize = 12;
  DockPanel.SetDock(statsText, Dock.Right);
  bottomDock.Children.Add(statsText);

  layerInfoText.Text = "Layer: -";
  layerInfoText.FontWeight = FontWeights.SemiBold;
  layerInfoText.Width = 180;
  DockPanel.SetDock(layerInfoText, Dock.Left);
  bottomDock.Children.Add(layerInfoText);

  layerSlider.Minimum = 0;
  layerSlider.Maximum = 0;
  layerSlider.IsEnabled = false;
  layerSlider.TickFrequency = 1;
  layerSlider.IsSnapToTickEnabled = true;
  layerSlider.ValueChanged += (s, e) => DrawActiveLayer();
  bottomDock.Children.Add(layerSlider);

  Loaded += (s, e) => PerformSlice();
 }

 void PerformSlice() {
  if (model == null) return;
  try {
   settings.LayerHeight = (double)heightCombo.SelectedItem;
   string infStr = (string)infillCombo.SelectedItem;
   settings.InfillDensity = double.Parse(infStr.TrimEnd('%'));

   result = SlicerEngine.Slice(model, settings);

   layerSlider.Minimum = 0;
   layerSlider.Maximum = Math.Max(0, result.Layers.Count - 1);
   layerSlider.Value = layerSlider.Maximum;
   layerSlider.IsEnabled = result.Layers.Count > 0;
   exportBtn.IsEnabled = result.Layers.Count > 0;

   TimeSpan t = TimeSpan.FromSeconds(result.TotalTimeSeconds);
   statsText.Text = result.Layers.Count + " layers · " +
                    result.TotalFilamentMeters.ToString("0.##") + " m (" +
                    result.TotalFilamentGrams.ToString("0.#") + " g) · Est: " +
                    (t.Hours > 0 ? t.Hours + "h " : "") + t.Minutes + "m " + t.Seconds + "s";

   DrawActiveLayer();
  } catch (Exception ex) {
   MessageBox.Show(this, "Slicing failed: " + ex.Message, "Slicer", MessageBoxButton.OK, MessageBoxImage.Warning);
  }
 }

 void DrawActiveLayer() {
  canvas.Children.Clear();
  if (result == null || result.Layers.Count == 0) return;

  int currentIdx = (int)Math.Round(layerSlider.Value);
  currentIdx = Math.Max(0, Math.Min(result.Layers.Count - 1, currentIdx));
  SliceLayer layer = result.Layers[currentIdx];

  layerInfoText.Text = "Layer " + (currentIdx + 1) + " / " + result.Layers.Count +
                       " (Z=" + layer.Z.ToString("0.##") + " mm)";

  double cW = canvas.ActualWidth > 10 ? canvas.ActualWidth : 800;
  double cH = canvas.ActualHeight > 10 ? canvas.ActualHeight : 450;

  var b = result.Bounds;
  double scaleX = (cW - 80) / Math.Max(1.0, b.SizeX);
  double scaleY = (cH - 80) / Math.Max(1.0, b.SizeY);
  double scale = Math.Min(scaleX, scaleY);

  Func<double, double, Point> toCanvas = (x, y) => {
   double cx = cW / 2.0 + (x - (b.X + b.SizeX / 2.0)) * scale;
   double cy = cH / 2.0 - (y - (b.Y + b.SizeY / 2.0)) * scale;
   return new Point(cx, cy);
  };

  // Draw Bed Center Grid
  Line gridX = new Line { X1 = cW / 2 - 100, Y1 = cH / 2, X2 = cW / 2 + 100, Y2 = cH / 2, Stroke = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), StrokeThickness = 1 };
  Line gridY = new Line { X1 = cW / 2, Y1 = cH / 2 - 100, X2 = cW / 2, Y2 = cH / 2 + 100, Stroke = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), StrokeThickness = 1 };
  canvas.Children.Add(gridX);
  canvas.Children.Add(gridY);

  // Draw Brim Loops (Green) & Overhang Supports (Cyan)
  foreach (var bPoly in layer.BrimLoops) {
   for (int i = 0; i < bPoly.Count; i++) {
    Point p1 = toCanvas(bPoly[i].X, bPoly[i].Y), p2 = toCanvas(bPoly[(i + 1) % bPoly.Count].X, bPoly[(i + 1) % bPoly.Count].Y);
    canvas.Children.Add(new Line { X1 = p1.X, Y1 = p1.Y, X2 = p2.X, Y2 = p2.Y, Stroke = new SolidColorBrush(Color.FromRgb(72, 208, 128)), StrokeThickness = 1.2 });
   }
  }
  foreach (var sLine in layer.SupportLines) {
   if (sLine.Count < 2) continue;
   Point p1 = toCanvas(sLine[0].X, sLine[0].Y), p2 = toCanvas(sLine[1].X, sLine[1].Y);
   canvas.Children.Add(new Line { X1 = p1.X, Y1 = p1.Y, X2 = p2.X, Y2 = p2.Y, Stroke = new SolidColorBrush(Color.FromRgb(76, 194, 245)), StrokeThickness = 1.4 });
  }

  // Draw Outer Perimeters (Orange / Red)
  foreach (var poly in layer.Perimeters) {
   if (poly.Count < 2) continue;
   for (int i = 0; i < poly.Count; i++) {
    Point p1 = toCanvas(poly[i].X, poly[i].Y);
    Point p2 = toCanvas(poly[(i + 1) % poly.Count].X, poly[(i + 1) % poly.Count].Y);
    Line l = new Line {
     X1 = p1.X, Y1 = p1.Y, X2 = p2.X, Y2 = p2.Y,
     Stroke = new SolidColorBrush(Color.FromRgb(240, 90, 60)),
     StrokeThickness = 2.0
    };
    canvas.Children.Add(l);
   }
  }

  // Draw Infill Lines (Yellow / Gold)
  foreach (var line in layer.InfillLines) {
   if (line.Count < 2) continue;
   Point p1 = toCanvas(line[0].X, line[0].Y);
   Point p2 = toCanvas(line[1].X, line[1].Y);
   Line l = new Line {
    X1 = p1.X, Y1 = p1.Y, X2 = p2.X, Y2 = p2.Y,
    Stroke = new SolidColorBrush(Color.FromRgb(230, 190, 50)),
    StrokeThickness = 1.3
   };
   canvas.Children.Add(l);
  }
 }

 void SaveGCode() {
  if (result == null || result.Layers.Count == 0) return;
  SaveFileDialog sfd = new SaveFileDialog {
   Filter = "G-Code for 3D Printers|*.gcode",
   DefaultExt = ".gcode",
   FileName = (model != null ? model.Name : "print") + ".gcode"
  };
  if (sfd.ShowDialog(this) == true) {
   string gcode = SlicerEngine.ExportGCode(result, settings, model != null ? model.Name : "model");
   File.WriteAllText(sfd.FileName, gcode, Encoding.ASCII);
   MessageBox.Show(this, "Exported G-code successfully:\n" + sfd.FileName + "\n\nTotal Layers: " + result.Layers.Count + "\nFilament: " + result.TotalFilamentMeters.ToString("0.#") + " m", "G-Code Exported", MessageBoxButton.OK, MessageBoxImage.Information);
  }
 }
}
}
