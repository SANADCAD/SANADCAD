using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
public class LayerInfo {
 public string Name = "Default";
 public bool Visible = true;
 public bool Locked = false;
 public Color Color = Color.FromRgb(80, 110, 130);
}

public class ComponentDefinition {
 public string Id = Guid.NewGuid().ToString("N");
 public string Name = "Component";
 public Model Prototype;
 public string ExternalRefPath = "";
 public DateTime LastUpdatedUtc = DateTime.UtcNow;
}

public partial class Model {
 public string PersistentId = Guid.NewGuid().ToString("N");
 public string LayerName = "Default";
 public string GroupId = "";
 public string ParentGroupId = "";
 public string ComponentId = "";
 public bool Locked = false;
 public string BimCategory = ""; // Wall, Door, Window, Slab, Stair, Roof, Furniture
 public Dictionary<string, string> BimMetadata = new Dictionary<string, string>();
 public Dictionary<int, string> FaceIds = new Dictionary<int, string>();
 public string ExternalRefPath = "";

 public string GetFaceId(int face) {
  string id;
  if (FaceIds != null && FaceIds.TryGetValue(face, out id) && !string.IsNullOrEmpty(id)) return id;
  id = PersistentId + ":F" + face;
  if (FaceIds != null) FaceIds[face] = id;
  return id;
 }
}

public class SceneGraphManager {
 public readonly List<LayerInfo> Layers = new List<LayerInfo>();
 public readonly Dictionary<string, ComponentDefinition> Components = new Dictionary<string, ComponentDefinition>();
 public readonly Dictionary<string, string> GroupNames = new Dictionary<string, string>();
 public readonly Dictionary<string, string> GroupParents = new Dictionary<string, string>();

 public SceneGraphManager() {
  Layers.Add(new LayerInfo { Name = "Default", Visible = true, Locked = false, Color = Color.FromRgb(70, 95, 115) });
  Layers.Add(new LayerInfo { Name = "Architecture", Visible = true, Locked = false, Color = Color.FromRgb(45, 125, 155) });
  Layers.Add(new LayerInfo { Name = "Structure", Visible = true, Locked = false, Color = Color.FromRgb(165, 95, 55) });
  Layers.Add(new LayerInfo { Name = "Furniture", Visible = true, Locked = false, Color = Color.FromRgb(65, 145, 85) });
 }

 public LayerInfo EnsureLayer(string name) {
  if (string.IsNullOrWhiteSpace(name)) name = "Default";
  LayerInfo found = Layers.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));
  if (found != null) return found;
  found = new LayerInfo { Name = name, Visible = true, Locked = false };
  Layers.Add(found);
  return found;
 }

 public bool IsEffectivelyLocked(Model m) {
  if (m == null) return false;
  if (m.Locked) return true;
  LayerInfo layer = Layers.FirstOrDefault(l => string.Equals(l.Name, m.LayerName, StringComparison.OrdinalIgnoreCase));
  return layer != null && layer.Locked;
 }

 public void SetLayerVisibility(Scene scene, string layerName, bool visible) {
  LayerInfo layer = EnsureLayer(layerName);
  layer.Visible = visible;
  foreach (Model m in scene.Items) {
   if (string.Equals(m.LayerName, layer.Name, StringComparison.OrdinalIgnoreCase)) m.Visible = visible;
  }
  scene.Notify();
 }

 public ComponentDefinition CreateComponent(Model source, string name) {
  if (source == null) throw new Exception("Select an object to convert into a smart component.");
  ComponentDefinition def = new ComponentDefinition {
   Name = string.IsNullOrWhiteSpace(name) ? source.Name : name,
   Prototype = source.Copy(),
   ExternalRefPath = source.ExternalRefPath
  };
  def.Prototype.ComponentId = "";
  Components[def.Id] = def;
  source.ComponentId = def.Id;
  return def;
 }

 public Model InstantiateComponent(string componentId, Vector3D offset) {
  ComponentDefinition def;
  if (!Components.TryGetValue(componentId, out def) || def.Prototype == null)
   throw new Exception("Component definition not found: " + componentId);
  Model inst = def.Prototype.Copy();
  inst.PersistentId = Guid.NewGuid().ToString("N");
  inst.ComponentId = def.Id;
  inst.Name = def.Name + " (Instance)";
  if (offset.Length > 1e-9) {
   Matrix3D tr = Matrix3D.Identity;
   tr.Translate(offset);
   inst.Transform(tr);
  }
  return inst;
 }

 public int SyncInstancesFrom(Scene scene, Model edited) {
  if (scene == null || edited == null || string.IsNullOrEmpty(edited.ComponentId)) return 0;
  ComponentDefinition def;
  if (!Components.TryGetValue(edited.ComponentId, out def)) return 0;

  Rect3D oldProtoBounds = def.Prototype != null ? def.Prototype.Bounds() : edited.Bounds();
  Point3D oldProtoCenter = oldProtoBounds.IsEmpty ? new Point3D() : Geometry.Center(oldProtoBounds);
  Rect3D editedBounds = edited.Bounds();
  Point3D editedCenter = editedBounds.IsEmpty ? new Point3D() : Geometry.Center(editedBounds);

  // Update prototype centered on edited geometry
  Model newProto = edited.Copy();
  newProto.ComponentId = "";
  def.Prototype = newProto;
  def.LastUpdatedUtc = DateTime.UtcNow;

  int updated = 0;
  for (int i = 0; i < scene.Items.Count; i++) {
   Model other = scene.Items[i];
   if (other == edited || other.ComponentId != edited.ComponentId) continue;
   Rect3D ob = other.Bounds();
   Point3D oc = ob.IsEmpty ? new Point3D() : Geometry.Center(ob);
   Vector3D shift = oc - editedCenter;

   Model rebuilt = newProto.Copy();
   rebuilt.PersistentId = other.PersistentId;
   rebuilt.Name = other.Name;
   rebuilt.LayerName = other.LayerName;
   rebuilt.GroupId = other.GroupId;
   rebuilt.ParentGroupId = other.ParentGroupId;
   rebuilt.ComponentId = other.ComponentId;
   rebuilt.Visible = other.Visible;
   if (shift.Length > 1e-9) {
    Matrix3D tr = Matrix3D.Identity;
    tr.Translate(shift);
    rebuilt.Transform(tr);
   }
   scene.Items[i] = rebuilt;
   updated++;
  }
  return updated;
 }

 public string GroupModels(IList<Model> models, string groupName, string parentGroupId = "") {
  if (models == null || models.Count == 0) throw new Exception("Select at least one object to group.");
  string gid = "GRP-" + Guid.NewGuid().ToString("N").Substring(0, 8);
  GroupNames[gid] = string.IsNullOrWhiteSpace(groupName) ? "Group " + (GroupNames.Count + 1) : groupName;
  if (!string.IsNullOrEmpty(parentGroupId)) GroupParents[gid] = parentGroupId;
  foreach (Model m in models) {
   if (!string.IsNullOrEmpty(m.GroupId) && string.IsNullOrEmpty(m.ParentGroupId)) m.ParentGroupId = m.GroupId;
   m.GroupId = gid;
  }
  return gid;
 }

 public void Ungroup(Scene scene, string groupId) {
  if (scene == null || string.IsNullOrEmpty(groupId)) return;
  string parent = "";
  GroupParents.TryGetValue(groupId, out parent);
  foreach (Model m in scene.Items) {
   if (m.GroupId == groupId) {
    m.GroupId = parent ?? "";
    m.ParentGroupId = "";
   }
  }
  GroupNames.Remove(groupId);
  GroupParents.Remove(groupId);
 }

 // Item 15: XREF External Linked Projects Manager (Attach, Relative Path Resolve, Timestamp Reload)
 public readonly Dictionary<string, DateTime> XrefTimestamps = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

 public static string ResolveXrefPath(string projectFilePath, string xrefPath) {
  if (string.IsNullOrWhiteSpace(xrefPath)) return "";
  if (Path.IsPathRooted(xrefPath)) return Path.GetFullPath(xrefPath);
  string baseDir = !string.IsNullOrEmpty(projectFilePath) ? Path.GetDirectoryName(Path.GetFullPath(projectFilePath)) : AppDomain.CurrentDomain.BaseDirectory;
  return SecurityAndStability.SanitizeSafePath(baseDir, xrefPath);
 }

 public int AttachXref(Scene scene, string path, string projectFilePath = null) {
  string resolved = ResolveXrefPath(projectFilePath, path);
  if (!File.Exists(resolved)) throw new FileNotFoundException("XREF file not found: " + resolved);
  List<Model> loaded = LoadXrefModels(resolved);
  string gid = "XREF-" + Guid.NewGuid().ToString("N").Substring(0, 6);
  GroupNames[gid] = "XREF: " + Path.GetFileName(resolved);
  foreach (Model m in loaded) {
   m.ExternalRefPath = path;
   m.GroupId = gid;
   scene.Items.Add(m);
  }
  XrefTimestamps[resolved] = File.GetLastWriteTimeUtc(resolved);
  scene.Notify();
  return loaded.Count;
 }

 public int ReloadModifiedXrefs(Scene scene, string projectFilePath = null) {
  if (scene == null) return 0;
  int reloaded = 0;
  var paths = scene.Items.Where(m => !string.IsNullOrEmpty(m.ExternalRefPath)).Select(m => m.ExternalRefPath).Distinct().ToList();
  foreach (string rel in paths) {
   string resolved = ResolveXrefPath(projectFilePath, rel);
   if (!File.Exists(resolved)) continue;
   DateTime mtime = File.GetLastWriteTimeUtc(resolved);
   DateTime prev;
   if (XrefTimestamps.TryGetValue(resolved, out prev) && mtime <= prev) continue;
   List<Model> fresh = LoadXrefModels(resolved);
   if (fresh.Count == 0) continue;
   string gid = scene.Items.FirstOrDefault(m => m.ExternalRefPath == rel)?.GroupId ?? "";
   scene.Items.RemoveAll(m => m.ExternalRefPath == rel);
   foreach (Model fm in fresh) { fm.ExternalRefPath = rel; if (!string.IsNullOrEmpty(gid)) fm.GroupId = gid; scene.Items.Add(fm); }
   XrefTimestamps[resolved] = mtime;
   reloaded += fresh.Count;
  }
  if (reloaded > 0) scene.Notify();
  return reloaded;
 }

 static List<Model> LoadXrefModels(string resolvedPath) {
  string ext = Path.GetExtension(resolvedPath).ToLowerInvariant();
  if (ext == ".obj" || ext == ".stl") return MeshImport.ImportFile(resolvedPath);
  if (ext == ".step" || ext == ".stp" || ext == ".ifc") return StepAndIfcExchange.ImportStepOrIfc(resolvedPath);
  if (ext == ".dxf") { int sk; return CadExchange.Import(resolvedPath, out sk); }
  return ModelIO.Decode(File.ReadAllText(resolvedPath));
 }
}
}
