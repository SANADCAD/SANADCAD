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
using Microsoft.Win32;

namespace CadSketch {
public partial class MainWindow {
 void RegisterPillarCommands() {
  // 1. Scene Graph & Smart Components
  Add("makeComponent", "Make Smart Component", "Copy", "Convert selected object into a reusable linked component", Key.None, 0, MakeComponentDialog, () => Workspace.Selected >= 0);
  Add("insertComponent", "Instantiate Component…", "Copy", "Place a linked instance of an existing component", Key.None, 0, InsertComponentDialog);
  Add("syncComponents", "Sync Linked Instances", "Smooth", "Propagate edits from the selected component instance to all linked copies", Key.None, 0, SyncComponentAction, () => Workspace.Selected >= 0);
  Add("manageLayers", "Layers & Groups…", "Axes", "Manage scene layers, visibility, and nested groups", Key.None, 0, ManageLayersDialog);

  // 2. Non-Destructive Modifier Stack
  Add("modifierStack", "Modifier Stack…", "Mesh", "Add, edit, or collapse non-destructive modifiers (Extrude, Bevel, Array, Mirror, Subdivide, Shell)", Key.None, 0, ModifierStackDialog, () => Workspace.Selected >= 0);

  // 4. Parametric Dimensions
  Add("editParametric", "Parametric Properties…", "Settings", "Edit parametric dimensions of the selected shape or architectural element", Key.None, 0, ParametricDialog, () => Workspace.Selected >= 0 && Document.Items[Workspace.Selected].Parametric != null);

  // 5. Smart Architecture (BIM)
  Add("bimWall", "Create Wall…", "Box", "Create a parametric architectural wall", Key.None, 0, CreateWallDialog);
  Add("bimOpening", "Insert Window / Door…", "FacePlane", "Cut an opening in a wall and insert a linked Window or Door", Key.None, 0, InsertBimOpeningDialog, () => Workspace.Selected >= 0);
  Add("bimSlab", "Create Floor Slab…", "Box", "Create a parametric structural floor slab", Key.None, 0, CreateSlabDialog);
  Add("bimStair", "Create Staircase…", "Box", "Create a parametric staircase", Key.None, 0, CreateStairDialog);
  Add("bimRoof", "Create Gable Roof…", "Box", "Create a parametric gable roof", Key.None, 0, CreateRoofDialog);
  Add("bimSchedule", "Quantity Takeoff Schedule…", "MeshCheck", "View architectural quantities, areas, and volumes or export CSV", Key.None, 0, ShowBimScheduleDialog);

  // 6. Formats & Asset Library
  Add("exportGlb", "Export glTF / GLB…", "Export", "Export PBR model to glTF 2.0 / binary GLB", Key.None, 0, () => ExportProFormat("glb"));
  Add("exportUsda", "Export USD (.usda)…", "Export", "Export scene to Universal Scene Description ASCII", Key.None, 0, () => ExportProFormat("usda"));
  Add("exportIfc", "Export IFC (.ifc)…", "Export", "Export BIM model to STEP IFC", Key.None, 0, () => ExportProFormat("ifc"));
  Add("assetLibrary", "Asset & Furniture Library…", "Box", "Insert built-in parametric furniture and architectural assets", Key.None, 0, AssetLibraryDialog);

  // 7. Plugins & Python Automation
  Add("pluginRunner", "Plugins & Python Scripting…", "Settings", "Run C# plugins or Python automation scripts in a permission sandbox", Key.None, 0, PluginConsoleDialog);

  // 8. AI Design Assistant & Universal AI Agent Bridge
  Add("aiAssistant", "AI Agent Bridge & Design Assistant…", "Search", "Connect any AI Agent (HTTP 127.0.0.1:18765 / File Inbox / CLI) or type Arabic/English & DSL commands to draw instantly", Key.F2, 0, AiAssistantDialog);
 }

 void AddPillarMenus(Menu menu) {
  MenuItem arch = Menu(menu, "_Architecture");
  Items(arch, new[] { "bimLevels", "|", "bimWall", "bimOpening", "bimColumn", "bimCurtainWall", "bimRailing", "bimSlab", "bimStair", "bimRoof", "|", "addAssocDim", "exportSheetPdf", "floorplanTo3D", "|", "bimClashCheck", "bimSchedule", "|", "assetLibrary", "|", "importStepIfc", "exportStep", "exportGlb", "exportUsda", "exportIfc" });
  MenuItem pro = Menu(menu, "_Pro");
  Items(pro, new[] { "makeComponent", "insertComponent", "syncComponents", "manageLayers", "|", "modifierStack", "editParametric", "sketchConstraints", "uvEditor", "|", "pluginRunner", "aiAssistant" });
 }

 void MakeComponentDialog() {
  Model m = Document.Items[Workspace.Selected];
  string cname = AskValue("Make Smart Component", "Component name", m.Name);
  if (string.IsNullOrWhiteSpace(cname)) return;
  Document.Checkpoint();
  ComponentDefinition def = Document.Graph.CreateComponent(m, cname);
  Document.Notify();
  Workspace.Report("Created Smart Component '" + def.Name + "' (" + def.Id.Substring(0, 6) + ").");
 }

 void InsertComponentDialog() {
  if (Document.Graph.Components.Count == 0) throw new Exception("No Smart Components defined yet. Select an object and click Make Smart Component first.");
  var list = Document.Graph.Components.Values.ToList();
  double[] off = Parameters("Instantiate Component: " + list[0].Name, new[] { "Offset X", "Offset Y", "Offset Z" }, new[] { 3.0, 0.0, 0.0 });
  if (off == null) return;
  Model inst = Document.Graph.InstantiateComponent(list[0].Id, new Vector3D(off[0], off[1], off[2]));
  Document.Add(inst);
  Workspace.Select(Document.Items.Count - 1, -1);
  Workspace.Fit();
 }

 void SyncComponentAction() {
  Model m = Document.Items[Workspace.Selected];
  if (string.IsNullOrEmpty(m.ComponentId)) throw new Exception("Selected object is not a Smart Component instance.");
  Document.Checkpoint();
  int updated = Document.Graph.SyncInstancesFrom(Document, m);
  Document.Notify();
  Workspace.Report("Synced " + updated + " linked component instance(s).");
 }

 void ManageLayersDialog() {
  Window d = new Window { Owner = this, Title = "Layers & Scene Graph", Width = 420, Height = 380, WindowStartupLocation = WindowStartupLocation.CenterOwner };
  StackPanel sp = new StackPanel { Margin = new Thickness(16) }; d.Content = sp;
  sp.Children.Add(new TextBlock { Text = "Scene Layers (Toggle Visibility)", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
  foreach (LayerInfo l in Document.Graph.Layers) {
   LayerInfo layer = l;
   CheckBox cb = new CheckBox { Content = layer.Name + " (" + Document.Items.Count(m => m.LayerName == layer.Name) + " objects)", IsChecked = layer.Visible, Margin = new Thickness(0, 3, 0, 3) };
   cb.Click += (s, e) => Document.Graph.SetLayerVisibility(Document, layer.Name, cb.IsChecked == true);
   sp.Children.Add(cb);
  }
  Button groupBtn = new Button { Content = "Group Selected Objects", Margin = new Thickness(0, 14, 0, 4), Padding = new Thickness(8, 5, 8, 5) };
  groupBtn.Click += (s, e) => Run(() => {
   var sel = Workspace.Selection.Where(c => c.Model != null).Select(c => c.Model).Distinct().ToList();
   if (sel.Count == 0 && Workspace.Selected >= 0) sel.Add(Document.Items[Workspace.Selected]);
   string gid = Document.Graph.GroupModels(sel, "Group " + (Document.Graph.GroupNames.Count + 1));
   Workspace.Report("Grouped " + sel.Count + " object(s) into " + gid);
  });
  sp.Children.Add(groupBtn);
  d.ShowDialog();
 }

 void ModifierStackDialog() {
  Model m = Document.Items[Workspace.Selected];
  Window d = new Window { Owner = this, Title = "Non-Destructive Modifier Stack — " + m.Name, Width = 460, Height = 440, WindowStartupLocation = WindowStartupLocation.CenterOwner };
  DockPanel root = new DockPanel { Margin = new Thickness(14) }; d.Content = root;
  ListBox lb = new ListBox { Height = 210, Margin = new Thickness(0, 0, 0, 10) };
  Action refresh = () => {
   lb.Items.Clear();
   foreach (MeshModifier mod in m.Modifiers) lb.Items.Add((mod.Enabled ? "[ON] " : "[OFF] ") + mod.Describe());
  };
  refresh();
  WrapPanel btns = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) }; DockPanel.SetDock(btns, Dock.Top); root.Children.Add(btns);
  Action<string, Func<MeshModifier>> addMod = (label, ctor) => {
   Button b = new Button { Content = "+ " + label, Margin = new Thickness(0, 0, 5, 5), Padding = new Thickness(7, 4, 7, 4) };
   b.Click += (s, e) => Run(() => { Document.Checkpoint(); m.AddModifier(ctor()); Document.Notify(); refresh(); });
   btns.Children.Add(b);
  };
  addMod("Bevel", () => new BevelModifier { Inset = 0.08, Height = 0.05 });
  addMod("Array", () => new ArrayModifier { Count = 3, OffsetX = Math.Max(1.0, m.Bounds().SizeX * 1.2) });
  addMod("Mirror", () => new MirrorModifier { Axis = "X", KeepOriginal = true });
  addMod("Subdivide", () => new SubdivideModifier { Levels = 1 });
  addMod("Shell", () => new ShellModifier { Thickness = Math.Max(0.05, m.Bounds().SizeX * 0.08) });
  addMod("Smooth", () => new SmoothModifier { Angle = 45 });

  StackPanel bot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; DockPanel.SetDock(bot, Dock.Bottom); root.Children.Add(bot);
  Button toggleBtn = new Button { Content = "Toggle On/Off", Margin = new Thickness(0, 0, 6, 0) };
  toggleBtn.Click += (s, e) => {
   int i = lb.SelectedIndex; if (i < 0 || i >= m.Modifiers.Count) return;
   Document.Checkpoint(); m.Modifiers[i].Enabled = !m.Modifiers[i].Enabled; m.EvaluateModifiers(); Document.Notify(); refresh();
  };
  Button collapseBtn = new Button { Content = "Collapse Stack" };
  collapseBtn.Click += (s, e) => { Document.Checkpoint(); m.CollapseModifiers(); Document.Notify(); refresh(); };
  bot.Children.Add(toggleBtn); bot.Children.Add(collapseBtn);
  root.Children.Add(lb);
  d.ShowDialog();
 }

 void ParametricDialog() {
  Model m = Document.Items[Workspace.Selected];
  ParametricSpec spec = m.Parametric;
  string[] keys = spec.Params.Keys.ToArray();
  double[] vals = keys.Select(k => spec.Params[k]).ToArray();
  double[] next = Parameters("Parametric " + spec.Kind, keys, vals, null, spec.Kind);
  if (next == null) return;
  Document.Checkpoint();
  for (int i = 0; i < keys.Length; i++) spec.Set(keys[i], next[i]);
  m.RegenerateParametric();
  Document.Notify();
  Workspace.Report("Updated parametric " + spec.Kind + ".");
 }

 void CreateWallDialog() {
  double[] n = Parameters("Create Wall", new[] { "Length", "Thickness", "Height" }, new[] { 5.0, 0.2, 3.0 }, null, "Wall");
  if (n == null) return;
  Model wall = BimArchitecture.CreateWall(Workspace.WorldCursor, Workspace.WorldCursor + new Vector3D(n[0], 0, 0), n[1], n[2]);
  Document.Add(wall); Workspace.Select(Document.Items.Count - 1, -1); Workspace.Fit();
 }

 void InsertBimOpeningDialog() {
  Model wall = Document.Items[Workspace.Selected];
  double[] n = Parameters("Insert Window / Door", new[] { "Width", "Height", "Offset along wall", "Sill height (0=Door)" }, new[] { 1.2, 1.2, 1.0, 0.9 });
  if (n == null) return;
  string kind = n[3] < 0.05 ? "Door" : "Window";
  Model updatedWall;
  Model insert = BimArchitecture.InsertLinkedOpening(wall, kind, n[0], n[1], n[2], n[3], out updatedWall);
  Document.Checkpoint();
  Document.Items[Workspace.Selected] = updatedWall;
  Document.Items.Add(insert);
  Document.Notify();
  Workspace.Report("Inserted linked " + kind + " opening into " + wall.Name + ".");
 }

 void CreateSlabDialog() {
  double[] n = Parameters("Create Floor Slab", new[] { "Width", "Depth", "Thickness" }, new[] { 6.0, 5.0, 0.25 }, null, "Box");
  if (n == null) return;
  Document.Add(BimArchitecture.CreateFloorSlab(Workspace.WorldCursor, n[0], n[1], n[2]));
  Workspace.Select(Document.Items.Count - 1, -1); Workspace.Fit();
 }

 void CreateStairDialog() {
  double[] n = Parameters("Create Staircase", new[] { "Width", "Step Rise", "Step Run", "Step Count" }, new[] { 1.2, 0.18, 0.28, 10 }, null, "Stair");
  if (n == null) return;
  Document.Add(BimArchitecture.CreateStaircase(Workspace.WorldCursor, n[0], n[1], n[2], (int)Math.Round(n[3])));
  Workspace.Select(Document.Items.Count - 1, -1); Workspace.Fit();
 }

 void CreateRoofDialog() {
  double[] n = Parameters("Create Gable Roof", new[] { "Width", "Depth", "Pitch (deg)", "Overhang" }, new[] { 6.0, 5.0, 25.0, 0.35 }, null, "Roof");
  if (n == null) return;
  Document.Add(BimArchitecture.CreateGableRoof(Workspace.WorldCursor, n[0], n[1], n[2], n[3]));
  Workspace.Select(Document.Items.Count - 1, -1); Workspace.Fit();
 }

 void ShowBimScheduleDialog() {
  List<BimScheduleRow> rows = BimArchitecture.GenerateSchedule(Document.Items);
  string text = string.Join("\n", rows.Select(r => string.Format(CultureInfo.InvariantCulture, "{0,-12} | {1,-18} | Qty: {2,2} | Area: {3,7:0.##} | Vol: {4,7:0.##}", r.Category, r.Material, r.Count, r.Area, r.Volume)));
  if (string.IsNullOrWhiteSpace(text)) text = "No visible objects in scene.";
  if (MessageBox.Show(this, text + "\n\nExport CSV schedule?", "BIM Quantity Takeoff Schedule", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes) {
   SaveFileDialog d = new SaveFileDialog { Filter = "CSV|*.csv", DefaultExt = ".csv", FileName = "bim-schedule.csv" };
   if (d.ShowDialog(this) == true) File.WriteAllText(d.FileName, BimArchitecture.ScheduleCsv(Document.Items));
  }
 }

 void ExportProFormat(string ext) {
  SaveFileDialog d = new SaveFileDialog { Filter = ext.ToUpperInvariant() + "|*." + ext, DefaultExt = "." + ext, FileName = "model." + ext };
  if (d.ShowDialog(this) != true) return;
  if (ext == "glb") AssetAndFormatIO.ExportGltf(d.FileName, Document.Items, true);
  else if (ext == "usda") AssetAndFormatIO.ExportUsda(d.FileName, Document.Items);
  else if (ext == "ifc") AssetAndFormatIO.ExportIfc(d.FileName, Document.Items);
  Workspace.Report("Exported " + d.FileName);
 }

 void AssetLibraryDialog() {
  Window d = new Window { Owner = this, Title = "Asset & Furniture Library", Width = 340, Height = 340, WindowStartupLocation = WindowStartupLocation.CenterOwner };
  StackPanel sp = new StackPanel { Margin = new Thickness(14) }; d.Content = sp;
  sp.Children.Add(new TextBlock { Text = "Click an asset to insert at cursor:", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
  foreach (string asset in AssetAndFormatIO.BuiltInAssets) {
   string name = asset;
   Button b = new Button { Content = name, Margin = new Thickness(0, 3, 0, 3), Padding = new Thickness(8, 5, 8, 5) };
   b.Click += (s, e) => { Document.Add(AssetAndFormatIO.CreateLibraryAsset(name, Workspace.WorldCursor)); Workspace.Select(Document.Items.Count - 1, -1); Workspace.Fit(); d.Close(); };
   sp.Children.Add(b);
  }
  d.ShowDialog();
 }

 void PluginConsoleDialog() {
  Window d = new Window { Owner = this, Title = "Plugins & Python Automation", Width = 580, Height = 460, WindowStartupLocation = WindowStartupLocation.CenterOwner };
  DockPanel root = new DockPanel { Margin = new Thickness(12) }; d.Content = root;
  StackPanel top = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) }; DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
  ComboBox lang = new ComboBox { Width = 120, Margin = new Thickness(0, 0, 8, 0) }; lang.Items.Add("Python"); lang.Items.Add("C# Plugin"); lang.SelectedIndex = 0; top.Children.Add(lang);
  CheckBox allowWrite = new CheckBox { Content = "Allow Modify Geometry", IsChecked = true, VerticalAlignment = VerticalAlignment.Center }; top.Children.Add(allowWrite);
  TextBox code = new TextBox { AcceptsReturn = true, FontFamily = new FontFamily("Consolas"), Text = "cad.add_box('PyBox', 0, 0, 0, 2, 2, 1.5, 'Marble · Nero Gold')" };
  Button runBtn = new Button { Content = "Run Script", Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(12, 6, 12, 6) }; DockPanel.SetDock(runBtn, Dock.Bottom); root.Children.Add(runBtn);
  runBtn.Click += (s, e) => Run(() => {
   PluginPermission perms = PluginPermission.ReadScene | PluginPermission.RunPython | (allowWrite.IsChecked == true ? PluginPermission.ModifyGeometry : PluginPermission.None);
   string outMsg = lang.SelectedIndex == 0 ? PluginManager.RunPythonScript(code.Text, Document, perms) : PluginManager.CompileAndRunCSharp(code.Text, Document, perms);
   Workspace.Fit();
   MessageBox.Show(d, outMsg, "Script Output");
  });
  root.Children.Add(code);
  d.ShowDialog();
 }

 void AiAssistantDialog() {
  Window d = new Window { Owner = this, Title = "AI Agent Bridge & Universal Design Studio (F2)", Width = 650, Height = 540, WindowStartupLocation = WindowStartupLocation.CenterOwner };
  StackPanel sp = new StackPanel { Margin = new Thickness(16) }; d.Content = sp;
  Border statusBanner = new Border { Background = new SolidColorBrush(Color.FromRgb(228, 246, 238)), BorderBrush = new SolidColorBrush(Color.FromRgb(118, 200, 158)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 10) };
  StackPanel bannerCol = new StackPanel();
  bannerCol.Children.Add(new TextBlock { Text = "● Universal AI Agent Bridge Active — Zero-Setup Ready for ChatGPT, Claude, Antigravity & Scripts", FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(20, 95, 60)) });
  bannerCol.Children.Add(new TextBlock { Text = "HTTP REST API:  http://127.0.0.1:" + AiAgentBridge.DefaultPort + "/draw   |   GET /state   |   GET /render.png\nLive Inbox Drop: " + AiAgentBridge.InboxDir + "\nCLI Headless:    CadSketch-Studio.exe --ai \"HOUSE 8 6 3.2; TREE -2 -1 0\" --render out.png", FontSize = 11, FontFamily = new FontFamily("Consolas"), Foreground = new SolidColorBrush(Color.FromRgb(35, 75, 58)), Margin = new Thickness(0, 4, 0, 0) });
  statusBanner.Child = bannerCol;
  sp.Children.Add(statusBanner);

  sp.Children.Add(new TextBlock { Text = "Type or paste any AI command (Arabic, English, Multi-line DSL, JSON, or Python):", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
  TextBox promptBox = new TextBox { AcceptsReturn = true, Height = 120, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Consolas"), Text = "CLEAR\nHOUSE 8 6 3.2\nTREE -2.5 -1.5 0\nLAMP 9.5 -1.2 0\nTEXT3D text=\"CadSketch AI\" height=1.2 depth=0.35 material=\"Gold\"", Padding = new Thickness(8), Margin = new Thickness(0, 0, 0, 8) };
  sp.Children.Add(promptBox);

  WrapPanel presets = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
  Action<string, string> addPreset = (label, script) => {
   Button pb = new Button { Content = label, Margin = new Thickness(0, 0, 6, 4), Padding = new Thickness(8, 3, 8, 3), FontSize = 11 };
   pb.Click += (s, e) => { promptBox.Text = script; };
   presets.Children.Add(pb);
  };
  addPreset("🏠 فيلا مع حديقة", "CLEAR\nارسم منزل 8 6 3.2 مع سقف وحديقة\nTABLE 2.5 2 0.25\nCHAIR 2.0 2 0.25\nTEXT3D text=\"بسم الله\" height=1.1 depth=0.3 material=\"Gold\"");
  addPreset("⚙ استوديو وتروس", "CLEAR\nSTUDIO\nGEAR 1.8 0.28 20 0.5 material=\"Gold\"\nMOVE 0 5 0");
  addPreset("🏛 قاعة أعمدة وقبة", "CLEAR\nSLAB 10 10 0.3 material=\"Marble · Nero Gold\"\nCYLINDER 1 1 0 0.45 4 material=\"Marble\"\nCYLINDER 9 1 0 0.45 4 material=\"Marble\"\nCYLINDER 1 9 0 0.45 4 material=\"Marble\"\nCYLINDER 9 9 0 0.45 4 material=\"Marble\"\nDOME 5 5 4 3.5 material=\"Gold\"");
  addPreset("🔧 أنبوب كروم وصامولة", "CLEAR\nPIPE 1.5 1.05 4.0 material=\"Metal · Chrome\"\nHEXNUT 2.2 0.9 1.0 material=\"Metal · Brushed Steel\"\nMOVE 4.5 0 0");
  sp.Children.Add(presets);

  TextBox previewBox = new TextBox { Height = 125, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontFamily = new FontFamily("Consolas"), Margin = new Thickness(0, 0, 0, 10) };
  sp.Children.Add(previewBox);

  StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; sp.Children.Add(row);
  Button copyEndpointBtn = new Button { Content = "Copy AI Guide Path", Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(10, 6, 10, 6) };
  Button execBtn = new Button { Content = "▶ Draw / Execute Now (Undoable)", Background = Accent, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, Padding = new Thickness(14, 6, 14, 6) };
  copyEndpointBtn.Click += (s, e) => {
   AiAgentBridge.WriteAgentGuide();
   try { Clipboard.SetText(AiAgentBridge.GuidePath); } catch { }
   previewBox.Text = "Saved & copied AI Agent Guide path to clipboard:\n" + AiAgentBridge.GuidePath + "\n\nGive this file path or http://127.0.0.1:" + AiAgentBridge.DefaultPort + "/help to any AI agent!";
  };
  execBtn.Click += (s, e) => Run(() => {
   string jsonRes = AiAgentBridge.ExecuteUniversalPayload(promptBox.Text, Document, Workspace, this);
   AiAgentBridge.WriteSceneStateSnapshot(Document, Workspace);
   previewBox.Text = jsonRes;
  });
  row.Children.Add(copyEndpointBtn);
  row.Children.Add(execBtn);
  d.ShowDialog();
 }
}
}
