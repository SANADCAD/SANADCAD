using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace CadSketch {
public static class GpuInfo {
 [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
 struct DISPLAY_DEVICE {
  public int cb;
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
  public int StateFlags;
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
 }
 [DllImport("user32.dll", CharSet = CharSet.Ansi)]
 static extern bool EnumDisplayDevices(string lpDevice, uint iDevNum, ref DISPLAY_DEVICE lpDisplayDevice, uint dwFlags);
 public static string DetectGpuName() {
  try {
   List<string> gpus = new List<string>();
   DISPLAY_DEVICE d = new DISPLAY_DEVICE();
   d.cb = Marshal.SizeOf(d);
   for (uint i = 0; EnumDisplayDevices(null, i, ref d, 0); i++) {
    if ((d.StateFlags & 0x00000001) != 0 && !string.IsNullOrWhiteSpace(d.DeviceString)) {
     string name = d.DeviceString.Trim();
     if (!gpus.Contains(name)) gpus.Add(name);
    }
    d.cb = Marshal.SizeOf(d);
   }
   string adapter = gpus.FirstOrDefault(g => g.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0 || g.IndexOf("AMD", StringComparison.OrdinalIgnoreCase) >= 0 || g.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0) ?? gpus.FirstOrDefault() ?? "Unknown display adapter";
   int tier = RenderCapability.Tier >> 16;
   return adapter + " (Direct3D 11 HLSL PBR · Tier " + tier + ")";
  } catch { return "Direct3D 11 PBR"; }
 }
}

// Modern GPU Viewport powered by Direct3D 11 + HLSL PBR + Texture Mapping + Shadow Map + Progressive AA.
public class GpuRenderViewport : Grid, IDisposable {
 readonly Image display = new Image { Stretch = Stretch.Fill };
 D3D11PbrEngine engine = new D3D11PbrEngine();
 List<Model> models;
 double sceneSize, groundZ;
 Point3D sceneCenter;
 WriteableBitmap targetBmp;
 readonly object renderGate = new object();
 int lampCount;
 int accumSamples;
 string lastStateKey = "";
 CameraFrame lastCam;
 RenderSettings lastSettings;
 readonly Dictionary<string, Tuple<long, HashSet<long>, Vector3D[][]>> gpuModelPrepCache = new Dictionary<string, Tuple<long, HashSet<long>, Vector3D[][]>>();
 readonly Dictionary<string, Tuple<long, Model>> gpuSnapshotCache = new Dictionary<string, Tuple<long, Model>>();
 public readonly VramMemoryManager VramManager = new VramMemoryManager();
 public int InstancedPrototypeCount { get; private set; }
 public int TotalInstanceCount { get; private set; }

 public int PreviewEmitterCount { get; private set; }
 public bool IsGpuAvailable { get { return engine != null && engine.IsInitialized; } }
 public bool IsHardwareGpu { get { return IsGpuAvailable && engine.IsHardwareGpu; } }
 public string EngineName { get { return engine.DriverInfo; } }

 public GpuRenderViewport(IList<Model> source) : this(source,false) {}

 internal GpuRenderViewport(IList<Model> source,bool immutableSnapshot) {
  SetModelsInternal(source,immutableSnapshot);
  ClipToBounds = true;
  RenderOptions.SetBitmapScalingMode(display, BitmapScalingMode.HighQuality);
  Children.Add(display);
  SizeChanged += (s, e) => {
   if (lastCam != null && lastSettings != null) ApplyCameraAndEnvironment(lastCam, lastSettings);
  };
  Unloaded += (s, e) => Dispose();
  Loaded += (s,e) => {
   if(!disposed)return;
   engine=new D3D11PbrEngine(); disposed=false;
   if(lastCam!=null)ApplyCameraAndEnvironment(lastCam,lastSettings);
  };
 }

 void SetModelsInternal(IList<Model> source,bool immutableSnapshot=false) {
  if (source == null) {
   models = new List<Model>();
  } else if (immutableSnapshot) {
   models = source.Where(m => m != null && m.Visible).ToList();
  } else {
   models = new List<Model>(source.Count);
   if (gpuSnapshotCache.Count > 4096) gpuSnapshotCache.Clear();
   for (int i = 0; i < source.Count; i++) {
    Model m = source[i];
    if (m == null || !m.Visible) continue;
    if (string.IsNullOrEmpty(m.PersistentId)) m.PersistentId = Guid.NewGuid().ToString("N");
    long packedCol = ((long)m.Color.A << 24) | ((long)m.Color.R << 16) | ((long)m.Color.G << 8) | m.Color.B;
    long faceMatCount = ((m.FaceColors != null ? m.FaceColors.Count : 0) * 97L) ^ ((m.FaceFinishes != null ? m.FaceFinishes.Count : 0) * 193L);
    long sKey = unchecked((m.Vertices.Count * 397L) ^ (m.Faces.Count * 7919L) ^ m.GeometryVersion ^ (m.MaterialVersion * 65537L) ^ (m.Finish ?? "").GetHashCode() ^ (packedCol * 16777619L) ^ faceMatCount ^ m.SmoothAngle.GetHashCode() ^ m.TextureSize.GetHashCode());
    if (m.Vertices.Count > 0) { Point3D p0 = m.Vertices[0], pN = m.Vertices[m.Vertices.Count - 1]; sKey = unchecked(sKey * 31 + p0.X.GetHashCode() ^ pN.Z.GetHashCode()); }
    Tuple<long, Model> cachedSnap;
    if (gpuSnapshotCache.TryGetValue(m.PersistentId, out cachedSnap) && cachedSnap.Item1 == sKey) {
     models.Add(cachedSnap.Item2);
    } else {
     Model cloned = m.Copy();
     gpuSnapshotCache[m.PersistentId] = Tuple.Create(sKey, cloned);
     models.Add(cloned);
    }
   }
  }
  Rect3D bounds = Geometry.Bounds(models);
  sceneCenter = Geometry.Center(bounds);
  sceneSize = bounds.IsEmpty ? 20 : Math.Max(1.0, Math.Sqrt(bounds.SizeX * bounds.SizeX + bounds.SizeY * bounds.SizeY + bounds.SizeZ * bounds.SizeZ));
  groundZ = (bounds.IsEmpty ? 0 : Math.Min(0, bounds.Z)) - Math.Max(1e-4, sceneSize * 1e-4);
 }

 public void UpdateModels(IList<Model> source, RenderSettings settings) {
  lock(renderGate) {
   SetModelsInternal(source);
   lastStateKey = null;
   accumSamples = 0;
  }
 }

 void EnsureScene(RenderSettings settings) {
  bool ground = settings.Ground && !settings.Transparent;
  string secKey = (settings.SectionPlane != null && settings.SectionPlane.Enabled)
   ? (settings.SectionPlane.Normal.X.ToString("0.###") + "," + settings.SectionPlane.Normal.Y.ToString("0.###") + "," + settings.SectionPlane.Normal.Z.ToString("0.###") + "," + settings.SectionPlane.Offset.ToString("0.###"))
   : "nosec";
  string key = (ground ? settings.GroundStyle ?? "Concrete" : "off") + "|" + settings.Relief3D + "|" + (settings.Relief3D ? settings.ReliefStrength : 0) + "|" + secKey;
  if (key != lastStateKey) {
   UploadScene(settings);
   lastStateKey = key;
  }
  PreviewEmitterCount = settings.EmissiveStrength > 0 ? lampCount : 0;
 }

 static long EdgeKey(int a,int b){return ((long)Math.Min(a,b)<<32) | (uint)Math.Max(a,b);}

 void UploadScene(RenderSettings settings) {
  List<D3D11PbrEngine.PbrVertex> verts = new List<D3D11PbrEngine.PbrVertex>();
  List<uint> idx = new List<uint>();
  List<D3D11PbrEngine.DrawBatch> batches = new List<D3D11PbrEngine.DrawBatch>();

  var lamps = PreviewLighting.Candidates(models, D3D11PbrEngine.MaxLights, true);
  engine.SetLights(lamps);
  lampCount = lamps.Count;

  // Ground plane batch
  if (settings.Ground && !settings.Transparent) {
   double r = sceneSize * 12.0;
   double tileWorld = Math.Max(0.5, sceneSize * 0.16);
   float reps = (float)Math.Max(8, Math.Round((2 * r) / tileWorld));
   string gs = settings.GroundStyle ?? "Concrete";
   string gFin = gs == "Grass" ? "Grass" : gs == "Plaza" ? "Tile" : gs == "Studio" ? "Paint" : "Concrete";
   Color gc = gs == "Grass" ? Color.FromRgb(82, 134, 58) : gs == "Plaza" ? Color.FromRgb(186, 190, 196) : gs == "Studio" ? Color.FromRgb(208, 208, 204) : Color.FromRgb(172, 172, 168);
   float gr = gs == "Plaza" ? 0.14f : gs == "Grass" ? 0.88f : gs == "Studio" ? 0.48f : 0.68f;
   float gCoat = gs == "Plaza" ? 0.65f : 0.0f;
   bool gTex = Surfaces.Textured(gFin);
   IntPtr gSrv = gTex ? engine.GetOrCreateTexture(gFin, gc) : IntPtr.Zero;
   IntPtr gPbr = engine.GetOrCreatePbrMap(gFin);

   uint startIdx = (uint)idx.Count;
   uint b = (uint)verts.Count;
   Point3D[] gp = {
    new Point3D(sceneCenter.X - r, sceneCenter.Y - r, groundZ),
    new Point3D(sceneCenter.X + r, sceneCenter.Y - r, groundZ),
    new Point3D(sceneCenter.X + r, sceneCenter.Y + r, groundZ),
    new Point3D(sceneCenter.X - r, sceneCenter.Y + r, groundZ)
   };
   for (int i = 0; i < 4; i++) {
    float er = gTex ? 1.0f : gc.R / 255.0f, eg = gTex ? 1.0f : gc.G / 255.0f, eb = gTex ? 1.0f : gc.B / 255.0f;
    verts.Add(new D3D11PbrEngine.PbrVertex {
     px = (float)gp[i].X, py = (float)gp[i].Y, pz = (float)gp[i].Z,
     nx = 0, ny = 0, nz = 1,
     u = (i == 1 || i == 2) ? reps : 0, v = (i >= 2) ? reps : 0,
     r = er, g = eg, b = eb, a = 1.0f,
     rough = gr, metal = 0.0f, emissive = 0.0f, useTex = gTex ? 1.0f : 0.0f,
     f0r = 0.04f, f0g = 0.04f, f0b = 0.04f, coatAniso = gCoat,
     edge0 = 1f, edge1 = 1f, edge2 = 1f, isBlade = 0f
    });
   }
   idx.Add(b); idx.Add(b + 1); idx.Add(b + 2);
   idx.Add(b); idx.Add(b + 2); idx.Add(b + 3);
   batches.Add(new D3D11PbrEngine.DrawBatch { StartIndex = startIdx, IndexCount = 6, TextureSrv = gSrv, PbrSrv = gPbr, IsGround = true });
   if (gs == "Grass" && settings.Relief3D) {
    AddGpuGroundGrassBlades(verts, idx, batches, gc, settings.ReliefStrength);
   }
  }

  var instancedGroups = UnifiedSceneBufferCache.BuildInstancedGroups(models);
  InstancedPrototypeCount = instancedGroups.Count;
  TotalInstanceCount = models.Count;
  // Incremental per-model cache for sharp edges & smooth corner normals (avoids recomputing untouched objects when adding 1 new object!)
  var modelSharpEdges=new Dictionary<Model,HashSet<long>>();
  var modelCornerNormals=new Dictionary<Model,Vector3D[][]>();
  foreach (Model m in models) {
   if (m.Faces.Count == 0) continue;
   if (string.IsNullOrEmpty(m.PersistentId)) m.PersistentId = Guid.NewGuid().ToString("N");
   long gKey = unchecked((m.Vertices.Count * 397L) ^ (m.Faces.Count * 7919L) ^ m.GeometryVersion ^ m.SmoothAngle.GetHashCode() ^ ((long)(m.HiddenFaces != null ? m.HiddenFaces.Count : 0) << 17));
   Tuple<long, HashSet<long>, Vector3D[][]> cachedPrep;
   if (gpuModelPrepCache.TryGetValue(m.PersistentId, out cachedPrep) && cachedPrep.Item1 == gKey) {
    modelSharpEdges[m] = cachedPrep.Item2;
    modelCornerNormals[m] = cachedPrep.Item3;
    continue;
   }
   var firstFace=new Dictionary<long,int>();
   var sharp=new HashSet<long>();
   var faceNormals=new Vector3D[m.Faces.Count];
   for (int f = 0; f < m.Faces.Count; f++) {
    if (m.IsFaceHidden(f)) continue;
    faceNormals[f]=m.Normal(f);
    int[] loop = m.Faces[f];
    for (int j = 0; j < loop.Length; j++) {
     long key=EdgeKey(loop[j],loop[(j+1)%loop.Length]);
     int other;
     if(!firstFace.TryGetValue(key,out other))firstFace.Add(key,f);
     else if(other>=0){
      if(Vector3D.DotProduct(faceNormals[other],faceNormals[f])<0.985)sharp.Add(key);
      firstFace[key]=-1;
     }
    }
   }
   foreach(var edge in firstFace)if(edge.Value>=0)sharp.Add(edge.Key);
   Vector3D[][] cNorms = m.CornerNormals();
   if (gpuModelPrepCache.Count > 4096) gpuModelPrepCache.Clear();
   gpuModelPrepCache[m.PersistentId] = Tuple.Create(gKey, sharp, cNorms);
   modelSharpEdges[m] = sharp;
   modelCornerNormals[m] = cNorms;
  }

  // Group all scene faces by material key so each textured material renders in 1 GPU batch
  Dictionary<string, List<Tuple<Model, int, Vector3D[][]>>> matBuckets = new Dictionary<string, List<Tuple<Model, int, Vector3D[][]>>>();
  for(int modelIndex=0;modelIndex<models.Count;modelIndex++) {
   Model m=models[modelIndex];
   if (m.Faces.Count == 0) continue;
   Vector3D[][] normals = modelCornerNormals[m];
   for (int f = 0; f < m.Faces.Count; f++) {
    if (m.IsFaceHidden(f)) continue;
    string fin = m.GetFaceFinish(f);
    Color col = m.GetFaceColor(f);
    string key = fin + "|" + col.ToString();
    if(MaterialProfiles.Transparent(fin))key+="|"+modelIndex;
    List<Tuple<Model, int, Vector3D[][]>> list;
    if (!matBuckets.TryGetValue(key, out list)) { list = new List<Tuple<Model, int, Vector3D[][]>>(); matBuckets[key] = list; }
    list.Add(Tuple.Create(m, f, normals));
   }
  }

  int reliefBudget = settings.Relief3D ? 65000 : 0;
  int grassBudget = settings.Relief3D ? 4200 : 0;

  foreach (var kv in matBuckets) {
   var first = kv.Value[0];
   string fin = first.Item1.GetFaceFinish(first.Item2);
   Color col = first.Item1.GetFaceColor(first.Item2);
   bool hasTex = Surfaces.Textured(fin);
   float textureMode=ScannedMaterial.For(fin)!=null?2.0f:hasTex?1.0f:0.0f;
   IntPtr srv = hasTex ? engine.GetOrCreateTexture(fin, col) : IntPtr.Zero;
   IntPtr pbrSrv = engine.GetOrCreatePbrMap(fin);
   MeasuredPbrProfile prof = PbrMaterialLibrary.GetProfile(fin);
   float rough = prof.Roughness;
   float metal = prof.Metallic;
   float coatAniso = metal >= 0.5f ? -prof.Anisotropy : prof.ClearCoat;
   float emis = MaterialProfiles.Emissive(fin) ? 1.0f : 0.0f;
   float alpha = MaterialProfiles.Transparent(fin) ? (MaterialProfiles.Water(fin) ? 0.62f : 0.45f) : 1.0f;
   uint startIdx = (uint)idx.Count;

   foreach (var item in kv.Value) {
    Model m = item.Item1;
    int f = item.Item2;
    Vector3D[][] normals = item.Item3;
    Vector3D fn = m.Normal(f);
    int[] fv = m.Faces[f];

    if (settings.Relief3D && reliefBudget > 32 && TryAddGpuReliefFace(m, f, normals[f], fin, col, hasTex, rough, metal, emis, alpha, prof, coatAniso, settings.ReliefStrength, verts, idx, ref reliefBudget)) {
     if (fin == "Grass" && grassBudget > 0) AddGpuFaceGrassBlades(m, f, col, settings.ReliefStrength, verts, idx, ref grassBudget);
     continue;
    }

    var sharpEdges=modelSharpEdges[m];
    Dictionary<int, int> vToCorner = new Dictionary<int, int>();
    for (int j = 0; j < fv.Length; j++) vToCorner[fv[j]] = j;

    foreach (int[] t in m.Triangles(f)) {
     int i0 = t[0], i1 = t[1], i2 = t[2];
     int c0, c1, c2;
     Vector3D n0 = vToCorner.TryGetValue(i0, out c0) ? normals[f][c0] : fn;
     Vector3D n1 = vToCorner.TryGetValue(i1, out c1) ? normals[f][c1] : fn;
     Vector3D n2 = vToCorner.TryGetValue(i2, out c2) ? normals[f][c2] : fn;
     bool s01 = sharpEdges.Contains(EdgeKey(i0,i1)) && Vector3D.DotProduct(n0, fn) > 0.999 && Vector3D.DotProduct(n1, fn) > 0.999;
     bool s12 = sharpEdges.Contains(EdgeKey(i1,i2)) && Vector3D.DotProduct(n1, fn) > 0.999 && Vector3D.DotProduct(n2, fn) > 0.999;
     bool s20 = sharpEdges.Contains(EdgeKey(i2,i0)) && Vector3D.DotProduct(n2, fn) > 0.999 && Vector3D.DotProduct(n0, fn) > 0.999;
     uint bTri = (uint)verts.Count;
     int[] triV = { i0, i1, i2 };
     Vector3D[] triN = { n0, n1, n2 };
     float[,] triE = {
      { 1f, s20 ? 0f : 1f, s01 ? 0f : 1f },
      { s12 ? 0f : 1f, 1f, s01 ? 0f : 1f },
      { s12 ? 0f : 1f, s20 ? 0f : 1f, 1f }
     };
     for (int k = 0; k < 3; k++) {
      Point3D p = m.Vertices[triV[k]];
      Vector3D cn = triN[k];
      Point uv = Surfaces.UV(p, fn, m, f);
      bool isTrip = hasTex && m.EffectiveUvMode(f) == UvMappingMode.Triplanar;
      float vTexMode = isTrip ? (textureMode + 4.0f) : textureMode;
      float vBlade = isTrip ? -(float)(1.0 / Math.Max(1e-4, m.TextureSize)) : 0f;
      float rr = hasTex ? 1.0f : col.R / 255.0f;
      float gg = hasTex ? 1.0f : col.G / 255.0f;
      float bb = hasTex ? 1.0f : col.B / 255.0f;
      verts.Add(new D3D11PbrEngine.PbrVertex {
       px = (float)p.X, py = (float)p.Y, pz = (float)p.Z,
       nx = (float)cn.X, ny = (float)cn.Y, nz = (float)cn.Z,
       u = (float)uv.X, v = (float)uv.Y,
       r = rr, g = gg, b = bb, a = alpha,
       rough = rough, metal = metal, emissive = emis, useTex = vTexMode,
       f0r = prof.F0R, f0g = prof.F0G, f0b = prof.F0B, coatAniso = coatAniso,
       edge0 = triE[k, 0], edge1 = triE[k, 1], edge2 = triE[k, 2], isBlade = vBlade
      });
     }
     idx.Add(bTri); idx.Add(bTri + 1); idx.Add(bTri + 2);
    }
    if (settings.Relief3D && fin == "Grass" && grassBudget > 0) {
     AddGpuFaceGrassBlades(m, f, col, settings.ReliefStrength, verts, idx, ref grassBudget);
    }
   }
   uint count = (uint)idx.Count - startIdx;
   if (count > 0) batches.Add(new D3D11PbrEngine.DrawBatch { StartIndex = startIdx, IndexCount = count, TextureSrv = srv, PbrSrv = pbrSrv, Transparent = alpha<1, Center=alpha<1?Geometry.Center(first.Item1.Bounds()):new Point3D() });
  }

  engine.UploadGeometry(verts.ToArray(), idx.ToArray(), batches);
 }


 bool TryAddGpuReliefFace(Model model, int face, Vector3D[] cornerNormals, string finish, Color col, bool hasTex, float rough, float metal, float emis, float alpha, MeasuredPbrProfile prof, float coatAniso, double reliefStrength, List<D3D11PbrEngine.PbrVertex> verts, List<uint> idx, ref int remaining) {
  if (!RenderGeometry.ReliefMaterial(finish) || remaining < 32) return false;
  List<int[]> original = model.Triangles(face);
  if (original.Count == 0) return false;
  double repeat = Math.Max(1e-6, model.TextureSize), longest = 0;
  for (int ti = 0; ti < original.Count; ti++) {
   int[] tri = original[ti];
   for (int i = 0; i < 3; i++) longest = Math.Max(longest, (model.Vertices[tri[i]] - model.Vertices[tri[(i + 1) % 3]]).Length);
  }
  if (model.SmoothAngle>0 && model.Faces.Count>64 && longest<repeat*0.35) return false;
  int steps = Math.Max(4, (int)Math.Min(30, Math.Ceiling(longest / repeat * 14)));
  steps = Math.Min(steps, (int)Math.Floor(Math.Sqrt((double)remaining / original.Count)));
  if (steps < 4) return false;
  Vector3D faceNormal = model.Normal(face);
  double amplitude = RenderGeometry.Amplitude(finish, repeat) * reliefStrength;
  double fadeWidth = Math.Max(repeat * 0.015, sceneSize * 1e-4);
  float rr = hasTex ? 1.0f : col.R / 255.0f;
  float gg = hasTex ? 1.0f : col.G / 255.0f;
  float bb = hasTex ? 1.0f : col.B / 255.0f;
  float textureMode=ScannedMaterial.For(finish)!=null?2.0f:hasTex?1.0f:0.0f;

  if(finish.StartsWith("Tile") && finish!="Tile · Hexagon" && textureMode!=2.0f) {
   var surface=new D3D11PbrEngine.PbrVertex {r=rr,g=gg,b=bb,a=alpha,rough=rough,metal=metal,emissive=emis,useTex=1,
    f0r=prof.F0R,f0g=prof.F0G,f0b=prof.F0B,coatAniso=coatAniso,edge0=1,edge1=1,edge2=1};
   return RenderGeometry.AddTileRelief(model,face,finish,reliefStrength,sceneSize*1e-6,ref remaining,null,
    (a,b,c,n)=>{
     surface.nx=(float)n.X;surface.ny=(float)n.Y;surface.nz=(float)n.Z;
     AddTileVertex(a,surface,verts,idx);AddTileVertex(b,surface,verts,idx);AddTileVertex(c,surface,verts,idx);
    });
  }

  for (int ti = 0; ti < original.Count; ti++) {
   int[] tri = original[ti];
   Point3D a = model.Vertices[tri[0]], b = model.Vertices[tri[1]], c = model.Vertices[tri[2]];
   List<Point3D> positions = new List<Point3D>();
   List<Vector3D> normals = new List<Vector3D>();
   Vector3D nA=cornerNormals[Array.IndexOf(model.Faces[face],tri[0])], nB=cornerNormals[Array.IndexOf(model.Faces[face],tri[1])], nC=cornerNormals[Array.IndexOf(model.Faces[face],tri[2])];
   List<Vector3D> smooth=new List<Vector3D>();
   List<Point> uvs = new List<Point>();
   int[][] grid = new int[steps + 1][];
   for (int i = 0; i <= steps; i++) {
    grid[i] = new int[steps - i + 1];
    for (int j = 0; j <= steps - i; j++) {
     Point3D basePoint = a + (b - a) * (i / (double)steps) + (c - a) * (j / (double)steps);
     Point uv = Surfaces.UV(basePoint, faceNormal, model, face);
     double h = model.EffectiveUvMode(face) == UvMappingMode.Triplanar
      ? UvMappingEngine.SampleTriplanarHeight(finish, basePoint, faceNormal, model)
      : Surfaces.Height(finish, uv.X, uv.Y);
     double fade = Math.Min(1.0, RenderGeometry.BoundaryDistance(model, face, basePoint) / fadeWidth);
     grid[i][j] = positions.Count;
     positions.Add(basePoint + faceNormal * ((h - 0.5) * amplitude * fade));
     normals.Add(new Vector3D());
     smooth.Add(nA+(nB-nA)*(i/(double)steps)+(nC-nA)*(j/(double)steps));
     uvs.Add(uv);
    }
   }
   List<int> subIdx = new List<int>(steps * steps * 3);
   for (int i = 0; i < steps; i++) for (int j = 0; j < steps - i; j++) {
    int p = grid[i][j], q = grid[i + 1][j], r = grid[i][j + 1];
    subIdx.Add(p); subIdx.Add(q); subIdx.Add(r);
    if (i + j < steps - 1) { subIdx.Add(q); subIdx.Add(grid[i + 1][j + 1]); subIdx.Add(r); }
   }
   for (int k = 0; k < subIdx.Count; k += 3) {
    int x = subIdx[k], y = subIdx[k + 1], z = subIdx[k + 2];
    Vector3D n = Vector3D.CrossProduct(positions[y] - positions[x], positions[z] - positions[x]);
    normals[x] += n; normals[y] += n; normals[z] += n;
   }
   uint baseV = (uint)verts.Count;
   for (int k = 0; k < positions.Count; k++) {
    Vector3D n = normals[k];
    if (n.LengthSquared < 1e-24) n = faceNormal; else n.Normalize();
    if (Vector3D.DotProduct(n, faceNormal) < 0) n = -n;
    n += smooth[k]-faceNormal;
    if(n.LengthSquared>1e-16)n.Normalize();else n=faceNormal;
    Point3D p = positions[k];
    Point uv = uvs[k];
    bool isTrip = hasTex && model.EffectiveUvMode(face) == UvMappingMode.Triplanar;
    verts.Add(new D3D11PbrEngine.PbrVertex {
     px = (float)p.X, py = (float)p.Y, pz = (float)p.Z,
     nx = (float)n.X, ny = (float)n.Y, nz = (float)n.Z,
     u = (float)uv.X, v = (float)uv.Y,
     r = rr, g = gg, b = bb, a = alpha,
     rough = rough, metal = metal, emissive = emis, useTex = isTrip ? (textureMode + 4.0f) : textureMode,
     f0r = prof.F0R, f0g = prof.F0G, f0b = prof.F0B, coatAniso = coatAniso,
     edge0 = 1f, edge1 = 1f, edge2 = 1f, isBlade = isTrip ? -(float)(1.0 / Math.Max(1e-4, model.TextureSize)) : 0f
    });
   }
   for (int k = 0; k < subIdx.Count; k++) idx.Add(baseV + (uint)subIdx[k]);
  }
  remaining -= original.Count * steps * steps;
  return true;
 }

 static void AddTileVertex(RenderGeometry.ClipVertex point,D3D11PbrEngine.PbrVertex surface,List<D3D11PbrEngine.PbrVertex> verts,List<uint> indices) {
  surface.px=(float)point.Point.X;surface.py=(float)point.Point.Y;surface.pz=(float)point.Point.Z;
  surface.u=(float)point.Uv.X;surface.v=(float)point.Uv.Y;
  indices.Add((uint)verts.Count);verts.Add(surface);
 }

 static void AddGpuBladeRibbon(List<D3D11PbrEngine.PbrVertex> verts, List<uint> idx, Point3D basePoint, Vector3D normal, Vector3D axis, Vector3D side, double angle, double height, double width, double bend, Vector3D wind, Color tint, int seedIdx) {
  Vector3D dir = axis * Math.Cos(angle) + side * Math.Sin(angle);
  Vector3D d2 = dir + wind * 0.36; if (d2.LengthSquared > 1e-12) { d2.Normalize(); dir = d2; }
  Vector3D span = Vector3D.CrossProduct(normal, dir); if (span.LengthSquared > 1e-12) span.Normalize(); else span = side;
  Point3D mid = basePoint + normal * (height * 0.54) + dir * (height * bend * 0.30);
  Point3D tip = basePoint + normal * height + dir * (height * bend * 0.90);
  Point3D a = basePoint - span * (width * 0.50), b = basePoint + span * (width * 0.50);
  Point3D c = mid - span * (width * 0.29), d = mid + span * (width * 0.29);
  Vector3D nBase = normal * 0.52 + dir * 0.65; nBase.Normalize();
  Vector3D nMid = normal * 0.78 + dir * 0.48; nMid.Normalize();
  Vector3D nTip = normal * 0.96 + dir * 0.22; nTip.Normalize();
  Color sample = GrassMaterial.Texel(tint, ((seedIdx * 0.173) % 1.0 + 1.0) % 1.0, ((seedIdx * 0.419) % 1.0 + 1.0) % 1.0);
  float br = sample.R / 255.0f, bg = sample.G / 255.0f, bb = sample.B / 255.0f;
  uint bv = (uint)verts.Count;
  Point3D[] pts = { a, b, c, d, tip };
  Vector3D[] nrms = { nBase, nBase, nMid, nMid, nTip };
  float[] shade = { 0.62f, 0.62f, 0.88f, 0.88f, 1.16f };
  for (int k = 0; k < 5; k++) {
   verts.Add(new D3D11PbrEngine.PbrVertex {
    px = (float)pts[k].X, py = (float)pts[k].Y, pz = (float)pts[k].Z,
    nx = (float)nrms[k].X, ny = (float)nrms[k].Y, nz = (float)nrms[k].Z,
    u = 0.5f, v = k * 0.25f,
    r = Math.Min(1f, br * shade[k]), g = Math.Min(1f, bg * shade[k]), b = Math.Min(1f, bb * shade[k]), a = 1f,
    rough = 0.76f, metal = 0f, emissive = 0f, useTex = 0f,
    f0r = 0.03f, f0g = 0.03f, f0b = 0.03f, coatAniso = 0f,
    edge0 = 1f, edge1 = 1f, edge2 = 1f, isBlade = 1f
   });
  }
  idx.Add(bv + 0); idx.Add(bv + 1); idx.Add(bv + 3);
  idx.Add(bv + 0); idx.Add(bv + 3); idx.Add(bv + 2);
  idx.Add(bv + 2); idx.Add(bv + 3); idx.Add(bv + 4);
 }

 void AddGpuFaceGrassBlades(Model source, int face, Color tint, double reliefStrength, List<D3D11PbrEngine.PbrVertex> verts, List<uint> idx, ref int remaining) {
  Vector3D normal = source.Normal(face);
  if (normal.Z < 0.25) return;
  List<int[]> faces = source.Triangles(face);
  List<double> cumulative = new List<double>();
  double area = 0;
  for (int i = 0; i < faces.Count; i++) {
   int[] t = faces[i];
   area += Vector3D.CrossProduct(source.Vertices[t[1]] - source.Vertices[t[0]], source.Vertices[t[2]] - source.Vertices[t[0]]).Length * 0.5;
   cumulative.Add(area);
  }
  if (area <= 0) return;
  double repeat = Math.Max(1e-6, source.TextureSize);
  int count = Math.Min(remaining, Math.Min(1800, Math.Max(160, (int)Math.Min(1800, area / (repeat * repeat) * 2200))));
  double height = Math.Min(repeat * 0.020, Math.Sqrt(area) * 0.050) * reliefStrength;
  if (height <= 1e-5) return;
  double width = height * 0.18;
  Vector3D axis = Vector3D.CrossProduct(normal, Math.Abs(normal.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(0, 1, 0)); axis.Normalize();
  Vector3D side = Vector3D.CrossProduct(normal, axis);
  Random random = new Random(1337 + face * 97);
  for (int i = 0; i < count; i++) {
   double pick = random.NextDouble() * area;
   int index = cumulative.FindIndex(v => v >= pick);
   if (index < 0) index = faces.Count - 1;
   int[] t = faces[index];
   double r = Math.Sqrt(random.NextDouble()), s = random.NextDouble();
   Point3D a = source.Vertices[t[0]], b = source.Vertices[t[1]], c = source.Vertices[t[2]];
   Point3D pt = a + (b - a) * (r * (1 - s)) + (c - a) * (r * s);
   double wave = Math.Sin(pt.X * 1.8 + pt.Y * 1.3) * 0.55 + Math.Cos(pt.X * 0.9 - pt.Y * 1.6) * 0.35;
   Vector3D wind = axis * (0.42 + 0.25 * wave) + side * (0.25 * wave);
   double baseAngle = random.NextDouble() * Math.PI * 2;
   for (int bIdx = 0; bIdx < 2; bIdx++) {
    double angle = baseAngle + bIdx * 2.1 + (random.NextDouble() - 0.5) * 0.5;
    double bend = 0.30 + random.NextDouble() * 0.58;
    double bh = height * (0.72 + random.NextDouble() * 0.52);
    AddGpuBladeRibbon(verts, idx, pt, normal, axis, side, angle, bh, width, bend, wind, tint, i * 2 + bIdx);
   }
  }
  remaining -= count;
 }

 void AddGpuGroundGrassBlades(List<D3D11PbrEngine.PbrVertex> verts, List<uint> idx, List<D3D11PbrEngine.DrawBatch> batches, Color tint, double reliefStrength) {
  int count = 2200;
  double span = sceneSize * 2.5;
  double height = Math.Max(sceneSize * 1e-4, sceneSize * 0.0042) * reliefStrength;
  double width = height * 0.18;
  Vector3D normal = new Vector3D(0, 0, 1), axis = new Vector3D(1, 0, 0), side = new Vector3D(0, 1, 0);
  Random random = new Random(17639);
  uint startIdx = (uint)idx.Count;
  for (int i = 0; i < count; i++) {
   Point3D pt = new Point3D(sceneCenter.X + (random.NextDouble() - 0.5) * span, sceneCenter.Y + (random.NextDouble() - 0.5) * span, groundZ);
   double wave = Math.Sin(pt.X * 1.8 + pt.Y * 1.3) * 0.55 + Math.Cos(pt.X * 0.9 - pt.Y * 1.6) * 0.35;
   Vector3D wind = axis * (0.42 + 0.25 * wave) + side * (0.25 * wave);
   double baseAngle = random.NextDouble() * Math.PI * 2;
   for (int bIdx = 0; bIdx < 2; bIdx++) {
    double angle = baseAngle + bIdx * 2.1 + (random.NextDouble() - 0.5) * 0.5;
    double bend = 0.30 + random.NextDouble() * 0.58;
    double bh = height * (0.68 + random.NextDouble() * 0.62);
    AddGpuBladeRibbon(verts, idx, pt, normal, axis, side, angle, bh, width, bend, wind, tint, i * 2 + bIdx);
   }
  }
  uint bladeIndices = (uint)idx.Count - startIdx;
  if (bladeIndices > 0) batches.Add(new D3D11PbrEngine.DrawBatch { StartIndex = startIdx, IndexCount = bladeIndices, TextureSrv = IntPtr.Zero, PbrSrv = IntPtr.Zero, IsGround = false });
 }

 internal static void LightingColors(RenderSettings settings, out Color sunC, out Color skyTop, out Color skyBot) {
  if (settings.Lighting == "Golden") {
   sunC = Color.FromRgb(255, 188, 120); skyTop = Color.FromRgb(32, 52, 102); skyBot = Color.FromRgb(245, 156, 96);
  } else if (settings.Lighting == "Studio") {
   sunC = Color.FromRgb(255, 248, 236); skyTop = Color.FromRgb(56, 64, 74); skyBot = Color.FromRgb(132, 140, 148);
  } else if (settings.Lighting == "Overcast") {
   sunC = Color.FromRgb(190, 198, 208); skyTop = Color.FromRgb(115, 128, 142); skyBot = Color.FromRgb(196, 204, 210);
  } else if (settings.Lighting == "Night") {
   sunC = Color.FromRgb(130, 165, 235); skyTop = Color.FromRgb(8, 14, 32); skyBot = Color.FromRgb(36, 54, 92);
  } else {
   sunC = Color.FromRgb(255, 244, 224); skyTop = Color.FromRgb(42, 102, 196); skyBot = Color.FromRgb(218, 234, 246);
  }
 }

 byte[] previewPixels;
 bool restorePreviewSize;
 bool disposed;

 public void ApplyCameraAndEnvironment(CameraFrame cam, RenderSettings settings) {
  ApplyCameraAndEnvironment(cam,settings,false);
 }

 public void ApplyCameraAndEnvironment(CameraFrame cam, RenderSettings settings, bool navigating) {
  if (!IsGpuAvailable || !Monitor.TryEnter(renderGate)) return;
  try {
   lastCam = new CameraFrame { Target=cam.Target, Yaw=cam.Yaw, Pitch=cam.Pitch, Width=cam.Width, FieldOfView=cam.FieldOfView, Perspective=cam.Perspective, TwoPointPerspective=cam.TwoPointPerspective };
   lastSettings = settings;
   restorePreviewSize = navigating;
   StartPreview(navigating);
  } finally { Monitor.Exit(renderGate); }
 }

 void StartPreview(bool navigating) {
  EnsureScene(lastSettings);
  int longest = IsHardwareGpu ? (navigating ? 864 : 1600) : (navigating ? 384 : 720);
  double width=Math.Max(1,ActualWidth), height=Math.Max(1,ActualHeight);
  double scale=Math.Min(1,longest/Math.Max(width,height));
  int w=Math.Max(1,(int)Math.Round(width*scale)), h=Math.Max(1,(int)Math.Round(height*scale));
  DrawSample(w,h,lastCam,lastSettings,0,16,true);
  engine.AddSample(true);
  accumSamples=1;
  engine.ResolveSamples(1,false,0);
  PresentPreview(w,h);
 }

 void PresentPreview(int w,int h) {
  previewPixels=engine.ReadFrame(previewPixels);
  if(targetBmp==null || targetBmp.PixelWidth!=w || targetBmp.PixelHeight!=h) {
   targetBmp=new WriteableBitmap(w,h,96,96,PixelFormats.Bgra32,null);
   display.Source=targetBmp;
  }
  targetBmp.WritePixels(new Int32Rect(0,0,w,h),previewPixels,w*4,0);
 }

 public bool StepProgressive() {
  if (!IsGpuAvailable || lastCam==null || targetBmp==null || !Monitor.TryEnter(renderGate)) return false;
  try {
   if(restorePreviewSize || accumSamples==0) {
    restorePreviewSize=false;
    StartPreview(false);
    return true;
   }
   if(accumSamples>=16)return false;
   int w=targetBmp.PixelWidth,h=targetBmp.PixelHeight;
   DrawSample(w,h,lastCam,lastSettings,accumSamples,16,false);
   engine.AddSample(false);
   engine.ResolveSamples(++accumSamples,false,0);
   PresentPreview(w,h);
   return true;
  } finally { Monitor.Exit(renderGate); }
 }

 void DrawSample(int w,int h,CameraFrame cam,RenderSettings settings,int index,int count,bool centered) {
  double az=settings.SunAzimuth*Math.PI/180,el=settings.SunElevation*Math.PI/180;
  Vector3D sun=new Vector3D(Math.Cos(az)*Math.Cos(el),Math.Sin(az)*Math.Cos(el),Math.Sin(el));
  Vector3D lens=new Vector3D();
  float jx=0,jy=0;
  if(!centered) {
   jx=(float)(Halton(index+1,2)-0.5); jy=(float)(Halton(index+1,3)-0.5);
   double angle=(index+0.5)*2.39996322972865, radius=Math.Sqrt((index+0.5)/count);
   double x=Math.Cos(angle)*radius, y=Math.Sin(angle)*radius;
   Vector3D u=Vector3D.CrossProduct(sun,Math.Abs(sun.Z)<0.9?new Vector3D(0,0,1):new Vector3D(0,1,0)); u.Normalize();
   var probe=LightProbe.For(settings.Lighting);
   double sourceAngle=probe!=null?probe.KeyRadius:settings.Lighting=="Overcast"?.10:.012;
   sun += (u*x+Vector3D.CrossProduct(sun,u)*y)*(settings.SunSoftness*sourceAngle);
   sun.Normalize();
   if(cam.Perspective && settings.Aperture>0)
    lens=(cam.Right*x+cam.Up*y)*(settings.Aperture*cam.Distance);
  }
  Color sunColor,skyTop,skyBottom;
  LightingColors(settings,out sunColor,out skyTop,out skyBottom);
  engine.DrawScene(w,h,cam,settings,sceneCenter,sceneSize,groundZ,sun,sunColor,skyTop,skyBottom,jx,jy,centered?0:index+1,(float)settings.SunSoftness,lens);
 }

 static double Halton(int index,int radix) {
  double weight=1,result=0;
  while(index>0) { weight/=radix; result+=weight*(index%radix); index/=radix; }
  return result;
 }

 void CheckCapture(int w,int h) {
  if(!IsGpuAvailable || lastCam==null)throw new InvalidOperationException("Direct3D preview is unavailable.");
  if(w<1 || h<1 || w>16384 || h>16384)throw new ArgumentOutOfRangeException("Invalid image dimensions.");
 }

 BitmapSource CapturePixels(int w,int h) {
  var image=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,engine.ReadFrame(),w*4);
  image.Freeze();
  return image;
 }

 public BitmapSource CaptureGpuFrame(int width,int height) {
  lock(renderGate) {
   CheckCapture(width,height);
   EnsureScene(lastSettings);
   accumSamples=0;
   DrawSample(width,height,lastCam,lastSettings,0,1,true);
   engine.AddSample(true);engine.ResolveSamples(1,false,0);
   return CapturePixels(width,height);
  }
 }

 public BitmapSource CaptureGpuUltraFrame(int width,int height,int samples,RenderSettings settings,CancellationToken token,Action<int> onProgress) {
  lock(renderGate) {
   token.ThrowIfCancellationRequested();
   CheckCapture(width,height);
   EnsureScene(settings);
   accumSamples=0;
   int count=Math.Max(4,Math.Min(256,samples));
   try {
    for(int s=0;s<count;s++) {
     token.ThrowIfCancellationRequested();
     DrawSample(width,height,lastCam,settings,s,count,false);
     engine.AddSample(s==0);
     if((s+1)%8==0 && s+1<count) {
      engine.WaitForSamples(token);
      if(onProgress!=null)onProgress((s+1)*100/count);
     }
    }
    token.ThrowIfCancellationRequested();
    engine.ResolveSamples(count,settings.Denoise,settings.Bloom);
    var image=CapturePixels(width,height);
    token.ThrowIfCancellationRequested();
    if(onProgress!=null)onProgress(100);
    return image;
   } finally { accumSamples=0; }
  }
 }

 public void Dispose() {
  lock(renderGate) {
   disposed=true;
   engine.Dispose();
   accumSamples=0; lastStateKey=null; previewPixels=null; targetBmp=null; display.Source=null;
  }
 }
}
}
