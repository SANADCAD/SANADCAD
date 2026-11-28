using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace CadSketch {
public sealed class SessionState {
 public string LastFilePath { get; set; }
 public string Unit { get; set; } = "m";
 public bool GpuLive { get; set; }
 public bool Studio { get; set; }
 public bool TwoPointPerspective { get; set; }
 public bool HasUnsavedScene { get; set; }
 public double CamTargetX { get; set; }
 public double CamTargetY { get; set; }
 public double CamTargetZ { get; set; }
 public double CamYaw { get; set; } = -55;
 public double CamPitch { get; set; } = 24;
 public double CamDistance { get; set; } = 16;
 public double CamWidth { get; set; } = 12;
 public double CamFov { get; set; } = 42;
 public bool CamPerspective { get; set; } = true;
}

public class AutoSaveManager {
 public static readonly string AppDataRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CadSketch");
 public static readonly string Folder = Path.Combine(AppDataRoot, "Autosave");
 public static readonly string FilePath = Path.Combine(Folder, "autosave_session.cadsketch");
 public static readonly string LockPath = Path.Combine(Folder, "session_active.lock");
 public static readonly string RecentFilesPath = Path.Combine(AppDataRoot, "recent_files.json");
 public static readonly string SessionStatePath = Path.Combine(AppDataRoot, "last_session.json");
 public static readonly string LastSessionModelPath = Path.Combine(AppDataRoot, "last_session.cadsketch");
 const int MaxRecentFiles = 12;

 DispatcherTimer timer;
 MainWindow window;
 DateTime lastSave = DateTime.MinValue;

 public AutoSaveManager(MainWindow win) {
  window = win;
  try {
   if (!Directory.Exists(Folder)) Directory.CreateDirectory(Folder);
  } catch {}

  timer = new DispatcherTimer();
  timer.Interval = TimeSpan.FromSeconds(60);
  timer.Tick += (s, e) => SaveSnapshot();
  timer.Start();

  MarkSessionActive();
 }

 void MarkSessionActive() {
  try {
   File.WriteAllText(LockPath, DateTime.UtcNow.ToString("o"));
  } catch {}
 }

 public void SaveSnapshot() {
  if (window == null || window.Document == null) return;
  if (!window.Document.Dirty || window.Document.Items.Count == 0) return;

  try {
   MaterialModelIO.ActiveGroupNames = window.Document.Graph.GroupNames;
   MaterialModelIO.ActiveNotes = window.Document.Notes;
   string encoded = ModelIO.Encode(window.Document.Items, window.Document.Unit);
   SecurityAndStability.AtomicWriteText(FilePath, encoded, new UTF8Encoding(false));
   SaveSessionState(window, window.CurrentFilePath);
   lastSave = DateTime.Now;
  } catch {}
 }

 public static List<string> GetRecentFiles(bool existingOnly = true) {
  try {
   if (!File.Exists(RecentFilesPath)) return new List<string>();
   var list = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(RecentFilesPath, Encoding.UTF8)) ?? new List<string>();
   if (existingOnly) list = list.Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p)).ToList();
   return list;
  } catch {
   return new List<string>();
  }
 }

 public static void AddRecentFile(string path) {
  if (string.IsNullOrWhiteSpace(path)) return;
  try {
   string full = Path.GetFullPath(path);
   if (!File.Exists(full)) return;
   Directory.CreateDirectory(AppDataRoot);
   List<string> list = GetRecentFiles(false);
   list.RemoveAll(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase));
   list.Insert(0, full);
   if (list.Count > MaxRecentFiles) list = list.Take(MaxRecentFiles).ToList();
   SecurityAndStability.AtomicWriteText(RecentFilesPath, JsonSerializer.Serialize(list, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
  } catch {}
 }

 public static void ClearRecentFiles() {
  try {
   if (File.Exists(RecentFilesPath)) File.Delete(RecentFilesPath);
  } catch {}
 }

 public static void SaveSessionState(MainWindow win, string currentFilePath) {
  if (win == null || win.Document == null || win.Workspace == null) return;
  try {
   Directory.CreateDirectory(AppDataRoot);
   CameraFrame cam = win.Workspace.Frame;
   bool hasUnsaved = win.Document.Items.Count > 0 && string.IsNullOrEmpty(currentFilePath);
   if (hasUnsaved) {
    MaterialModelIO.ActiveGroupNames = win.Document.Graph.GroupNames;
    MaterialModelIO.ActiveNotes = win.Document.Notes;
    string encoded = ModelIO.Encode(win.Document.Items, win.Document.Unit);
    SecurityAndStability.AtomicWriteText(LastSessionModelPath, encoded, new UTF8Encoding(false));
   } else if (File.Exists(LastSessionModelPath)) {
    try { File.Delete(LastSessionModelPath); } catch {}
   }
   SessionState state = new SessionState {
    LastFilePath = !string.IsNullOrEmpty(currentFilePath) && File.Exists(currentFilePath) ? Path.GetFullPath(currentFilePath) : null,
    Unit = win.Document.Unit,
    GpuLive = win.Workspace.GpuLive,
    Studio = win.Workspace.Studio,
    TwoPointPerspective = win.Workspace.TwoPointPerspective,
    HasUnsavedScene = hasUnsaved,
    CamTargetX = cam.Target.X,
    CamTargetY = cam.Target.Y,
    CamTargetZ = cam.Target.Z,
    CamYaw = cam.Yaw,
    CamPitch = cam.Pitch,
    CamDistance = cam.Distance,
    CamWidth = cam.Width,
    CamFov = cam.FieldOfView,
    CamPerspective = cam.Perspective
   };
   SecurityAndStability.AtomicWriteText(SessionStatePath, JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
  } catch {}
 }

 public static SessionState LoadSessionState() {
  try {
   if (!File.Exists(SessionStatePath)) return null;
   return JsonSerializer.Deserialize<SessionState>(File.ReadAllText(SessionStatePath, Encoding.UTF8));
  } catch {
   return null;
  }
 }

 public static bool HasRecovery() {
  try {
   return File.Exists(LockPath) && File.Exists(FilePath) && new FileInfo(FilePath).Length > 20;
  } catch {
   return false;
  }
 }

 public static string GetRecoveryTimestamp() {
  try {
   if (File.Exists(FilePath)) {
    return File.GetLastWriteTime(FilePath).ToString("g");
   }
  } catch {}
  return "previous session";
 }

 public static void Clear() {
  try {
   if (File.Exists(LockPath)) File.Delete(LockPath);
   if (File.Exists(FilePath)) File.Delete(FilePath);
  } catch {}
 }
}
}
