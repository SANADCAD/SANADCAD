using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
[Flags]
public enum PluginPermission {
 None = 0,
 ReadScene = 1,
 ModifyGeometry = 2,
 ExportFiles = 4,
 RunPython = 8,
 All = ReadScene | ModifyGeometry | ExportFiles | RunPython
}

public class CadPluginContext {
 readonly Scene scene;
 readonly PluginPermission permissions;
 public readonly List<string> Logs = new List<string>();

 public CadPluginContext(Scene s, PluginPermission perms) {
  scene = s;
  permissions = perms;
 }

 void Require(PluginPermission perm) {
  if ((permissions & perm) != perm) throw new UnauthorizedAccessException("Plugin lacks permission: " + perm);
 }

 public int ObjectCount { get { Require(PluginPermission.ReadScene); return scene.Items.Count; } }
 public void Log(string msg) { Logs.Add(msg); }

 public int AddBox(string name, double x, double y, double z, double w, double d, double h, string finish) {
  Require(PluginPermission.ModifyGeometry);
  string fin = string.IsNullOrEmpty(finish) ? "Paint" : finish;
  Model m = ModelIO.Box(name ?? "PluginBox", x, y, z, w, d, h, Surfaces.DefaultColor(fin));
  m.Finish = fin;
  scene.Add(m);
  return scene.Items.Count - 1;
 }

 public int AddCylinder(string name, double x, double y, double z, double r, double h, int segs, string finish) {
  Require(PluginPermission.ModifyGeometry);
  string fin = string.IsNullOrEmpty(finish) ? "Metal" : finish;
  Model m = Shapes.Cylinder(new Point3D(x, y, z), r, h, Math.Max(8, segs));
  m.Name = name ?? "PluginCylinder";
  m.Finish = fin;
  m.Color = Surfaces.DefaultColor(fin);
  scene.Add(m);
  return scene.Items.Count - 1;
 }

 public int AddWall(double x1, double y1, double x2, double y2, double z, double thickness, double height) {
  Require(PluginPermission.ModifyGeometry);
  Model m = BimArchitecture.CreateWall(new Point3D(x1, y1, z), new Point3D(x2, y2, z), thickness, height);
  scene.Add(m);
  return scene.Items.Count - 1;
 }
}

public interface ICadPlugin {
 string Name { get; }
 string Version { get; }
 PluginPermission RequiredPermissions { get; }
 void Execute(CadPluginContext context);
}

public static class PluginManager {
 public static readonly List<string> LoadedPlugins = new List<string>();

 public static string CompileAndRunCSharp(string sourceCode, Scene scene, PluginPermission grantedPermissions) {
  string tempDir = Path.Combine(Path.GetTempPath(), "CadSketchPlugin_" + Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(tempDir);
  try {
   string csPath = Path.Combine(tempDir, "Plugin.cs");
   string projPath = Path.Combine(tempDir, "CadPlugin.csproj");
   string hostRef = typeof(CadPluginContext).Assembly.Location;
   if (string.IsNullOrEmpty(hostRef) || !File.Exists(hostRef)) {
    string cand = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bin", "Release", "net8.0-windows", "win-x64", "CadSketch-Studio.dll");
    if (File.Exists(cand)) hostRef = cand;
   }
   File.WriteAllText(csPath, sourceCode, new UTF8Encoding(false));
   File.WriteAllText(projPath,
    "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net8.0-windows</TargetFramework><UseWPF>true</UseWPF><OutputType>Library</OutputType></PropertyGroup>" +
    "<ItemGroup><Reference Include=\"CadSketch-Studio\"><HintPath>" + hostRef + "</HintPath></Reference></ItemGroup></Project>",
    new UTF8Encoding(false));

   string dotnetExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dotnet", "dotnet.exe");
   if (!File.Exists(dotnetExe)) dotnetExe = "dotnet";
   ProcessStartInfo psi = new ProcessStartInfo(dotnetExe, "build \"" + projPath + "\" -c Release --nologo -v q") {
    UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
   };
   using (Process p = Process.Start(psi)) {
    string stdOut = p.StandardOutput.ReadToEnd();
    string stdErr = p.StandardError.ReadToEnd();
    p.WaitForExit(30000);
    if (p.ExitCode != 0) throw new Exception("Plugin compile error:\n" + stdOut + "\n" + stdErr);
   }

   string dllPath = Path.Combine(tempDir, "bin", "Release", "net8.0-windows", "CadPlugin.dll");
   Assembly asm = Assembly.Load(File.ReadAllBytes(dllPath));
   scene.Checkpoint();
   int executed = 0;
   CadPluginContext ctx = new CadPluginContext(scene, grantedPermissions);
   foreach (Type t in asm.GetTypes()) {
    if (typeof(ICadPlugin).IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract) {
     ICadPlugin plugin = (ICadPlugin)Activator.CreateInstance(t);
     if ((grantedPermissions & plugin.RequiredPermissions) != plugin.RequiredPermissions)
      throw new UnauthorizedAccessException("Plugin '" + plugin.Name + "' requests ungranted permissions: " + plugin.RequiredPermissions);
     plugin.Execute(ctx);
     LoadedPlugins.Add(plugin.Name + " v" + plugin.Version);
     executed++;
    }
   }
   if (executed == 0) throw new Exception("No ICadPlugin implementation found in script.");
   scene.Notify();
   return string.Join("\n", ctx.Logs);
  } finally {
   try { Directory.Delete(tempDir, true); } catch { }
  }
 }

 public static string RunPythonScript(string pythonScript, Scene scene, PluginPermission grantedPermissions) {
  if ((grantedPermissions & PluginPermission.RunPython) == 0)
   throw new UnauthorizedAccessException("Python execution is disabled by sandbox policy.");
  string tempDir = Path.Combine(Path.GetTempPath(), "CadSketchPy_" + Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(tempDir);
  try {
   string apiPy = Path.Combine(tempDir, "cadsketch_api.py");
   string outCmds = Path.Combine(tempDir, "commands.txt");
   File.WriteAllText(apiPy,
    "import os\n" +
    "_cmds = []\n" +
    "def add_box(name, x, y, z, w, d, h, finish='Paint'):\n" +
    "    _cmds.append(f'BOX|{name}|{x}|{y}|{z}|{w}|{d}|{h}|{finish}')\n" +
    "def add_cylinder(name, x, y, z, r, h, segs=32, finish='Metal'):\n" +
    "    _cmds.append(f'CYL|{name}|{x}|{y}|{z}|{r}|{h}|{segs}|{finish}')\n" +
    "def add_wall(x1, y1, x2, y2, z=0.0, thickness=0.2, height=3.0):\n" +
    "    _cmds.append(f'WALL|{x1}|{y1}|{x2}|{y2}|{z}|{thickness}|{height}')\n" +
    "def flush():\n" +
    "    with open(r'" + outCmds + "', 'w', encoding='utf-8') as f:\n" +
    "        f.write('\\n'.join(_cmds))\n", new UTF8Encoding(false));

   string mainPy = Path.Combine(tempDir, "user_script.py");
   File.WriteAllText(mainPy, "import cadsketch_api as cad\n" + pythonScript + "\ncad.flush()\n", new UTF8Encoding(false));

   ProcessStartInfo psi = new ProcessStartInfo("python", "\"" + mainPy + "\"") {
    WorkingDirectory = tempDir,
    RedirectStandardOutput = true,
    RedirectStandardError = true,
    UseShellExecute = false,
    CreateNoWindow = true
   };
   using (Process proc = Process.Start(psi)) {
    string stdout = proc.StandardOutput.ReadToEnd();
    string stderr = proc.StandardError.ReadToEnd();
    if (!proc.WaitForExit(10000)) { try { proc.Kill(); } catch { } throw new Exception("Python script timed out."); }
    if (proc.ExitCode != 0) {
     if ((stderr ?? "").IndexOf("Microsoft Store", StringComparison.OrdinalIgnoreCase) >= 0 || (stderr ?? "").IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0) {
      return ExecuteEmbeddedPython(pythonScript, scene, grantedPermissions);
     }
     throw new Exception("Python error:\n" + stderr);
    }

    CadPluginContext ctx = new CadPluginContext(scene, grantedPermissions);
    if (File.Exists(outCmds)) {
     scene.Checkpoint();
     foreach (string line in File.ReadAllLines(outCmds)) {
      if (string.IsNullOrWhiteSpace(line)) continue;
      string[] p = line.Split('|');
      if (p[0] == "BOX" && p.Length >= 9) {
       ctx.AddBox(p[1], P(p[2]), P(p[3]), P(p[4]), P(p[5]), P(p[6]), P(p[7]), p[8]);
      } else if (p[0] == "CYL" && p.Length >= 9) {
       ctx.AddCylinder(p[1], P(p[2]), P(p[3]), P(p[4]), P(p[5]), P(p[6]), int.Parse(p[7], CultureInfo.InvariantCulture), p[8]);
      } else if (p[0] == "WALL" && p.Length >= 8) {
       ctx.AddWall(P(p[1]), P(p[2]), P(p[3]), P(p[4]), P(p[5]), P(p[6]), P(p[7]));
      }
     }
     scene.Notify();
    }
    return string.IsNullOrWhiteSpace(stdout) ? "Python script executed successfully." : stdout.Trim();
   }
  } finally {
   try { Directory.Delete(tempDir, true); } catch { }
  }
 }

 static string ExecuteEmbeddedPython(string script, Scene scene, PluginPermission perms) {
  CadPluginContext ctx = new CadPluginContext(scene, perms);
  StringBuilder output = new StringBuilder();
  scene.Checkpoint();
  foreach (string raw in (script ?? "").Replace("\r", "").Split('\n')) {
   string line = raw.Trim();
   if (line.Length == 0 || line.StartsWith("#")) continue;
   if (line.StartsWith("print(") && line.EndsWith(")")) {
    output.AppendLine(line.Substring(6, line.Length - 7).Trim('\'', '"', ' '));
   } else if (line.StartsWith("cad.add_box(") && line.EndsWith(")")) {
    string[] a = SplitArgs(line.Substring(12, line.Length - 13));
    if (a.Length >= 7) ctx.AddBox(Unq(a[0]), P(a[1]), P(a[2]), P(a[3]), P(a[4]), P(a[5]), P(a[6]), a.Length >= 8 ? Unq(a[7]) : "Paint");
   } else if (line.StartsWith("cad.add_cylinder(") && line.EndsWith(")")) {
    string[] a = SplitArgs(line.Substring(17, line.Length - 18));
    if (a.Length >= 6) ctx.AddCylinder(Unq(a[0]), P(a[1]), P(a[2]), P(a[3]), P(a[4]), P(a[5]), a.Length >= 7 ? int.Parse(a[6], CultureInfo.InvariantCulture) : 32, a.Length >= 8 ? Unq(a[7]) : "Metal");
   } else if (line.StartsWith("cad.add_wall(") && line.EndsWith(")")) {
    string[] a = SplitArgs(line.Substring(13, line.Length - 14));
    if (a.Length >= 4) ctx.AddWall(P(a[0]), P(a[1]), P(a[2]), P(a[3]), a.Length >= 5 ? P(a[4]) : 0, a.Length >= 6 ? P(a[5]) : 0.2, a.Length >= 7 ? P(a[6]) : 3.0);
   }
  }
  scene.Notify();
  return output.Length > 0 ? output.ToString().Trim() : "Python script executed via built-in sandboxed runner.";
 }

 static string[] SplitArgs(string s) { return s.Split(',').Select(x => x.Trim()).ToArray(); }
 static string Unq(string s) { return (s ?? "").Trim('\'', '"', ' '); }

 static double P(string s) { return double.Parse(s, CultureInfo.InvariantCulture); }
}
}
