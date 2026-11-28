using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace CadSketch {
// Real-Time Hardware Telemetry, Performance Profile Switcher & Multi-Scale Benchmark Window
public class PerformanceMonitorWindow : Window {
 readonly DispatcherTimer timer;
 readonly TextBlock statsText;
 readonly TextBox benchLog;

 public PerformanceMonitorWindow(Window owner, Scene scene, Workspace ws) {
  Owner = owner;
  Title = "CadSketch Hardware Telemetry, CPU/GPU Scheduler & Benchmark Suite";
  Width = 640; Height = 560;
  WindowStartupLocation = WindowStartupLocation.CenterOwner;
  Background = new SolidColorBrush(Color.FromRgb(245, 247, 250));

  DockPanel root = new DockPanel { Margin = new Thickness(14) };
  Content = root;

  StackPanel top = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
  DockPanel.SetDock(top, Dock.Top);

  WrapPanel profRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
  profRow.Children.Add(new TextBlock { Text = "Performance Profile:", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
  ComboBox profBox = new ComboBox { Width = 200, Margin = new Thickness(0, 0, 10, 0) };
  foreach (PerformanceProfile pp in Enum.GetValues(typeof(PerformanceProfile))) profBox.Items.Add(pp.ToString());
  profBox.SelectedIndex = (int)ComputeScheduler.ActiveProfile;
  profBox.SelectionChanged += (s, e) => {
   if (profBox.SelectedIndex >= 0) ComputeScheduler.ActiveProfile = (PerformanceProfile)profBox.SelectedIndex;
  };
  Button benchBtn = new Button { Content = "▶ Run 10K / 100K / 1M Benchmark", Padding = new Thickness(12, 4, 12, 4) };
  profRow.Children.Add(profBox);
  profRow.Children.Add(benchBtn);
  top.Children.Add(profRow);

  statsText = new TextBlock { FontFamily = new FontFamily("Consolas"), FontSize = 12, Background = Brushes.White, Padding = new Thickness(10) };
  top.Children.Add(new Border { BorderBrush = Brushes.LightGray, BorderThickness = new Thickness(1), Child = statsText });
  root.Children.Add(top);

  benchLog = new TextBox {
   IsReadOnly = true, FontFamily = new FontFamily("Consolas"), FontSize = 11.5,
   VerticalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.Wrap,
   Text = "Click 'Run 10K / 100K / 1M Benchmark' to measure real CPU Sequential vs CPU Multi-Core vs RTX GPU Compute (cs_5_0) performance on this machine."
  };
  root.Children.Add(benchLog);

  Action refreshStats = () => {
   HardwareCapabilities caps = ComputeScheduler.ProbeHardware();
   int objs = scene != null ? scene.Items.Count : 0;
   int verts = 0, tris = 0;
   if (scene != null) {
    foreach (Model m in scene.Items) {
     if (m == null || !m.Visible) continue;
     verts += m.Vertices.Count;
     for (int f = 0; f < m.Faces.Count; f++) tris += Math.Max(0, m.Faces[f].Length - 2);
    }
   }
   double procMb = ComputeScheduler.GetProcessWorkingSetBytes() / (1024.0 * 1024.0);
   double totRamGb = caps.TotalSystemRamBytes / (1024.0 * 1024.0 * 1024.0);
   double vramGb = caps.DedicatedVramBytes / (1024.0 * 1024.0 * 1024.0);
   statsText.Text = string.Format(CultureInfo.InvariantCulture,
    "GPU Adapter     : {0} ({1:0.0} GB Dedicated VRAM · CS 5.0: {2})\n" +
    "CPU & System RAM: {3} Logical Cores · {4:0.0} GB RAM · Process RAM: {5:0.0} MB\n" +
    "Active Scene    : {6:N0} Objects · {7:N0} Vertices · {8:N0} Triangles · GPU Live: {9}\n" +
    "Compute Telemetry: GPU Ops={10} ({11:0.00} ms) · CPU Ops={12} ({13:0.00} ms)\n" +
    "GPU Path Tracer : Last {14} SPP · {15:0.0} Mrays/sec · Profile: {16}",
    caps.GpuAdapterName, vramGb, caps.HasComputeShader5 ? "YES" : "NO",
    caps.CpuLogicalCores, totRamGb, procMb,
    objs, verts, tris, ws != null && ws.GpuLive ? "ON" : "OFF",
    ComputeScheduler.GpuComputeDispatches, ComputeScheduler.LastGpuComputeMs,
    ComputeScheduler.CpuComputeDispatches, ComputeScheduler.LastCpuComputeMs,
    ComputeScheduler.LastPathTraceSpp, ComputeScheduler.LastPathTraceMraysPerSec,
    ComputeScheduler.ActiveProfile);
  };

  benchBtn.Click += (s, e) => {
   benchLog.Text = RunFullScaleBenchmarkReport();
   refreshStats();
  };

  refreshStats();
  timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
  timer.Tick += (s, e) => refreshStats();
  timer.Start();
  Closed += (s, e) => timer.Stop();
 }

 public static string RunFullScaleBenchmarkReport(string savePath = null) {
  HardwareCapabilities caps = ComputeScheduler.ProbeHardware();
  StringBuilder sb = new StringBuilder();
  sb.AppendLine("=== CadSketch Studio Real Hardware Benchmark (" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + ") ===");
  sb.AppendLine("GPU: " + caps.GpuAdapterName + " (" + (caps.DedicatedVramBytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " GB VRAM) | CPU: " + caps.CpuLogicalCores + " threads");
  sb.AppendLine();

  Matrix3D mat = Matrix3D.Identity;
  mat.Rotate(new Quaternion(new Vector3D(0, 0, 1), 33.0));
  mat.Translate(new Vector3D(12.5, -4.0, 2.25));

  using (GpuGeometryCompute gpu = new GpuGeometryCompute()) {
   foreach (int count in new[] { 10000, 100000, 1000000 }) {
    SoaPointCloud soa = new SoaPointCloud(count);
    for (int i = 0; i < count; i++) { soa.X[i] = (i % 1000) * 0.1; soa.Y[i] = (i / 1000) * 0.1; soa.Z[i] = (i % 9) * 0.2; }

    ComputeScheduler.ActiveProfile = PerformanceProfile.CpuCompatibility;
    Stopwatch swCpu = Stopwatch.StartNew();
    soa.TransformHybrid(mat, true, null);
    swCpu.Stop();

    GpuGeometryCompute.ComputeBenchmarkReport gRep = gpu.RunMillionVertexBenchmark(count);
    sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
     "[{0,9:N0} vertices] CPU Seq: {1,6:0.00} ms | CPU Multi-Core: {2,6:0.00} ms | GPU Kernel(TS): {3,6:0.000} ms ({4:0.1}x) | Submit: {5:0.000} ms | Upload: {6:0.00} ms | Readback: {7:0.00} ms | EndToEnd: {8:0.00} ms | MaxErr: {9:0.00000}",
     count, gRep.CpuTransformMs, swCpu.Elapsed.TotalMilliseconds, gRep.GpuKernelTimestampMs, gRep.ResidentSpeedup, gRep.GpuResidentDispatchMs, gRep.GpuUploadMs, gRep.GpuReadbackMs, gRep.EndToEndGpuMs, gRep.MaxFp32VsFp64Error));
   }
  }
  ComputeScheduler.ActiveProfile = PerformanceProfile.Automatic;
  string txt = sb.ToString();
  if (!string.IsNullOrWhiteSpace(savePath)) {
   Directory.CreateDirectory(Path.GetDirectoryName(savePath));
   File.WriteAllText(savePath, txt, new UTF8Encoding(false));
  }
  return txt;
 }
}
}
