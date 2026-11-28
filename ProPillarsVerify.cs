using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using CadSketch;

class ProPillarsVerify {
 static int failures;
 static void Check(bool ok, string msg) { Console.WriteLine((ok ? "PASS: " : "FAIL: ") + msg); if (!ok) failures++; }

 [STAThread]
 static int Main() {
  // 1. Scene Graph, Layers, Groups, Smart Components & Linked Instances
  Scene scene = new Scene();
  Model win1 = ModelIO.Box("WindowUnit", 0, 0, 0, 1.2, 0.1, 1.5, Colors.LightBlue);
  win1.LayerName = "Architecture";
  scene.Add(win1);
  ComponentDefinition comp = scene.Graph.CreateComponent(win1, "StandardWindow");
  Model win2 = scene.Graph.InstantiateComponent(comp.Id, new Vector3D(4, 0, 0));
  scene.Add(win2);
  win1.Finish = "Gold";
  int synced = scene.Graph.SyncInstancesFrom(scene, win1);
  Check(synced == 1 && scene.Items[1].Finish == "Gold", "Pillar 1: Linked component instance synced Finish across all instances");
  string gid = scene.Graph.GroupModels(new[] { scene.Items[0], scene.Items[1] }, "FacadeWindows");
  Check(!string.IsNullOrEmpty(gid) && scene.Items[0].GroupId == gid, "Pillar 1: Nested group assignment");
  scene.Graph.SetLayerVisibility(scene, "Architecture", false);
  Check(!scene.Items[0].Visible && !scene.Items[1].Visible, "Pillar 1: Layer visibility toggles all objects in layer");
  scene.Graph.SetLayerVisibility(scene, "Architecture", true);

  // 2. Non-Destructive Modifier Stack
  Model modBox = ModelIO.Box("ModBox", 0, 0, 0, 2, 2, 2, Colors.Gray);
  modBox.AddModifier(new ArrayModifier { Count = 3, OffsetX = 3 });
  Check(modBox.Faces.Count == 18 && Math.Abs(modBox.Bounds().SizeX - 8.0) < 1e-4, "Pillar 2: ArrayModifier non-destructively builds 3 copies");
  modBox.Modifiers[0].Enabled = false;
  modBox.EvaluateModifiers();
  Check(modBox.Faces.Count == 6 && Math.Abs(modBox.Bounds().SizeX - 2.0) < 1e-4, "Pillar 2: Disabling modifier restores original geometry non-destructively");

  // 3. Direct3D 11 HLSL PBR GPU Engine
  var gpu = new GpuRenderViewport(new[] { modBox });
  gpu.Measure(new Size(320, 180)); gpu.Arrange(new Rect(0, 0, 320, 180)); gpu.UpdateLayout();
  var cam = new CameraFrame { Target = new Point3D(1, 1, 1), Yaw = -55, Pitch = 30, Width = 6 };
  var rset = new RenderSettings();
  gpu.ApplyCameraAndEnvironment(cam, rset);
  bool prog = gpu.StepProgressive();
  BitmapSource snap = gpu.CaptureGpuFrame(320, 180);
  byte[] px = new byte[320 * 180 * 4]; snap.CopyPixels(px, 320 * 4, 0);
  int nonZero = 0; for (int i = 0; i < px.Length; i += 4) if (px[i] + px[i + 1] + px[i + 2] > 10) nonZero++;
  Check(gpu.EngineName.Contains("Direct3D 11") && prog && nonZero > 1000, "Pillar 3: Direct3D 11 HLSL PBR engine rendered + progressive accumulation");

  // 4. Parametric Modeling & Constraint Solver
  Model pBox = ModelIO.Box("ParamBox", 0, 0, 0, 2, 2, 2, Colors.Silver);
  pBox.Parametric = new ParametricSpec { Kind = "Box", Origin = new Point3D(0, 0, 0) };
  pBox.Parametric.Set("Width", 2); pBox.Parametric.Set("Depth", 2); pBox.Parametric.Set("Height", 2);
  pBox.UpdateParametric("Width", 7.5);
  Check(Math.Abs(pBox.Bounds().SizeX - 7.5) < 1e-4, "Pillar 4: Parametric Width update regenerated geometry to 7.5");
  List<Point3D> pts = new List<Point3D> { new Point3D(0, 0, 0), new Point3D(3, 1.2, 0) };
  ConstraintSolver.Solve(pts, new[] {
   new SketchConstraint { Kind = ConstraintKind.Horizontal, A0 = 0, A1 = 1 },
   new SketchConstraint { Kind = ConstraintKind.FixedLength, A0 = 0, A1 = 1, Value = 10.0 }
  });
  Check(Math.Abs(pts[0].Y - pts[1].Y) < 1e-4 && Math.Abs((pts[1] - pts[0]).Length - 10.0) < 1e-3, "Pillar 4: ConstraintSolver solved Horizontal + FixedLength=10");

  // 5. Smart Architectural BIM
  Model wall = BimArchitecture.CreateWall(new Point3D(0, 0, 0), new Point3D(6, 0, 0), 0.2, 3.0);
  Model updatedWall;
  Model winGlass = BimArchitecture.InsertLinkedOpening(wall, "Window", 1.4, 1.2, 1.5, 0.9, out updatedWall);
  Model slab = BimArchitecture.CreateFloorSlab(new Point3D(0, 0, 0), 6, 4, 0.25);
  Model stair = BimArchitecture.CreateStaircase(new Point3D(1, 1, 0), 1.2, 0.18, 0.28, 8);
  Model roof = BimArchitecture.CreateGableRoof(new Point3D(0, 0, 3), 6, 4, 25, 0.3);
  List<BimScheduleRow> sched = BimArchitecture.GenerateSchedule(new[] { updatedWall, winGlass, slab, stair, roof });
  Check(updatedWall.IsClosed() && winGlass.BimCategory == "Window" && sched.Count >= 4, "Pillar 5: BIM Wall+Window opening, Slab, Stair, Roof & Schedule");

  // 6. glTF/GLB, USD, IFC & Asset Library
  string tmp = Path.Combine(Path.GetTempPath(), "CadPillars_" + Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(tmp);
  try {
   string glb = Path.Combine(tmp, "out.glb"), usda = Path.Combine(tmp, "out.usda"), ifc = Path.Combine(tmp, "out.ifc");
   AssetAndFormatIO.ExportGltf(glb, new[] { updatedWall, slab }, true);
   AssetAndFormatIO.ExportUsda(usda, new[] { updatedWall, slab });
   AssetAndFormatIO.ExportIfc(ifc, new[] { updatedWall, winGlass, slab, stair, roof });
   byte[] glbBytes = File.ReadAllBytes(glb);
   Check(glbBytes.Length > 100 && glbBytes[0] == 'g' && glbBytes[1] == 'l', "Pillar 6: Binary GLB exported with valid glTF header");
   Check(File.ReadAllText(usda).Contains("#usda 1.0"), "Pillar 6: USDA exported");
   Check(File.ReadAllText(ifc).Contains("IFCWALLSTANDARDCASE") && File.ReadAllText(ifc).Contains("IFCWINDOW"), "Pillar 6: IFC exported with BIM classes");
   Model table = AssetAndFormatIO.CreateLibraryAsset("Dining Table", new Point3D());
   Check(table.Faces.Count > 10, "Pillar 6: Built-in Asset Library generated Dining Table");
  } finally { Directory.Delete(tmp, true); }

  // 7. Plugins & Python Automation + Security Sandbox
  Scene pScene = new Scene();
  bool sandboxBlocked = false;
  try {
   PluginManager.CompileAndRunCSharp(
    "using CadSketch; public class BadPlug : ICadPlugin { public string Name { get { return \"Bad\"; } } public string Version { get { return \"1.0\"; } } public PluginPermission RequiredPermissions { get { return PluginPermission.ModifyGeometry; } } public void Execute(CadPluginContext c) { c.AddBox(\"X\",0,0,0,1,1,1,\"Paint\"); } }",
    pScene, PluginPermission.ReadScene);
  } catch (UnauthorizedAccessException) { sandboxBlocked = true; }
  Check(sandboxBlocked, "Pillar 7: Sandbox blocked ungranted ModifyGeometry permission");
  string pyOut = PluginManager.RunPythonScript("cad.add_box('PyTestBox', 0, 0, 0, 3, 2, 1, 'Gold')\nprint('PY_OK')", pScene, PluginPermission.All);
  Check(pyOut.Contains("PY_OK") && pScene.Items.Count == 1 && pScene.Items[0].Name == "PyTestBox", "Pillar 7: Python automation script created geometry via cadsketch_api");

  // 8. AI Design Assistant (Arabic & English + Undo)
  Scene aiScene = new Scene();
  AiCommandPlan plan = AiDesignAssistant.PlanFromPrompt("اصنع غرفة 6 5 3 مع نافذة وسقف", aiScene, -1);
  AiDesignAssistant.ApplyPlan(plan, aiScene);
  Check(aiScene.Items.Count >= 6, "Pillar 8: AI Assistant built architectural room with window and roof from Arabic prompt");
  aiScene.Undo();
  Check(aiScene.Items.Count == 0, "Pillar 8: AI Assistant plan is cleanly undoable in one step");

  return failures == 0 ? 0 : 1;
 }
}
