using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
public static class AssetAndFormatIO {
 // 1. glTF 2.0 / GLB Binary & JSON Exporter
 public static void ExportGltf(string path, IEnumerable<Model> models, bool binaryGlb) {
  List<Model> visible = models.Where(m => m.Visible && m.Faces.Count > 0).ToList();
  if (visible.Count == 0) throw new Exception("No visible mesh objects to export.");
  using (MemoryStream bin = new MemoryStream())
  using (BinaryWriter bw = new BinaryWriter(bin)) {
   List<string> accessors = new List<string>();
   List<string> bufferViews = new List<string>();
   List<string> meshes = new List<string>();
   List<string> nodes = new List<string>();
   List<string> materials = new List<string>();
   Dictionary<string, int> matMap = new Dictionary<string, int>();

   foreach (Model m in visible) {
    List<int> primIndices = new List<int>();
    Dictionary<string, List<int>> byMat = new Dictionary<string, List<int>>();
    for (int f = 0; f < m.Faces.Count; f++) {
     string key = m.GetFaceFinish(f) + "|" + m.GetFaceColor(f).ToString();
     List<int> list; if (!byMat.TryGetValue(key, out list)) { list = new List<int>(); byMat[key] = list; }
     list.Add(f);
    }
    List<string> prims = new List<string>();
    foreach (var kv in byMat) {
     int matIdx;
     if (!matMap.TryGetValue(kv.Key, out matIdx)) {
      int ff = kv.Value[0];
      string fin = m.GetFaceFinish(ff);
      Color col = m.GetFaceColor(ff);
      double rough = MaterialProfiles.Roughness(fin);
      double metal = MaterialProfiles.Metal(fin) ? 1.0 : 0.0;
      double alpha = MaterialProfiles.Transparent(fin) ? (MaterialProfiles.Water(fin) ? 0.55 : 0.35) : 1.0;
      string alphaMode = alpha < 0.99 ? ",\"alphaMode\":\"BLEND\"" : "";
      matIdx = materials.Count;
      materials.Add(string.Format(CultureInfo.InvariantCulture,
       "{{\"name\":\"{0}\",\"pbrMetallicRoughness\":{{\"baseColorFactor\":[{1:0.###},{2:0.###},{3:0.###},{4:0.###}],\"metallicFactor\":{5:0.###},\"roughnessFactor\":{6:0.###}}}{7}}}",
       EscapeJson(fin), col.R / 255.0, col.G / 255.0, col.B / 255.0, alpha, metal, rough, alphaMode));
      matMap[kv.Key] = matIdx;
     }

     List<float> pos = new List<float>();
     List<float> nrm = new List<float>();
     List<uint> idx = new List<uint>();
     float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
     float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
     uint vCursor = 0;
     foreach (int f in kv.Value) {
      Vector3D fn = m.Normal(f);
      foreach (int[] t in m.Triangles(f)) {
       for (int k = 0; k < 3; k++) {
        Point3D p = m.Vertices[t[k]];
        // glTF uses Y-up right-handed; CadSketch is Z-up -> (X, Z, -Y)
        float gx = (float)p.X, gy = (float)p.Z, gz = (float)(-p.Y);
        pos.Add(gx); pos.Add(gy); pos.Add(gz);
        nrm.Add((float)fn.X); nrm.Add((float)fn.Z); nrm.Add((float)(-fn.Y));
        minX = Math.Min(minX, gx); minY = Math.Min(minY, gy); minZ = Math.Min(minZ, gz);
        maxX = Math.Max(maxX, gx); maxY = Math.Max(maxY, gy); maxZ = Math.Max(maxZ, gz);
        idx.Add(vCursor++);
       }
      }
     }
     if (idx.Count == 0) continue;

     while (bin.Position % 4 != 0) bw.Write((byte)0);
     int posOff = (int)bin.Position;
     foreach (float f in pos) bw.Write(f);
     int posLen = (int)bin.Position - posOff;

     int nrmOff = (int)bin.Position;
     foreach (float f in nrm) bw.Write(f);
     int nrmLen = (int)bin.Position - nrmOff;

     int idxOff = (int)bin.Position;
     foreach (uint u in idx) bw.Write(u);
     int idxLen = (int)bin.Position - idxOff;

     int bvPos = bufferViews.Count;
     bufferViews.Add(string.Format(CultureInfo.InvariantCulture, "{{\"buffer\":0,\"byteOffset\":{0},\"byteLength\":{1},\"target\":34962}}", posOff, posLen));
     int bvNrm = bufferViews.Count;
     bufferViews.Add(string.Format(CultureInfo.InvariantCulture, "{{\"buffer\":0,\"byteOffset\":{0},\"byteLength\":{1},\"target\":34962}}", nrmOff, nrmLen));
     int bvIdx = bufferViews.Count;
     bufferViews.Add(string.Format(CultureInfo.InvariantCulture, "{{\"buffer\":0,\"byteOffset\":{0},\"byteLength\":{1},\"target\":34963}}", idxOff, idxLen));

     int accPos = accessors.Count;
     accessors.Add(string.Format(CultureInfo.InvariantCulture, "{{\"bufferView\":{0},\"componentType\":5126,\"count\":{1},\"type\":\"VEC3\",\"min\":[{2:0.######},{3:0.######},{4:0.######}],\"max\":[{5:0.######},{6:0.######},{7:0.######}]}}",
      bvPos, vCursor, minX, minY, minZ, maxX, maxY, maxZ));
     int accNrm = accessors.Count;
     accessors.Add(string.Format(CultureInfo.InvariantCulture, "{{\"bufferView\":{0},\"componentType\":5126,\"count\":{1},\"type\":\"VEC3\"}}", bvNrm, vCursor));
     int accIdx = accessors.Count;
     accessors.Add(string.Format(CultureInfo.InvariantCulture, "{{\"bufferView\":{0},\"componentType\":5125,\"count\":{1},\"type\":\"SCALAR\"}}", bvIdx, idx.Count));

     prims.Add(string.Format(CultureInfo.InvariantCulture, "{{\"attributes\":{{\"POSITION\":{0},\"NORMAL\":{1}}},\"indices\":{2},\"material\":{3}}}", accPos, accNrm, accIdx, matIdx));
    }
    if (prims.Count > 0) {
     int meshIdx = meshes.Count;
     meshes.Add("{\"name\":\"" + EscapeJson(m.Name) + "\",\"primitives\":[" + string.Join(",", prims) + "]}");
     nodes.Add("{\"name\":\"" + EscapeJson(m.Name) + "\",\"mesh\":" + meshIdx + "}");
    }
   }

   while (bin.Position % 4 != 0) bw.Write((byte)0);
   byte[] binBytes = bin.ToArray();
   string bufDecl = binaryGlb
    ? "{\"byteLength\":" + binBytes.Length + "}"
    : "{\"uri\":\"" + EscapeJson(Path.GetFileNameWithoutExtension(path) + ".bin") + "\",\"byteLength\":" + binBytes.Length + "}";
   string nodeIndices = string.Join(",", Enumerable.Range(0, nodes.Count));
   string json = "{\"asset\":{\"version\":\"2.0\",\"generator\":\"CadSketch Pro\"},\"scene\":0,\"scenes\":[{\"nodes\":[" + nodeIndices + "]}],\"nodes\":[" + string.Join(",", nodes) + "],\"meshes\":[" + string.Join(",", meshes) + "],\"materials\":[" + string.Join(",", materials) + "],\"accessors\":[" + string.Join(",", accessors) + "],\"bufferViews\":[" + string.Join(",", bufferViews) + "],\"buffers\":[" + bufDecl + "]}";

   if (binaryGlb) {
    byte[] jsonBytes = Encoding.UTF8.GetBytes(json);
    int jsonPad = (4 - (jsonBytes.Length % 4)) % 4;
    int totalLen = 12 + 8 + jsonBytes.Length + jsonPad + 8 + binBytes.Length;
    using (FileStream fs = File.Create(path))
    using (BinaryWriter w = new BinaryWriter(fs)) {
     w.Write(0x46546C67); // "glTF"
     w.Write(2);          // version 2
     w.Write(totalLen);
     w.Write(jsonBytes.Length + jsonPad);
     w.Write(0x4E4F534A); // "JSON"
     w.Write(jsonBytes);
     for (int i = 0; i < jsonPad; i++) w.Write((byte)0x20);
     w.Write(binBytes.Length);
     w.Write(0x004E4942); // "BIN"
     w.Write(binBytes);
    }
   } else {
    File.WriteAllText(path, json, new UTF8Encoding(false));
    File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path) + ".bin"), binBytes);
   }
  }
 }

 // 2. Universal Scene Description ASCII (.usda) Exporter
 public static void ExportUsda(string path, IEnumerable<Model> models) {
  List<Model> visible = models.Where(m => m.Visible && m.Faces.Count > 0).ToList();
  if (visible.Count == 0) throw new Exception("No visible mesh objects to export.");
  StringBuilder sb = new StringBuilder();
  sb.AppendLine("#usda 1.0");
  sb.AppendLine("(");
  sb.AppendLine("    defaultPrim = \"World\"");
  sb.AppendLine("    upAxis = \"Z\"");
  sb.AppendLine("    metersPerUnit = 1.0");
  sb.AppendLine(")");
  sb.AppendLine("def Xform \"World\" {");
  int idx = 0;
  foreach (Model m in visible) {
   idx++;
   string safeName = "Obj_" + idx + "_" + SanitizeId(m.Name);
   sb.AppendLine("    def Mesh \"" + safeName + "\" {");
   sb.Append("        point3f[] points = [");
   sb.Append(string.Join(", ", m.Vertices.Select(p => string.Format(CultureInfo.InvariantCulture, "({0:0.######}, {1:0.######}, {2:0.######})", p.X, p.Y, p.Z))));
   sb.AppendLine("]");
   sb.Append("        int[] faceVertexCounts = [");
   sb.Append(string.Join(", ", m.Faces.Select(f => f.Length.ToString(CultureInfo.InvariantCulture))));
   sb.AppendLine("]");
   sb.Append("        int[] faceVertexIndices = [");
   sb.Append(string.Join(", ", m.Faces.SelectMany(f => f).Select(v => v.ToString(CultureInfo.InvariantCulture))));
   sb.AppendLine("]");
   Color c = m.Color;
   sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "        color3f[] primvars:displayColor = [({0:0.###}, {1:0.###}, {2:0.###})]", c.R / 255.0, c.G / 255.0, c.B / 255.0));
   sb.AppendLine("    }");
  }
  sb.AppendLine("}");
  File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
 }

 // 3. IFC (STEP ISO-10303-21) Architectural Exporter
 public static void ExportIfc(string path, IEnumerable<Model> models) {
  List<Model> visible = models.Where(m => m.Visible && m.Faces.Count > 0).ToList();
  if (visible.Count == 0) throw new Exception("No visible objects to export to IFC.");
  StringBuilder sb = new StringBuilder();
  sb.AppendLine("ISO-10303-21;");
  sb.AppendLine("HEADER;");
  sb.AppendLine("FILE_DESCRIPTION(('ViewDefinition [CoordinationView]'),'2;1');");
  sb.AppendLine("FILE_NAME('" + Path.GetFileName(path) + "','" + DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + "',('CadSketch'),('CadSketch Pro'),'','CadSketch IFC Exporter','');");
  sb.AppendLine("FILE_SCHEMA(('IFC2X3'));");
  sb.AppendLine("ENDSEC;");
  sb.AppendLine("DATA;");
  int id = 1;
  Func<string> nextGuid = () => "'" + Guid.NewGuid().ToString("N").Substring(0, 22) + "'";
  int proj = id++; sb.AppendLine("#" + proj + "=IFCPROJECT(" + nextGuid() + ",$,'CadSketch Project',$,$,$,$,$,#2);");
  int unitAssign = id++; sb.AppendLine("#" + unitAssign + "=IFCUNITASSIGNMENT((#3));");
  int lenUnit = id++; sb.AppendLine("#" + lenUnit + "=IFCSIUNIT(*,.LENGTHUNIT.,$,.METRE.);");
  int originPt = id++; sb.AppendLine("#" + originPt + "=IFCCARTESIANPOINT((0.,0.,0.));");
  int placement = id++; sb.AppendLine("#" + placement + "=IFCLOCALPLACEMENT($,#6);");
  int axis3d = id++; sb.AppendLine("#" + axis3d + "=IFCAXIS2PLACEMENT3D(#4,$,$);");
  int site = id++; sb.AppendLine("#" + site + "=IFCSITE(" + nextGuid() + ",$,'Site',$,$,#5,$,$,.ELEMENT.,$,$,$,$,$);");
  int bldg = id++; sb.AppendLine("#" + bldg + "=IFCBUILDING(" + nextGuid() + ",$,'Building',$,$,#5,$,$,.ELEMENT.,$,$,$);");
  int storey = id++; sb.AppendLine("#" + storey + "=IFCBUILDINGSTOREY(" + nextGuid() + ",$,'Level 0',$,$,#5,$,$,.ELEMENT.,0.);");

  List<int> elementIds = new List<int>();
  foreach (Model m in visible) {
   string cat = (m.BimCategory ?? "").ToUpperInvariant();
   string ifcType = cat == "WALL" ? "IFCWALLSTANDARDCASE"
    : cat == "DOOR" ? "IFCDOOR"
    : cat == "WINDOW" ? "IFCWINDOW"
    : cat == "SLAB" ? "IFCSLAB"
    : cat == "STAIR" ? "IFCSTAIR"
    : cat == "ROOF" ? "IFCROOF"
    : "IFCBUILDINGELEMENTPROXY";
   Rect3D b = m.Bounds();
   int pt = id++; sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "#{0}=IFCCARTESIANPOINT(({1:0.######},{2:0.######},{3:0.######}));", pt, b.X, b.Y, b.Z));
   int ax = id++; sb.AppendLine("#" + ax + "=IFCAXIS2PLACEMENT3D(#" + pt + ",$,$);");
   int lp = id++; sb.AppendLine("#" + lp + "=IFCLOCALPLACEMENT(#" + placement + ",#" + ax + ");");
   // Export real exact IFCFACETEDBREP geometry relative to element local placement origin (b.X, b.Y, b.Z)
   string prodShapeRef = "$";
   if (m.Vertices.Count >= 3 && m.Faces.Count >= 1) {
    int[] vIds = new int[m.Vertices.Count];
    for (int vi = 0; vi < m.Vertices.Count; vi++) {
     Point3D vp = m.Vertices[vi];
     int cpId = id++;
     sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "#{0}=IFCCARTESIANPOINT(({1:0.######},{2:0.######},{3:0.######}));", cpId, vp.X - b.X, vp.Y - b.Y, vp.Z - b.Z));
     vIds[vi] = cpId;
    }
    List<int> faceIds = new List<int>();
    for (int fi = 0; fi < m.Faces.Count; fi++) {
     int[] fl = m.Faces[fi];
     if (fl.Length < 3) continue;
     int plId = id++;
     sb.AppendLine("#" + plId + "=IFCPOLYLOOP((" + string.Join(",", fl.Select(vi => "#" + vIds[vi])) + "));");
     int fobId = id++;
     sb.AppendLine("#" + fobId + "=IFCFACEOUTERBOUND(#" + plId + ",.T.);");
     int fId = id++;
     sb.AppendLine("#" + fId + "=IFCFACE((#" + fobId + "));");
     faceIds.Add(fId);
    }
    if (faceIds.Count > 0) {
     int shellId = id++;
     sb.AppendLine("#" + shellId + "=IFCCLOSEDSHELL((" + string.Join(",", faceIds.Select(x => "#" + x)) + "));");
     int brepId = id++;
     sb.AppendLine("#" + brepId + "=IFCFACETEDBREP(#" + shellId + ");");
     int repId = id++;
     sb.AppendLine("#" + repId + "=IFCSHAPEREPRESENTATION($,'Body','Brep',(#" + brepId + "));");
     int pdsId = id++;
     sb.AppendLine("#" + pdsId + "=IFCPRODUCTDEFINITIONSHAPE($,$,(#" + repId + "));");
     prodShapeRef = "#" + pdsId;
    }
   }
   int el = id++;
   sb.AppendLine("#" + el + "=" + ifcType + "(" + nextGuid() + ",$,'" + m.Name.Replace("'", "") + "','" + m.Finish + "',$,#" + lp + "," + prodShapeRef + ",$);");
   elementIds.Add(el);
  }
  int rel = id++;
  sb.AppendLine("#" + rel + "=IFCRELCONTAINEDINSPATIALSTRUCTURE(" + nextGuid() + ",$,'BuildingStorey',$,(" + string.Join(",", elementIds.Select(e => "#" + e)) + "),#" + storey + ");");
  sb.AppendLine("ENDSEC;");
  sb.AppendLine("END-ISO-10303-21;");
  File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
 }

 // Item 13: DWG Binary Version Probe & Explicit ODA/CAD Exchange Bridge
 public static string ProbeDwgVersion(string path) {
  if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) throw new FileNotFoundException("DWG file not found.", path);
  byte[] hdr = new byte[6];
  using (FileStream fs = File.OpenRead(path)) {
   if (fs.Read(hdr, 0, 6) < 6) throw new Exception("Invalid or truncated DWG file.");
  }
  string sig = Encoding.ASCII.GetString(hdr, 0, 6);
  if (!sig.StartsWith("AC10", StringComparison.Ordinal)) throw new Exception("Not a valid AutoCAD DWG binary header (" + sig + ").");
  return sig; // e.g. AC1015 (R2000), AC1024 (R2010), AC1027 (R2013), AC1032 (R2018+)
 }

 public static List<Model> ImportDwg(string path) {
  string ver = ProbeDwgVersion(path);
  string oda = Environment.GetEnvironmentVariable("ODA_CONVERTER_EXE") ?? "";
  if (string.IsNullOrEmpty(oda) || !File.Exists(oda)) {
   throw new Exception("Detected AutoCAD DWG (" + ver + "). Native DWG decoding requires ODAFileConverter.exe (set ODA_CONVERTER_EXE) or exporting to DXF/IFC/STEP.");
  }
  string tmpDir = Path.Combine(Path.GetTempPath(), "CadDwg_" + Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(tmpDir);
  try {
   var psi = new System.Diagnostics.ProcessStartInfo(oda, "\"" + Path.GetDirectoryName(path) + "\" \"" + tmpDir + "\" ACAD2018 DXF 0 1 \"" + Path.GetFileName(path) + "\"") {
    UseShellExecute = false, CreateNoWindow = true
   };
   using (var p = System.Diagnostics.Process.Start(psi)) { p.WaitForExit(30000); }
   string dxfOut = Path.Combine(tmpDir, Path.GetFileNameWithoutExtension(path) + ".dxf");
   if (!File.Exists(dxfOut)) throw new Exception("ODA converter did not emit DXF output.");
   int skipped;
   return CadExchange.Import(dxfOut, out skipped);
  } finally {
   try { Directory.Delete(tmpDir, true); } catch { }
  }
 }

 // 4. Built-in Architectural & Furniture Asset Library
 public static readonly string[] BuiltInAssets = {
  "Dining Table", "Modern Chair", "Lounge Sofa", "Double Bed", "Kitchen Island", "Pine Tree", "Street Lamp"
 };

 public static Model CreateLibraryAsset(string name, Point3D origin) {
  Model combined = new Model { Name = name, LayerName = "Furniture", BimCategory = "Furniture" };
  Action<Model, string> addPart = (part, fin) => {
   int off = combined.Vertices.Count;
   combined.Vertices.AddRange(part.Vertices);
   Color c = Surfaces.DefaultColor(fin);
   foreach (int[] f in part.Faces) {
    int fi = combined.Faces.Count;
    combined.Faces.Add(f.Select(v => v + off).ToArray());
    combined.FaceFinishes[fi] = fin;
    combined.FaceColors[fi] = c;
   }
  };
  if (name == "Dining Table") {
   addPart(ModelIO.Box("Top", origin.X, origin.Y, origin.Z + 0.72, 1.8, 0.9, 0.05, Colors.BurlyWood), "Wood · Oak");
   foreach (var pt in new[] { new Point3D(0.05, 0.05, 0), new Point3D(1.68, 0.05, 0), new Point3D(0.05, 0.78, 0), new Point3D(1.68, 0.78, 0) }) {
    addPart(ModelIO.Box("Leg", origin.X + pt.X, origin.Y + pt.Y, origin.Z, 0.07, 0.07, 0.72, Colors.Gray), "Metal · Black Steel");
   }
  } else if (name == "Modern Chair") {
   addPart(ModelIO.Box("Seat", origin.X, origin.Y, origin.Z + 0.43, 0.46, 0.46, 0.04, Colors.Tan), "Wood · Walnut");
   addPart(ModelIO.Box("Back", origin.X, origin.Y + 0.42, origin.Z + 0.47, 0.46, 0.04, 0.42, Colors.Tan), "Wood · Walnut");
   foreach (var pt in new[] { new Point3D(0.02, 0.02, 0), new Point3D(0.40, 0.02, 0), new Point3D(0.02, 0.40, 0), new Point3D(0.40, 0.40, 0) }) {
    addPart(ModelIO.Box("Leg", origin.X + pt.X, origin.Y + pt.Y, origin.Z, 0.04, 0.04, 0.43, Colors.Gray), "Metal · Black Steel");
   }
  } else if (name == "Lounge Sofa") {
   addPart(ModelIO.Box("Base", origin.X, origin.Y, origin.Z + 0.12, 2.1, 0.88, 0.28, Colors.SlateGray), "Plastic · Matte");
   addPart(ModelIO.Box("Backrest", origin.X, origin.Y + 0.70, origin.Z + 0.40, 2.1, 0.18, 0.42, Colors.SlateGray), "Plastic · Matte");
   addPart(ModelIO.Box("ArmL", origin.X, origin.Y, origin.Z + 0.40, 0.18, 0.88, 0.26, Colors.SlateGray), "Plastic · Matte");
   addPart(ModelIO.Box("ArmR", origin.X + 1.92, origin.Y, origin.Z + 0.40, 0.18, 0.88, 0.26, Colors.SlateGray), "Plastic · Matte");
  } else if (name == "Double Bed") {
   addPart(ModelIO.Box("Frame", origin.X, origin.Y, origin.Z + 0.15, 1.8, 2.0, 0.22, Colors.SaddleBrown), "Wood · Walnut");
   addPart(ModelIO.Box("Mattress", origin.X + 0.05, origin.Y + 0.05, origin.Z + 0.37, 1.7, 1.9, 0.22, Colors.WhiteSmoke), "Paint");
   addPart(ModelIO.Box("Headboard", origin.X, origin.Y + 1.92, origin.Z + 0.37, 1.8, 0.08, 0.75, Colors.SaddleBrown), "Wood · Walnut");
  } else if (name == "Kitchen Island") {
   addPart(ModelIO.Box("Cabinet", origin.X, origin.Y, origin.Z, 2.4, 1.0, 0.88, Colors.White), "Wood · Ash");
   addPart(ModelIO.Box("Counter", origin.X - 0.04, origin.Y - 0.04, origin.Z + 0.88, 2.48, 1.08, 0.05, Colors.White), "Marble");
  } else if (name == "Pine Tree") {
   addPart(Shapes.Cylinder(origin, 0.15, 1.4, 16), "Wood · Walnut");
   addPart(Shapes.Cone(origin + new Vector3D(0, 0, 1.0), 1.1, 2.2, 18), "Grass");
   addPart(Shapes.Cone(origin + new Vector3D(0, 0, 2.1), 0.85, 1.9, 18), "Grass");
  } else {
   addPart(Shapes.Cylinder(origin, 0.07, 3.2, 16), "Metal · Black Steel");
   addPart(Shapes.Sphere(origin + new Vector3D(0, 0, 3.35), 0.22, 16), "Emissive · Warm LED");
  }
  combined.Finish = "Wood · Oak";
  combined.Color = Surfaces.DefaultColor("Wood · Oak");
  combined.InvalidateRegions();
  return combined;
 }

 static string EscapeJson(string s) {
  return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", " ");
 }
 static string SanitizeId(string s) {
  StringBuilder sb = new StringBuilder();
  foreach (char c in (s ?? "Item")) sb.Append(char.IsLetterOrDigit(c) ? c : '_');
  return sb.Length == 0 ? "Item" : sb.ToString();
 }
}
}
