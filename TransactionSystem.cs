using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
// S6 (Hardened P0): Reliable Full-Hash Delta & Transaction Undo/Redo System
// Uses a full 64-bit FNV-1a fingerprint over ALL vertices, faces, wires, materials, UVs, and metadata
// (zero sampling) AND snapshots complete project state (Models, Notes incl. empty, BIM Levels, Grids,
// Associative Dimensions, and Live Section Plane).
public class UndoHistoryEntry {
 public string Title = "Edit";
 public DateTime TimestampUtc = DateTime.UtcNow;
 public List<string> OrderIds = new List<string>();
 public Dictionary<string, Model> ChangedSnapshots = new Dictionary<string, Model>();
 public List<SceneNote> NotesSnapshot = new List<SceneNote>();
 public List<BimLevel> LevelsSnapshot = new List<BimLevel>();
 public List<BimGrid> GridsSnapshot = new List<BimGrid>();
 public List<AssociativeDimension> DimensionsSnapshot = new List<AssociativeDimension>();
 public SectionPlaneSpec SectionPlaneSnapshot;
 public string ActiveGroupId = "";
 public int ChangedCount;
}

public partial class Scene {
 readonly List<UndoHistoryEntry> txUndo = new List<UndoHistoryEntry>();
 readonly List<UndoHistoryEntry> txRedo = new List<UndoHistoryEntry>();
 readonly Dictionary<string, Tuple<ulong, long, Model>> sharedModelVault = new Dictionary<string, Tuple<ulong, long, Model>>();
 int activeTransactionDepth = 0;
 UndoHistoryEntry pendingTransactionEntry;
 string pendingTransactionTitle = "Transaction";

 public const int MaxUndoSteps = 80;
 public List<BimLevel> Levels = new List<BimLevel>();
 public List<BimGrid> Grids = new List<BimGrid>();
 public List<AssociativeDimension> Dimensions = new List<AssociativeDimension>();
 public SectionPlaneSpec SectionPlane = new SectionPlaneSpec();

 static SceneNote CloneSceneNote(SceneNote n) {
  if (n == null) return null;
  return new SceneNote {
   Id = n.Id, Text = n.Text, Anchor = n.Anchor, FontFamily = n.FontFamily,
   FontSize = n.FontSize, Bold = n.Bold, Italic = n.Italic, Color = n.Color, Visible = n.Visible
  };
 }

 static BimLevel CloneLevel(BimLevel l) {
  if (l == null) return null;
  return new BimLevel { Id = l.Id, Name = l.Name, Elevation = l.Elevation };
 }

 static BimGrid CloneGrid(BimGrid g) {
  if (g == null) return null;
  return new BimGrid { Label = g.Label, Start = g.Start, End = g.End };
 }

 static AssociativeDimension CloneDimension(AssociativeDimension d) {
  if (d == null) return null;
  return new AssociativeDimension {
   Id = d.Id, Kind = d.Kind, ModelIdA = d.ModelIdA, ModelIdB = d.ModelIdB,
   VertexA = d.VertexA, VertexB = d.VertexB, FallbackA = d.FallbackA, FallbackB = d.FallbackB,
   PivotPoint = d.PivotPoint, Offset = d.Offset, Prefix = d.Prefix
  };
 }

 static SectionPlaneSpec CloneSectionPlane(SectionPlaneSpec sp) {
  if (sp == null) return new SectionPlaneSpec();
  return new SectionPlaneSpec {
   Enabled = sp.Enabled,
   Normal = sp.Normal,
   Offset = sp.Offset,
   ShowCutLines = sp.ShowCutLines
  };
 }

 public int UndoCount { get { return txUndo.Count; } }
 public int RedoCount { get { return txRedo.Count; } }

 public IList<UndoHistoryEntry> GetUndoHistory() {
  return txUndo.AsReadOnly();
 }

 UndoHistoryEntry CaptureDeltaSnapshot(string title) {
  UndoHistoryEntry entry = new UndoHistoryEntry {
   Title = string.IsNullOrWhiteSpace(title) ? "Edit" : title,
   TimestampUtc = DateTime.UtcNow,
   ActiveGroupId = ActiveGroupId ?? "",
   SectionPlaneSnapshot = CloneSectionPlane(SectionPlane)
  };
  int newlyCloned = 0;
  for (int i = 0; i < Items.Count; i++) {
   Model m = Items[i];
   if (m == null) continue;
   if (string.IsNullOrEmpty(m.PersistentId)) m.PersistentId = Guid.NewGuid().ToString("N");
   string id = m.PersistentId;
   while (entry.ChangedSnapshots.ContainsKey(id)) {
    m.PersistentId = Guid.NewGuid().ToString("N");
    id = m.PersistentId;
   }
   entry.OrderIds.Add(id);

   Tuple<ulong, long, Model> cached;
   ulong fp = ComputeExactModelFingerprint(m);
   long ver = m.GeometryVersion ^ (m.MaterialVersion * 397L);
   if (sharedModelVault.TryGetValue(id, out cached) && cached.Item1 == fp && cached.Item2 == ver) {
    entry.ChangedSnapshots[id] = cached.Item3;
   } else {
    Model snap = m.Copy();
    sharedModelVault[id] = Tuple.Create(fp, ver, snap);
    entry.ChangedSnapshots[id] = snap;
    newlyCloned++;
   }
  }
  entry.ChangedCount = newlyCloned;
  // Always capture complete Notes, Levels, Grids, and Dimensions (even when empty!)
  entry.NotesSnapshot = new List<SceneNote>();
  if (Notes != null) {
   foreach (SceneNote n in Notes) {
    SceneNote c = CloneSceneNote(n);
    if (c != null) entry.NotesSnapshot.Add(c);
   }
  }
  entry.LevelsSnapshot = new List<BimLevel>();
  if (Levels != null) {
   foreach (BimLevel l in Levels) {
    BimLevel c = CloneLevel(l);
    if (c != null) entry.LevelsSnapshot.Add(c);
   }
  }
  entry.GridsSnapshot = new List<BimGrid>();
  if (Grids != null) {
   foreach (BimGrid g in Grids) {
    BimGrid c = CloneGrid(g);
    if (c != null) entry.GridsSnapshot.Add(c);
   }
  }
  entry.DimensionsSnapshot = new List<AssociativeDimension>();
  if (Dimensions != null) {
   foreach (AssociativeDimension d in Dimensions) {
    AssociativeDimension c = CloneDimension(d);
    if (c != null) entry.DimensionsSnapshot.Add(c);
   }
  }
  return entry;
 }

 static void HashUInt64(ref ulong h, ulong v) {
  unchecked {
   h ^= v;
   h *= 1099511628211UL;
  }
 }

 static void HashDouble(ref ulong h, double d) {
  HashUInt64(ref h, (ulong)BitConverter.DoubleToInt64Bits(d));
 }

 static void HashString(ref ulong h, string s) {
  if (s == null) { HashUInt64(ref h, 0x9E3779B97F4A7C15UL); return; }
  HashUInt64(ref h, (ulong)s.Length);
  for (int i = 0; i < s.Length; i++) HashUInt64(ref h, s[i]);
 }

 // Exact 64-bit FNV-1a fingerprint over ALL geometry, topology, materials, UVs, and metadata (zero sampling!)
 internal static ulong ComputeExactModelFingerprint(Model m) {
  unchecked {
   ulong h = 14695981039346656037UL;
   if (m == null) return h;

   HashString(ref h, m.Name);
   HashString(ref h, m.Finish);
   HashUInt64(ref h, ((ulong)m.Color.A << 24) | ((ulong)m.Color.R << 16) | ((ulong)m.Color.G << 8) | m.Color.B);
   HashUInt64(ref h, (m.Visible ? 1UL : 0UL) | (m.Locked ? 2UL : 0UL));
   HashDouble(ref h, m.SmoothAngle);
   HashDouble(ref h, m.TextureSize);
   HashUInt64(ref h, (ulong)(int)m.UvMode);
   HashDouble(ref h, m.UvScaleU);
   HashDouble(ref h, m.UvScaleV);
   HashDouble(ref h, m.UvOffsetU);
   HashDouble(ref h, m.UvOffsetV);
   HashDouble(ref h, m.UvRotationDeg);
   HashString(ref h, m.LayerName);
   HashString(ref h, m.GroupId);
   HashString(ref h, m.ParentGroupId);
   HashString(ref h, m.ComponentId);
   HashString(ref h, m.BimCategory);
   HashString(ref h, m.ExternalRefPath);

   // ALL vertices (every single coordinate)
   HashUInt64(ref h, (ulong)m.Vertices.Count);
   for (int i = 0; i < m.Vertices.Count; i++) {
    Point3D p = m.Vertices[i];
    HashDouble(ref h, p.X);
    HashDouble(ref h, p.Y);
    HashDouble(ref h, p.Z);
   }

   // ALL faces & vertex loops
   HashUInt64(ref h, (ulong)m.Faces.Count);
   for (int f = 0; f < m.Faces.Count; f++) {
    int[] loop = m.Faces[f];
    HashUInt64(ref h, (ulong)loop.Length);
    for (int k = 0; k < loop.Length; k++) HashUInt64(ref h, (ulong)(uint)loop[k]);
   }

   // ALL wires
   HashUInt64(ref h, (ulong)m.Wires.Count);
   for (int w = 0; w < m.Wires.Count; w++) {
    int[] wire = m.Wires[w];
    HashUInt64(ref h, (ulong)wire.Length);
    for (int k = 0; k < wire.Length; k++) HashUInt64(ref h, (ulong)(uint)wire[k]);
   }

   // Per-face finishes, colors, UVs, hidden faces, metadata (zero-allocation order-independent commutative 64-bit mixing!)
   if (m.FaceFinishes != null && m.FaceFinishes.Count > 0) {
    HashUInt64(ref h, (ulong)m.FaceFinishes.Count);
    ulong accSum = 0, accXor = 0;
    foreach (var kv in m.FaceFinishes) {
     ulong eh = 14695981039346656037UL;
     HashUInt64(ref eh, (ulong)(uint)kv.Key);
     HashString(ref eh, kv.Value);
     accSum += eh; accXor ^= eh * 0x9E3779B97F4A7C15UL;
    }
    HashUInt64(ref h, accSum); HashUInt64(ref h, accXor);
   }
   if (m.FaceColors != null && m.FaceColors.Count > 0) {
    HashUInt64(ref h, (ulong)m.FaceColors.Count);
    ulong accSum = 0, accXor = 0;
    foreach (var kv in m.FaceColors) {
     ulong eh = 14695981039346656037UL;
     HashUInt64(ref eh, (ulong)(uint)kv.Key);
     Color c = kv.Value;
     HashUInt64(ref eh, ((ulong)c.A << 24) | ((ulong)c.R << 16) | ((ulong)c.G << 8) | c.B);
     accSum += eh; accXor ^= eh * 0x9E3779B97F4A7C15UL;
    }
    HashUInt64(ref h, accSum); HashUInt64(ref h, accXor);
   }
   if (m.FaceUvs != null && m.FaceUvs.Count > 0) {
    HashUInt64(ref h, (ulong)m.FaceUvs.Count);
    ulong accSum = 0, accXor = 0;
    foreach (var kv in m.FaceUvs) {
     ulong eh = 14695981039346656037UL;
     HashUInt64(ref eh, (ulong)(uint)kv.Key);
     FaceUvOverride u = kv.Value;
     if (u != null) {
      HashUInt64(ref eh, (ulong)(int)u.Mode);
      HashDouble(ref eh, u.ScaleU); HashDouble(ref eh, u.ScaleV);
      HashDouble(ref eh, u.OffsetU); HashDouble(ref eh, u.OffsetV);
      HashDouble(ref eh, u.RotationDeg);
     }
     accSum += eh; accXor ^= eh * 0x9E3779B97F4A7C15UL;
    }
    HashUInt64(ref h, accSum); HashUInt64(ref h, accXor);
   }
   if (m.HiddenFaces != null && m.HiddenFaces.Count > 0) {
    HashUInt64(ref h, (ulong)m.HiddenFaces.Count);
    ulong accSum = 0, accXor = 0;
    foreach (int hf in m.HiddenFaces) {
     ulong eh = ((ulong)(uint)hf + 1UL) * 0xBF58476D1CE4E5B9UL;
     accSum += eh; accXor ^= eh;
    }
    HashUInt64(ref h, accSum); HashUInt64(ref h, accXor);
   }
   if (m.BimMetadata != null && m.BimMetadata.Count > 0) {
    HashUInt64(ref h, (ulong)m.BimMetadata.Count);
    ulong accSum = 0, accXor = 0;
    foreach (var kv in m.BimMetadata) {
     ulong eh = 14695981039346656037UL;
     HashString(ref eh, kv.Key);
     HashString(ref eh, kv.Value);
     accSum += eh; accXor ^= eh * 0x9E3779B97F4A7C15UL;
    }
    HashUInt64(ref h, accSum); HashUInt64(ref h, accXor);
   }
   if (m.Modifiers != null) HashUInt64(ref h, (ulong)m.Modifiers.Count);
   return h;
  }
 }

 void RestoreSnapshot(UndoHistoryEntry entry) {
  if (entry == null) return;
  List<Model> restored = new List<Model>(entry.OrderIds.Count);
  foreach (string id in entry.OrderIds) {
   Model snap;
   if (entry.ChangedSnapshots.TryGetValue(id, out snap) && snap != null) {
    restored.Add(snap.Copy());
   }
  }
  Items = restored;
  ActiveGroupId = entry.ActiveGroupId ?? "";

  // Restore Notes (including properly clearing when NotesSnapshot is empty!)
  Notes.Clear();
  if (entry.NotesSnapshot != null) {
   foreach (SceneNote n in entry.NotesSnapshot) {
    SceneNote c = CloneSceneNote(n);
    if (c != null) Notes.Add(c);
   }
  }

  // Restore BIM Levels, Grids, Associative Dimensions, and Section Plane
  Levels.Clear();
  if (entry.LevelsSnapshot != null) {
   foreach (BimLevel l in entry.LevelsSnapshot) Levels.Add(CloneLevel(l));
  }
  Grids.Clear();
  if (entry.GridsSnapshot != null) {
   foreach (BimGrid g in entry.GridsSnapshot) Grids.Add(CloneGrid(g));
  }
  Dimensions.Clear();
  if (entry.DimensionsSnapshot != null) {
   foreach (AssociativeDimension d in entry.DimensionsSnapshot) Dimensions.Add(CloneDimension(d));
  }
  SectionPlane = CloneSectionPlane(entry.SectionPlaneSnapshot);
 }

 public void BeginTransaction(string title) {
  if (activeTransactionDepth == 0) {
   pendingTransactionTitle = string.IsNullOrWhiteSpace(title) ? "Transaction" : title;
   pendingTransactionEntry = CaptureDeltaSnapshot(pendingTransactionTitle);
  }
  activeTransactionDepth++;
 }

 public void CommitTransaction() {
  if (activeTransactionDepth <= 0) return;
  activeTransactionDepth--;
  if (activeTransactionDepth == 0 && pendingTransactionEntry != null) {
   PushUndoEntry(pendingTransactionEntry);
   pendingTransactionEntry = null;
   Notify();
  }
 }

 public void RollbackTransaction() {
  if (activeTransactionDepth <= 0) return;
  activeTransactionDepth = 0;
  if (pendingTransactionEntry != null) {
   RestoreSnapshot(pendingTransactionEntry);
   pendingTransactionEntry = null;
   Notify();
  }
 }

 void PushUndoEntry(UndoHistoryEntry entry) {
  txUndo.Add(entry);
  if (txUndo.Count > MaxUndoSteps) txUndo.RemoveAt(0);
  txRedo.Clear();
 }

 public void RecordUndoStep(string title) {
  if (activeTransactionDepth > 0) return;
  PushUndoEntry(CaptureDeltaSnapshot(title));
 }

 public void Checkpoint(string title) {
  RecordUndoStep(title);
 }

 public bool PerformUndo() {
  if (txUndo.Count == 0) return false;
  UndoHistoryEntry current = CaptureDeltaSnapshot("Redo State");
  UndoHistoryEntry prev = txUndo[txUndo.Count - 1];
  txUndo.RemoveAt(txUndo.Count - 1);
  current.Title = prev.Title;
  txRedo.Add(current);
  RestoreSnapshot(prev);
  Notify();
  return true;
 }

 public bool PerformRedo() {
  if (txRedo.Count == 0) return false;
  UndoHistoryEntry current = CaptureDeltaSnapshot("Undo State");
  UndoHistoryEntry next = txRedo[txRedo.Count - 1];
  txRedo.RemoveAt(txRedo.Count - 1);
  current.Title = next.Title;
  txUndo.Add(current);
  RestoreSnapshot(next);
  Notify();
  return true;
 }

 public void UndoToStep(int stepsBack) {
  int count = Math.Max(0, Math.Min(stepsBack, txUndo.Count));
  for (int i = 0; i < count; i++) PerformUndo();
 }
}

public class UndoHistoryWindow : Window {
 public UndoHistoryWindow(Window owner, Scene scene) {
  Owner = owner;
  Title = "Transaction & Delta Undo History";
  Width = 440;
  Height = 400;
  WindowStartupLocation = WindowStartupLocation.CenterOwner;
  Background = new SolidColorBrush(Color.FromRgb(245, 247, 249));

  DockPanel root = new DockPanel { Margin = new Thickness(14) };
  Content = root;

  TextBlock header = new TextBlock {
   Text = "Undo Stack (" + scene.UndoCount + " steps · Full-Hash Delta Vault)",
   FontWeight = FontWeights.SemiBold,
   Margin = new Thickness(0, 0, 0, 8)
  };
  DockPanel.SetDock(header, Dock.Top);
  root.Children.Add(header);

  ListBox list = new ListBox { Margin = new Thickness(0, 0, 0, 10) };
  var history = scene.GetUndoHistory();
  for (int i = history.Count - 1; i >= 0; i--) {
   UndoHistoryEntry e = history[i];
   int steps = history.Count - i;
   list.Items.Add(new ListBoxItem {
    Tag = steps,
    Content = string.Format(CultureInfo.InvariantCulture, "#{0} · {1}  ({2} changed obj · {3:HH:mm:ss})",
     i + 1, e.Title, e.ChangedCount, e.TimestampUtc.ToLocalTime())
   });
  }
  if (list.Items.Count > 0) list.SelectedIndex = 0;

  StackPanel bottom = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
  DockPanel.SetDock(bottom, Dock.Bottom);
  Button revertBtn = new Button { Content = "Revert to Selected Step", Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(10, 5, 10, 5), IsEnabled = list.Items.Count > 0 };
  Button closeBtn = new Button { Content = "Close", IsDefault = true, Padding = new Thickness(12, 5, 12, 5) };
  revertBtn.Click += (s, e) => {
   ListBoxItem item = list.SelectedItem as ListBoxItem;
   if (item != null && item.Tag is int) {
    scene.UndoToStep((int)item.Tag);
    DialogResult = true;
   }
  };
  closeBtn.Click += (s, e) => { DialogResult = false; };
  bottom.Children.Add(revertBtn);
  bottom.Children.Add(closeBtn);
  root.Children.Add(bottom);
  root.Children.Add(list);
 }
}
}
