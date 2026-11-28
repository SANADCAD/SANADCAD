using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace CadSketch {
// S5 (Hardened .NET 8): Official Model Context Protocol (MCP JSON-RPC 2.0) Server using native System.Text.Json
// + Single-Pass Side-Effect-Free Dry-Run Engineering Validation Gate
// + Floorplan-to-3D BIM Converter + Architectural Walkthrough & Sun-Study Animator!

public class SceneValidationReport {
 public bool IsValid = true;
 public int ObjectCount;
 public List<string> FloatingObjects = new List<string>();
 public List<BimClashResult> Clashes = new List<BimClashResult>();
 public List<string> NonManifoldObjects = new List<string>();
 public List<string> DegenerateObjects = new List<string>();
 public List<string> BlockedSideEffects = new List<string>();
 public List<string> Warnings = new List<string>();

 public string ToJson() {
  return JsonSerializer.Serialize(new Dictionary<string, object> {
   { "valid", IsValid },
   { "objectCount", ObjectCount },
   { "floatingObjects", FloatingObjects },
   { "nonManifoldObjects", NonManifoldObjects },
   { "degenerateObjects", DegenerateObjects },
   { "blockedSideEffects", BlockedSideEffects },
   { "clashes", Clashes.Select(c => new Dictionary<string, object> {
    { "a", c.ObjectA }, { "b", c.ObjectB }, { "volume", Math.Round(c.OverlapVolume, 4) }, { "severity", c.Severity }
   }).ToList() },
   { "warnings", Warnings }
  });
 }
}

public static class EngineeringSceneValidator {
 static readonly string[] SideEffectVerbs = { "SAVE", "EXPORT", "LOAD", "OPEN", "RENDER", "QUIT", "EXIT", "SHELL", "EXEC" };

 public static string SanitizeForDryRun(string payload, List<string> blockedOut) {
  if (string.IsNullOrWhiteSpace(payload)) return "";
  StringBuilder safe = new StringBuilder();
  string[] lines = payload.Replace("\r\n", "\n").Split('\n');
  foreach (string raw in lines) {
   string trimmed = raw.Trim();
   if (trimmed.Length == 0) continue;
   string firstWord = trimmed.Split(new[] { ' ', '\t', ';', '(' }, StringSplitOptions.RemoveEmptyEntries)[0].ToUpperInvariant();
   bool blocked = false;
   foreach (string verb in SideEffectVerbs) {
    if (firstWord == verb || firstWord.StartsWith(verb + "_")) { blocked = true; break; }
   }
   if (blocked) {
    if (blockedOut != null) blockedOut.Add(trimmed);
   } else {
    safe.AppendLine(raw);
   }
  }
  return safe.ToString();
 }

 public static SceneValidationReport Validate(Scene scene) {
  SceneValidationReport rep = new SceneValidationReport();
  if (scene == null) return rep;
  List<Model> visible = scene.Items.Where(m => m != null && m.Visible).ToList();
  rep.ObjectCount = visible.Count;
  Rect3D[] boxes = visible.Select(m => m.Bounds()).ToArray();

  for (int i = 0; i < visible.Count; i++) {
   Model m = visible[i];
   Rect3D b = boxes[i];

   // 0. Check non-finite coordinates & degenerate empty meshes
   bool badCoord = false;
   for (int v = 0; v < m.Vertices.Count; v++) {
    Point3D p = m.Vertices[v];
    if (double.IsNaN(p.X) || double.IsInfinity(p.X) || double.IsNaN(p.Y) || double.IsInfinity(p.Y) || double.IsNaN(p.Z) || double.IsInfinity(p.Z)) {
     badCoord = true; break;
    }
   }
   if (badCoord || m.Faces.Count == 0 || b.IsEmpty) {
    rep.DegenerateObjects.Add(m.Name);
    rep.Warnings.Add("Degenerate or non-finite geometry: " + m.Name);
    continue;
   }

   // 1. Check solid manifold closure for multi-face 3D solids
   if (m.Faces.Count >= 4 && !m.IsClosed()) {
    rep.NonManifoldObjects.Add(m.Name);
    rep.Warnings.Add("Open/non-manifold solid shell: " + m.Name);
   }

   // 2. Check for floating architectural objects (Z > 0.08 with nothing touching underneath!)
   bool isLight = MaterialProfiles.Emissive(m.Finish);
   if (!isLight && b.Z > 0.08) {
    bool supported = false;
    for (int j = 0; j < visible.Count; j++) {
     if (j == i || boxes[j].IsEmpty) continue;
     Rect3D sub = boxes[j];
     bool xOverlap = sub.X <= b.X + b.SizeX + 0.06 && sub.X + sub.SizeX + 0.06 >= b.X;
     bool yOverlap = sub.Y <= b.Y + b.SizeY + 0.06 && sub.Y + sub.SizeY + 0.06 >= b.Y;
     bool zSupports = sub.Z <= b.Z + 0.05 && (sub.Z + sub.SizeZ) >= b.Z - 0.12;
     if (xOverlap && yOverlap && zSupports) { supported = true; break; }
    }
    if (!supported) {
     rep.FloatingObjects.Add(m.Name + " (minZ=" + b.Z.ToString("0.##", CultureInfo.InvariantCulture) + ")");
     rep.Warnings.Add("Floating unsupported object: " + m.Name + " at Z=" + b.Z.ToString("0.##", CultureInfo.InvariantCulture));
    }
   }
  }

  // 3. Exact Narrow-Phase Clash Detection
  rep.Clashes = BimConnectedExtensions.DetectClashes(visible, 0.04);
  foreach (BimClashResult cl in rep.Clashes) {
   rep.Warnings.Add("Solid clash (" + cl.Severity + "): " + cl.ObjectA + " overlaps " + cl.ObjectB + " (" + cl.OverlapVolume.ToString("0.###", CultureInfo.InvariantCulture) + " u³)");
  }

  rep.IsValid = rep.DegenerateObjects.Count == 0 &&
                rep.NonManifoldObjects.Count == 0 &&
                rep.FloatingObjects.Count == 0 &&
                rep.Clashes.All(c => c.Severity != "Critical");
  return rep;
 }

 // Single-Pass Isolated Execution: runs payload ONCE on a side-effect-free Shadow Scene,
 // validates all geometry errors, and commits the validated shadow models directly in ONE atomic transaction!
 public static string ExecuteDryRunOrValidated(string payload, Scene liveScene, Workspace liveWs, MainWindow win, bool dryRunOnly, bool strictCommit) {
  List<string> blocked = new List<string>();
  string safePayload = SanitizeForDryRun(payload, blocked);

  Scene shadow = new Scene { Unit = liveScene != null ? liveScene.Unit : "m" };
  if (liveScene != null) {
   foreach (Model m in liveScene.Items) shadow.Items.Add(m.Copy());
   foreach (SceneNote n in liveScene.Notes) shadow.Notes.Add(new SceneNote { Id = n.Id, Text = n.Text, Anchor = n.Anchor, FontFamily = n.FontFamily, FontSize = n.FontSize, Bold = n.Bold, Italic = n.Italic, Color = n.Color, Visible = n.Visible });
  }
  Workspace shadowWs = new Workspace(shadow) { Width = 800, Height = 600, Studio = false };
  string execRes = AiAgentBridge.ExecuteUniversalPayload(safePayload, shadow, shadowWs, null);
  SceneValidationReport report = Validate(shadow);
  report.BlockedSideEffects.AddRange(blocked);
  if (blocked.Count > 0) {
   report.Warnings.Add("Blocked " + blocked.Count + " side-effect command(s) during isolated execution.");
  }

  if (dryRunOnly || (strictCommit && !report.IsValid) || liveScene == null) {
   return "{\"ok\":" + (report.IsValid ? "true" : "false") +
          ",\"dryRun\":" + (dryRunOnly ? "true" : "false") +
          ",\"committed\":false" +
          ",\"validation\":" + report.ToJson() +
          ",\"shadowResult\":" + execRes + "}";
  }

  // Passed validation -> commit validated shadow models DIRECTLY without executing commands a second time!
  liveScene.BeginTransaction("AI Validated Build");
  try {
   liveScene.Items = shadow.Items.Select(m => m.Copy()).ToList();
   liveScene.Notes.Clear();
   foreach (SceneNote n in shadow.Notes) liveScene.Notes.Add(n);
   liveScene.CommitTransaction();
   if (liveWs != null) { liveWs.Fit(); liveWs.Rebuild(); }
   return "{\"ok\":true,\"dryRun\":false,\"committed\":true,\"singlePass\":true,\"validation\":" + report.ToJson() + ",\"result\":" + execRes + "}";
  } catch {
   liveScene.RollbackTransaction();
   throw;
  }
 }
}

// Native Model Context Protocol (MCP 2024-11-05 JSON-RPC 2.0) Handler using .NET 8 System.Text.Json!
public static class McpProtocolServer {
 static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
 public static string GetToolsSchemaJson() {
  return "[" +
   "{\"name\":\"get_scene_state\",\"description\":\"Read full 3D scene state, objects, bounds, materials, BIM categories, and validation status.\",\"inputSchema\":{\"type\":\"object\",\"properties\":{}}}," +
   "{\"name\":\"execute_cad_commands\",\"description\":\"Execute multi-line CAD DSL, Arabic/English modeling instructions, or Python cad.* commands inside a single-pass validated Undo transaction.\",\"inputSchema\":{\"type\":\"object\",\"properties\":{\"commands\":{\"type\":\"string\",\"description\":\"Multi-line CAD DSL or Python commands\"},\"strictValidation\":{\"type\":\"boolean\",\"description\":\"Validate against floating roofs, non-manifold shells, and critical clashes before commit\"}},\"required\":[\"commands\"]}}," +
   "{\"name\":\"dry_run_validate\",\"description\":\"Simulate CAD commands on an isolated side-effect-free shadow scene without modifying the live project, returning floating-object, manifold, degenerate, and clash diagnostics.\",\"inputSchema\":{\"type\":\"object\",\"properties\":{\"commands\":{\"type\":\"string\"}},\"required\":[\"commands\"]}}," +
   "{\"name\":\"fillet_chamfer_solid\",\"description\":\"Apply watertight 3D Edge Fillet or Chamfer to a solid object.\",\"inputSchema\":{\"type\":\"object\",\"properties\":{\"objectIndex\":{\"type\":\"integer\"},\"faceIndex\":{\"type\":\"integer\"},\"radius\":{\"type\":\"number\"},\"segments\":{\"type\":\"integer\"},\"chamfer\":{\"type\":\"boolean\"}},\"required\":[\"radius\"]}}," +
   "{\"name\":\"export_2d_sheet\",\"description\":\"Generate multi-view 2D architectural construction sheet (Plan, Section, Front/Right Elevations, Dimensions, Title Block) as Vector PDF or SVG.\",\"inputSchema\":{\"type\":\"object\",\"properties\":{\"path\":{\"type\":\"string\"},\"title\":{\"type\":\"string\"},\"sectionZ\":{\"type\":\"number\"}},\"required\":[\"path\"]}}," +
   "{\"name\":\"floorplan_to_3d\",\"description\":\"Convert a 2D raster floorplan image into 3D parametric BIM walls and slab, explicitly tagging confirmed vs inferred scale.\",\"inputSchema\":{\"type\":\"object\",\"properties\":{\"imagePath\":{\"type\":\"string\"},\"confirmedWidth\":{\"type\":\"number\"},\"wallHeight\":{\"type\":\"number\"}},\"required\":[\"imagePath\"]}}" +
  "]";
 }

 public static string HandleJsonRpc(string jsonRequest, Scene scene, Workspace ws, MainWindow win) {
  JsonDocument doc;
  try {
   doc = JsonDocument.Parse(jsonRequest);
  } catch (Exception ex) {
   return JsonSerializer.Serialize(new Dictionary<string, object> {
    { "jsonrpc", "2.0" }, { "id", null },
    { "error", new Dictionary<string, object> { { "code", -32700 }, { "message", "Parse error: " + ex.Message } } }
   });
  }
  using (doc) {
   JsonElement root = doc.RootElement;
   if (root.ValueKind != JsonValueKind.Object) {
    return JsonSerializer.Serialize(new Dictionary<string, object> {
     { "jsonrpc", "2.0" }, { "id", null },
     { "error", new Dictionary<string, object> { { "code", -32600 }, { "message", "Invalid JSON-RPC Request" } } }
    });
   }

   JsonElement idEl;
   bool hasId = root.TryGetProperty("id", out idEl);
   object idObj = hasId ? JsonElementToObj(idEl) : null;
   string idRaw = hasId ? idEl.GetRawText() : "null";
   string method = GetString(root, "method", "");
   JsonElement prm;
   bool hasPrm = root.TryGetProperty("params", out prm) && prm.ValueKind == JsonValueKind.Object;

   if (method == "notifications/initialized" || method.StartsWith("notifications/")) {
    return "";
   }
   if (method == "initialize") {
    return "{\"jsonrpc\":\"2.0\",\"id\":" + idRaw + ",\"result\":{\"protocolVersion\":\"2024-11-05\",\"capabilities\":{\"tools\":{},\"resources\":{}},\"serverInfo\":{\"name\":\"CadSketch-Studio-MCP\",\"version\":\"2.2.0-net8\"}}}";
   }
   if (method == "tools/list") {
    return "{\"jsonrpc\":\"2.0\",\"id\":" + idRaw + ",\"result\":{\"tools\":" + GetToolsSchemaJson() + "}}";
   }
   if (method == "resources/list") {
    return "{\"jsonrpc\":\"2.0\",\"id\":" + idRaw + ",\"result\":{\"resources\":[{\"uri\":\"cadsketch://scene/state\",\"name\":\"Live 3D Scene State\",\"mimeType\":\"application/json\"},{\"uri\":\"cadsketch://guide\",\"name\":\"AI CAD Playbook\",\"mimeType\":\"text/markdown\"}]}}";
   }
   if (method == "resources/read") {
    string uri = hasPrm ? GetString(prm, "uri", "") : "";
    string txt = uri.Contains("guide") ? AiAgentBridge.BuildGuideMarkdown() : AiAgentBridge.BuildSceneJson(scene, ws);
    return JsonSerializer.Serialize(new Dictionary<string, object> {
     { "jsonrpc", "2.0" }, { "id", idObj },
     { "result", new Dictionary<string, object> {
      { "contents", new object[] { new Dictionary<string, object> { { "uri", uri }, { "text", txt } } } }
     } }
    });
   }
   if (method == "tools/call") {
    string toolName = hasPrm ? GetString(prm, "name", "") : "";
    JsonElement argsEl = default(JsonElement);
    bool hasArgs = hasPrm && prm.TryGetProperty("arguments", out argsEl) && argsEl.ValueKind == JsonValueKind.Object;
    try {
     string toolOut = DispatchToolCall(toolName, hasArgs, argsEl, scene, ws, win);
     return JsonSerializer.Serialize(new Dictionary<string, object> {
      { "jsonrpc", "2.0" }, { "id", idObj },
      { "result", new Dictionary<string, object> {
       { "content", new object[] { new Dictionary<string, object> { { "type", "text" }, { "text", toolOut } } } },
       { "isError", false }
      } }
     }, JsonOpts);
    } catch (Exception ex) {
     return JsonSerializer.Serialize(new Dictionary<string, object> {
      { "jsonrpc", "2.0" }, { "id", idObj },
      { "result", new Dictionary<string, object> {
       { "content", new object[] { new Dictionary<string, object> { { "type", "text" }, { "text", "Error: " + ex.Message } } } },
       { "isError", true }
      } }
     }, JsonOpts);
    }
   }
   return JsonSerializer.Serialize(new Dictionary<string, object> {
    { "jsonrpc", "2.0" }, { "id", idObj },
    { "error", new Dictionary<string, object> { { "code", -32601 }, { "message", "Method not found: " + method } } }
   });
  }
 }

 static string DispatchToolCall(string tool, bool hasArgs, JsonElement args, Scene scene, Workspace ws, MainWindow win) {
  if (tool == "get_scene_state") {
   SceneValidationReport v = EngineeringSceneValidator.Validate(scene);
   return "{\"scene\":" + AiAgentBridge.BuildSceneJson(scene, ws) + ",\"validation\":" + v.ToJson() + "}";
  }
  if (tool == "dry_run_validate") {
   string cmds = hasArgs ? GetString(args, "commands", "") : "";
   return EngineeringSceneValidator.ExecuteDryRunOrValidated(cmds, scene, ws, win, true, false);
  }
  if (tool == "execute_cad_commands") {
   string cmds = hasArgs ? GetString(args, "commands", "") : "";
   bool strict = hasArgs && GetBool(args, "strictValidation", false);
   return EngineeringSceneValidator.ExecuteDryRunOrValidated(cmds, scene, ws, win, false, strict);
  }
  if (tool == "fillet_chamfer_solid") {
   double r = hasArgs ? GetDouble(args, "radius", 0.15) : 0.15;
   int segs = (int)(hasArgs ? GetDouble(args, "segments", 4) : 4);
   int defObj = ws != null && ws.Selected >= 0 ? ws.Selected : scene.Items.Count - 1;
   int objIdx = (int)(hasArgs ? GetDouble(args, "objectIndex", defObj) : defObj);
   int faceIdx = (int)(hasArgs ? GetDouble(args, "faceIndex", -1) : -1);
   bool cham = hasArgs && GetBool(args, "chamfer", false);
   if (objIdx < 0 || objIdx >= scene.Items.Count) throw new Exception("Invalid objectIndex.");
   scene.RecordUndoStep(cham ? "3D Chamfer" : "3D Fillet");
   scene.Items[objIdx] = SolidEdgeFillet.ApplySolidFilletOrChamfer(scene.Items[objIdx], faceIdx, r, segs, cham);
   scene.Notify();
   return JsonSerializer.Serialize(new Dictionary<string, object> { { "ok", true }, { "object", scene.Items[objIdx].Name }, { "faces", scene.Items[objIdx].Faces.Count } });
  }
  if (tool == "export_2d_sheet") {
   string outPath = hasArgs ? GetString(args, "path", "") : "";
   string title = hasArgs ? GetString(args, "title", "") : "";
   double secZ = hasArgs ? GetDouble(args, "sectionZ", 1.2) : 1.2;
   if (string.IsNullOrWhiteSpace(outPath)) throw new Exception("Missing 'path' argument.");
   if (outPath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) DocumentationSheets.ExportSheetSvg(outPath, scene, title, "A-101", secZ);
   else DocumentationSheets.ExportSheetPdf(outPath, scene, title, "A-101", secZ);
   return JsonSerializer.Serialize(new Dictionary<string, object> { { "ok", true }, { "exported", outPath } });
  }
  if (tool == "floorplan_to_3d") {
   string img = hasArgs ? GetString(args, "imagePath", "") : "";
   double w = hasArgs ? GetDouble(args, "confirmedWidth", 0) : 0;
   double h = hasArgs ? GetDouble(args, "wallHeight", 3.0) : 3.0;
   int added = FloorplanBuilder.ConvertImageToBim(img, scene, w > 0 ? w : 10.0, w > 0, h, 0.2);
   return JsonSerializer.Serialize(new Dictionary<string, object> { { "ok", true }, { "wallsCreated", added }, { "scaleConfirmed", w > 0 } });
  }
  throw new Exception("Unknown MCP tool: " + tool);
 }

 static object JsonElementToObj(JsonElement el) {
  if (el.ValueKind == JsonValueKind.String) return el.GetString();
  if (el.ValueKind == JsonValueKind.Number) { long lv; if (el.TryGetInt64(out lv)) return lv; return el.GetDouble(); }
  if (el.ValueKind == JsonValueKind.True) return true;
  if (el.ValueKind == JsonValueKind.False) return false;
  return null;
 }

 static string GetString(JsonElement obj, string key, string def) {
  JsonElement v;
  if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out v)) {
   if (v.ValueKind == JsonValueKind.String) return v.GetString() ?? def;
   if (v.ValueKind != JsonValueKind.Null) return v.ToString();
  }
  return def;
 }

 static bool GetBool(JsonElement obj, string key, bool def) {
  JsonElement v;
  if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out v)) {
   if (v.ValueKind == JsonValueKind.True) return true;
   if (v.ValueKind == JsonValueKind.False) return false;
   bool b; if (v.ValueKind == JsonValueKind.String && bool.TryParse(v.GetString(), out b)) return b;
  }
  return def;
 }

 static double GetDouble(JsonElement obj, string key, double def) {
  JsonElement v;
  if (obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out v)) {
   double num;
   if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out num)) return num;
   if (v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out num)) return num;
  }
  return def;
 }

 // Runs standard stdio MCP loop (`CadSketch-Studio.exe --mcp`), forwarding to live GUI on 127.0.0.1:18765 if running!
 public static int RunStdioServer() {
  Scene headlessScene = new Scene { Unit = "m" };
  Workspace headlessWs = null;
  Thread staInit = new Thread(() => { headlessWs = new Workspace(headlessScene) { Width = 1280, Height = 720, Studio = true }; });
  staInit.SetApartmentState(ApartmentState.STA);
  staInit.Start();
  staInit.Join();

  string line;
  while ((line = Console.ReadLine()) != null) {
   if (string.IsNullOrWhiteSpace(line)) continue;
   string resp = null;
   try {
    using (var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(4) }) {
     using (var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Post, "http://127.0.0.1:" + AiAgentBridge.DefaultPort + "/mcp")) {
      string tok = Environment.GetEnvironmentVariable("CADSKETCH_API_TOKEN");
      if (!string.IsNullOrEmpty(tok)) req.Headers.TryAddWithoutValidation("X-CadSketch-Token", tok);
      req.Content = new System.Net.Http.StringContent(line, Encoding.UTF8, "application/json");
      using (var wr = client.SendAsync(req).GetAwaiter().GetResult()) {
       wr.EnsureSuccessStatusCode();
       resp = wr.Content.ReadAsStringAsync().GetAwaiter().GetResult();
      }
     }
    }
   } catch {
    resp = HandleJsonRpc(line, headlessScene, headlessWs, null);
   }
   if (!string.IsNullOrEmpty(resp)) {
    Console.Out.WriteLine(resp);
    Console.Out.Flush();
   }
  }
  return 0;
 }
}

// Floorplan-to-3D Raster Vectorizer (distinguishes UserConfirmedScale vs InferredFromImagePixels!)
public static class FloorplanBuilder {
 public static int ConvertImageToBim(string imagePath, Scene scene, double targetWidthUnits, bool userConfirmedScale, double wallHeight = 3.0, double wallThickness = 0.2) {
  if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath)) throw new Exception("Floorplan image not found: " + imagePath);
  BitmapImage bi = new BitmapImage();
  using (FileStream fs = File.OpenRead(imagePath)) {
   bi.BeginInit(); bi.StreamSource = fs; bi.CacheOption = BitmapCacheOption.OnLoad; bi.EndInit();
  }
  FormatConvertedBitmap fcb = new FormatConvertedBitmap(bi, PixelFormats.Bgra32, null, 0);
  int w = fcb.PixelWidth, h = fcb.PixelHeight;
  byte[] px = new byte[w * h * 4];
  fcb.CopyPixels(px, w * 4, 0);

  // Downsample into coarse architectural occupancy grid (max 64x64 cells) to extract clean orthogonal wall runs
  int gx = Math.Min(64, Math.Max(12, w / 6));
  int gy = Math.Min(64, Math.Max(12, h / 6));
  bool[,] dark = new bool[gx, gy];
  for (int cy = 0; cy < gy; cy++) {
   for (int cx = 0; cx < gx; cx++) {
    int x0 = cx * w / gx, x1 = Math.Max(x0 + 1, (cx + 1) * w / gx);
    int y0 = cy * h / gy, y1 = Math.Max(y0 + 1, (cy + 1) * h / gy);
    int darkCnt = 0, tot = 0;
    for (int py = y0; py < y1; py++) {
     for (int pxI = x0; pxI < x1; pxI++) {
      int idx = (py * w + pxI) * 4;
      int lum = (px[idx + 2] * 30 + px[idx + 1] * 59 + px[idx] * 11) / 100;
      if (px[idx + 3] > 100 && lum < 135) darkCnt++;
      tot++;
     }
    }
    dark[cx, cy] = darkCnt * 3 >= tot;
   }
  }

  double worldW = Math.Max(2.0, targetWidthUnits);
  double worldD = worldW * (h / (double)Math.Max(1, w));
  double cellW = worldW / gx, cellD = worldD / gy;
  string dimTag = userConfirmedScale ? "UserConfirmedScale" : "InferredFromImagePixels";

  scene.RecordUndoStep("Floorplan to 3D BIM");
  Model slab = BimArchitecture.CreateFloorSlab(new Point3D(0, 0, 0), worldW, worldD, 0.25);
  slab.Name = "Floorplan Slab (" + dimTag + ")";
  slab.BimMetadata["DimensionSource"] = dimTag;
  scene.Items.Add(slab);

  bool[,] usedH = new bool[gx, gy];
  bool[,] usedV = new bool[gx, gy];
  int wallsAdded = 0;

  // Horizontal wall runs
  for (int cy = 0; cy < gy; cy++) {
   int cx = 0;
   while (cx < gx) {
    if (!dark[cx, cy]) { cx++; continue; }
    int start = cx;
    while (cx < gx && dark[cx, cy]) cx++;
    int runLen = cx - start;
    if (runLen >= 3) {
     for (int k = start; k < cx; k++) usedH[k, cy] = true;
     double yWorld = (gy - 1 - cy + 0.5) * cellD;
     Model wall = BimArchitecture.CreateWall(new Point3D(start * cellW, yWorld, 0), new Point3D(cx * cellW, yWorld, 0), wallThickness, wallHeight);
     wall.Name = "FP Wall H" + (++wallsAdded) + (userConfirmedScale ? "" : " [Inferred]");
     wall.BimMetadata["DimensionSource"] = dimTag;
     scene.Items.Add(wall);
    }
   }
  }
  // Vertical wall runs
  for (int cx = 0; cx < gx; cx++) {
   int cy = 0;
   while (cy < gy) {
    if (!dark[cx, cy]) { cy++; continue; }
    int start = cy;
    while (cy < gy && dark[cx, cy]) cy++;
    int runLen = cy - start;
    if (runLen >= 3) {
     bool allCovered = true;
     for (int k = start; k < cy; k++) if (!usedH[cx, k]) { allCovered = false; usedV[cx, k] = true; }
     if (!allCovered) {
      double xWorld = (cx + 0.5) * cellW;
      double yStart = (gy - start) * cellD, yEnd = (gy - cy) * cellD;
      Model wall = BimArchitecture.CreateWall(new Point3D(xWorld, yEnd, 0), new Point3D(xWorld, yStart, 0), wallThickness, wallHeight);
      wall.Name = "FP Wall V" + (++wallsAdded) + (userConfirmedScale ? "" : " [Inferred]");
      wall.BimMetadata["DimensionSource"] = dimTag;
      scene.Items.Add(wall);
     }
    }
   }
  }
  scene.Notify();
  return wallsAdded;
 }
}

// Architectural Camera Walkthrough & Sun-Study Keyframe Animator
public class WalkthroughKeyframe {
 public double TimeSeconds;
 public Point3D Target;
 public double Yaw, Pitch, Width, Fov = 45;
 public double SunAzimuth = 225, SunElevation = 38;
}

public class WalkthroughAnimator {
 public readonly List<WalkthroughKeyframe> Keyframes = new List<WalkthroughKeyframe>();

 public void AddKeyframe(CameraFrame frame, double timeSec, double sunAz = 225, double sunEl = 38) {
  Keyframes.Add(new WalkthroughKeyframe {
   TimeSeconds = timeSec,
   Target = frame.Target,
   Yaw = frame.Yaw,
   Pitch = frame.Pitch,
   Width = frame.Width,
   Fov = frame.FieldOfView,
   SunAzimuth = sunAz,
   SunElevation = sunEl
  });
  Keyframes.Sort((a, b) => a.TimeSeconds.CompareTo(b.TimeSeconds));
 }

 public CameraFrame Evaluate(double t, out double sunAz, out double sunEl) {
  sunAz = 225; sunEl = 38;
  if (Keyframes.Count == 0) return new CameraFrame();
  if (Keyframes.Count == 1 || t <= Keyframes[0].TimeSeconds) {
   WalkthroughKeyframe k0 = Keyframes[0];
   sunAz = k0.SunAzimuth; sunEl = k0.SunElevation;
   return new CameraFrame { Target = k0.Target, Yaw = k0.Yaw, Pitch = k0.Pitch, Width = k0.Width, FieldOfView = k0.Fov, Perspective = true };
  }
  WalkthroughKeyframe last = Keyframes[Keyframes.Count - 1];
  if (t >= last.TimeSeconds) {
   sunAz = last.SunAzimuth; sunEl = last.SunElevation;
   return new CameraFrame { Target = last.Target, Yaw = last.Yaw, Pitch = last.Pitch, Width = last.Width, FieldOfView = last.Fov, Perspective = true };
  }
  int seg = 0;
  for (int i = 0; i < Keyframes.Count - 1; i++) {
   if (t >= Keyframes[i].TimeSeconds && t <= Keyframes[i + 1].TimeSeconds) { seg = i; break; }
  }
  WalkthroughKeyframe a = Keyframes[seg], b = Keyframes[seg + 1];
  double span = Math.Max(1e-5, b.TimeSeconds - a.TimeSeconds);
  double u = (t - a.TimeSeconds) / span;
  // Smoothstep easing for architectural camera motion
  double s = u * u * (3.0 - 2.0 * u);
  sunAz = a.SunAzimuth + (b.SunAzimuth - a.SunAzimuth) * s;
  sunEl = a.SunElevation + (b.SunElevation - a.SunElevation) * s;
  return new CameraFrame {
   Target = new Point3D(a.Target.X + (b.Target.X - a.Target.X) * s, a.Target.Y + (b.Target.Y - a.Target.Y) * s, a.Target.Z + (b.Target.Z - a.Target.Z) * s),
   Yaw = a.Yaw + (b.Yaw - a.Yaw) * s,
   Pitch = a.Pitch + (b.Pitch - a.Pitch) * s,
   Width = a.Width + (b.Width - a.Width) * s,
   FieldOfView = a.Fov + (b.Fov - a.Fov) * s,
   Perspective = true
  };
 }

 public void ExportAnimatedGifWalkthrough(string gifPath, IList<Model> models, int width, int height, int frameCount, int samples = 8) {
  if (Keyframes.Count < 2) throw new Exception("Add at least 2 keyframes first.");
  GifBitmapEncoder gif = new GifBitmapEncoder();
  double t0 = Keyframes[0].TimeSeconds, t1 = Keyframes[Keyframes.Count - 1].TimeSeconds;
  using (GpuRenderViewport gpu = new GpuRenderViewport(models, true)) {
   for (int i = 0; i < frameCount; i++) {
    double t = t0 + (t1 - t0) * (i / (double)Math.Max(1, frameCount - 1));
    double az, el;
    CameraFrame cam = Evaluate(t, out az, out el);
    RenderSettings rs = new RenderSettings { Lighting = "Daylight", Ground = true, GroundStyle = "Studio", SunAzimuth = az, SunElevation = el, Exposure = 0.96, Relief3D = true };
    gpu.ApplyCameraAndEnvironment(cam, rs, false);
    BitmapSource bmp = gpu.IsHardwareGpu
     ? gpu.CaptureGpuUltraFrame(width, height, samples, rs, CancellationToken.None, null)
     : BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, Renderer.Render(models, cam, width, height, 2, CancellationToken.None, null, rs), width * 4);
    gif.Frames.Add(BitmapFrame.Create(bmp));
   }
  }
  using (FileStream fs = File.Create(gifPath)) gif.Save(fs);
 }
}
}
