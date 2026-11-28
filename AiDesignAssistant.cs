using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
public class AiPlannedStep {
 public string Summary;
 public Action<Scene> Execute;
}

public class AiCommandPlan {
 public string Prompt;
 public readonly List<AiPlannedStep> Steps = new List<AiPlannedStep>();
 public readonly List<string> Diagnostics = new List<string>();
}

public static class AiDesignAssistant {
 public static List<string> AnalyzeSceneErrors(Scene scene) {
  List<string> issues = new List<string>();
  if (scene == null || scene.Items.Count == 0) {
   issues.Add("Scene is empty.");
   return issues;
  }
  for (int i = 0; i < scene.Items.Count; i++) {
   Model m = scene.Items[i];
   if (m.Faces.Count == 0 && m.Wires.Count > 0) {
    issues.Add("[" + m.Name + "] has open 2D lines with no closed face.");
   } else if (m.Faces.Count > 1) {
    MeshReport rep = MeshHealth.Inspect(m);
    if (rep.BoundaryEdges > 0) issues.Add("[" + m.Name + "] has " + rep.BoundaryEdges + " open boundary edges (not watertight).");
    if (rep.NonManifoldEdges > 0) issues.Add("[" + m.Name + "] has " + rep.NonManifoldEdges + " non-manifold edges.");
   }
   for (int f = 0; f < m.Faces.Count; f++) {
    if (m.FaceArea(f) < 1e-8) { issues.Add("[" + m.Name + "] Face " + f + " has near-zero area."); break; }
   }
  }
  if (issues.Count == 0) issues.Add("No geometry errors detected. All solids are closed and valid.");
  return issues;
 }

 static void AddNoCheckpoint(Scene s, Model m) {
  if (m == null) return;
  foreach (Model other in s.Items) {
   if (other != m && other.Visible && Model.BoundsTouch(m, other)) Model.ConformTouching(m, other);
  }
  s.Items.Add(m);
 }

 public static AiCommandPlan PlanFromPrompt(string prompt, Scene scene, int selectedIdx) {
  AiCommandPlan plan = new AiCommandPlan { Prompt = prompt ?? "" };
  string p = (prompt ?? "").Trim();
  string low = p.ToLowerInvariant();
  List<double> nums = ExtractNumbers(p);

  if (low.Contains("check") || low.Contains("error") || low.Contains("فحص") || low.Contains("اخطاء") || low.Contains("أخطاء")) {
   plan.Diagnostics.AddRange(AnalyzeSceneErrors(scene));
   return plan;
  }

  // Room / Architectural room generator (Arabic & English)
  if (low.Contains("room") || low.Contains("غرفة") || low.Contains("غرفه")) {
   double w = nums.Count > 0 ? nums[0] : 5.0;
   double d = nums.Count > 1 ? nums[1] : 4.0;
   double h = nums.Count > 2 ? nums[2] : 3.0;
   double t = 0.2;
   plan.Steps.Add(new AiPlannedStep {
    Summary = string.Format(CultureInfo.InvariantCulture, "Create Floor Slab ({0:0.##} x {1:0.##})", w, d),
    Execute = s => AddNoCheckpoint(s, BimArchitecture.CreateFloorSlab(new Point3D(0, 0, 0), w, d, 0.2))
   });
   plan.Steps.Add(new AiPlannedStep {
    Summary = string.Format(CultureInfo.InvariantCulture, "Create 4 Perimeter Walls (height={0:0.##}, thickness={1:0.##})", h, t),
    Execute = s => {
     AddNoCheckpoint(s, BimArchitecture.CreateWall(new Point3D(0, 0, 0), new Point3D(w, 0, 0), t, h));
     AddNoCheckpoint(s, BimArchitecture.CreateWall(new Point3D(w, 0, 0), new Point3D(w, d, 0), t, h));
     AddNoCheckpoint(s, BimArchitecture.CreateWall(new Point3D(w, d, 0), new Point3D(0, d, 0), t, h));
     AddNoCheckpoint(s, BimArchitecture.CreateWall(new Point3D(0, d, 0), new Point3D(0, 0, 0), t, h));
    }
   });
   if (low.Contains("window") || low.Contains("نافذ") || low.Contains("شباك")) {
    plan.Steps.Add(new AiPlannedStep {
     Summary = "Insert Window Opening + Glass in Front Wall",
     Execute = s => {
      Model frontWall = s.Items.LastOrDefault(m => m.BimCategory == "Wall");
      if (frontWall != null) {
       int idx = s.Items.IndexOf(frontWall);
       Model updated;
       Model win = BimArchitecture.InsertLinkedOpening(frontWall, "Window", Math.Min(1.5, w * 0.35), Math.Min(1.2, h * 0.45), w * 0.3, h * 0.3, out updated);
       s.Items[idx] = updated;
       AddNoCheckpoint(s, win);
      }
     }
    });
   }
   if (low.Contains("roof") || low.Contains("سقف")) {
    plan.Steps.Add(new AiPlannedStep {
     Summary = "Add Gable Roof on top of walls",
     Execute = s => AddNoCheckpoint(s, BimArchitecture.CreateGableRoof(new Point3D(0, 0, h), w, d, 25, 0.3))
    });
   }
   return plan;
  }

  // Staircase
  if (low.Contains("stair") || low.Contains("درج") || low.Contains("سلم")) {
   int steps = nums.Count > 0 ? Math.Max(3, (int)Math.Round(nums[0])) : 10;
   double w = nums.Count > 1 ? nums[1] : 1.2;
   plan.Steps.Add(new AiPlannedStep {
    Summary = "Create Parametric Staircase (" + steps + " steps, width=" + w.ToString("0.##", CultureInfo.InvariantCulture) + ")",
    Execute = s => s.Add(BimArchitecture.CreateStaircase(new Point3D(0, 0, 0), w, 0.18, 0.28, steps))
   });
   return plan;
  }

  // Box / Cylinder / Sphere
  if (low.Contains("box") || low.Contains("cube") || low.Contains("مكعب") || low.Contains("صندوق")) {
   double w = nums.Count > 0 ? nums[0] : 2.0, d = nums.Count > 1 ? nums[1] : w, h = nums.Count > 2 ? nums[2] : d;
   plan.Steps.Add(new AiPlannedStep {
    Summary = string.Format(CultureInfo.InvariantCulture, "Create Parametric Box ({0:0.##} x {1:0.##} x {2:0.##})", w, d, h),
    Execute = s => {
     Model m = ModelIO.Box("AI Box", 0, 0, 0, w, d, h, Surfaces.DefaultColor("Paint"));
     m.Parametric = new ParametricSpec { Kind = "Box", Origin = new Point3D(0, 0, 0) };
     m.Parametric.Set("Width", w); m.Parametric.Set("Depth", d); m.Parametric.Set("Height", h);
     s.Add(m);
    }
   });
   return plan;
  }

  // Array modifier
  if (low.Contains("array") || low.Contains("تكرار") || low.Contains("مصفوفة")) {
   int cnt = nums.Count > 0 ? Math.Max(2, (int)Math.Round(nums[0])) : 4;
   double dx = nums.Count > 1 ? nums[1] : 2.5;
   plan.Steps.Add(new AiPlannedStep {
    Summary = "Add Non-Destructive Array Modifier (count=" + cnt + ", step=" + dx + ")",
    Execute = s => {
     if (selectedIdx >= 0 && selectedIdx < s.Items.Count) {
      s.Items[selectedIdx].AddModifier(new ArrayModifier { Count = cnt, OffsetX = dx });
     }
    }
   });
   return plan;
  }

  // Material assignment
  foreach (string mat in Surfaces.Names) {
   string ml = mat.ToLowerInvariant();
   if (low.Contains(ml) || (mat == "Marble" && low.Contains("رخام")) || (mat == "Wood" && low.Contains("خشب")) || (mat == "Glass" && low.Contains("زجاج")) || (mat == "Brick" && low.Contains("طوب")) || (mat == "Grass" && low.Contains("عشب"))) {
    string chosen = mat;
    plan.Steps.Add(new AiPlannedStep {
     Summary = "Apply PBR Material '" + chosen + "' to selected object",
     Execute = s => {
      if (selectedIdx >= 0 && selectedIdx < s.Items.Count) {
       s.Items[selectedIdx].Finish = chosen;
       s.Items[selectedIdx].Color = Surfaces.DefaultColor(chosen);
       s.Items[selectedIdx].ClearFaceMaterials();
      }
     }
    });
    return plan;
   }
  }

  plan.Diagnostics.Add("Try prompts like: 'room 6 5 3 with window and roof', 'stair 12', 'box 3 2 1', 'array 5 3', 'marble', or 'check errors'.");
  return plan;
 }

 public static void ApplyPlan(AiCommandPlan plan, Scene scene) {
  if (plan == null || plan.Steps.Count == 0 || scene == null) return;
  scene.Checkpoint();
  foreach (AiPlannedStep step in plan.Steps) step.Execute(scene);
  scene.Notify();
 }

 static List<double> ExtractNumbers(string text) {
  List<double> list = new List<double>();
  string norm = Workspace.NormalizeNumber(text ?? "");
  foreach (Match m in Regex.Matches(norm, @"[-+]?\d+(\.\d+)?")) {
   double v;
   if (double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) list.Add(v);
  }
  return list;
 }
}
}
