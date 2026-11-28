using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Microsoft.Win32;

namespace CadSketch {
// Unified UI Commands, Menus & Dialogs for Pro Modeling, BIM, Render & Diagnostics
public partial class MainWindow {
 readonly WalkthroughAnimator walkthrough = new WalkthroughAnimator();
 DispatcherTimer walkthroughTimer;
 double walkthroughPlayTime = 0;

 void RegisterMasterSuiteCommands() {
  // S1: UV Mapping
  Add("uvEditor", "2D UV Mapping Editor…", "Paint", "Configure Planar, Box, Triplanar, Cylindrical, or Spherical UV projection, rotation, scale & 2D UV preview", Key.U, ModifierKeys.Control | ModifierKeys.Shift, OpenUvEditorDialog, () => Workspace.Selected >= 0);

  // S2: 3D Fillet, 3D Chamfer, Inset Face, Gizmo, Custom Pivot, 2D Constraint Solver
  Add("solidFillet3D", "3D Solid Edge Fillet…", "Fillet", "Round 3D edges of the selected solid or selected face perimeter while keeping the solid closed", Key.None, 0, () => SolidFilletChamferDialog(false), () => Workspace.Selected >= 0);
  Add("solidChamfer3D", "3D Solid Edge Chamfer…", "Chamfer", "Bevel/chamfer 3D edges of the selected solid or face perimeter", Key.None, 0, () => SolidFilletChamferDialog(true), () => Workspace.Selected >= 0);
  Add("insetFaceCmd", "Inset / Outset Face…", "Offset", "Create a precise inner or outer frame loop on the selected face", Key.I, 0, InsetFaceDialog, () => Workspace.Selected >= 0 && Workspace.Face >= 0);
  Add("toggleGizmo", "Toggle 3D Transform Gizmo", "Axes", "Show or hide interactive X/Y/Z Move, Rotate & Scale gizmo handles", Key.G, ModifierKeys.Control, () => { Workspace.ShowTransformGizmo = !Workspace.ShowTransformGizmo; Workspace.Rebuild(); Workspace.Report("3D Transform Gizmo: " + (Workspace.ShowTransformGizmo ? "ON" : "OFF")); });
  Add("setCustomPivot", "Set / Reset Custom Pivot", "Axes", "Set custom transform pivot to current snapped cursor point (or reset to object center)", Key.None, 0, ToggleCustomPivotAction);
  Add("sketchConstraints", "2D Sketch Constraint Solver…", "Sketch", "Apply Horizontal, Vertical, Parallel, Perpendicular, Equal, or Distance constraints with DOF check", Key.None, 0, SketchConstraintsDialog, () => Workspace.Selected >= 0);

  // S3: Live Section Plane, Two-Point Perspective, 4-Up Quad Viewport
  Add("sectionPlane", "Live Section Plane (Section View)…", "Slicer", "Slice through buildings & solids interactively in GPU PBR, Modeling, and Sheets", Key.K, ModifierKeys.Control, OpenSectionPlaneDialog);
  Add("twoPointPersp", "Two-Point Architectural Perspective", "Perspective", "Keep vertical building lines strictly vertical (architectural tilt-shift camera)", Key.None, 0, ToggleTwoPointPerspective);
  Add("quadViewport", "4-Up Quad Viewport (Top/Front/Right/3D)", "Iso", "Toggle synchronized 4-view engineering layout alongside 3D viewport", Key.Q, ModifierKeys.Control | ModifierKeys.Shift, () => { Workspace.QuadViewEnabled = !Workspace.QuadViewEnabled; Workspace.Rebuild(); Workspace.Report("4-Up Multi-Viewport: " + (Workspace.QuadViewEnabled ? "Enabled" : "Single View")); });

  // S4: BIM Levels, Columns, Curtain Wall, Railing, Clash Detection, Associative Dimensions, 2D Sheets (PDF/SVG), STEP/IFC Import, Laser Nesting
  Add("bimLevels", "BIM Levels & Story Elevations…", "Axes", "Manage building story levels and auto-stretch bound walls & columns", Key.None, 0, BimLevelsDialog);
  Add("bimColumn", "Create Structural Column…", "Box", "Create a concrete rectangular or circular BIM column", Key.None, 0, CreateColumnDialog);
  Add("bimCurtainWall", "Create Glass Curtain Wall…", "FacePlane", "Create a parametric mullion-and-glass architectural curtain wall", Key.None, 0, CreateCurtainWallDialog);
  Add("bimRailing", "Create Architectural Railing…", "Tube", "Create a parametric steel post-and-handrail assembly", Key.None, 0, CreateRailingDialog);
  Add("bimClashCheck", "Clash Detection & Scene Validation…", "MeshCheck", "Detect solid overlaps, non-manifold shells, and unsupported floating elements", Key.None, 0, RunClashAndValidationDialog);
  Add("addAssocDim", "Add Associative Dimension…", "Measure", "Attach a live updating Linear, Vertical, or Radial dimension to selected geometry", Key.D, ModifierKeys.Control | ModifierKeys.Shift, AddAssociativeDimensionDialog);
  Add("exportSheetPdf", "Generate 2D Construction Sheet (PDF / SVG)…", "Print", "Generate multi-view Plan, Section, Front & Right Elevations with Title Block to Vector PDF or SVG", Key.P, ModifierKeys.Control, ExportConstructionSheetDialog);
  Add("importStepIfc", "Import STEP / IFC CAD Model…", "Open", "Import mechanical STEP (.step/.stp) or architectural BIM IFC (.ifc) models", Key.None, 0, ImportStepOrIfcDialog);
  Add("exportStep", "Export STEP AP214 Solid (.step)…", "Export", "Export 3D solids to ISO 10303-21 STEP B-Rep for SolidWorks / Fusion 360 / AutoCAD", Key.None, 0, ExportStepDialog);
  Add("laserNesting", "2D Laser / CNC Sheet Nesting…", "Slicer", "Extract flat parts with kerf compensation, nest onto a sheet, and export DXF + Cut List", Key.None, 0, LaserNestingDialog);

  // S5 & S6: Floorplan-to-3D, Walkthrough Animator, Undo History, GPU Compute Benchmark
  Add("floorplanTo3D", "Floorplan Image to 3D BIM…", "Open", "Vectorize a 2D floorplan image into 3D parametric walls & slab", Key.None, 0, FloorplanTo3DDialog);
  Add("walkthroughAnim", "Camera Walkthrough & Sun Animator…", "Render", "Record camera & sun keyframes, play smooth walkthroughs, or export animated GIF", Key.None, 0, WalkthroughDialog);
  Add("undoHistory", "Transaction Undo History…", "Undo", "Inspect delta undo transactions and revert to any step", Key.H, ModifierKeys.Control | ModifierKeys.Shift, () => new UndoHistoryWindow(this, Document).ShowDialog());
  Add("gpuComputeBench", "GPU Geometry Compute Benchmark (1M Vertices)…", "Render", "Benchmark Direct3D 11 Compute Shaders (cs_5_0) vs CPU on 1,000,000 vertices in VRAM", Key.None, 0, RunGpuComputeBenchmarkDialog);
  Add("gpuPathTracer", "GPU Monte Carlo Path Tracer (Direct3D 11 Compute)…", "Render", "Launch real multi-bounce Monte Carlo GPU Path Tracing with BVH, Soft Sun, GI, Glass Refraction & AOV passes", Key.R, ModifierKeys.Control | ModifierKeys.Shift, () => new GpuPathTracerWindow(this, Document, Workspace.Frame).ShowDialog());
  Add("perfMonitor", "Hardware Telemetry & CPU/GPU Scheduler Monitor…", "MeshCheck", "Inspect real-time GPU/VRAM/RAM/Triangles telemetry, switch performance profiles, and run 10K–1M benchmarks", Key.None, 0, () => new PerformanceMonitorWindow(this, Document, Workspace).Show());
  Add("xrefAttach", "Attach External Reference (XREF)…", "Open", "Attach another .cadsketch project as a linked External Reference", Key.None, 0, AttachXrefDialog);
  Add("xrefReload", "Reload Modified XREFs", "Open", "Reload any modified External Reference files linked to this scene", Key.None, 0, () => { int n = Document.Graph.ReloadModifiedXrefs(Document); Document.Notify(); Workspace.Report("Reloaded " + n + " modified XREF(s)."); });
  Add("geomNodesEval", "Procedural Geometry Nodes Array…", "Array", "Evaluate a non-destructive Geometry Node Graph (Box → Fillet → Array)", Key.None, 0, RunGeometryNodesDialog);
  Add("engineDiag", "Engine & SDK Diagnostics (DX12 / DXR / OCCT / VRAM)…", "MeshCheck", "Inspect DirectX 12 DXR, Open CASCADE native probe, and Unified VRAM Cache telemetry", Key.None, 0, ShowEngineDiagnosticsDialog);
  Add("ws2dCad", "Workspace: 2D CAD Drafting", "Top", "Switch to Top-Down Orthographic Sketch Drafting mode", Key.None, 0, () => ApplyWorkspacePreset("2D CAD"));
  Add("ws3dModel", "Workspace: 3D Modeling", "Perspective", "Switch to 3D Perspective Modeling mode", Key.None, 0, () => ApplyWorkspacePreset("3D Modeling"));
  Add("wsBimArch", "Workspace: BIM Architecture", "Iso", "Switch to BIM Architectural Two-Point Perspective & Studio mode", Key.None, 0, () => ApplyWorkspacePreset("BIM Architecture"));
  Add("wsGpuRender", "Workspace: GPU Render Studio", "Render", "Switch to Live Direct3D 11 PBR Studio mode", Key.None, 0, () => ApplyWorkspacePreset("GPU Render Studio"));
 }

 void ApplyWorkspacePreset(string preset) {
  if (preset == "2D CAD") {
   Workspace.SetGpuLive(false);
   Workspace.Studio = false;
   Workspace.TwoPointPerspective = false;
   Workspace.SetView("Top");
   Workspace.SetPlane("XY");
  } else if (preset == "3D Modeling") {
   Workspace.SetGpuLive(false);
   Workspace.Studio = false;
   Workspace.TwoPointPerspective = false;
   Workspace.SetView("Perspective");
  } else if (preset == "BIM Architecture") {
   Workspace.SetGpuLive(false);
   Workspace.Studio = true;
   Workspace.TwoPointPerspective = true;
   Workspace.SetView("Perspective");
  } else if (preset == "GPU Render Studio") {
   Workspace.Studio = true;
   Workspace.SetView("Perspective");
   Workspace.SetGpuLive(true);
  }
  Workspace.Refresh();
  Workspace.Report("Workspace switched to: " + preset);
 }

 void AttachXrefDialog() {
  OpenFileDialog dlg = new OpenFileDialog { Filter = "CadSketch Project (*.cadsketch)|*.cadsketch", Title = "Attach External Reference (XREF)" };
  if (dlg.ShowDialog(this) != true) return;
  int count = Document.Graph.AttachXref(Document, dlg.FileName);
  Document.Notify();
  Workspace.Report("Attached XREF '" + Path.GetFileName(dlg.FileName) + "' (" + count + " objects).");
 }

 void RunGeometryNodesDialog() {
  double[] vals = Parameters("Procedural Geometry Node Graph", new[] { "Box Size", "Array Count", "Spacing X", "Fillet Radius" }, new[] { 1.0, 3.0, 2.0, 0.08 });
  if (vals == null) return;
  var graph = new GeometryNodeGraph {
   Name = "UI Procedural Array",
   OutputNode = new ArrayNode {
    Count = Math.Max(1, (int)Math.Round(vals[1])),
    Step = new Vector3D(vals[2], 0, 0),
    Inputs = {
     new FilletNode {
      Radius = Math.Max(0, vals[3]),
      Chamfer = true,
      Inputs = { new PrimitiveBoxNode { Width = vals[0], Depth = vals[0], Height = vals[0] } }
     }
    }
   }
  };
  Model res = graph.Evaluate();
  if (res == null) return;
  Document.RecordUndoStep("Geometry Nodes Graph");
  Document.Items.Add(res);
  Document.Notify();
  Workspace.Report("Geometry Nodes generated '" + res.Name + "' (" + res.Faces.Count + " faces).");
 }

 void ShowEngineDiagnosticsDialog() {
  var dx12 = Dx12RayTracingEngine.Probe();
  var occt = OpenCascadeBridge.Probe();
  string msg =
   "Direct3D 12 / DXR: " + dx12.AdapterName + " | DXR Supported: " + dx12.IsDxrSupported + " (" + dx12.TierLabel + ")\n" +
   "Open CASCADE Native Bridge: " + (occt.IsNativeOcctLoaded ? "LOADED (" + occt.NativeLibraryPath + ")" : "NOT INSTALLED (Fallback: " + occt.BackendName + ")") + "\n" +
   "Unified Scene Cache: BuildHits=" + UnifiedSceneBufferCache.BuildHits + ", CacheHits=" + UnifiedSceneBufferCache.CacheHits + "\n" +
   "XREF Attachments: " + Document.Graph.XrefTimestamps.Count;
  MessageBox.Show(this, msg, "CadSketch Engine & SDK Diagnostics", MessageBoxButton.OK, MessageBoxImage.Information);
 }

 void RunGpuComputeBenchmarkDialog() {
  using (GpuGeometryCompute gpu = new GpuGeometryCompute()) {
   if (!gpu.IsAvailable) throw new Exception("Hardware Direct3D 11 Compute (cs_5_0) is unavailable on this GPU.");
   GpuGeometryCompute.ComputeBenchmarkReport rep = gpu.RunMillionVertexBenchmark(1000000);
   MessageBox.Show(this, rep.Summary(), "GPU-First Geometry Compute Benchmark (Direct3D 11 cs_5_0)", MessageBoxButton.OK, MessageBoxImage.Information);
   Workspace.Report("GPU Compute (1M vertices): " + rep.GpuResidentDispatchMs.ToString("0.2", CultureInfo.InvariantCulture) + " ms vs CPU " + rep.CpuTransformMs.ToString("0.1", CultureInfo.InvariantCulture) + " ms (" + rep.ResidentSpeedup.ToString("0.1", CultureInfo.InvariantCulture) + "x faster).");
  }
 }

 void OpenUvEditorDialog() {
  if (Workspace.Selected < 0 || Workspace.Selected >= Document.Items.Count) return;
  new UvInspectorWindow(this, Document, Document.Items[Workspace.Selected], Workspace.Face).ShowDialog();
 }

 void SolidFilletChamferDialog(bool chamfer) {
  if (Workspace.Selected < 0 || Workspace.Selected >= Document.Items.Count) return;
  Model m = Document.Items[Workspace.Selected];
  Rect3D b = m.Bounds();
  double defR = b.IsEmpty ? 0.15 : Math.Round(Math.Max(0.02, Math.Min(b.SizeX, Math.Min(b.SizeY, b.SizeZ)) * 0.12), 3);
  double[] vals = chamfer
   ? Parameters("3D Solid Edge Chamfer", new[] { "Chamfer Distance (" + Document.Unit + ")" }, new[] { defR }, Workspace.Face >= 0 ? "Applies chamfer around selected Face " + Workspace.Face + "." : "Applies 3D chamfer to all sharp edges of " + m.Name + ".")
   : Parameters("3D Solid Edge Fillet", new[] { "Fillet Radius (" + Document.Unit + ")", "Arc Segments (2–10)" }, new[] { defR, 4.0 }, Workspace.Face >= 0 ? "Applies curved fillet around selected Face " + Workspace.Face + "." : "Applies 3D curved fillet to all sharp edges of " + m.Name + ".");
  if (vals == null) return;
  int segs = chamfer ? 1 : (int)Math.Round(vals[1]);
  Model res = SolidEdgeFillet.ApplySolidFilletOrChamfer(m, Workspace.Face, vals[0], segs, chamfer);
  Document.RecordUndoStep(chamfer ? "3D Edge Chamfer" : "3D Edge Fillet");
  Document.Items[Workspace.Selected] = res;
  Workspace.Face = -1;
  Document.Notify();
  Workspace.Report((chamfer ? "Chamfered " : "Filleted ") + res.Name + " (" + res.Faces.Count + " faces, Closed=" + res.IsClosed() + ").");
 }

 void InsetFaceDialog() {
  if (Workspace.Selected < 0 || Workspace.Face < 0) return;
  Model m = Document.Items[Workspace.Selected];
  double[] vals = Parameters("Inset / Outset Face", new[] { "Inset Distance (+ inward, - outward)" }, new[] { 0.15 });
  if (vals == null) return;
  Model copy = m.Copy();
  copy.InsetFace(Workspace.Face, vals[0]);
  Document.RecordUndoStep("Inset Face");
  Document.Items[Workspace.Selected] = copy;
  Document.Notify();
  Workspace.Report("Inset face applied (" + vals[0].ToString("0.###", CultureInfo.InvariantCulture) + ").");
 }

 void ToggleCustomPivotAction() {
  if (Workspace.CustomPivot.HasValue) {
   Workspace.CustomPivot = null;
   Workspace.Rebuild();
   Workspace.Report("Custom Pivot reset to object/face center.");
  } else {
   Workspace.CustomPivot = Workspace.WorldCursor;
   Workspace.Rebuild();
   Workspace.Report(string.Format(CultureInfo.InvariantCulture, "Custom Pivot locked at ({0:0.##}, {1:0.##}, {2:0.##}).", Workspace.WorldCursor.X, Workspace.WorldCursor.Y, Workspace.WorldCursor.Z));
  }
 }

 void SketchConstraintsDialog() {
  if (Workspace.Selected < 0) return;
  Model m = Document.Items[Workspace.Selected];
  if (m.Vertices.Count < 2) throw new Exception("Selected object needs at least 2 vertices.");
  Window d = new Window { Owner = this, Title = "2D Sketch Constraint Solver — " + m.Name, Width = 440, Height = 320, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner };
  StackPanel sp = new StackPanel { Margin = new Thickness(16) }; d.Content = sp;
  ComboBox kindBox = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
  foreach (string k in new[] { "Horizontal (Edge 0-1)", "Vertical (Edge 0-1)", "Exact Edge Length (Edge 0-1)", "Equal Adjacent Edges (0-1 = 1-2)", "Perpendicular Corner (0-1 ⊥ 1-2)", "Regularize All Edges Equal" }) kindBox.Items.Add(k);
  kindBox.SelectedIndex = 2;
  sp.Children.Add(new TextBlock { Text = "Constraint Rule:", Margin = new Thickness(0, 0, 0, 4) });
  sp.Children.Add(kindBox);
  sp.Children.Add(new TextBlock { Text = "Target Value (Length / Angle if applicable):", Margin = new Thickness(0, 4, 0, 4) });
  double curEdge = (m.Vertices[1] - m.Vertices[0]).Length;
  TextBox valBox = new TextBox { Text = curEdge.ToString("0.###", CultureInfo.InvariantCulture), Margin = new Thickness(0, 0, 0, 10) };
  sp.Children.Add(valBox);
  TextBlock statusTxt = new TextBlock { Foreground = Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12), Text = "Vertices: " + m.Vertices.Count + " (2D DOF before constraints = " + (m.Vertices.Count * 2) + ")" };
  sp.Children.Add(statusTxt);
  Button solveBtn = new Button { Content = "Solve Constraints", IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(14, 6, 14, 6) };
  solveBtn.Click += (s, e) => Run(() => {
   List<SketchGeometricConstraint> list = new List<SketchGeometricConstraint>();
   list.Add(new SketchGeometricConstraint { Kind = SketchConstraintKind.Fixed, VertexA = 0, FixedPosition = m.Vertices[0] });
   double tv = Geometry.Parse(Workspace.NormalizeNumber(valBox.Text));
   int idx = kindBox.SelectedIndex;
   if (idx == 0) list.Add(new SketchGeometricConstraint { Kind = SketchConstraintKind.Horizontal, VertexA = 0, VertexB = 1 });
   else if (idx == 1) list.Add(new SketchGeometricConstraint { Kind = SketchConstraintKind.Vertical, VertexA = 0, VertexB = 1 });
   else if (idx == 2) list.Add(new SketchGeometricConstraint { Kind = SketchConstraintKind.Length, VertexA = 0, VertexB = 1, TargetValue = tv });
   else if (idx == 3 && m.Vertices.Count >= 3) list.Add(new SketchGeometricConstraint { Kind = SketchConstraintKind.EqualLength, VertexA = 0, VertexB = 1, VertexC = 1, VertexD = 2 });
   else if (idx == 4 && m.Vertices.Count >= 3) list.Add(new SketchGeometricConstraint { Kind = SketchConstraintKind.Perpendicular, VertexA = 0, VertexB = 1, VertexC = 1, VertexD = 2 });
   else if (idx == 5) {
    for (int v = 0; v < m.Vertices.Count; v++) list.Add(new SketchGeometricConstraint { Kind = SketchConstraintKind.Length, VertexA = v, VertexB = (v + 1) % m.Vertices.Count, TargetValue = tv });
   }
   Document.RecordUndoStep("2D Sketch Constraints");
   ConstraintSolveReport rep = SketchConstraintSolver.Solve(m, list);
   Document.Notify();
   statusTxt.Text = rep.Summary;
   Workspace.Report("Constraint Solver: " + rep.Summary);
  });
  sp.Children.Add(solveBtn);
  d.ShowDialog();
 }

 void OpenSectionPlaneDialog() {
  new SectionPlaneDialog(this, Document, Workspace).ShowDialog();
 }

 void ToggleTwoPointPerspective() {
  Workspace.Perspective = true;
  Workspace.TwoPointPerspective = !Workspace.TwoPointPerspective;
  Workspace.Rebuild();
  Workspace.Report("Two-Point Architectural Perspective: " + (Workspace.TwoPointPerspective ? "ON (verticals locked upright)" : "Standard 3-Point Perspective"));
 }

 void BimLevelsDialog() {
  BimConnectedExtensions.EnsureDefaultLevels(Document);
  Window d = new Window { Owner = this, Title = "BIM Story Levels & Parametric Elevations", Width = 460, Height = 360, WindowStartupLocation = WindowStartupLocation.CenterOwner };
  StackPanel sp = new StackPanel { Margin = new Thickness(16) }; d.Content = sp;
  sp.Children.Add(new TextBlock { Text = "Edit story elevations (bound walls/columns stretch automatically):", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });
  List<Tuple<BimLevel, TextBox>> rows = new List<Tuple<BimLevel, TextBox>>();
  foreach (BimLevel lvl in Document.Levels) {
   DockPanel r = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
   r.Children.Add(new TextBlock { Text = lvl.Name + " (" + lvl.Id + ")", Width = 200, VerticalAlignment = VerticalAlignment.Center });
   TextBox tb = new TextBox { Text = lvl.Elevation.ToString("0.###", CultureInfo.InvariantCulture) };
   r.Children.Add(tb);
   sp.Children.Add(r);
   rows.Add(Tuple.Create(lvl, tb));
  }
  Button bindBtn = new Button { Content = "Bind Selected Object to Ground → Level 1", Margin = new Thickness(0, 10, 0, 6), IsEnabled = Workspace.Selected >= 0 && Document.Levels.Count >= 2 };
  bindBtn.Click += (s, e) => {
   Model m = Document.Items[Workspace.Selected];
   m.BimMetadata["BaseLevelId"] = Document.Levels[0].Id;
   m.BimMetadata["TopLevelId"] = Document.Levels[1].Id;
   Workspace.Report("Bound " + m.Name + " between " + Document.Levels[0].Name + " and " + Document.Levels[1].Name + ".");
  };
  sp.Children.Add(bindBtn);
  Button applyBtn = new Button { Content = "Update Levels & Regenerate Building", IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 8, 0, 0) };
  applyBtn.Click += (s, e) => Run(() => {
   Document.RecordUndoStep("Update BIM Levels");
   int totalUpdated = 0;
   foreach (var pair in rows) {
    double nv = Geometry.Parse(Workspace.NormalizeNumber(pair.Item2.Text));
    totalUpdated += BimConnectedExtensions.UpdateLevelElevation(Document, pair.Item1.Id, nv);
   }
   Workspace.Report("Updated BIM Levels (" + totalUpdated + " bound element(s) stretched).");
   d.DialogResult = true;
  });
  sp.Children.Add(applyBtn);
  d.ShowDialog();
 }

 void CreateColumnDialog() {
  double[] v = Parameters("Create Structural Column", new[] { "Width / Diameter", "Depth", "Height", "Circular (1=Yes, 0=Rect)" }, new[] { 0.4, 0.4, 3.2, 0.0 });
  if (v == null) return;
  Document.Add(BimConnectedExtensions.CreateColumn(Workspace.WorldCursor, v[0], v[1], v[2], v[3] >= 0.5));
  Workspace.Select(Document.Items.Count - 1, -1); Workspace.Fit();
 }

 void CreateCurtainWallDialog() {
  double[] v = Parameters("Create Glass Curtain Wall", new[] { "Length", "Height", "Columns", "Rows" }, new[] { 6.0, 3.2, 4.0, 2.0 });
  if (v == null) return;
  Document.Add(BimConnectedExtensions.CreateCurtainWall(Workspace.WorldCursor, Workspace.WorldCursor + new Vector3D(v[0], 0, 0), v[1], (int)Math.Round(v[2]), (int)Math.Round(v[3])));
  Workspace.Select(Document.Items.Count - 1, -1); Workspace.Fit();
 }

 void CreateRailingDialog() {
  double[] v = Parameters("Create Architectural Railing", new[] { "Length", "Height", "Post Spacing" }, new[] { 4.0, 1.0, 1.0 });
  if (v == null) return;
  Document.Add(BimConnectedExtensions.CreateRailing(Workspace.WorldCursor, Workspace.WorldCursor + new Vector3D(v[0], 0, 0), v[1], v[2]));
  Workspace.Select(Document.Items.Count - 1, -1); Workspace.Fit();
 }

 void RunClashAndValidationDialog() {
  SceneValidationReport rep = EngineeringSceneValidator.Validate(Document);
  string msg = "Scene Health: " + (rep.IsValid ? "✓ VALID (Production Ready)" : "⚠ ISSUES DETECTED") +
   "\nVisible Objects: " + rep.ObjectCount +
   "\nSolid Clashes: " + rep.Clashes.Count +
   "\nFloating Unsupported Objects: " + rep.FloatingObjects.Count +
   "\nOpen/Non-Manifold Shells: " + rep.NonManifoldObjects.Count +
   (rep.Warnings.Count > 0 ? "\n\nDetails:\n• " + string.Join("\n• ", rep.Warnings.Take(12)) : "\n\nZero clashes and zero floating elements detected.");
  MessageBox.Show(this, msg, "BIM Clash Detection & Engineering Validation", MessageBoxButton.OK, rep.IsValid ? MessageBoxImage.Information : MessageBoxImage.Warning);
 }

 void AddAssociativeDimensionDialog() {
  Point3D a = new Point3D(0, 0, 0), b = new Point3D(5, 0, 0);
  string idA = "", idB = "";
  int vA = -1, vB = -1;
  if (Workspace.Selected >= 0 && Workspace.Selected < Document.Items.Count) {
   Model m = Document.Items[Workspace.Selected];
   idA = idB = m.PersistentId;
   if (m.Vertices.Count >= 2) {
    vA = 0; vB = 1;
    a = m.Vertices[0]; b = m.Vertices[1];
   }
  }
  AssociativeDimension dim = new AssociativeDimension {
   Kind = DimensionKind.Aligned,
   ModelIdA = idA, VertexA = vA, FallbackA = a,
   ModelIdB = idB, VertexB = vB, FallbackB = b
  };
  Document.Dimensions.Add(dim);
  Workspace.Rebuild();
  Workspace.Report("Added Associative Dimension: " + dim.FormattedLabel(Document));
 }

 void ExportConstructionSheetDialog() {
  double[] p = Parameters("2D Construction Documentation Sheet", new[] { "Section Cut Elevation Z (" + Document.Unit + ")" }, new[] { 1.2 }, "Generates 4 associative views (Floor Plan, Front Elevation, Section Cut, Right Elevation) + Dimensions + ISO Title Block.");
  if (p == null) return;
  SaveFileDialog d = new SaveFileDialog { Filter = "Vector PDF Sheet (*.pdf)|*.pdf|Scalable Vector Sheet (*.svg)|*.svg", DefaultExt = ".pdf", FileName = "Architectural-Sheet-A101.pdf" };
  if (d.ShowDialog(this) != true) return;
  string title = filePath != null ? Path.GetFileNameWithoutExtension(filePath).ToUpperInvariant() : "CADSKETCH ARCHITECTURAL PROJECT";
  if (d.FileName.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) DocumentationSheets.ExportSheetSvg(d.FileName, Document, title, "A-101", p[0]);
  else DocumentationSheets.ExportSheetPdf(d.FileName, Document, title, "A-101", p[0]);
  Workspace.Report("Exported 2D Construction Sheet: " + d.FileName);
 }

 void ImportStepOrIfcDialog() {
  OpenFileDialog d = new OpenFileDialog { Filter = "STEP / IFC CAD Models (*.step;*.stp;*.ifc)|*.step;*.stp;*.ifc|STEP AP214 (*.step;*.stp)|*.step;*.stp|BIM IFC (*.ifc)|*.ifc" };
  if (d.ShowDialog(this) != true) return;
  StepIfcImportReport report = StepAndIfcExchange.ImportStepOrIfcWithReport(d.FileName);
  if (report.Models.Count == 0) {
   string warnMsg = report.Warnings.Count > 0 ? "\n\nWarnings:\n• " + string.Join("\n• ", report.Warnings.Take(10)) : "";
   throw new Exception("No valid STEP/IFC geometry entities could be imported from file." + warnMsg);
  }
  Document.RecordUndoStep("Import STEP/IFC");
  foreach (Model m in report.Models) Document.Items.Add(m);
  Document.Notify();
  Workspace.Select(Document.Items.Count - 1, -1);
  Workspace.Fit();
  Workspace.Report("Imported " + report.Models.Count + " object(s) from " + Path.GetFileName(d.FileName) + (report.SkippedElements.Count > 0 ? " (" + report.SkippedElements.Count + " skipped — see warning)" : "."));
  if (report.Warnings.Count > 0) {
   MessageBox.Show(this, "Imported " + report.Models.Count + " object(s), skipped " + report.SkippedElements.Count + " element(s) without resolvable geometry (no default fallback boxes were fabricated):\n\n• " + string.Join("\n• ", report.Warnings.Take(12)), "STEP / IFC Import Warnings", MessageBoxButton.OK, MessageBoxImage.Warning);
  }
 }

 void ExportStepDialog() {
  SaveFileDialog d = new SaveFileDialog { Filter = "STEP ISO-10303-21 AP214 (*.step)|*.step", DefaultExt = ".step", FileName = "model.step" };
  if (d.ShowDialog(this) != true) return;
  StepAndIfcExchange.ExportStep(d.FileName, Document.Items);
  Workspace.Report("Exported STEP AP214 solid B-Rep: " + d.FileName);
 }

 void LaserNestingDialog() {
  double[] p = Parameters("2D Laser / CNC Sheet Nesting", new[] { "Sheet Width (" + Document.Unit + ")", "Sheet Height (" + Document.Unit + ")", "Laser Kerf Compensation (" + Document.Unit + ")", "Part Spacing (" + Document.Unit + ")" }, new[] { 24.0, 12.0, 0.02, 0.25 });
  if (p == null) return;
  NestingReport rep = SheetNester.NestParts(Document.Items, p[0], p[1], p[2], p[3]);
  if (MessageBox.Show(this, "Nested " + rep.Placements.Count + " part(s) · Sheet Utilization: " + rep.UtilizationPercent.ToString("0.1", CultureInfo.InvariantCulture) + "%\n\nCut List:\n" + rep.CutListSummary + "\nSave nested Laser DXF?", "Laser / CNC Nesting", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes) {
   SaveFileDialog sd = new SaveFileDialog { Filter = "Laser DXF (*.dxf)|*.dxf", DefaultExt = ".dxf", FileName = "laser-nested.dxf" };
   if (sd.ShowDialog(this) == true) {
    SheetNester.ExportNestedDxf(sd.FileName, rep);
    Workspace.Report("Exported nested laser DXF: " + sd.FileName);
   }
  }
 }

 void FloorplanTo3DDialog() {
  OpenFileDialog od = new OpenFileDialog { Filter = "Floorplan Image (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp" };
  if (od.ShowDialog(this) != true) return;
  double[] vals = Parameters("Floorplan Image to 3D BIM", new[] { "Overall Width (" + Document.Unit + ")", "Wall Height (" + Document.Unit + ")", "Wall Thickness (" + Document.Unit + ")", "Scale Confirmed by User (1=Yes, 0=Inferred)" }, new[] { 12.0, 3.0, 0.2, 1.0 });
  if (vals == null) return;
  int walls = FloorplanBuilder.ConvertImageToBim(od.FileName, Document, vals[0], vals[3] >= 0.5, vals[1], vals[2]);
  Workspace.Fit();
  Workspace.Report("Floorplan-to-3D created " + walls + " parametric wall(s) + slab.");
 }

 void WalkthroughDialog() {
  Window d = new Window { Owner = this, Title = "Architectural Walkthrough & Sun-Study Animator", Width = 460, Height = 340, WindowStartupLocation = WindowStartupLocation.CenterOwner };
  StackPanel sp = new StackPanel { Margin = new Thickness(16) }; d.Content = sp;
  ListBox lb = new ListBox { Height = 150, Margin = new Thickness(0, 0, 0, 10) };
  Action refresh = () => {
   lb.Items.Clear();
   for (int i = 0; i < walkthrough.Keyframes.Count; i++) {
    WalkthroughKeyframe k = walkthrough.Keyframes[i];
    lb.Items.Add(string.Format(CultureInfo.InvariantCulture, "KF #{0} @ {1:0.#}s · Yaw={2:0.#}° Pitch={3:0.#}° · Sun=({4:0.#}°, {5:0.#}°)", i + 1, k.TimeSeconds, k.Yaw, k.Pitch, k.SunAzimuth, k.SunElevation));
   }
  };
  refresh();
  sp.Children.Add(lb);
  WrapPanel btns = new WrapPanel();
  Button addKf = new Button { Content = "+ Capture Current View", Margin = new Thickness(0, 0, 6, 6) };
  addKf.Click += (s, e) => {
   double nextT = walkthrough.Keyframes.Count == 0 ? 0.0 : walkthrough.Keyframes[walkthrough.Keyframes.Count - 1].TimeSeconds + 2.0;
   walkthrough.AddKeyframe(Workspace.Frame, nextT, 210 + walkthrough.Keyframes.Count * 25, 38);
   refresh();
  };
  Button playBtn = new Button { Content = "▶ Play in Viewport", Margin = new Thickness(0, 0, 6, 6) };
  playBtn.Click += (s, e) => {
   if (walkthrough.Keyframes.Count < 2) { MessageBox.Show(d, "Capture at least 2 camera views first."); return; }
   walkthroughPlayTime = walkthrough.Keyframes[0].TimeSeconds;
   if (walkthroughTimer == null) {
    walkthroughTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
    walkthroughTimer.Tick += (ts, te) => {
     double endT = walkthrough.Keyframes[walkthrough.Keyframes.Count - 1].TimeSeconds;
     if (walkthroughPlayTime > endT) { walkthroughTimer.Stop(); return; }
     double az, el;
     CameraFrame cf = walkthrough.Evaluate(walkthroughPlayTime, out az, out el);
     Workspace.Target = cf.Target; Workspace.Yaw = cf.Yaw; Workspace.Pitch = cf.Pitch; Workspace.WidthWorld = cf.Width;
     Workspace.Rebuild();
     walkthroughPlayTime += 0.033;
    };
   }
   walkthroughTimer.Start();
  };
  Button exportGif = new Button { Content = "Export Walkthrough GIF…", Margin = new Thickness(0, 0, 6, 6) };
  exportGif.Click += (s, e) => Run(() => {
   SaveFileDialog sd = new SaveFileDialog { Filter = "Animated GIF (*.gif)|*.gif", DefaultExt = ".gif", FileName = "walkthrough.gif" };
   if (sd.ShowDialog(d) == true) {
    walkthrough.ExportAnimatedGifWalkthrough(sd.FileName, Document.Items, 640, 360, 24, 6);
    Workspace.Report("Exported Walkthrough GIF: " + sd.FileName);
   }
  });
  Button clearBtn = new Button { Content = "Clear", Margin = new Thickness(0, 0, 6, 6) };
  clearBtn.Click += (s, e) => { walkthrough.Keyframes.Clear(); refresh(); };
  btns.Children.Add(addKf); btns.Children.Add(playBtn); btns.Children.Add(exportGif); btns.Children.Add(clearBtn);
  sp.Children.Add(btns);
  d.ShowDialog();
 }
}
}
