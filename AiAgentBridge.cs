using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace CadSketch {
// Universal Zero-Setup AI Agent Bridge (HTTP REST + Live File-Drop + CLI + Natural Language + DSL + Python)
// Lets ANY AI agent (Antigravity, ChatGPT, Claude, Cursor, Python/Node/PowerShell/curl scripts) connect,
// inspect the 3D scene, draw any shape/architecture/3D text/boolean/material, and render PNG screenshots effortlessly.
public static class AiAgentBridge {
 public const int DefaultPort = 18765;
 public static readonly string BridgeDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ai-bridge");
 public static readonly string InboxDir = Path.Combine(BridgeDir, "inbox");
 public static readonly string OutboxDir = Path.Combine(BridgeDir, "outbox");
 public static readonly string GuidePath = Path.Combine(BridgeDir, "AI_AGENT_GUIDE.md");
 public static readonly string SceneStatePath = Path.Combine(BridgeDir, "scene_state.json");

 static TcpListener tcpListener;
 static DispatcherTimer inboxTimer;
 static MainWindow activeWindow;
 public static bool IsHttpListening { get; private set; }
 public static int ActivePort { get; private set; }
 public static string LastAgentCommand = "Idle";
 public static int CommandsProcessed = 0;

 public static void Start(MainWindow window, int port = DefaultPort) {
  activeWindow = window;
  ActivePort = port;
  try {
   Directory.CreateDirectory(BridgeDir);
   Directory.CreateDirectory(InboxDir);
   Directory.CreateDirectory(OutboxDir);
   EnsureSessionToken();
   WriteAgentGuide();
   WriteSceneStateSnapshot(window.Document, window.Workspace);
  } catch { }

  // 1. Live Inbox File-Drop Watcher (zero-network fallback: any agent can write a file into ai-bridge/inbox/)
  if (inboxTimer == null) {
   inboxTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
   inboxTimer.Tick += (s, e) => PollInboxFolder();
   inboxTimer.Start();
  }

  // 2. Local HTTP REST Server on http://127.0.0.1:18765/ via TcpListener (never requires admin URLACL)
  StartHttpServer(port);
 }

 public static void Stop() {
  try { if (inboxTimer != null) inboxTimer.Stop(); } catch { }
  IsHttpListening = false;
  try { if (tcpListener != null) tcpListener.Stop(); } catch { }
 }

 static string sessionApiToken;
 static string EnsureSessionToken() {
  if (!string.IsNullOrEmpty(sessionApiToken)) return sessionApiToken;
  byte[] rnd = new byte[24];
  using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create()) rng.GetBytes(rnd);
  sessionApiToken = Convert.ToBase64String(rnd).Replace('+', '-').Replace('/', '_').TrimEnd('=');
  try { SecurityAndStability.AtomicWriteText(Path.Combine(BridgeDir, "session_token.txt"), sessionApiToken); } catch { }
  return sessionApiToken;
 }
 static bool ContainsSensitiveOperation(string path, string body) {
  if (path != "/draw" && path != "/command" && path != "/exec" && path != "/ai" && path != "/mcp") return false;
  if (string.IsNullOrWhiteSpace(body)) return false;
  string up = body.ToUpperInvariant();
  return System.Text.RegularExpressions.Regex.IsMatch(up, @"\b(SAVE|EXPORT|XREF|FLOORPLAN|SHEET)\b") ||
   (System.Text.RegularExpressions.Regex.IsMatch(up, @"\b(RENDER|SCREENSHOT)\b") && up.Contains("PATH"));
 }
 static void StartHttpServer(int port) {
  if (IsHttpListening) return;
  try {
   tcpListener = new TcpListener(IPAddress.Loopback, port);
   tcpListener.Start();
   IsHttpListening = true;
   ThreadPool.QueueUserWorkItem(_ => HttpLoop());
  } catch {
   IsHttpListening = false;
  }
 }

 static void HttpLoop() {
  while (IsHttpListening && tcpListener != null) {
   TcpClient client = null;
   try {
    client = tcpListener.AcceptTcpClient();
   } catch {
    break;
   }
   if (client == null) continue;
   ThreadPool.QueueUserWorkItem(state => HandleTcpHttpClient((TcpClient)state), client);
  }
 }

 static void HandleTcpHttpClient(TcpClient client) {
  using (client) {
   client.ReceiveTimeout = 5000;
   client.SendTimeout = 10000;
   NetworkStream stream = client.GetStream();
   byte[] buf = new byte[65536];
   int total = 0;
   int headerEnd = -1;
   while (total < buf.Length) {
    int r = stream.Read(buf, total, buf.Length - total);
    if (r <= 0) break;
    total += r;
    headerEnd = FindHeaderEnd(buf, total);
    if (headerEnd >= 0) break;
   }
   if (headerEnd < 0) return;

   string headerText = Encoding.UTF8.GetString(buf, 0, headerEnd);
   string[] headerLines = headerText.Replace("\r\n", "\n").Split('\n');
   if (headerLines.Length == 0) return;
   string[] reqParts = headerLines[0].Split(' ');
   string method = reqParts.Length > 0 ? reqParts[0].ToUpperInvariant() : "GET";
   string rawTarget = reqParts.Length > 1 ? reqParts[1] : "/";

   int contentLength = 0;
   string providedToken = "";
   foreach (string hl in headerLines) {
    if (hl.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) {
     int.TryParse(hl.Substring(15).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out contentLength);
    } else if (hl.StartsWith("X-CadSketch-Token:", StringComparison.OrdinalIgnoreCase)) {
     providedToken = hl.Substring(18).Trim();
    }
   }
   if (contentLength > 4194304) {
    WriteHttpText(stream, 413, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"Payload exceeds 4MB safety limit.\"}");
    return;
   }
   string requiredToken = Environment.GetEnvironmentVariable("CADSKETCH_API_TOKEN");
   if (!string.IsNullOrEmpty(requiredToken) && providedToken != requiredToken) {
    WriteHttpText(stream, 401, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"Invalid or missing X-CadSketch-Token.\"}");
    return;
   }

   int bodyStart = headerEnd + 4;
   int bodyAlready = Math.Max(0, total - bodyStart);
   byte[] bodyBytes = new byte[Math.Max(contentLength, bodyAlready)];
   if (bodyAlready > 0) Buffer.BlockCopy(buf, bodyStart, bodyBytes, 0, bodyAlready);
   int bodyRead = bodyAlready;
   while (bodyRead < contentLength) {
    int r = stream.Read(bodyBytes, bodyRead, contentLength - bodyRead);
    if (r <= 0) break;
    bodyRead += r;
   }
   string body = bodyRead > 0 ? Encoding.UTF8.GetString(bodyBytes, 0, bodyRead) : "";

   string path = rawTarget;
   string query = "";
   int qIdx = rawTarget.IndexOf('?');
   if (qIdx >= 0) {
    path = rawTarget.Substring(0, qIdx);
    query = rawTarget.Substring(qIdx + 1);
   }
   path = (path ?? "/").TrimEnd('/').ToLowerInvariant();
   if (path.Length == 0) path = "/";

   Dictionary<string, string> qMap = ParseQueryString(query);
   if (string.IsNullOrWhiteSpace(body)) {
    string qCmd;
    if (qMap.TryGetValue("cmd", out qCmd) || qMap.TryGetValue("prompt", out qCmd)) body = qCmd;
   }

   if (method == "OPTIONS") {
    WriteHttpResponse(stream, 200, "text/plain", new byte[0]);
    return;
   }
   if (path == "/draw" || path == "/command" || path == "/exec" || path == "/ai" || path == "/mcp") {
    string expectedToken = !string.IsNullOrEmpty(requiredToken) ? requiredToken : EnsureSessionToken();
    if (ContainsSensitiveOperation(path, body) && providedToken != expectedToken) {
     WriteHttpText(stream, 401, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"Authentication required for sensitive file/project operations. Provide X-CadSketch-Token.\"}");
     return;
    }
   }

   try {
    if (path == "/" || path == "/help" || path == "/schema") {
     WriteHttpText(stream, 200, "text/markdown; charset=utf-8", BuildGuideMarkdown());
     return;
    }
    if (path == "/state" || path == "/scene") {
     string json = InvokeOnUi(() => BuildSceneJson(activeWindow.Document, activeWindow.Workspace));
     WriteHttpText(stream, 200, "application/json; charset=utf-8", json);
     return;
    }
    if (path == "/render.png" || path == "/screenshot.png") {
     string sw, sh, ss;
     int w = qMap.TryGetValue("w", out sw) ? ParseInt(sw, 1280) : 1280;
     int h = qMap.TryGetValue("h", out sh) ? ParseInt(sh, 720) : 720;
     int samples = qMap.TryGetValue("samples", out ss) ? ParseInt(ss, 16) : 16;
     byte[] png = InvokeOnUi(() => RenderSceneToPngBytes(activeWindow.Document, activeWindow.Workspace, w, h, samples));
     WriteHttpResponse(stream, 200, "image/png", png);
     return;
    }
    if (path == "/tools" || path == "/tools.json") {
     WriteHttpText(stream, 200, "application/json; charset=utf-8", McpProtocolServer.GetToolsSchemaJson());
     return;
    }
    if (path == "/mcp") {
     string mcpOut = InvokeOnUi(() => {
      string r = McpProtocolServer.HandleJsonRpc(body, activeWindow.Document, activeWindow.Workspace, activeWindow);
      WriteSceneStateSnapshot(activeWindow.Document, activeWindow.Workspace);
      return r;
     });
     WriteHttpText(stream, 200, "application/json; charset=utf-8", mcpOut);
     return;
    }
    if (path == "/validate" || path == "/dry-run") {
     string valOut = InvokeOnUi(() => string.IsNullOrWhiteSpace(body)
      ? EngineeringSceneValidator.Validate(activeWindow.Document).ToJson()
      : EngineeringSceneValidator.ExecuteDryRunOrValidated(body, activeWindow.Document, activeWindow.Workspace, activeWindow, true, false));
     WriteHttpText(stream, 200, "application/json; charset=utf-8", valOut);
     return;
    }
    if (path == "/draw" || path == "/command" || path == "/exec" || path == "/ai") {
     string dryFlag;
     bool isDry = qMap.TryGetValue("dryRun", out dryFlag) && (dryFlag == "1" || string.Equals(dryFlag, "true", StringComparison.OrdinalIgnoreCase));
     string strictFlag;
     bool isStrict = qMap.TryGetValue("strict", out strictFlag) && (strictFlag == "1" || string.Equals(strictFlag, "true", StringComparison.OrdinalIgnoreCase));
     string resultJson = InvokeOnUi(() => {
      string res = (isDry || isStrict)
       ? EngineeringSceneValidator.ExecuteDryRunOrValidated(body, activeWindow.Document, activeWindow.Workspace, activeWindow, isDry, isStrict)
       : ExecuteUniversalPayload(body, activeWindow.Document, activeWindow.Workspace, activeWindow);
      WriteSceneStateSnapshot(activeWindow.Document, activeWindow.Workspace);
      return res;
     });
     WriteHttpText(stream, 200, "application/json; charset=utf-8", resultJson);
     return;
    }
    WriteHttpText(stream, 404, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"Unknown endpoint. Use GET /help, GET /state, POST /draw, or GET /render.png\"}");
   } catch (Exception ex) {
    WriteHttpText(stream, 500, "application/json; charset=utf-8", "{\"ok\":false,\"error\":\"" + EscapeJson(ex.Message) + "\"}");
   }
  }
 }

 static T InvokeOnUi<T>(Func<T> func) {
  if (activeWindow == null) throw new Exception("MainWindow is not active.");
  if (activeWindow.Dispatcher.CheckAccess()) return func();
  return (T)activeWindow.Dispatcher.Invoke(DispatcherPriority.Normal, func);
 }

 static int FindHeaderEnd(byte[] buf, int len) {
  for (int i = 0; i <= len - 4; i++) {
   if (buf[i] == 13 && buf[i + 1] == 10 && buf[i + 2] == 13 && buf[i + 3] == 10) return i;
  }
  return -1;
 }

 static Dictionary<string, string> ParseQueryString(string query) {
  Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
  if (string.IsNullOrWhiteSpace(query)) return map;
  foreach (string part in query.Split('&')) {
   int eq = part.IndexOf('=');
   if (eq > 0) {
    string k = Uri.UnescapeDataString(part.Substring(0, eq).Replace('+', ' '));
    string v = Uri.UnescapeDataString(part.Substring(eq + 1).Replace('+', ' '));
    map[k] = v;
   }
  }
  return map;
 }

 static void WriteHttpText(NetworkStream stream, int status, string contentType, string text) {
  WriteHttpResponse(stream, status, contentType, Encoding.UTF8.GetBytes(text ?? ""));
 }

 static void WriteHttpResponse(NetworkStream stream, int status, string contentType, byte[] body) {
  string statusText = status == 200 ? "OK" : status == 404 ? "Not Found" : "Internal Server Error";
  string hdr = "HTTP/1.1 " + status + " " + statusText + "\r\n" +
   "Content-Type: " + contentType + "\r\n" +
   "Content-Length: " + body.Length + "\r\n" +
   "Access-Control-Allow-Origin: *\r\n" +
   "Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n" +
   "Access-Control-Allow-Headers: Content-Type\r\n" +
   "Connection: close\r\n\r\n";
  byte[] hdrBytes = Encoding.ASCII.GetBytes(hdr);
  stream.Write(hdrBytes, 0, hdrBytes.Length);
  if (body.Length > 0) stream.Write(body, 0, body.Length);
  stream.Flush();
 }

 static void PollInboxFolder() {
  if (activeWindow == null || !Directory.Exists(InboxDir)) return;
  string[] files;
  try { files = Directory.GetFiles(InboxDir); } catch { return; }
  if (files == null || files.Length == 0) return;
  Array.Sort(files, StringComparer.OrdinalIgnoreCase);
  foreach (string file in files) {
   string ext = Path.GetExtension(file).ToLowerInvariant();
   if (ext == ".tmp" || ext == ".part") continue;
   string baseName = Path.GetFileNameWithoutExtension(file);
   string content = "";
   try {
    content = File.ReadAllText(file, Encoding.UTF8);
    File.Delete(file);
   } catch {
    continue;
   }
   try {
    string responseJson = ExecuteUniversalPayload(content, activeWindow.Document, activeWindow.Workspace, activeWindow);
    File.WriteAllText(Path.Combine(OutboxDir, baseName + ".response.json"), responseJson, new UTF8Encoding(false));
    WriteSceneStateSnapshot(activeWindow.Document, activeWindow.Workspace);
   } catch (Exception ex) {
    string errJson = "{\"ok\":false,\"error\":\"" + EscapeJson(ex.Message) + "\"}";
    try { File.WriteAllText(Path.Combine(OutboxDir, baseName + ".error.json"), errJson, new UTF8Encoding(false)); } catch { }
   }
  }
 }

 public static void WriteSceneStateSnapshot(Scene scene, Workspace ws) {
  try {
   if (!Directory.Exists(BridgeDir)) Directory.CreateDirectory(BridgeDir);
   File.WriteAllText(SceneStatePath, BuildSceneJson(scene, ws), new UTF8Encoding(false));
  } catch { }
 }

 // Headless / CLI execution: allows running `CadSketch-Studio.exe --ai "..." --save out.cadsketch --render out.png`
 public static int RunCliArgs(string[] args) {
  Scene scene = new Scene();
  CameraFrame cam = new CameraFrame { Target = new Point3D(0, 0, 1.5), Yaw = -55, Pitch = 25, Width = 16, Perspective = true };
  List<string> logs = new List<string>();
  string renderOut = null;
  string saveOut = null;
  int renderW = 1280, renderH = 720, renderSamples = 24;

  for (int i = 0; i < args.Length; i++) {
   string a = args[i] ?? "";
   string low = a.ToLowerInvariant();
   if ((low == "--open" || low == "-o") && i + 1 < args.Length) {
    string path = args[++i];
    if (File.Exists(path)) {
     scene.Replace(ModelIO.Decode(File.ReadAllText(path, Encoding.UTF8)));
     logs.Add("Opened: " + path);
    }
   } else if ((low == "--ai" || low == "--draw" || low == "--cmd" || low == "-c") && i + 1 < args.Length) {
    string cmdText = args[++i];
    string res = ExecuteUniversalPayload(cmdText, scene, null, null);
    logs.Add(res);
   } else if ((low == "--script" || low == "-s") && i + 1 < args.Length) {
    string scriptPath = args[++i];
    if (!File.Exists(scriptPath)) throw new FileNotFoundException("Script file not found: " + scriptPath);
    string res = ExecuteUniversalPayload(File.ReadAllText(scriptPath, Encoding.UTF8), scene, null, null);
    logs.Add(res);
   } else if (low == "--save" && i + 1 < args.Length) {
    saveOut = args[++i];
   } else if (low == "--render" && i + 1 < args.Length) {
    renderOut = args[++i];
   } else if (low == "--size" && i + 1 < args.Length) {
    string[] wh = args[++i].ToLowerInvariant().Split('x');
    if (wh.Length == 2) { renderW = ParseInt(wh[0], 1280); renderH = ParseInt(wh[1], 720); }
   } else if (low == "--samples" && i + 1 < args.Length) {
    renderSamples = ParseInt(args[++i], 24);
   }
  }

  Rect3D bounds = Geometry.Bounds(scene.Items);
  if (!bounds.IsEmpty) {
   cam.Target = Geometry.Center(bounds);
   double diag = Math.Sqrt(bounds.SizeX * bounds.SizeX + bounds.SizeY * bounds.SizeY + bounds.SizeZ * bounds.SizeZ);
   cam.Width = Math.Max(4.0, diag * 1.45);
  }

  if (!string.IsNullOrWhiteSpace(saveOut)) {
   string saveDir = Path.GetDirectoryName(Path.GetFullPath(saveOut));
   if (!string.IsNullOrEmpty(saveDir)) Directory.CreateDirectory(saveDir);
   string ext = Path.GetExtension(saveOut).ToLowerInvariant();
   if (ext == ".glb") AssetAndFormatIO.ExportGltf(saveOut, scene.Items, true);
   else if (ext == ".usda") AssetAndFormatIO.ExportUsda(saveOut, scene.Items);
   else if (ext == ".ifc") AssetAndFormatIO.ExportIfc(saveOut, scene.Items);
   else if (ext == ".obj" || ext == ".dae") UnitExport.Mesh(saveOut, scene.Items, new ExportOptions { Unit = UnitDefinition.All[0], Scale = 1.0 });
   else if (ext == ".stl") PrintExport.Stl(saveOut, scene.Items, new ExportOptions { Unit = UnitDefinition.All[0], Scale = 1.0 });
   else ModelIO.Save(saveOut, scene.Items, scene.Unit);
   logs.Add("Saved model: " + saveOut);
  }

  if (!string.IsNullOrWhiteSpace(renderOut)) {
   string renderDir = Path.GetDirectoryName(Path.GetFullPath(renderOut));
   if (!string.IsNullOrEmpty(renderDir)) Directory.CreateDirectory(renderDir);
   byte[] png = RenderHeadlessToPngBytes(scene, cam, renderW, renderH, renderSamples);
   File.WriteAllBytes(renderOut, png);
   logs.Add("Rendered PNG: " + renderOut + " (" + renderW + "x" + renderH + ")");
  }

  try {
   Directory.CreateDirectory(BridgeDir);
   File.WriteAllText(SceneStatePath, BuildSceneJson(scene, null), new UTF8Encoding(false));
  } catch { }

  foreach (string l in logs) Console.WriteLine(l);
  return 0;
 }

 // Universal AI Payload Executor:
 // Understands:
 // 1. Multi-line CadSketch AI DSL (BOX, CYLINDER, SPHERE, CONE, TORUS, ROUNDEDBOX, POLYGON, WALL, SLAB, STAIR, ROOF, OPENING, ROOM, HOUSE, TABLE, CHAIR, SOFA, BED, TREE, LAMP, TEXT3D, PIPE, GEAR, IBEAM, ARCH, DOME, PYRAMID, CAPSULE, SPRING, WEDGE, STAR, HEXNUT, LBRACKET, CCHANNEL, TRUSS, EXTRUDE, OFFSET, MOVE, ROTATE, SCALE, MIRROR, ARRAY, UNION, SUBTRACT, INTERSECT, SHELL, SUBDIVIDE, MATERIAL, COLOR, DELETE, CLEAR, FIT, VIEW, SAVE, EXPORT, RENDER, etc.)
 // 2. Python scripts (`cad.add_box(...)`, `add_box(...)`, `import cadsketch_api`)
 // 3. JSON command objects / arrays (`{"command":"box",...}` or `{"commands":[...]}`)
 // 4. Natural Language Arabic & English prompts (`ارسم منزل من طابقين مع سقف ونوافذ وحديقة`, `draw a table and 4 chairs`, `create a spur gear with 24 teeth in gold`, etc.)
 public static string ExecuteUniversalPayload(string payload, Scene scene, Workspace ws, MainWindow win) {
  if (scene == null) throw new ArgumentNullException("scene");
  string text = (payload ?? "").Trim();
  if (text.Length == 0) return "{\"ok\":false,\"error\":\"Empty command payload.\"}";

  CommandsProcessed++;
  LastAgentCommand = text.Length > 72 ? text.Substring(0, 72) + "..." : text;
  List<string> logs = new List<string>();
  int beforeCount = scene.Items.Count;

  // Unwrap simple JSON wrapper {"prompt":"..."} or {"script":"..."} or {"commands":[...]}
  if (text.StartsWith("{") && text.EndsWith("}")) {
   string extracted = ExtractJsonCommandsOrScript(text);
   if (!string.IsNullOrWhiteSpace(extracted)) text = extracted;
  } else if (text.StartsWith("[") && text.EndsWith("]")) {
   string extracted = ExtractJsonArrayCommands(text);
   if (!string.IsNullOrWhiteSpace(extracted)) text = extracted;
  }

  // Check if it's a Python script
  if (text.Contains("cad.add_") || text.Contains("import cadsketch_api") || text.StartsWith("#!python")) {
   string pyOut = PluginManager.RunPythonScript(text, scene, PluginPermission.All);
   logs.Add(pyOut);
   if (ws != null) { ws.Fit(); ws.Rebuild(); }
   return BuildResultJson(true, logs, scene, beforeCount);
  }

  scene.RecordUndoStep("AI Draw");
  string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
  List<string> expandedLines = new List<string>();
  foreach (string rawLine in lines) {
   string trimmed = rawLine.Trim();
   if (trimmed.Length == 0 || trimmed.StartsWith("#") || trimmed.StartsWith("//")) continue;
   // Allow semicolon-separated commands on a single line unless it's a comment
   foreach (string sub in SplitTopLevelSemicolons(trimmed)) {
    string s = sub.Trim();
    if (s.Length > 0) expandedLines.Add(s);
   }
  }

  bool anyExecuted = false;
  foreach (string cmdLine in expandedLines) {
   if (TryExecuteDslOrNaturalLine(cmdLine, scene, ws, win, logs)) {
    anyExecuted = true;
   }
  }

  if (!anyExecuted) {
   // Fallback to AiDesignAssistant natural language planner
   AiCommandPlan plan = AiDesignAssistant.PlanFromPrompt(text, scene, ws != null ? ws.Selected : scene.Items.Count - 1);
   if (plan.Steps.Count > 0) {
    foreach (AiPlannedStep step in plan.Steps) {
     step.Execute(scene);
     logs.Add(step.Summary);
    }
    anyExecuted = true;
   } else if (plan.Diagnostics.Count > 0) {
    logs.AddRange(plan.Diagnostics);
   }
  }

  scene.Notify();
  if (ws != null) {
   if (scene.Items.Count > 0 && ws.Selected < 0) ws.Select(scene.Items.Count - 1, -1);
   ws.Fit();
   ws.Rebuild();
   ws.Report("AI Agent executed " + logs.Count + " action(s).");
  }

  return BuildResultJson(anyExecuted, logs, scene, beforeCount);
 }

 static bool TryExecuteDslOrNaturalLine(string line, Scene scene, Workspace ws, MainWindow win, List<string> logs) {
  string clean = line.Trim();
  if (clean.StartsWith("- ")) clean = clean.Substring(2).Trim();
  string[] tokens = Tokenize(clean);
  if (tokens.Length == 0) return false;

  string head = tokens[0].ToUpperInvariant();
  Dictionary<string, string> named = ParseNamedArgs(tokens);
  List<double> nums = ExtractAllNumbers(clean);
  string mat = ExtractMaterialName(clean, named);
  string objName = GetNamed(named, "name", null);

  // 1. CLEAR / NEW / OPEN
  if (head == "OPEN" || head == "LOAD") {
   string openPath = GetNamed(named, "path", tokens.Length > 1 ? tokens[1].Trim('"', '\'') : "");
   if (!string.IsNullOrWhiteSpace(openPath)) {
    if (!Path.IsPathRooted(openPath)) openPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, openPath);
    if (!File.Exists(openPath)) throw new FileNotFoundException("Scene file not found: " + openPath);
    if (win != null) win.OpenFile(openPath);
    else scene.Replace(ModelIO.Decode(File.ReadAllText(openPath, Encoding.UTF8)));
    logs.Add("Opened scene: " + openPath);
    return true;
   }
  }
  if (head == "CLEAR" || head == "RESET" || head == "NEW" || clean.Contains("امسح الكل") || clean.Contains("مشروع جديد") || clean.ToLowerInvariant() == "clear scene") {
   scene.Items.Clear();
   scene.Notes.Clear();
   if (ws != null) ws.Select(-1, -1);
   logs.Add("Cleared scene.");
   return true;
  }

  // 2. BOX / CUBE
  if (head == "BOX" || head == "CUBE" || MatchesWord(clean, "box", "cube", "مكعب", "صندوق", "بوكس")) {
   double x = GetNum(named, "x", nums, 0, 0);
   double y = GetNum(named, "y", nums, 1, 0);
   double z = GetNum(named, "z", nums, 2, 0);
   double w, d, h;
   if (nums.Count >= 6 && !named.ContainsKey("w")) {
    w = nums[3]; d = nums[4]; h = nums[5];
   } else if (nums.Count >= 3 && !named.ContainsKey("x")) {
    x = 0; y = 0; z = 0;
    w = nums[0]; d = nums[1]; h = nums[2];
   } else if (nums.Count == 1 && !named.ContainsKey("w")) {
    x = 0; y = 0; z = 0;
    w = d = h = nums[0];
   } else {
    w = GetNum(named, "w", nums, 0, 2.0);
    d = GetNum(named, "d", nums, 1, w);
    h = GetNum(named, "h", nums, 2, w);
   }
   string fin = mat ?? "Paint";
   Model m = ModelIO.Box(objName ?? "Box", x, y, z, Math.Max(0.05, w), Math.Max(0.05, d), Math.Max(0.05, h), Surfaces.DefaultColor(fin));
   m.Finish = fin;
   ApplyOptionalColor(m, named);
   m.Parametric = new ParametricSpec { Kind = "Box", Origin = new Point3D(x, y, z) };
   m.Parametric.Set("Width", w); m.Parametric.Set("Depth", d); m.Parametric.Set("Height", h);
   AddModelToScene(scene, ws, m);
   logs.Add(string.Format(CultureInfo.InvariantCulture, "Created Box '{0}' ({1:0.##}x{2:0.##}x{3:0.##}) at ({4:0.##},{5:0.##},{6:0.##}) [{7}]", m.Name, w, d, h, x, y, z, m.Finish));
   return true;
  }

  // 3. ROUNDEDBOX
  if (head == "ROUNDEDBOX" || head == "RBOX" || MatchesWord(clean, "rounded box", "roundedbox", "صندوق بحواف ناعمة", "مكعب ناعم")) {
   double x = GetNum(named, "x", nums, 0, 0), y = GetNum(named, "y", nums, 1, 0), z = GetNum(named, "z", nums, 2, 0);
   double w = 4, d = 3, h = 2, r = 0.35;
   if (nums.Count >= 7) { w = nums[3]; d = nums[4]; h = nums[5]; r = nums[6]; }
   else if (nums.Count >= 4 && !named.ContainsKey("x")) { x = 0; y = 0; z = 0; w = nums[0]; d = nums[1]; h = nums[2]; r = nums[3]; }
   else if (nums.Count >= 3 && !named.ContainsKey("x")) { x = 0; y = 0; z = 0; w = nums[0]; d = nums[1]; h = nums[2]; r = Math.Min(w, Math.Min(d, h)) * 0.15; }
   r = Math.Max(0.02, Math.Min(r, Math.Min(w, Math.Min(d, h)) * 0.45));
   Model m = Shapes.RoundedBox(new Point3D(x, y, z + h * 0.5), w, d, h, r, 12);
   m.Name = objName ?? "Rounded Box";
   m.Finish = mat ?? "Metal · Brushed Steel";
   m.Color = Surfaces.DefaultColor(m.Finish);
   ApplyOptionalColor(m, named);
   AddModelToScene(scene, ws, m);
   logs.Add(string.Format(CultureInfo.InvariantCulture, "Created RoundedBox '{0}' ({1:0.##}x{2:0.##}x{3:0.##}, r={4:0.##}) [{5}]", m.Name, w, d, h, r, m.Finish));
   return true;
  }

  // 4. SPHERE
  if (head == "SPHERE" || head == "BALL" || MatchesWord(clean, "sphere", "ball", "كرة", "كره")) {
   double x = 0, y = 0, z = 0, r = 1.5;
   if (nums.Count >= 4) { x = nums[0]; y = nums[1]; z = nums[2]; r = nums[3]; }
   else if (nums.Count >= 1) { r = nums[0]; }
   r = GetNum(named, "r", nums, nums.Count >= 4 ? 3 : 0, r);
   Model m = Shapes.Sphere(new Point3D(x, y, z + r), Math.Max(0.05, r), 48);
   m.Name = objName ?? "Sphere";
   m.Finish = mat ?? "Glass · Clear";
   m.Color = Surfaces.DefaultColor(m.Finish);
   ApplyOptionalColor(m, named);
   AddModelToScene(scene, ws, m);
   logs.Add(string.Format(CultureInfo.InvariantCulture, "Created Sphere '{0}' (R={1:0.##}) at ({2:0.##},{3:0.##},{4:0.##}) [{5}]", m.Name, r, x, y, z, m.Finish));
   return true;
  }

  // 5. CYLINDER / COLUMN
  if (head == "CYLINDER" || head == "CYL" || head == "COLUMN" || MatchesWord(clean, "cylinder", "column", "اسطوانة", "أسطوانة", "عمود")) {
   double x = 0, y = 0, z = 0, r = 1.0, h = 3.0;
   if (nums.Count >= 5) { x = nums[0]; y = nums[1]; z = nums[2]; r = nums[3]; h = nums[4]; }
   else if (nums.Count >= 2) { r = nums[0]; h = nums[1]; }
   else if (nums.Count == 1) { r = nums[0]; h = r * 2.5; }
   int segs = (int)GetNum(named, "segments", nums, 99, 48);
   Model m = Shapes.Cylinder(new Point3D(x, y, z), Math.Max(0.05, r), Math.Max(0.05, h), Math.Max(8, Math.Min(128, segs)));
   m.Name = objName ?? "Cylinder";
   m.Finish = mat ?? "Marble";
   m.Color = Surfaces.DefaultColor(m.Finish);
   ApplyOptionalColor(m, named);
   AddModelToScene(scene, ws, m);
   logs.Add(string.Format(CultureInfo.InvariantCulture, "Created Cylinder '{0}' (R={1:0.##}, H={2:0.##}) [{3}]", m.Name, r, h, m.Finish));
   return true;
  }

  // 6. CONE
  if (head == "CONE" || MatchesWord(clean, "cone", "مخروط")) {
   double x = 0, y = 0, z = 0, r = 1.2, h = 2.5;
   if (nums.Count >= 5) { x = nums[0]; y = nums[1]; z = nums[2]; r = nums[3]; h = nums[4]; }
   else if (nums.Count >= 2) { r = nums[0]; h = nums[1]; }
   Model m = Shapes.Cone(new Point3D(x, y, z), Math.Max(0.05, r), Math.Max(0.05, h), 48);
   m.Name = objName ?? "Cone";
   m.Finish = mat ?? "Paint";
   m.Color = Surfaces.DefaultColor(m.Finish);
   ApplyOptionalColor(m, named);
   AddModelToScene(scene, ws, m);
   logs.Add(string.Format(CultureInfo.InvariantCulture, "Created Cone '{0}' (R={1:0.##}, H={2:0.##})", m.Name, r, h));
   return true;
  }

  // 7. TORUS / RING
  if (head == "TORUS" || head == "RING" || MatchesWord(clean, "torus", "donut", "حلقة", "طوق")) {
   double x = 0, y = 0, z = 0, mr = 1.5, tr = 0.4;
   if (nums.Count >= 5) { x = nums[0]; y = nums[1]; z = nums[2]; mr = nums[3]; tr = nums[4]; }
   else if (nums.Count >= 2) { mr = nums[0]; tr = nums[1]; }
   tr = Math.Min(mr * 0.85, Math.Max(0.02, tr));
   Model m = Shapes.Torus(new Point3D(x, y, z + tr), Math.Max(0.1, mr), tr, 64);
   m.Name = objName ?? "Torus";
   m.Finish = mat ?? "Gold";
   m.Color = Surfaces.DefaultColor(m.Finish);
   ApplyOptionalColor(m, named);
   AddModelToScene(scene, ws, m);
   logs.Add(string.Format(CultureInfo.InvariantCulture, "Created Torus '{0}' (R={1:0.##}, r={2:0.##}) [{3}]", m.Name, mr, tr, m.Finish));
   return true;
  }

  // 8. POLYGON / HEXAGON / OCTAGON
  if (head == "POLYGON" || head == "HEXAGON" || head == "OCTAGON" || MatchesWord(clean, "polygon", "hexagon", "octagon", "pentagon", "مضلع", "سداسي", "ثماني", "خماسي")) {
   int sides = head == "HEXAGON" || clean.Contains("سداسي") || clean.Contains("hexagon") ? 6
    : head == "OCTAGON" || clean.Contains("ثماني") || clean.Contains("octagon") ? 8
    : clean.Contains("خماسي") || clean.Contains("pentagon") ? 5
    : (int)GetNum(named, "sides", nums, 0, 6);
   sides = Math.Max(3, Math.Min(128, sides));
   double r = nums.Count >= 2 ? nums[1] : (nums.Count == 1 && (head == "HEXAGON" || head == "OCTAGON" || clean.Contains("سداسي")) ? nums[0] : 2.0);
   double h = nums.Count >= 3 ? nums[2] : 1.0;
   double x = nums.Count >= 6 ? nums[3] : 0, y = nums.Count >= 6 ? nums[4] : 0, z = nums.Count >= 6 ? nums[5] : 0;
   Model m = Shapes.Polygon(new Point3D(x, y, z), new Vector3D(1, 0, 0), new Vector3D(0, 1, 0), Math.Max(0.1, r), sides);
   m.Name = objName ?? ("Polygon " + sides);
   if (h > 1e-4) m.Extrude(0, h);
   m.Finish = mat ?? "Paint";
   m.Color = Surfaces.DefaultColor(m.Finish);
   ApplyOptionalColor(m, named);
   AddModelToScene(scene, ws, m);
   logs.Add(string.Format(CultureInfo.InvariantCulture, "Created {0}-sided Polygon '{1}' (R={2:0.##}, H={3:0.##})", sides, m.Name, r, h));
   return true;
  }

  // 9. PIPE / HOLLOWTUBE / TUBE
  if (head == "PIPE" || head == "HOLLOWTUBE" || head == "TUBE" || MatchesWord(clean, "pipe", "hollow tube", "tube", "انبوب", "أنبوب", "ماسورة")) {
   double x = 0, y = 0, z = 0, rOut = 1.2, rIn = 0.85, h = 3.5;
   if (nums.Count >= 6) { x = nums[0]; y = nums[1]; z = nums[2]; rOut = nums[3]; rIn = nums[4]; h = nums[5]; }
   else if (nums.Count >= 3) { rOut = nums[0]; rIn = nums[1]; h = nums[2]; }
   else if (nums.Count == 2) { rOut = nums[0]; rIn = rOut * 0.72; h = nums[1]; }
   if (rIn >= rOut) rIn = rOut * 0.72;
   Model m = SolidCraftModeling.CreateHollowTube(new Point3D(x, y, z), Math.Max(0.1, rOut), Math.Max(0.05, rIn), Math.Max(0.1, h), 64);
   m.Name = objName ?? "Hollow Pipe";
   m.Finish = mat ?? "Metal · Chrome";
   m.Color = Surfaces.DefaultColor(m.Finish);
   ApplyOptionalColor(m, named);
   AddModelToScene(scene, ws, m);
   logs.Add(string.Format(CultureInfo.InvariantCulture, "Created Hollow Pipe '{0}' (OD={1:0.##}, ID={2:0.##}, H={3:0.##}) [{4}]", m.Name, rOut * 2, rIn * 2, h, m.Finish));
   return true;
  }

  // 10. MECHANICAL & ARCHITECTURAL SOLIDS (GEAR, IBEAM, ARCH, DOME, PYRAMID, FRUSTUM, CAPSULE, SPRING, WEDGE, STAR, HEXNUT, LBRACKET, CCHANNEL, TRUSS, VASE)
  if (head == "GEAR" || MatchesWord(clean, "gear", "ترس", "مسنن")) {
   double r = nums.Count > 0 ? nums[0] : 1.6;
   double td = nums.Count > 1 ? nums[1] : r * 0.18;
   int teeth = nums.Count > 2 ? Math.Max(6, (int)Math.Round(nums[2])) : 18;
   double h = nums.Count > 3 ? nums[3] : 0.45;
   if (r > 6 && nums.Count <= 2) { teeth = (int)Math.Round(r); r = 1.6; td = 0.28; }
   Model m = SolidCraftModeling.CreateGear(new Point3D(0, 0, 0), r, td, teeth, h);
   m.Name = objName ?? ("Spur Gear " + teeth + "T");
   m.Finish = mat ?? "Metal · Brushed Steel";
   m.Color = Surfaces.DefaultColor(m.Finish);
   AddModelToScene(scene, ws, m);
   logs.Add("Created Spur Gear (" + teeth + " teeth, R=" + r + ") [" + m.Finish + "]");
   return true;
  }
  if (head == "IBEAM" || MatchesWord(clean, "i-beam", "ibeam", "كمرة", "عارضة حديد")) {
   double w = nums.Count > 0 ? nums[0] : 1.0, h = nums.Count > 1 ? nums[1] : 1.6, t = nums.Count > 2 ? nums[2] : 0.18, len = nums.Count > 3 ? nums[3] : 5.0;
   Model m = SolidCraftModeling.CreateIBeam(new Point3D(0, 0, h * 0.5), w, h, t, t, len);
   m.Finish = mat ?? "Metal · Black Steel"; m.Color = Surfaces.DefaultColor(m.Finish);
   AddModelToScene(scene, ws, m);
   logs.Add("Created Structural I-Beam (" + w + "x" + h + ", L=" + len + ")");
   return true;
  }
  if (head == "ARCH" || MatchesWord(clean, "arch", "قوس معماري", "قنطرة")) {
   double span = nums.Count > 0 ? nums[0] : 4.0, h = nums.Count > 1 ? nums[1] : 2.8, d = nums.Count > 2 ? nums[2] : 0.8, t = nums.Count > 3 ? nums[3] : 0.4;
   Model m = SolidCraftModeling.CreateArch(new Point3D(0, 0, 0), span, h, d, t, 32);
   m.Finish = mat ?? "Stone · Limestone"; m.Color = Surfaces.DefaultColor(m.Finish);
   AddModelToScene(scene, ws, m);
   logs.Add("Created Architectural Arch (span=" + span + ", H=" + h + ")");
   return true;
  }
  if (head == "DOME" || MatchesWord(clean, "dome", "قبة", "قبه")) {
   double x = nums.Count >= 4 ? nums[0] : 0, y = nums.Count >= 4 ? nums[1] : 0, z = nums.Count >= 4 ? nums[2] : 0;
   double r = nums.Count >= 4 ? nums[3] : (nums.Count > 0 ? nums[0] : 2.5);
   Model m = SolidCraftModeling.CreateDome(new Point3D(x, y, z), r, 48);
   m.Finish = mat ?? "Gold"; m.Color = Surfaces.DefaultColor(m.Finish);
   AddModelToScene(scene, ws, m);
   logs.Add("Created Dome (R=" + r + ") [" + m.Finish + "]");
   return true;
  }
  if (head == "PYRAMID" || MatchesWord(clean, "pyramid", "هرم")) {
   double r = nums.Count > 0 ? nums[0] : 2.5, h = nums.Count > 1 ? nums[1] : 3.2;
   int sides = nums.Count > 2 ? Math.Max(3, (int)Math.Round(nums[2])) : 4;
   Model m = SolidCraftModeling.CreatePyramid(new Point3D(0, 0, 0), r, h, sides);
   m.Finish = mat ?? "Stone · Limestone"; m.Color = Surfaces.DefaultColor(m.Finish);
   AddModelToScene(scene, ws, m);
   logs.Add("Created Pyramid (R=" + r + ", H=" + h + ", sides=" + sides + ")");
   return true;
  }
  if (head == "SPRING" || MatchesWord(clean, "spring", "helix", "نابض", "زنبرك", "سوستة")) {
   double r = nums.Count > 0 ? nums[0] : 1.2, wr = nums.Count > 1 ? nums[1] : 0.18, pitch = nums.Count > 2 ? nums[2] : 0.65, turns = nums.Count > 3 ? nums[3] : 5.0;
   Model m = SolidCraftModeling.CreateSpring(new Point3D(0, 0, 0), r, wr, pitch, turns, 24);
   m.Finish = mat ?? "Metal · Chrome"; m.Color = Surfaces.DefaultColor(m.Finish);
   AddModelToScene(scene, ws, m);
   logs.Add("Created Helical Spring (R=" + r + ", turns=" + turns + ")");
   return true;
  }
  if (head == "CAPSULE" || MatchesWord(clean, "capsule", "كبسولة")) {
   double r = nums.Count > 0 ? nums[0] : 1.0, h = nums.Count > 1 ? nums[1] : 2.0;
   Model m = SolidCraftModeling.CreateCapsule(new Point3D(0, 0, 0), r, h, 48);
   m.Finish = mat ?? "Plastic · Glossy"; m.Color = Surfaces.DefaultColor(m.Finish);
   AddModelToScene(scene, ws, m);
   logs.Add("Created Capsule (R=" + r + ", H=" + h + ")");
   return true;
  }
  if (head == "HEXNUT" || MatchesWord(clean, "hex nut", "hexnut", "صامولة")) {
   double rOut = nums.Count > 0 ? nums[0] : 1.2, rIn = nums.Count > 1 ? nums[1] : 0.55, h = nums.Count > 2 ? nums[2] : 0.8;
   Model m = SolidCraftModeling.CreateHexNut(new Point3D(0, 0, 0), rOut, rIn, h);
   m.Finish = mat ?? "Metal · Brushed Steel"; m.Color = Surfaces.DefaultColor(m.Finish);
   AddModelToScene(scene, ws, m);
   logs.Add("Created Hex Nut");
   return true;
  }
  if (head == "STAR" || MatchesWord(clean, "star", "نجمة")) {
   double rOut = nums.Count > 0 ? nums[0] : 2.0, rIn = nums.Count > 1 ? nums[1] : 0.85;
   int pts = nums.Count > 2 ? Math.Max(3, (int)Math.Round(nums[2])) : 5;
   double h = nums.Count > 3 ? nums[3] : 0.6;
   Model m = SolidCraftModeling.CreateStarPrism(new Point3D(0, 0, 0), rOut, rIn, pts, h);
   m.Finish = mat ?? "Gold"; m.Color = Surfaces.DefaultColor(m.Finish);
   AddModelToScene(scene, ws, m);
   logs.Add("Created " + pts + "-point Star Prism");
   return true;
  }
  if (head == "WEDGE" || MatchesWord(clean, "wedge", "ramp", "منحدر", "وتد")) {
   double w = nums.Count > 0 ? nums[0] : 3.0, d = nums.Count > 1 ? nums[1] : 2.0, h = nums.Count > 2 ? nums[2] : 1.5;
   Model m = SolidCraftModeling.CreateWedge(new Point3D(0, 0, 0), w, d, h);
   m.Finish = mat ?? "Concrete"; m.Color = Surfaces.DefaultColor(m.Finish);
   AddModelToScene(scene, ws, m);
   logs.Add("Created Wedge / Ramp");
   return true;
  }
  if (head == "VASE" || MatchesWord(clean, "vase", "مزهرية", "فازة")) {
   List<Model> vases = ProExamples.Printable();
   foreach (Model v in vases) {
    if (mat != null) { v.Finish = mat; v.Color = Surfaces.DefaultColor(mat); }
    AddModelToScene(scene, ws, v);
   }
   logs.Add("Created Revolved Ceramic Vase");
   return true;
  }
  if (head == "STUDIO" || MatchesWord(clean, "product studio", "استوديو", "نموذج استوديو")) {
   foreach (Model pm in ProExamples.Product()) AddModelToScene(scene, ws, pm);
   logs.Add("Loaded Product Studio 5-object PBR Showcase");
   return true;
  }

  // 11. 3D TEXT (Arabic & English)
  if (head == "TEXT3D" || head == "TEXT" || MatchesWord(clean, "3d text", "text3d", "اكتب", "نص", "كتابة")) {
   string txt = GetNamed(named, "text", null);
   if (string.IsNullOrWhiteSpace(txt)) txt = ExtractQuotedString(clean);
   if (string.IsNullOrWhiteSpace(txt)) {
    int idx = clean.IndexOf(':');
    if (idx >= 0 && idx + 1 < clean.Length) txt = clean.Substring(idx + 1).Trim();
    else if (tokens.Length > 1) txt = tokens[1];
    else txt = "CadSketch";
   }
   double h = GetNum(named, "height", nums, 0, 2.0);
   double depth = GetNum(named, "depth", nums, 1, 0.45);
   string font = GetNamed(named, "font", "Segoe UI");
   Model m = Text3DBuilder.Build(txt, font, true, false, Math.Max(0.2, h), Math.Max(0.02, depth), true);
   m.Finish = mat ?? "Gold";
   m.Color = Surfaces.DefaultColor(m.Finish);
   ApplyOptionalColor(m, named);
   if (nums.Count >= 5) {
    Matrix3D tr = Matrix3D.Identity;
    tr.Translate(new Vector3D(nums[2], nums[3], nums[4]));
    m.Transform(tr);
   }
   AddModelToScene(scene, ws, m);
   logs.Add("Created 3D Text '" + txt + "' [" + m.Finish + "]");
   return true;
  }

  // 12. ARCHITECTURE & BIM (WALL, SLAB, STAIR, ROOF, ROOM, HOUSE, VILLA)
  if (head == "WALL" || MatchesWord(clean, "wall", "جدار", "حائط")) {
   double x1 = 0, y1 = 0, x2 = 5, y2 = 0, t = 0.25, h = 3.0;
   if (nums.Count >= 6) { x1 = nums[0]; y1 = nums[1]; x2 = nums[2]; y2 = nums[3]; t = nums[4]; h = nums[5]; }
   else if (nums.Count >= 3) { x2 = nums[0]; t = nums[1]; h = nums[2]; }
   else if (nums.Count == 2) { x2 = nums[0]; h = nums[1]; }
   else if (nums.Count == 1) { x2 = nums[0]; }
   Model m = BimArchitecture.CreateWall(new Point3D(x1, y1, 0), new Point3D(x2, y2, 0), Math.Max(0.05, t), Math.Max(0.2, h));
   if (mat != null) { m.Finish = mat; m.Color = Surfaces.DefaultColor(mat); }
   AddModelToScene(scene, ws, m);
   logs.Add(string.Format(CultureInfo.InvariantCulture, "Created Wall ({0:0.##},{1:0.##})->({2:0.##},{3:0.##}) H={4:0.##}", x1, y1, x2, y2, h));
   return true;
  }
  if (head == "SLAB" || head == "FLOOR" || MatchesWord(clean, "slab", "floor slab", "ارضية", "أرضية", "بلاطة")) {
   double x = nums.Count >= 6 ? nums[0] : 0, y = nums.Count >= 6 ? nums[1] : 0, z = nums.Count >= 6 ? nums[2] : 0;
   double w = nums.Count >= 6 ? nums[3] : (nums.Count > 0 ? nums[0] : 6.0);
   double d = nums.Count >= 6 ? nums[4] : (nums.Count > 1 ? nums[1] : 5.0);
   double t = nums.Count >= 6 ? nums[5] : (nums.Count > 2 ? nums[2] : 0.25);
   Model m = BimArchitecture.CreateFloorSlab(new Point3D(x, y, z), w, d, t);
   if (mat != null) { m.Finish = mat; m.Color = Surfaces.DefaultColor(mat); }
   AddModelToScene(scene, ws, m);
   logs.Add(string.Format(CultureInfo.InvariantCulture, "Created Floor Slab ({0:0.##}x{1:0.##})", w, d));
   return true;
  }
  if (head == "STAIR" || head == "STAIRS" || MatchesWord(clean, "stair", "staircase", "درج", "سلم")) {
   int steps = nums.Count > 0 && nums[0] >= 3 ? (int)Math.Round(nums[0]) : 12;
   double w = nums.Count > 1 ? nums[1] : 1.3;
   double rise = nums.Count > 2 ? nums[2] : 0.18;
   double run = nums.Count > 3 ? nums[3] : 0.28;
   Model m = BimArchitecture.CreateStaircase(new Point3D(0, 0, 0), w, rise, run, steps);
   if (mat != null) { m.Finish = mat; m.Color = Surfaces.DefaultColor(mat); }
   AddModelToScene(scene, ws, m);
   logs.Add("Created Parametric Staircase (" + steps + " steps)");
   return true;
  }
  if (head == "ROOF" || MatchesWord(clean, "roof", "gable roof", "سقف")) {
   double w = nums.Count > 0 ? nums[0] : 6.0, d = nums.Count > 1 ? nums[1] : 5.0, z = nums.Count > 2 ? nums[2] : 3.0, pitch = nums.Count > 3 ? nums[3] : 26.0;
   Model m = BimArchitecture.CreateGableRoof(new Point3D(0, 0, z), w, d, pitch, 0.35);
   if (mat != null) { m.Finish = mat; m.Color = Surfaces.DefaultColor(mat); }
   AddModelToScene(scene, ws, m);
   logs.Add("Created Gable Roof (" + w + "x" + d + " at Z=" + z + ")");
   return true;
  }
  if (head == "HOUSE" || head == "VILLA" || head == "ROOM" || MatchesWord(clean, "house", "villa", "home", "building", "room", "منزل", "بيت", "فيلا", "غرفة", "غرفه", "مبنى")) {
   double w = nums.Count > 0 ? Math.Max(3.0, nums[0]) : 7.0;
   double d = nums.Count > 1 ? Math.Max(3.0, nums[1]) : 5.5;
   double h = nums.Count > 2 ? Math.Max(2.4, nums[2]) : 3.2;
   double t = 0.24;
   bool isHouse = head == "HOUSE" || head == "VILLA" || MatchesWord(clean, "house", "villa", "home", "منزل", "بيت", "فيلا") || clean.Contains("سقف") || clean.ToLowerInvariant().Contains("roof");

   Model slab = BimArchitecture.CreateFloorSlab(new Point3D(0, 0, 0), w, d, 0.25);
   slab.Finish = "Tile · Warm Travertine"; slab.Color = Surfaces.DefaultColor(slab.Finish);
   AddModelToScene(scene, ws, slab);

   Model wFront = BimArchitecture.CreateWall(new Point3D(0, 0, 0), new Point3D(w, 0, 0), t, h);
   Model wRight = BimArchitecture.CreateWall(new Point3D(w, 0, 0), new Point3D(w, d, 0), t, h);
   Model wBack  = BimArchitecture.CreateWall(new Point3D(w, d, 0), new Point3D(0, d, 0), t, h);
   Model wLeft  = BimArchitecture.CreateWall(new Point3D(0, d, 0), new Point3D(0, 0, 0), t, h);

   // Insert front door and window automatically for houses/rooms
   try {
    Model wFrontCut;
    Model door = BimArchitecture.InsertLinkedOpening(wFront, "Door", Math.Min(1.2, w * 0.22), Math.Min(2.2, h * 0.72), w * 0.2, 0.0, out wFrontCut);
    wFront = wFrontCut;
    AddModelToScene(scene, ws, wFront);
    AddModelToScene(scene, ws, door);
   } catch { AddModelToScene(scene, ws, wFront); }

   try {
    Model wRightCut;
    Model winPane = BimArchitecture.InsertLinkedOpening(wRight, "Window", Math.Min(1.6, d * 0.35), Math.Min(1.2, h * 0.4), d * 0.3, h * 0.32, out wRightCut);
    wRight = wRightCut;
    AddModelToScene(scene, ws, wRight);
    AddModelToScene(scene, ws, winPane);
   } catch { AddModelToScene(scene, ws, wRight); }

   AddModelToScene(scene, ws, wBack);
   AddModelToScene(scene, ws, wLeft);

   if (isHouse) {
    Model roof = BimArchitecture.CreateGableRoof(new Point3D(0, 0, h), w, d, 25, 0.4);
    AddModelToScene(scene, ws, roof);
    if (clean.Contains("حديقة") || clean.Contains("شجر") || clean.ToLowerInvariant().Contains("tree") || clean.ToLowerInvariant().Contains("garden")) {
     AddModelToScene(scene, ws, AssetAndFormatIO.CreateLibraryAsset("Pine Tree", new Point3D(-2.2, -1.5, 0)));
     AddModelToScene(scene, ws, AssetAndFormatIO.CreateLibraryAsset("Street Lamp", new Point3D(w + 1.5, -1.2, 0)));
    }
   }
   logs.Add(string.Format(CultureInfo.InvariantCulture, "Built complete {0} ({1:0.##}x{2:0.##}x{3:0.##}) with walls, openings{4}", isHouse ? "House" : "Room", w, d, h, isHouse ? " & gable roof" : ""));
   return true;
  }

  // 13. BUILT-IN FURNITURE & ASSETS (TABLE, CHAIR, SOFA, BED, ISLAND, TREE, LAMP)
  string assetMatch = MatchAssetName(head, clean);
  if (assetMatch != null) {
   double x = nums.Count > 0 ? nums[0] : 0, y = nums.Count > 1 ? nums[1] : 0, z = nums.Count > 2 ? nums[2] : 0;
   Model asset = AssetAndFormatIO.CreateLibraryAsset(assetMatch, new Point3D(x, y, z));
   if (mat != null) { asset.Finish = mat; asset.Color = Surfaces.DefaultColor(mat); }
   AddModelToScene(scene, ws, asset);
   logs.Add(string.Format(CultureInfo.InvariantCulture, "Inserted Asset '{0}' at ({1:0.##},{2:0.##},{3:0.##})", assetMatch, x, y, z));
   return true;
  }

  // 14. OPERATIONS ON EXISTING / SELECTED OBJECTS (EXTRUDE, OFFSET, MOVE, ROTATE, SCALE, MIRROR, ARRAY, SHELL, SUBDIVIDE, UNION, SUBTRACT, INTERSECT, MATERIAL, DELETE)
  int targetIdx = ResolveTargetObjectIndex(scene, ws, named);
  if (head == "MATERIAL" || head == "FINISH" || head == "PAINT" || (mat != null && (clean.Contains("خامة") || clean.Contains("لون") || clean.ToLowerInvariant().StartsWith("material") || clean.ToLowerInvariant().StartsWith("set material")))) {
   if (targetIdx >= 0 && targetIdx < scene.Items.Count && mat != null) {
    Model m = scene.Items[targetIdx];
    m.Finish = mat;
    m.Color = Surfaces.DefaultColor(mat);
    m.ClearFaceMaterials();
    ApplyOptionalColor(m, named);
    logs.Add("Applied material '" + mat + "' to " + m.Name);
    return true;
   }
  }
  if (head == "EXTRUDE" || head == "PUSHPULL" || MatchesWord(clean, "extrude", "pushpull", "بثق", "سحب")) {
   if (targetIdx >= 0 && targetIdx < scene.Items.Count) {
    Model m = scene.Items[targetIdx];
    int face = (int)GetNum(named, "face", nums, 1, FindTopFaceIndex(m));
    double dist = GetNum(named, "d", nums, 0, 1.5);
    face = Math.Max(0, Math.Min(m.Faces.Count - 1, face));
    m.Extrude(face, dist);
    logs.Add("Extruded " + m.Name + " face " + face + " by " + dist);
    return true;
   }
  }
  if (head == "OFFSET" || head == "INSET" || MatchesWord(clean, "offset", "افست", "أوفست")) {
   if (targetIdx >= 0 && targetIdx < scene.Items.Count) {
    Model m = scene.Items[targetIdx];
    int face = (int)GetNum(named, "face", nums, 1, FindTopFaceIndex(m));
    double dist = GetNum(named, "d", nums, 0, 0.25);
    face = Math.Max(0, Math.Min(m.Faces.Count - 1, face));
    m.InsetFace(face, dist);
    logs.Add("Offset " + m.Name + " face " + face + " by " + dist);
    return true;
   }
  }
  if (head == "MOVE" || head == "TRANSLATE" || MatchesWord(clean, "move", "تحريك", "نقل")) {
   if (targetIdx >= 0 && targetIdx < scene.Items.Count) {
    double dx = nums.Count > 0 ? nums[0] : 0, dy = nums.Count > 1 ? nums[1] : 0, dz = nums.Count > 2 ? nums[2] : 0;
    Matrix3D tr = Matrix3D.Identity; tr.Translate(new Vector3D(dx, dy, dz));
    scene.Items[targetIdx].Transform(tr);
    logs.Add(string.Format(CultureInfo.InvariantCulture, "Moved {0} by ({1:0.##},{2:0.##},{3:0.##})", scene.Items[targetIdx].Name, dx, dy, dz));
    return true;
   }
  }
  if (head == "ROTATE" || MatchesWord(clean, "rotate", "تدوير", "دوران")) {
   if (targetIdx >= 0 && targetIdx < scene.Items.Count) {
    Model m = scene.Items[targetIdx];
    double ang = nums.Count > 0 ? nums[0] : 45;
    string ax = GetNamed(named, "axis", clean.Contains(" X") ? "X" : clean.Contains(" Y") ? "Y" : "Z").ToUpperInvariant();
    Vector3D axisVec = ax == "X" ? new Vector3D(1, 0, 0) : ax == "Y" ? new Vector3D(0, 1, 0) : new Vector3D(0, 0, 1);
    Matrix3D tr = Matrix3D.Identity;
    tr.RotateAt(new Quaternion(axisVec, ang), Geometry.Center(m.Bounds()));
    m.Transform(tr);
    logs.Add("Rotated " + m.Name + " " + ang + " deg around " + ax);
    return true;
   }
  }
  if (head == "SCALE" || MatchesWord(clean, "scale", "تكبير", "تصغير", "حجم")) {
   if (targetIdx >= 0 && targetIdx < scene.Items.Count) {
    Model m = scene.Items[targetIdx];
    double sx = nums.Count > 0 ? nums[0] : 1.5, sy = nums.Count > 1 ? nums[1] : sx, sz = nums.Count > 2 ? nums[2] : sx;
    Point3D c = Geometry.Center(m.Bounds());
    Matrix3D tr = Matrix3D.Identity;
    tr.ScaleAt(new Vector3D(sx, sy, sz), c);
    m.Transform(tr);
    logs.Add(string.Format(CultureInfo.InvariantCulture, "Scaled {0} by ({1:0.##},{2:0.##},{3:0.##})", m.Name, sx, sy, sz));
    return true;
   }
  }
  if (head == "SHELL" || head == "HOLLOW" || MatchesWord(clean, "shell", "hollow", "تفريغ", "تجويف")) {
   if (targetIdx >= 0 && targetIdx < scene.Items.Count) {
    Model m = scene.Items[targetIdx];
    double t = nums.Count > 0 ? nums[0] : 0.2;
    int openFace = FindTopFaceIndex(m);
    scene.Items[targetIdx] = ShellKernel.CreateShell(m, t, openFace);
    logs.Add("Shelled " + m.Name + " (thickness=" + t + ")");
    return true;
   }
  }
  if (head == "SUBDIVIDE" || MatchesWord(clean, "subdivide", "تقسيم", "تنعيم الشبكة")) {
   if (targetIdx >= 0 && targetIdx < scene.Items.Count) {
    scene.Items[targetIdx] = BlenderTools.Subdivide(scene.Items[targetIdx]);
    logs.Add("Subdivided " + scene.Items[targetIdx].Name);
    return true;
   }
  }
  if (head == "ARRAY" || MatchesWord(clean, "array", "مصفوفة", "تكرار")) {
   if (targetIdx >= 0 && targetIdx < scene.Items.Count) {
    int count = nums.Count > 0 ? Math.Max(2, (int)Math.Round(nums[0])) : 4;
    double dx = nums.Count > 1 ? nums[1] : Math.Max(1.5, scene.Items[targetIdx].Bounds().SizeX * 1.25);
    double dy = nums.Count > 2 ? nums[2] : 0, dz = nums.Count > 3 ? nums[3] : 0;
    Model src = scene.Items[targetIdx];
    for (int i = 1; i < count; i++) {
     Model copy = src.Copy();
     copy.Name = src.Name + " " + (i + 1);
     Matrix3D tr = Matrix3D.Identity; tr.Translate(new Vector3D(dx * i, dy * i, dz * i));
     copy.Transform(tr);
     scene.Items.Add(copy);
    }
    logs.Add("Created Linear Array (" + count + " copies)");
    return true;
   }
  }
  if (head == "UNION" || head == "SUBTRACT" || head == "INTERSECT" || MatchesWord(clean, "boolean union", "boolean subtract", "boolean intersect", "دمج", "طرح", "تقاطع")) {
   if (scene.Items.Count >= 2) {
    int idxB = scene.Items.Count - 1;
    int idxA = scene.Items.Count - 2;
    Model a = scene.Items[idxA], b = scene.Items[idxB];
    Model res = (head == "SUBTRACT" || clean.Contains("طرح") || clean.ToLowerInvariant().Contains("subtract"))
     ? SolidBoolean.Subtract(a, b)
     : (head == "INTERSECT" || clean.Contains("تقاطع") || clean.ToLowerInvariant().Contains("intersect"))
      ? SolidBoolean.Intersect(a, b)
      : SolidBoolean.Union(a, b);
    if (res != null && res.Faces.Count > 0) {
     res.Name = a.Name; res.Finish = a.Finish; res.Color = a.Color;
     scene.Items[idxA] = res;
     scene.Items.RemoveAt(idxB);
     logs.Add("Applied 3D Boolean operation -> " + res.Name);
     return true;
    }
   }
  }
  if (head == "DELETE" || head == "REMOVE" || MatchesWord(clean, "delete", "حذف")) {
   if (targetIdx >= 0 && targetIdx < scene.Items.Count) {
    string nm = scene.Items[targetIdx].Name;
    scene.Items.RemoveAt(targetIdx);
    logs.Add("Deleted " + nm);
    return true;
   }
  }
  if (head == "VIEW" || head == "CAMERA" || head == "GPUTOGGLE" || head == "GPULIVE") {
   if (ws != null) {
    if (head == "GPUTOGGLE" || head == "GPULIVE" || clean.ToLowerInvariant().Contains("gpu")) {
     ws.SetGpuLive(!ws.GpuLive);
     logs.Add("Toggled Live GPU Realistic mode: " + ws.GpuLive);
     return true;
    }
    if (nums.Count >= 2) { ws.Yaw = nums[0]; ws.Pitch = nums[1]; }
    ws.Fit();
    logs.Add("Updated camera view.");
    return true;
   }
  }
  if (head == "FILLET3D" || head == "CHAMFER3D") {
   if (targetIdx >= 0 && targetIdx < scene.Items.Count) {
    bool isCham = head == "CHAMFER3D";
    double rad = GetNum(named, "r", nums, 0, 0.15);
    int segs = (int)GetNum(named, "segments", nums, 1, 4);
    int face = (int)GetNum(named, "face", null, -1, -1);
    scene.Items[targetIdx] = SolidEdgeFillet.ApplySolidFilletOrChamfer(scene.Items[targetIdx], face, rad, segs, isCham);
    logs.Add((isCham ? "Chamfered 3D " : "Filleted 3D ") + scene.Items[targetIdx].Name);
    return true;
   }
  }
  if (head == "UVMODE") {
   if (targetIdx >= 0 && targetIdx < scene.Items.Count) {
    string modeStr = GetNamed(named, "mode", tokens.Length > 1 ? tokens[1].Trim('"', '\'') : "Triplanar");
    Model m = scene.Items[targetIdx];
    m.UvMode = UvMappingEngine.ParseMode(modeStr);
    m.UvRotationDeg = GetNum(named, "rot", nums, 0, m.UvRotationDeg);
    m.TouchMaterial();
    logs.Add("Set UV mode on " + m.Name + " to " + m.UvMode);
    return true;
   }
  }
  if (head == "SECTION") {
   string ax = GetNamed(named, "axis", tokens.Length > 1 ? tokens[1].ToUpperInvariant() : "Z");
   if (ax == "OFF" || ax == "NONE") {
    scene.SectionPlane.Enabled = false;
    logs.Add("Disabled Section Plane.");
   } else {
    double pos = GetNum(named, "pos", nums, 0, 1.5);
    scene.SectionPlane.SetAxisCut(ax == "X" || ax == "Y" ? ax : "Z", pos, true);
    logs.Add("Enabled Section Plane " + ax + " = " + pos.ToString("0.##", CultureInfo.InvariantCulture));
   }
   return true;
  }
  if (head == "TWOPOINT") {
   if (ws != null) {
    ws.Perspective = true;
    ws.TwoPointPerspective = !(tokens.Length > 1 && tokens[1].Equals("OFF", StringComparison.OrdinalIgnoreCase));
    logs.Add("Two-Point Perspective: " + ws.TwoPointPerspective);
   }
   return true;
  }
  if (head == "CURTAINWALL") {
   double x0 = GetNum(named, "x", nums, 0, 0), y0 = GetNum(named, "y", nums, 1, 0), z0 = GetNum(named, "z", nums, 2, 0);
   double len = GetNum(named, "w", nums, 3, 6.0), h = GetNum(named, "h", nums, 4, 3.2);
   int cols = (int)GetNum(named, "cols", nums, 5, 4), rows = (int)GetNum(named, "rows", nums, 6, 2);
   Model cw = BimConnectedExtensions.CreateCurtainWall(new Point3D(x0, y0, z0), new Point3D(x0 + len, y0, z0), h, cols, rows);
   AddModelToScene(scene, ws, cw);
   logs.Add("Created Curtain Wall");
   return true;
  }
  if (head == "RAILING") {
   double x0 = GetNum(named, "x", nums, 0, 0), y0 = GetNum(named, "y", nums, 1, 0), z0 = GetNum(named, "z", nums, 2, 0);
   double len = GetNum(named, "w", nums, 3, 4.0), h = GetNum(named, "h", nums, 4, 1.0);
   Model rl = BimConnectedExtensions.CreateRailing(new Point3D(x0, y0, z0), new Point3D(x0 + len, y0, z0), h, 1.0);
   AddModelToScene(scene, ws, rl);
   logs.Add("Created Architectural Railing");
   return true;
  }
  if (head == "SHEET") {
   string spath = GetNamed(named, "path", tokens.Length > 1 ? tokens[1].Trim('"', '\'') : Path.Combine(BridgeDir, "sheet_A101.pdf"));
   if (!Path.IsPathRooted(spath)) spath = Path.Combine(BridgeDir, spath);
   double secZ = GetNum(named, "z", nums, 0, 1.2);
   if (spath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) DocumentationSheets.ExportSheetSvg(spath, scene, "CADSKETCH AI SHEET", "A-101", secZ);
   else DocumentationSheets.ExportSheetPdf(spath, scene, "CADSKETCH AI SHEET", "A-101", secZ);
   logs.Add("Exported 2D Construction Sheet: " + spath);
   return true;
  }
  if (head == "FLOORPLAN") {
   string img = GetNamed(named, "path", tokens.Length > 1 ? tokens[1].Trim('"', '\'') : "");
   if (!Path.IsPathRooted(img)) img = Path.Combine(BridgeDir, img);
   double w = GetNum(named, "w", nums, 0, 12.0), h = GetNum(named, "h", nums, 1, 3.0);
   int wc = FloorplanBuilder.ConvertImageToBim(img, scene, w, named.ContainsKey("w"), h, 0.2);
   logs.Add("Converted floorplan to " + wc + " BIM walls");
   return true;
  }
  if (head == "XREF") {
   string xpath = GetNamed(named, "path", tokens.Length > 1 ? tokens[1].Trim('"', '\'') : "");
   if (string.IsNullOrWhiteSpace(xpath)) {
    int reloaded = scene.Graph.ReloadModifiedXrefs(scene);
    logs.Add("Reloaded " + reloaded + " modified XREF(s)");
    return true;
   }
   string safePath = SecurityAndStability.SanitizeSafePath(BridgeDir, xpath);
   int loadedCount = scene.Graph.AttachXref(scene, safePath);
   logs.Add("Attached XREF '" + Path.GetFileName(safePath) + "' (" + loadedCount + " objects)");
   return true;
  }
  if (head == "DIAGNOSTICS") {
   var dx12 = Dx12RayTracingEngine.Probe();
   var occt = OpenCascadeBridge.Probe();
   logs.Add("DX12=" + dx12.AdapterName + " DXR=" + dx12.TierLabel + " OCCT_Native=" + occt.IsNativeOcctLoaded + " CacheHits=" + UnifiedSceneBufferCache.CacheHits);
   return true;
  }
  if (head == "SAVE" || head == "EXPORT") {
   string rawPath = GetNamed(named, "path", tokens.Length > 1 ? tokens[1].Trim('"', '\'') : "ai_output.cadsketch");
   string path = SecurityAndStability.SanitizeSafePath(BridgeDir, rawPath);
   string dir = Path.GetDirectoryName(Path.GetFullPath(path));
   if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
   string ext = Path.GetExtension(path).ToLowerInvariant();
   if (ext == ".glb") AssetAndFormatIO.ExportGltf(path, scene.Items, true);
   else if (ext == ".usda") AssetAndFormatIO.ExportUsda(path, scene.Items);
   else if (ext == ".ifc") AssetAndFormatIO.ExportIfc(path, scene.Items);
   else if (ext == ".step" || ext == ".stp") StepAndIfcExchange.ExportStep(path, scene.Items);
   else if (ext == ".pdf") DocumentationSheets.ExportSheetPdf(path, scene, "SANAD CAD SHEET", "A-101", 1.2);
   else if (ext == ".svg") DocumentationSheets.ExportSheetSvg(path, scene, "SANAD CAD SHEET", "A-101", 1.2);
   else if (ext == ".stl") PrintExport.Stl(path, scene.Items, new ExportOptions { Unit = UnitDefinition.All[0], Scale = 1.0 });
   else ModelIO.Save(path, scene.Items, scene.Unit);
   logs.Add("Saved to " + path);
   return true;
  }
  if (head == "RENDER" || head == "SCREENSHOT") {
   string rawPath = GetNamed(named, "path", tokens.Length > 1 ? tokens[1].Trim('"', '\'') : "ai_render.png");
   string path = SecurityAndStability.SanitizeSafePath(BridgeDir, rawPath);
   string dir = Path.GetDirectoryName(Path.GetFullPath(path));
   if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
   int w = (int)GetNum(named, "w", nums, 0, 1280);
   int h = (int)GetNum(named, "h", nums, 1, 720);
   int samples = (int)GetNum(named, "samples", nums, 2, 16);
   byte[] png = ws != null ? RenderSceneToPngBytes(scene, ws, w, h, samples) : RenderHeadlessToPngBytes(scene, new CameraFrame { Target = Geometry.Center(Geometry.Bounds(scene.Items)), Yaw = -55, Pitch = 24, Width = 18, Perspective = true }, w, h, samples);
   File.WriteAllBytes(path, png);
   logs.Add("Rendered PNG to " + path);
   return true;
  }

  return false;
 }

 static void AddModelToScene(Scene scene, Workspace ws, Model m) {
  if (m == null) return;
  scene.Items.Add(m);
  if (ws != null) ws.Select(scene.Items.Count - 1, -1);
 }

 static int FindTopFaceIndex(Model m) {
  int best = 0; double bestZ = -1e9;
  for (int f = 0; f < m.Faces.Count; f++) {
   double nz = m.Normal(f).Z;
   if (nz > bestZ) { bestZ = nz; best = f; }
  }
  return best;
 }

 static int ResolveTargetObjectIndex(Scene scene, Workspace ws, Dictionary<string, string> named) {
  string targetName = GetNamed(named, "target", GetNamed(named, "object", null));
  if (!string.IsNullOrWhiteSpace(targetName)) {
   for (int i = scene.Items.Count - 1; i >= 0; i--) {
    if (scene.Items[i].Name.IndexOf(targetName, StringComparison.OrdinalIgnoreCase) >= 0) return i;
   }
  }
  if (ws != null && ws.Selected >= 0 && ws.Selected < scene.Items.Count) return ws.Selected;
  return scene.Items.Count - 1;
 }

 static string MatchAssetName(string head, string clean) {
  if (head == "TABLE" || MatchesWord(clean, "dining table", "table", "طاولة", "طاوله")) return "Dining Table";
  if (head == "CHAIR" || MatchesWord(clean, "chair", "كرسي")) return "Modern Chair";
  if (head == "SOFA" || head == "COUCH" || MatchesWord(clean, "sofa", "couch", "كنبة", "أريكة", "اريكة")) return "Lounge Sofa";
  if (head == "BED" || MatchesWord(clean, "bed", "سرير")) return "Double Bed";
  if (head == "ISLAND" || MatchesWord(clean, "kitchen island", "كاونتر مطبخ", "جزيرة مطبخ")) return "Kitchen Island";
  if (head == "TREE" || MatchesWord(clean, "pine tree", "tree", "شجرة", "شجره")) return "Pine Tree";
  if (head == "LAMP" || MatchesWord(clean, "street lamp", "lamp", "عمود انارة", "مصباح")) return "Street Lamp";
  return null;
 }

 static string ExtractMaterialName(string text, Dictionary<string, string> named) {
  string exp = GetNamed(named, "material", GetNamed(named, "finish", GetNamed(named, "mat", null)));
  if (!string.IsNullOrWhiteSpace(exp)) {
   foreach (string s in Surfaces.Names) if (string.Equals(s, exp, StringComparison.OrdinalIgnoreCase)) return s;
   foreach (string s in Surfaces.Names) if (s.IndexOf(exp, StringComparison.OrdinalIgnoreCase) >= 0) return s;
  }
  string low = text.ToLowerInvariant();
  // Match specific multi-word materials first
  foreach (string s in Surfaces.Names.OrderByDescending(n => n.Length)) {
   if (low.Contains(s.ToLowerInvariant())) return s;
  }
  if (low.Contains("gold") || low.Contains("ذهب")) return "Gold";
  if (low.Contains("chrome") || low.Contains("كروم")) return "Metal · Chrome";
  if (low.Contains("copper") || low.Contains("نحاس")) return "Copper";
  if (low.Contains("steel") || low.Contains("فولاذ") || low.Contains("حديد")) return "Metal · Brushed Steel";
  if (low.Contains("marble") || low.Contains("رخام")) return "Marble · Nero Gold";
  if (low.Contains("oak") || low.Contains("خشب بلوط")) return "Wood · Oak";
  if (low.Contains("walnut") || low.Contains("جوز")) return "Wood · Walnut";
  if (low.Contains("wood") || low.Contains("خشب")) return "Wood · Oak";
  if (low.Contains("glass") || low.Contains("زجاج")) return "Glass · Clear";
  if (low.Contains("water") || low.Contains("ماء") || low.Contains("مسبح")) return "Water · Pool";
  if (low.Contains("brick") || low.Contains("طوب")) return "Brick";
  if (low.Contains("grass") || low.Contains("عشب")) return "Grass";
  if (low.Contains("stone") || low.Contains("rock") || low.Contains("حجر") || low.Contains("صخر")) return "Stone · Rough Rock";
  if (low.Contains("slate") || low.Contains("اردواز")) return "Tile · Polished Slate";
  if (low.Contains("ceramic") || low.Contains("سيراميك")) return "Ceramic · Glossy";
  if (low.Contains("tile") || low.Contains("بلاط")) return "Tile · Porcelain Calacatta";
  if (low.Contains("concrete") || low.Contains("خرسانة") || low.Contains("اسمنت")) return "Concrete";
  if (low.Contains("led") || low.Contains("مضيء") || low.Contains("اضاءة")) return "Emissive · Warm LED";
  return null;
 }

 static void ApplyOptionalColor(Model m, Dictionary<string, string> named) {
  string hex = GetNamed(named, "color", null);
  if (string.IsNullOrWhiteSpace(hex)) return;
  try {
   if (!hex.StartsWith("#")) hex = "#" + hex;
   object col = ColorConverter.ConvertFromString(hex);
   if (col is Color) m.Color = (Color)col;
  } catch { }
 }

 public static byte[] RenderSceneToPngBytes(Scene scene, Workspace ws, int width, int height, int samples) {
  CameraFrame cam = ws != null ? ws.Frame : new CameraFrame { Target = new Point3D(0, 0, 1.5), Yaw = -55, Pitch = 24, Width = 16, Perspective = true };
  return RenderHeadlessToPngBytes(scene, cam, width, height, samples);
 }

 public static byte[] RenderHeadlessToPngBytes(Scene scene, CameraFrame cam, int width, int height, int samples) {
  width = Math.Max(64, Math.Min(3840, width));
  height = Math.Max(64, Math.Min(2160, height));
  samples = Math.Max(1, Math.Min(128, samples));
  RenderSettings rs = new RenderSettings {
   Lighting = "Studio",
   Ground = true,
   GroundStyle = "Studio",
   Relief3D = true,
   ReliefStrength = 1.0,
   SunIntensity = 1.05,
   AmbientIntensity = 0.78
  };
  BitmapSource bmp = null;
  try {
   using (GpuRenderViewport gv = new GpuRenderViewport(scene.Items, true)) {
    if (gv.IsGpuAvailable) {
     gv.ApplyCameraAndEnvironment(cam, rs);
     bmp = samples <= 1
      ? gv.CaptureGpuFrame(width, height)
      : gv.CaptureGpuUltraFrame(width, height, samples, rs, CancellationToken.None, null);
    }
   }
  } catch { }

  if (bmp == null) {
   byte[] px = Renderer.Render(scene.Items, cam, width, height, Math.Min(16, samples), CancellationToken.None, null, rs);
   bmp = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, px, width * 4);
  }

  PngBitmapEncoder enc = new PngBitmapEncoder();
  enc.Frames.Add(BitmapFrame.Create(bmp));
  using (MemoryStream ms = new MemoryStream()) {
   enc.Save(ms);
   return ms.ToArray();
  }
 }

 public static string BuildSceneJson(Scene scene, Workspace ws) {
  StringBuilder sb = new StringBuilder();
  sb.Append("{\n");
  sb.Append("  \"app\": \"CadSketch-Studio\",\n");
  sb.AppendFormat(CultureInfo.InvariantCulture, "  \"pid\": {0},\n", System.Diagnostics.Process.GetCurrentProcess().Id);
  sb.AppendFormat(CultureInfo.InvariantCulture, "  \"agentsPlaybook\": \"{0}\",\n", EscapeJson(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AGENTS.md")));
  sb.AppendFormat(CultureInfo.InvariantCulture, "  \"httpEndpoint\": \"http://127.0.0.1:{0}/\",\n", ActivePort > 0 ? ActivePort : DefaultPort);
  sb.AppendFormat(CultureInfo.InvariantCulture, "  \"inboxFolder\": \"{0}\",\n", EscapeJson(InboxDir));
  sb.AppendFormat(CultureInfo.InvariantCulture, "  \"unit\": \"{0}\",\n", EscapeJson(scene != null ? scene.Unit : "mm"));
  sb.AppendFormat(CultureInfo.InvariantCulture, "  \"objectCount\": {0},\n", scene != null ? scene.Items.Count : 0);
  sb.AppendFormat(CultureInfo.InvariantCulture, "  \"selectedObject\": {0},\n", ws != null ? ws.Selected : -1);
  sb.AppendFormat(CultureInfo.InvariantCulture, "  \"gpuLive\": {0},\n", ws != null && ws.GpuLive ? "true" : "false");
  sb.Append("  \"objects\": [\n");
  if (scene != null) {
   for (int i = 0; i < scene.Items.Count; i++) {
    Model m = scene.Items[i];
    Rect3D b = m.Bounds();
    sb.AppendFormat(CultureInfo.InvariantCulture,
     "    {{\"index\":{0},\"name\":\"{1}\",\"finish\":\"{2}\",\"layer\":\"{3}\",\"category\":\"{4}\",\"vertices\":{5},\"faces\":{6},\"closed\":{7},\"bounds\":{{\"x\":{8:0.###},\"y\":{9:0.###},\"z\":{10:0.###},\"sizeX\":{11:0.###},\"sizeY\":{12:0.###},\"sizeZ\":{13:0.###}}}}}",
     i, EscapeJson(m.Name), EscapeJson(m.Finish), EscapeJson(m.LayerName), EscapeJson(m.BimCategory ?? ""),
     m.Vertices.Count, m.Faces.Count, m.IsClosed() ? "true" : "false",
     b.IsEmpty ? 0 : b.X, b.IsEmpty ? 0 : b.Y, b.IsEmpty ? 0 : b.Z,
     b.IsEmpty ? 0 : b.SizeX, b.IsEmpty ? 0 : b.SizeY, b.IsEmpty ? 0 : b.SizeZ);
    if (i < scene.Items.Count - 1) sb.Append(",");
    sb.Append("\n");
   }
  }
  sb.Append("  ],\n");
  sb.Append("  \"materials\": [");
  for (int i = 0; i < Surfaces.Names.Length; i++) {
   if (i > 0) sb.Append(",");
   sb.Append("\"" + EscapeJson(Surfaces.Names[i]) + "\"");
  }
  sb.Append("]\n}");
  return sb.ToString();
 }

 static string BuildResultJson(bool ok, List<string> logs, Scene scene, int beforeCount) {
  StringBuilder sb = new StringBuilder();
  sb.Append("{\"ok\":" + (ok ? "true" : "false"));
  sb.Append(",\"objectCount\":" + scene.Items.Count);
  sb.Append(",\"addedObjects\":" + Math.Max(0, scene.Items.Count - beforeCount));
  sb.Append(",\"logs\":[");
  for (int i = 0; i < logs.Count; i++) {
   if (i > 0) sb.Append(",");
   sb.Append("\"" + EscapeJson(logs[i]) + "\"");
  }
  sb.Append("]}");
  return sb.ToString();
 }

 public static void WriteAgentGuide() {
  try {
   Directory.CreateDirectory(BridgeDir);
   File.WriteAllText(GuidePath, BuildGuideMarkdown(), new UTF8Encoding(false));
  } catch { }
 }

 public static string BuildGuideMarkdown() {
  return
@"# SANAD CAD — Universal AI Agent Drawing & Control Bridge

> **Full Project & Coding Playbook:** Always read `./AGENTS.md` (and `CLAUDE.md` / `GEMINI.md`) for codebase architecture, `.NET 8` build rules, Z-Up coordinate conventions, and mandatory verification workflows.
> **Coordinate System:** Right-Handed **Z-Up** (`+X` Right, `+Y` Back, `-Y` Front, `+Z` Up, Ground `Z = 0`). Always visually verify your 3D work via `GET /render.png` after `POST /draw`, and enable `GPULIVE` so the user sees live Direct3D 11 PBR materials!

Any AI agent (Antigravity, ChatGPT, Claude, Codex, Gemini, Cursor, Python, PowerShell, curl) can inspect and draw inside **SANADCAD.exe** with **zero setup** using any of the 3 channels below:

---

## Channel 1: Live HTTP REST API (When SANADCAD.exe is open)
Base URL: `http://127.0.0.1:18765`

- **`GET http://127.0.0.1:18765/state`** — Returns full JSON scene state (all 3D objects, bounds, materials, selection).
- **`POST http://127.0.0.1:18765/draw`** — Send **AI DSL commands**, **Natural Language (Arabic/English)**, **JSON**, or **Python** in the request body to draw or edit immediately in the live viewport.
- **`GET http://127.0.0.1:18765/render.png?w=1280&h=720&samples=16`** — Renders the current 3D scene on the GPU (Direct3D 11 PBR) and returns a `PNG` image directly.

### Quick PowerShell / curl Example:
```powershell
Invoke-RestMethod -Method Post -Uri 'http://127.0.0.1:18765/draw' -Body @'
CLEAR
HOUSE 8 6 3.2
TREE -2.5 -1.5 0
LAMP 9.5 -1.2 0
TEXT3D text=""Villa 2026"" height=1.2 depth=0.3 material=""Gold""
'@
```

---

## Channel 2: Zero-Network File Drop (`./ai-bridge/inbox/`)
Drop any `.txt`, `.ai`, `.json`, or `.py` file into:
`./ai-bridge/inbox/`
- SANAD CAD automatically executes it within 250ms, writes the result to `./ai-bridge/outbox/`, and updates `./ai-bridge/scene_state.json`.

---

## Channel 3: Headless CLI Automation (Even if GUI is closed)
```powershell
./SANADCAD.exe --ai ""CLEAR; STUDIO; GEAR 1.6 0.25 20 0.5 material='Gold'"" --save ""out.cadsketch"" --render ""out.png""
```

---

## Supported Universal AI Commands (DSL + Natural Language Arabic/English)
| Command | Parameters / Examples |
|---|---|
| `CLEAR` | Clears the scene (`CLEAR` or `امسح الكل`) |
| `BOX` | `BOX x y z w d h material=""Wood · Oak""` or `BOX 4 3 2` |
| `ROUNDEDBOX` | `ROUNDEDBOX w d h radius material=""Metal · Brushed Steel""` |
| `SPHERE` | `SPHERE x y z radius material=""Glass · Clear""` |
| `CYLINDER` | `CYLINDER x y z radius height material=""Marble""` |
| `CONE` | `CONE x y z radius height` |
| `TORUS` | `TORUS x y z majorR tubeR material=""Gold""` |
| `POLYGON` | `POLYGON sides=6 r=2 h=1` or `HEXAGON 2 1` / `ارسم سداسي` |
| `PIPE` | `PIPE rOut rIn height material=""Metal · Chrome""` |
| `GEAR` | `GEAR pitchR toothDepth teeth thickness material=""Metal · Brushed Steel""` |
| `IBEAM` / `ARCH` / `DOME` / `PYRAMID` / `SPRING` / `CAPSULE` / `STAR` / `HEXNUT` / `WEDGE` | `DOME 3.0 material=""Gold""`, `ARCH 4 2.8 0.8 0.4`, `PYRAMID 2.5 3.5 4` |
| `TEXT3D` | `TEXT3D text=""بسم الله"" height=2 depth=0.4 material=""Gold""` |
| `WALL` / `SLAB` / `STAIR` / `ROOF` | `WALL 0 0 6 0 0.25 3.2`, `STAIR 12 1.3`, `ROOF 6 5 3.2 25` |
| `HOUSE` / `ROOM` | `HOUSE 8 6 3.2` or `ارسم منزل مع سقف وحديقة` |
| `TABLE` / `CHAIR` / `SOFA` / `BED` / `ISLAND` / `TREE` / `LAMP` | `TABLE 0 0 0`, `SOFA 2 0 0`, `TREE -3 -2 0` |
| `EXTRUDE` / `OFFSET` / `SHELL` / `SUBDIVIDE` | `OFFSET d=0.25`, `EXTRUDE d=1.5`, `SHELL 0.15`, `SUBDIVIDE` |
| `MOVE` / `ROTATE` / `SCALE` / `ARRAY` | `MOVE 2 0 0`, `ROTATE 45 axis=Z`, `SCALE 1.5`, `ARRAY 5 2.5` |
| `UNION` / `SUBTRACT` / `INTERSECT` | 3D CSG Boolean on last two solids |
| `MATERIAL` | `MATERIAL ""Tile · Polished Slate""` |
| `SAVE` / `RENDER` | `SAVE path=""model.glb""`, `RENDER path=""shot.png"" w=1920 h=1080 samples=32` |
";
 }

 static List<string> SplitTopLevelSemicolons(string line) {
  List<string> res = new List<string>();
  bool inQuotes = false;
  char qChar = '"';
  int start = 0;
  for (int i = 0; i < line.Length; i++) {
   char c = line[i];
   if ((c == '"' || c == '\'') && (i == 0 || line[i - 1] != '\\')) {
    if (!inQuotes) { inQuotes = true; qChar = c; }
    else if (c == qChar) inQuotes = false;
   } else if (c == ';' && !inQuotes) {
    res.Add(line.Substring(start, i - start));
    start = i + 1;
   }
  }
  res.Add(line.Substring(start));
  return res;
 }

 static string[] Tokenize(string line) {
  List<string> tokens = new List<string>();
  StringBuilder cur = new StringBuilder();
  bool inQuotes = false;
  char qChar = '"';
  for (int i = 0; i < line.Length; i++) {
   char c = line[i];
   if ((c == '"' || c == '\'') && (i == 0 || line[i - 1] != '\\')) {
    if (!inQuotes) { inQuotes = true; qChar = c; }
    else if (c == qChar) inQuotes = false;
    cur.Append(c);
   } else if (char.IsWhiteSpace(c) && !inQuotes) {
    if (cur.Length > 0) { tokens.Add(cur.ToString()); cur.Clear(); }
   } else {
    cur.Append(c);
   }
  }
  if (cur.Length > 0) tokens.Add(cur.ToString());
  return tokens.ToArray();
 }

 static Dictionary<string, string> ParseNamedArgs(string[] tokens) {
  Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
  foreach (string t in tokens) {
   int eq = t.IndexOf('=');
   if (eq > 0 && eq < t.Length - 1) {
    string k = t.Substring(0, eq).Trim();
    string v = t.Substring(eq + 1).Trim().Trim('"', '\'');
    map[k] = v;
   }
  }
  return map;
 }

 static string GetNamed(Dictionary<string, string> map, string key, string fallback) {
  string v;
  return map != null && map.TryGetValue(key, out v) ? v : fallback;
 }

 static double GetNum(Dictionary<string, string> map, string key, List<double> posNums, int posIndex, double fallback) {
  string v;
  if (map != null && map.TryGetValue(key, out v)) {
   double parsed;
   if (double.TryParse(Workspace.NormalizeNumber(v), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)) return parsed;
  }
  if (posNums != null && posIndex >= 0 && posIndex < posNums.Count) return posNums[posIndex];
  return fallback;
 }

 static List<double> ExtractAllNumbers(string text) {
  List<double> list = new List<double>();
  // Remove quoted strings and hex colors before extracting numbers
  StringBuilder stripped = new StringBuilder();
  bool inQ = false; char qc = '"';
  for (int i = 0; i < text.Length; i++) {
   char c = text[i];
   if (c == '"' || c == '\'') {
    if (!inQ) { inQ = true; qc = c; } else if (c == qc) inQ = false;
    stripped.Append(' ');
   } else if (!inQ) stripped.Append(c);
  }
  string norm = Workspace.NormalizeNumber(stripped.ToString());
   norm = System.Text.RegularExpressions.Regex.Replace(norm, @"\b(3d|2d)\b", " ", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
   norm = System.Text.RegularExpressions.Regex.Replace(norm, @"#[0-9a-fA-F]{3,8}", " ");
  foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(norm, @"[-+]?\d+(\.\d+)?")) {
   double v;
   if (double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) list.Add(v);
  }
  return list;
 }

 static string ExtractQuotedString(string text) {
  int a = text.IndexOf('"');
  if (a >= 0) {
   int b = text.IndexOf('"', a + 1);
   if (b > a) return text.Substring(a + 1, b - a - 1);
  }
  int c = text.IndexOf('\'');
  if (c >= 0) {
   int d = text.IndexOf('\'', c + 1);
   if (d > c) return text.Substring(c + 1, d - c - 1);
  }
  return null;
 }

 static readonly HashSet<string> DslHeads = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
  "OPEN", "LOAD", "CLEAR", "RESET", "NEW", "BOX", "CUBE", "ROUNDEDBOX", "RBOX", "SPHERE", "BALL",
  "CYLINDER", "CYL", "COLUMN", "CONE", "TORUS", "RING", "POLYGON", "HEXAGON", "OCTAGON",
  "PIPE", "HOLLOWTUBE", "TUBE", "GEAR", "IBEAM", "ARCH", "DOME", "PYRAMID", "SPRING", "CAPSULE",
  "HEXNUT", "STAR", "WEDGE", "VASE", "STUDIO", "TEXT3D", "TEXT", "WALL", "SLAB", "FLOOR",
  "STAIR", "STAIRS", "ROOF", "HOUSE", "VILLA", "ROOM", "TABLE", "CHAIR", "SOFA", "COUCH",
  "BED", "ISLAND", "TREE", "LAMP", "MATERIAL", "FINISH", "PAINT", "EXTRUDE", "PUSHPULL",
  "OFFSET", "INSET", "MOVE", "TRANSLATE", "ROTATE", "SCALE", "SHELL", "HOLLOW", "SUBDIVIDE",
  "ARRAY", "UNION", "SUBTRACT", "INTERSECT", "DELETE", "REMOVE", "VIEW", "CAMERA", "GPUTOGGLE",
  "GPULIVE", "SAVE", "EXPORT", "RENDER", "SCREENSHOT", "FILLET3D", "CHAMFER3D", "UVMODE",
  "SECTION", "TWOPOINT", "CURTAINWALL", "RAILING", "SHEET", "FLOORPLAN"
 };

 static bool MatchesWord(string text, params string[] keywords) {
  string trimmed = (text ?? "").TrimStart();
  int sp = trimmed.IndexOfAny(new[] { ' ', '\t' });
  string firstToken = sp > 0 ? trimmed.Substring(0, sp) : trimmed;
  if (DslHeads.Contains(firstToken)) return false;
  string low = trimmed.ToLowerInvariant();
  foreach (string kw in keywords) {
   if (low.Contains(kw.ToLowerInvariant())) return true;
  }
  return false;
 }

 static string ExtractJsonCommandsOrScript(string json) {
  // Lightweight extractor for {"prompt":"..."}, {"cmd":"..."}, {"script":"..."}, or {"commands":["...", "..."]}
  foreach (string key in new[] { "prompt", "cmd", "command", "script", "dsl", "code" }) {
   string pat = "\"" + key + "\"";
   int idx = json.IndexOf(pat, StringComparison.OrdinalIgnoreCase);
   if (idx >= 0) {
    int colon = json.IndexOf(':', idx + pat.Length);
    if (colon >= 0) {
     int q1 = json.IndexOf('"', colon + 1);
     if (q1 >= 0) {
      StringBuilder sb = new StringBuilder();
      for (int i = q1 + 1; i < json.Length; i++) {
       if (json[i] == '\\' && i + 1 < json.Length) {
        char nxt = json[++i];
        if (nxt == 'n') sb.Append('\n');
        else if (nxt == 'r') sb.Append('\r');
        else if (nxt == 't') sb.Append('\t');
        else sb.Append(nxt);
       } else if (json[i] == '"') break;
       else sb.Append(json[i]);
      }
      string val = sb.ToString();
      // If JSON also has other properties like width/height/radius, append them as named args
      foreach (string p in new[] { "x", "y", "z", "w", "d", "h", "r", "sides", "material", "finish", "text", "name", "color" }) {
       string pv = TryExtractSimpleJsonProp(json, p);
       if (pv != null) val += " " + p + "=\"" + pv + "\"";
      }
      return val;
     }
    }
   }
  }
  int arrIdx = json.IndexOf("\"commands\"", StringComparison.OrdinalIgnoreCase);
  if (arrIdx >= 0) {
   int b1 = json.IndexOf('[', arrIdx);
   int b2 = json.LastIndexOf(']');
   if (b1 >= 0 && b2 > b1) return ExtractJsonArrayCommands(json.Substring(b1, b2 - b1 + 1));
  }
  return null;
 }

 static string ExtractJsonArrayCommands(string arrJson) {
  List<string> lines = new List<string>();
  bool inQ = false;
  StringBuilder cur = new StringBuilder();
  for (int i = 0; i < arrJson.Length; i++) {
   char c = arrJson[i];
   if (c == '\\' && inQ && i + 1 < arrJson.Length) {
    char nxt = arrJson[++i];
    cur.Append(nxt == 'n' ? '\n' : nxt);
   } else if (c == '"') {
    if (!inQ) { inQ = true; cur.Clear(); }
    else { inQ = false; if (cur.Length > 0) lines.Add(cur.ToString()); }
   } else if (inQ) {
    cur.Append(c);
   }
  }
  return string.Join("\n", lines);
 }

 static string TryExtractSimpleJsonProp(string json, string prop) {
  string pat = "\"" + prop + "\"";
  int idx = json.IndexOf(pat, StringComparison.OrdinalIgnoreCase);
  if (idx < 0) return null;
  int colon = json.IndexOf(':', idx + pat.Length);
  if (colon < 0) return null;
  int i = colon + 1;
  while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
  if (i >= json.Length) return null;
  if (json[i] == '"') {
   int end = json.IndexOf('"', i + 1);
   return end > i ? json.Substring(i + 1, end - i - 1) : null;
  }
  int start = i;
  while (i < json.Length && (char.IsLetterOrDigit(json[i]) || json[i] == '.' || json[i] == '-' || json[i] == '+')) i++;
  return i > start ? json.Substring(start, i - start) : null;
 }

 static int ParseInt(string s, int fallback) {
  int v;
  return !string.IsNullOrWhiteSpace(s) && int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : fallback;
 }

 static string EscapeJson(string s) {
  return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", "\\n");
 }
}
}
