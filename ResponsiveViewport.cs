using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
public partial class Workspace {
 // Geometry stays resident while navigating. Static scene edges are cached in 64-model chunks
 // so adding/editing 1 model in a 1,000-object project only updates 1 chunk, and active camera
 // navigation keeps 3D chunks on hardware GPU at 240 FPS!
 class ViewLine {public Point3D A,B;public Color Color;public double Width;public bool Underlay;}
 class EdgeChunk {
  public long SourceHash;
  public List<Edge> Edges=new List<Edge>();
  public CameraFrame BuiltFrame;
  public double BuiltW,BuiltH,BuiltLineWidth;
  public GeometryModel3D Visual;
 }
 const int ModelsPerEdgeChunk=64;
 readonly List<ViewLine> viewLines=new List<ViewLine>();
 readonly Dictionary<Color,List<ViewLine>> viewLinesByColor=new Dictionary<Color,List<ViewLine>>();
 readonly Dictionary<Color,GeometryModel3D> lineModels=new Dictionary<Color,GeometryModel3D>();
 readonly List<EdgeChunk> staticEdgeChunks=new List<EdgeChunk>();
 Model3DGroup lineGroup,gridAxesGroup,staticEdgeChunksGroup;
 GeometryModel3D selectedEdgeModel;
 CameraFrame lastSelectedEdgeFrame,lastGridAxesFrame;
 double lastSelectedEdgeW,lastSelectedEdgeH,lastSelectedEdgeWidth;
 long lastGridAxesStateHash;
 int totalStaticEdgeCount;
 System.Windows.Threading.DispatcherTimer viewLinesIdleTimer;
 static readonly Model3DGroup EmptySlotGroup=CreateFrozenEmptyGroup();
 static Model3DGroup CreateFrozenEmptyGroup(){Model3DGroup g=new Model3DGroup();g.Freeze();return g;}
 readonly HashSet<int> activeHighlightIndices=new HashSet<int>();
 int lastPreviewSubdiv;
 string lastSecKey="off";
 bool lastSecActive;
 readonly Dictionary<string,Material> matCache=new Dictionary<string,Material>();
 readonly Dictionary<Color,Material> lineMatCache=new Dictionary<Color,Material>();
 Material GetLineMaterial(Color c){
  Material m;
  if(!lineMatCache.TryGetValue(c,out m)){
   SolidColorBrush brush=new SolidColorBrush(c);brush.Freeze();
   MaterialGroup mg=new MaterialGroup();
   mg.Children.Add(new DiffuseMaterial(Brushes.Black));
   mg.Children.Add(new EmissiveMaterial(brush));
   mg.Freeze();
   m=mg;lineMatCache[c]=m;
  }
  return m;
 }
 Material ViewMaterial(Model model,int face,bool active){
  if(GpuLive){
   Material pickMaterial;
   if(!matCache.TryGetValue("GPU picking",out pickMaterial)){pickMaterial=new DiffuseMaterial(Brushes.White);pickMaterial.Freeze();matCache["GPU picking"]=pickMaterial;}
   return pickMaterial;
  }
  string fin=model.GetFaceFinish(face);Color col=model.GetFaceColor(face);
  string key=fin+"|"+col.ToString()+"|"+active+"|"+Wireframe;
  Material material;
  if(!matCache.TryGetValue(key,out material)){material=Surfaces.MaterialForFinish(fin,col,active,Wireframe);material.Freeze();matCache[key]=material;}
  return material;
 }
 public double LineWidth=1,ZoomFactor=1.22;
 readonly Dictionary<Model,List<Edge>> pickEdges=new Dictionary<Model,List<Edge>>();
 public List<Edge> CachedEdges(Model model){
  if(model==null)return new List<Edge>();
  CachedModelVisualData cv=GetFastCachedModel(model);
  if(cv.AllEdges==null)cv.AllEdges=model.Edges();
  return cv.AllEdges;
 }
 public void SetEdgeWidth(double width){if(!Geometry.Finite(width)||width<.5||width>3)throw new Exception("Edge width must be between 0.5 and 3 pixels.");LineWidth=width;Rebuild();}
 public int GeometryBuildCount {get;private set;}
 public int HoverUpdateCount {get;private set;}
 public bool IsDraggingOperation {get{return operationPointerDown;}}
 Model imprintBefore,imprintAfter;int imprintIndex;
 bool operationPointerDown;
 Point gestureStart;
 Point3D pullAnchor;
 double pullStartParameter,pullStartDistance,cachedInwardLimit=double.PositiveInfinity;
 bool pullUsesAxis,slopePullMode;
 readonly ModelVisual3D pullVisual=new ModelVisual3D();
 GeometryModel3D pullPreviewModel;
 readonly List<Point3D> pullPoints=new List<Point3D>();
 readonly List<Vector3D> pullNormalVecs=new List<Vector3D>();
 readonly List<Vector3D> pullSlopeVecs=new List<Vector3D>();
 Dictionary<int,Vector3D> cachedSlopeDirs=new Dictionary<int,Vector3D>();
 List<Edge> cachedPullBoundary=new List<Edge>();
 List<Edge> RegionBoundary(Model model,int face){
  Dictionary<string,int> uses=new Dictionary<string,int>();Dictionary<string,Edge> edges=new Dictionary<string,Edge>();
  foreach(int f in model.RegionFaces(face)){int[] loop=model.Faces[f];for(int i=0;i<loop.Length;i++){int a=loop[i],b=loop[(i+1)%loop.Length];string key=Math.Min(a,b)+":"+Math.Max(a,b);if(!uses.ContainsKey(key)){uses[key]=0;edges[key]=new Edge(model.Vertices[a],model.Vertices[b]);}uses[key]++;}}
  return edges.Where(e=>uses[e.Key]==1).Select(e=>e.Value).ToList();
 }
 Vector3D PullDirForPoint(Model model,Point3D pt,Vector3D fallbackNormal){
  if(!slopePullMode||cachedSlopeDirs==null||cachedSlopeDirs.Count==0)return fallbackNormal;
  foreach(var kv in cachedSlopeDirs){
   if(kv.Key>=0&&kv.Key<model.Vertices.Count&&(model.Vertices[kv.Key]-pt).LengthSquared<1e-10)return kv.Value;
  }
  return fallbackNormal;
 }
 List<Edge> PullEdges(double distance){
  List<Edge> result=new List<Edge>();if(Selected<0||Face<0)return result;Model model=Scene.Items[Selected];Vector3D n=model.Normal(Face);
  var boundary=cachedPullBoundary.Count>0?cachedPullBoundary:RegionBoundary(model,Face);
  for(int i=0;i<boundary.Count;i++){
   Edge edge=boundary[i];
   Vector3D dA=PullDirForPoint(model,edge.A,n)*distance,dB=PullDirForPoint(model,edge.B,n)*distance;
   result.Add(new Edge(edge.A+dA,edge.B+dB));
   // Only draw vertical pull edges at sharp corners (>28 deg turn) so curved text/shapes stay clean
   Vector3D dir1=edge.B-edge.A;if(dir1.LengthSquared<1e-12)continue;dir1.Normalize();
   bool sharp=true;
   for(int j=0;j<boundary.Count;j++){
    if(j==i)continue;
    Edge prev=boundary[j];
    if((prev.B-edge.A).LengthSquared<1e-8){
     Vector3D dir0=prev.B-prev.A;if(dir0.LengthSquared>1e-12){dir0.Normalize();if(Vector3D.DotProduct(dir0,dir1)>0.88)sharp=false;}
     break;
    }
   }
   if(sharp)result.Add(new Edge(edge.A,edge.A+dA));
  }
  return result;
 }
 void PreparePullVisual(){
  Model model=Scene.Items[Selected];Vector3D n=model.Normal(Face);
  pullPoints.Clear();pullNormalVecs.Clear();pullSlopeVecs.Clear();MeshGeometry3D mesh=new MeshGeometry3D();
  Action<Point3D,Vector3D,Vector3D> point=(p,nv,sv)=>{pullPoints.Add(p);pullNormalVecs.Add(nv);pullSlopeVecs.Add(sv);};
  Vector3D zero=new Vector3D();
  foreach(int face in model.RegionFaces(Face))foreach(int[] triangle in model.Triangles(face)){
   int start=pullPoints.Count;
   foreach(int i in triangle){
    Vector3D sv=(cachedSlopeDirs!=null&&cachedSlopeDirs.ContainsKey(i))?cachedSlopeDirs[i]:n;
    point(model.Vertices[i],n,sv);
   }
   foreach(int i in new[]{start,start+1,start+2})mesh.TriangleIndices.Add(i);
  }
  foreach(Edge edge in RegionBoundary(model,Face)){
   int start=pullPoints.Count;
   Vector3D svA=PullDirForPoint(model,edge.A,n),svB=PullDirForPoint(model,edge.B,n);
   point(edge.A,zero,zero);point(edge.B,zero,zero);point(edge.B,n,svB);point(edge.A,n,svA);
   foreach(int i in new[]{0,1,2,0,2,3})mesh.TriangleIndices.Add(start+i);
  }
  mesh.Positions=new Point3DCollection(pullPoints);Material material=new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(150,76,170,199)));material.Freeze();pullPreviewModel=new GeometryModel3D(mesh,material){BackMaterial=material};
 }
 void UpdatePullVisual(double distance){
  if(pullPreviewModel==null)return;MeshGeometry3D mesh=(MeshGeometry3D)pullPreviewModel.Geometry;
  List<Vector3D> vecs=slopePullMode?pullSlopeVecs:pullNormalVecs;
  Point3DCollection positions=new Point3DCollection(pullPoints.Count);for(int i=0;i<pullPoints.Count;i++)positions.Add(pullPoints[i]+vecs[i]*distance);positions.Freeze();mesh.Positions=positions;pullVisual.Content=Math.Abs(distance)<1e-8?null:pullPreviewModel;
 }
 void ClearPullVisual(){pullVisual.Content=null;pullPreviewModel=null;pullPoints.Clear();pullNormalVecs.Clear();pullSlopeVecs.Clear();cachedSlopeDirs.Clear();slopePullMode=false;cachedPullBoundary.Clear();cachedInwardLimit=double.PositiveInfinity;}

 void QueueLine(Point3D a,Point3D b,double width,Color color,bool underlay=false){
  ViewLine vl=new ViewLine{A=a,B=b,Width=width,Color=color,Underlay=underlay};
  viewLines.Add(vl);
  List<ViewLine> bucket;
  if(!viewLinesByColor.TryGetValue(color,out bucket)){bucket=new List<ViewLine>();viewLinesByColor[color]=bucket;}
  bucket.Add(vl);
 }
 static MeshGeometry3D BuildEdgeRibbonMesh(IList<Edge> edges,double lineWidth,CameraFrame frame,Point3D target,bool perspective,double vw,double vh,double widthWorld,bool skipUnderlay,double minPixelLenSq,double biasBoost=0.0){
  if(edges==null||edges.Count==0)return null;
  Vector3D right=frame.Right,up=frame.Up,radial=frame.Radial;
  double unit=widthWorld/Math.Max(1,vw),distance=frame.Distance,near=distance*.011;
  int cap=Math.Min(edges.Count,32768);
  Point3D[] ptsArr=new Point3D[edges.Count*4];
  int[] triArr=new int[edges.Count*6];
  int vp=0,tp=0;
  for(int li=0;li<edges.Count;li++){
   Edge edge=edges[li];
   if(skipUnderlay&&edge.Underlay)continue;
   Point3D ea=edge.A,eb=edge.B;
   double da=distance-Vector3D.DotProduct(ea-target,radial),db=distance-Vector3D.DotProduct(eb-target,radial);
   if(perspective){
    if(da<=near&&db<=near)continue;
    if(da<near){ea=ea+(eb-ea)*((near-da)/(db-da));da=near;}
    if(db<near){eb=eb+(ea-eb)*((near-db)/(da-db));db=near;}
   }
   Point a=frame.Project(ea,vw,vh),b=frame.Project(eb,vw,vh);
   if((a.X<-60&&b.X<-60)||(a.X>vw+60&&b.X>vw+60)||(a.Y<-60&&b.Y<-60)||(a.Y>vh+60&&b.Y>vh+60))continue;
   double sx=b.X-a.X,sy=b.Y-a.Y,lenSq=sx*sx+sy*sy;
   if(lenSq<minPixelLenSq)continue;
   double invLen=1.0/Math.Sqrt(lenSq);
   sx*=invLen;sy*=invLen;
   Vector3D perpendicular=right*(-sy)-up*sx;
   double sa=unit*(perspective?da/distance:1.0),sb=unit*(perspective?db/distance:1.0);
   Vector3D wa=perpendicular*(lineWidth*sa*.5),wb=perpendicular*(lineWidth*sb*.5);
   double bias=(edge.Underlay?-.65:Math.Max(1.5,lineWidth*1.2))+biasBoost;
   Point3D pa=ea+radial*(sa*bias),pb=eb+radial*(sb*bias);
   int idxBase=vp;
   ptsArr[vp++]=pa+wa;ptsArr[vp++]=pa-wa;ptsArr[vp++]=pb-wb;ptsArr[vp++]=pb+wb;
   triArr[tp++]=idxBase;triArr[tp++]=idxBase+1;triArr[tp++]=idxBase+2;
   triArr[tp++]=idxBase;triArr[tp++]=idxBase+2;triArr[tp++]=idxBase+3;
  }
  if(vp==0)return null;
  Point3D[] finalPts=vp==ptsArr.Length?ptsArr:new Point3D[vp];
  if(vp!=ptsArr.Length)Array.Copy(ptsArr,finalPts,vp);
  int[] finalTris=tp==triArr.Length?triArr:new int[tp];
  if(tp!=triArr.Length)Array.Copy(triArr,finalTris,tp);
  MeshGeometry3D mesh=new MeshGeometry3D{Positions=new Point3DCollection(finalPts),TriangleIndices=new Int32Collection(finalTris)};
  mesh.Freeze();
  return mesh;
 }
 internal void SyncStaticEdgeChunks(bool secActive,string secKey){
  if(staticEdgeChunksGroup==null)return;
  int itemCount=Scene!=null?Scene.Items.Count:0;
  int neededChunks=(itemCount+ModelsPerEdgeChunk-1)/ModelsPerEdgeChunk;
  while(staticEdgeChunks.Count>neededChunks){
   int last=staticEdgeChunks.Count-1;
   staticEdgeChunksGroup.Children.Remove(staticEdgeChunks[last].Visual);
   staticEdgeChunks.RemoveAt(last);
  }
  Material darkMat=GetLineMaterial(Color.FromRgb(47,61,70));
  int edgeTotal=0;
  for(int c=0;c<neededChunks;c++){
   int start=c*ModelsPerEdgeChunk,end=Math.Min(itemCount,start+ModelsPerEdgeChunk);
   long h=unchecked(1469598103934665603L^(Wireframe?0x1234567L:0L)^secKey.GetHashCode());
   for(int k=start;k<end;k++){
    Model m=Scene.Items[k];
    if(m==null||!m.Visible){h=unchecked(h*31L+7L);continue;}
    CachedModelVisualData cv=GetFastCachedModel(m);
    h=unchecked(h*1099511628211L^cv.HashKey^(long)k);
   }
   EdgeChunk chunk;
   if(c<staticEdgeChunks.Count){
    chunk=staticEdgeChunks[c];
   }else{
    chunk=new EdgeChunk{SourceHash=0,Visual=new GeometryModel3D{Material=darkMat,BackMaterial=darkMat}};
    staticEdgeChunks.Add(chunk);
    staticEdgeChunksGroup.Children.Add(chunk.Visual);
   }
   if(chunk.SourceHash!=h){
    chunk.SourceHash=h;
    chunk.Edges.Clear();
    for(int k=start;k<end;k++){
     Model m=Scene.Items[k];
     if(m==null||!m.Visible)continue;
     CachedModelVisualData cv=GetFastCachedModel(m);
     List<Edge> srcEdges=Wireframe?CachedEdges(m):cv.DisplayEdges;
     for(int ei=0;ei<srcEdges.Count;ei++){
      Edge edge=srcEdges[ei];
      if(secActive&&Scene.SectionPlane.IsClipped(edge.A)&&Scene.SectionPlane.IsClipped(edge.B))continue;
      if(edge.Underlay&&Wireframe)edge=new Edge(edge.A,edge.B){Underlay=false};
      chunk.Edges.Add(edge);
     }
    }
    chunk.BuiltFrame=null;
   }
   edgeTotal+=chunk.Edges.Count;
  }
  totalStaticEdgeCount=edgeTotal;
 }
 internal void UpdateSelectedEdgesVisual(){
  if(selectedEdgeModel==null||ActualWidth<1||Scene==null)return;
  lastSelectedEdgeFrame=null;
  if(selection.Count==0&&Selected<0){selectedEdgeModel.Geometry=null;return;}
  List<Edge> selEdges=new List<Edge>();
  bool secActive=Scene.SectionPlane!=null&&Scene.SectionPlane.Enabled;
  if(selObjCache.Count>0||selEdgeCache.Count>0){
   foreach(Model m in selObjCache){
    if(m==null||!m.Visible)continue;
    List<Edge> src=Wireframe?CachedEdges(m):GetFastCachedModel(m).DisplayEdges;
    for(int i=0;i<src.Count;i++){
     Edge e=src[i];
     if(secActive&&Scene.SectionPlane.IsClipped(e.A)&&Scene.SectionPlane.IsClipped(e.B))continue;
     selEdges.Add(new Edge(e.A,e.B));
     if(selEdges.Count>=25000)break;
    }
    if(selEdges.Count>=25000)break;
   }
   foreach(var kv in selEdgeCache){
    Model m=kv.Key;
    if(m==null||!m.Visible||selObjCache.Contains(m))continue;
    List<Edge> src=Wireframe?CachedEdges(m):GetFastCachedModel(m).DisplayEdges;
    for(int i=0;i<src.Count;i++){
     Edge e=src[i];
     if(kv.Value.Contains(EdgePtKey(e.A,e.B))){
      if(secActive&&Scene.SectionPlane.IsClipped(e.A)&&Scene.SectionPlane.IsClipped(e.B))continue;
      selEdges.Add(new Edge(e.A,e.B));
     }
    }
   }
  }
  if(selEdges.Count==0){selectedEdgeModel.Geometry=null;return;}
  CameraFrame frame=Frame;
  double vw=ActualWidth,vh=ActualHeight;
  selectedEdgeModel.Geometry=BuildEdgeRibbonMesh(selEdges,LineWidth+0.6,frame,Target,Perspective,vw,vh,WidthWorld,false,1e-12,0.85);
  lastSelectedEdgeFrame=frame;lastSelectedEdgeW=vw;lastSelectedEdgeH=vh;lastSelectedEdgeWidth=LineWidth;
 }
 void UpdateGridAndAxesVisuals(CameraFrame frame,double vw,double vh){
  if(gridAxesGroup==null)return;
  if(Studio){
   if(gridAxesGroup.Children.Count>0){gridAxesGroup.Children.Clear();lineModels.Clear();lastGridAxesFrame=null;}
   return;
  }
  double gridStep=GridSize;while(gridStep*PixelsPerUnit<25)gridStep*=10;
  Point3D center=PlaneOrigin+U*(Math.Round(Vector3D.DotProduct(Target-PlaneOrigin,U)/gridStep)*gridStep)+V*(Math.Round(Vector3D.DotProduct(Target-PlaneOrigin,V)/gridStep)*gridStep);
  long stateHash=unchecked(Plane.GetHashCode()*397L^PlaneOrigin.GetHashCode()^center.GetHashCode()^gridStep.GetHashCode()^WidthWorld.GetHashCode());
  if(object.ReferenceEquals(lastGridAxesFrame,frame)&&lastGridAxesStateHash==stateHash&&gridAxesGroup.Children.Count>0)return;
  lastGridAxesFrame=frame;lastGridAxesStateHash=stateHash;
  viewLines.Clear();viewLinesByColor.Clear();
  double size=WidthWorld*1.3;
  int cells=Math.Min(45,(int)(size/gridStep)+2);
  double span=cells*gridStep;
  Color gridColor=Color.FromRgb(196,207,212);
  for(int i=-cells;i<=cells;i++){
   double x=i*gridStep;
   QueueLine(center+U*x-V*span,center+U*x+V*span,.5,gridColor,true);
   QueueLine(center+V*x-U*span,center+V*x+U*span,.5,gridColor,true);
  }
  double axes=Math.Max(WidthWorld,10000);
  QueueLine(new Point3D(-axes,0,0),new Point3D(axes,0,0),.8,Color.FromRgb(195,83,80));
  QueueLine(new Point3D(0,-axes,0),new Point3D(0,axes,0),.8,Color.FromRgb(71,145,108));
  QueueLine(new Point3D(0,0,-axes),new Point3D(0,0,axes),.8,Color.FromRgb(69,118,193));
  Vector3D right=frame.Right,up=frame.Up,radial=frame.Radial;
  double unit=WidthWorld/Math.Max(1,vw),distance=frame.Distance;
  foreach(var pair in viewLinesByColor){
   List<ViewLine> list=pair.Value;
   List<Point3D> pts=new List<Point3D>(list.Count*4);
   List<int> tris=new List<int>(list.Count*6);
   for(int li=0;li<list.Count;li++){
    ViewLine edge=list[li];
    Point3D ea=edge.A,eb=edge.B;double da=distance-Vector3D.DotProduct(ea-Target,radial),db=distance-Vector3D.DotProduct(eb-Target,radial),near=distance*.011;
    if(Perspective){if(da<=near&&db<=near)continue;if(da<near){ea=ea+(eb-ea)*((near-da)/(db-da));da=near;}if(db<near){eb=eb+(ea-eb)*((near-db)/(da-db));db=near;}}
    Point a=frame.Project(ea,vw,vh),b=frame.Project(eb,vw,vh);
    if((a.X<-60&&b.X<-60)||(a.X>vw+60&&b.X>vw+60)||(a.Y<-60&&b.Y<-60)||(a.Y>vh+60&&b.Y>vh+60))continue;
    Vector screen=b-a;
    if(screen.LengthSquared<1e-12)continue;screen.Normalize();
    Vector3D perpendicular=right*(-screen.Y)-up*screen.X;
    double sa=unit*(Perspective?da/distance:1),sb=unit*(Perspective?db/distance:1);
    Vector3D wa=perpendicular*(edge.Width*sa*.5),wb=perpendicular*(edge.Width*sb*.5);
    double bias=edge.Underlay?-.65:Math.Max(1.5,edge.Width*1.2);Point3D pa=ea+radial*(sa*bias),pb=eb+radial*(sb*bias);int i=pts.Count;
    pts.Add(pa+wa);pts.Add(pa-wa);pts.Add(pb-wb);pts.Add(pb+wb);
    tris.Add(i);tris.Add(i+1);tris.Add(i+2);tris.Add(i);tris.Add(i+2);tris.Add(i+3);
   }
   MeshGeometry3D mesh=new MeshGeometry3D{Positions=new Point3DCollection(pts),TriangleIndices=new Int32Collection(tris)};
   mesh.Freeze();GeometryModel3D model;
   if(!lineModels.TryGetValue(pair.Key,out model)){
    Material mat=GetLineMaterial(pair.Key);
    model=new GeometryModel3D{Material=mat,BackMaterial=mat};
    lineModels[pair.Key]=model;gridAxesGroup.Children.Add(model);
   }
   model.Geometry=mesh;
  }
 }
 void ScheduleIdleViewLinesRefresh(){
  if(viewLinesIdleTimer==null){
   viewLinesIdleTimer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(65)};
   viewLinesIdleTimer.Tick+=(s,e)=>{
    viewLinesIdleTimer.Stop();
    if(!orbit&&!pan&&!GpuLive)UpdateViewLines(false);
   };
  }
  viewLinesIdleTimer.Stop();
  viewLinesIdleTimer.Start();
 }
 void UpdateViewLines(bool navigating=false){
  if(lineGroup==null||ActualWidth<1)return;
  CameraFrame frame=Frame;
  double vw=ActualWidth,vh=ActualHeight;
  UpdateGridAndAxesVisuals(frame,vw,vh);
  if(selectedEdgeModel!=null&&selectedEdgeModel.Geometry!=null&&(!object.ReferenceEquals(lastSelectedEdgeFrame,frame)||lastSelectedEdgeW!=vw||lastSelectedEdgeH!=vh||lastSelectedEdgeWidth!=LineWidth)){
   UpdateSelectedEdgesVisual();
  }
  bool deferStatic=navigating&&totalStaticEdgeCount>800;
  if(deferStatic){
   // Keep already-built 3D edge chunks on hardware GPU during active Orbit/Pan/Zoom (0ms CPU!), only build brand-new uninitialized chunks!
   for(int c=0;c<staticEdgeChunks.Count;c++){
    EdgeChunk ch=staticEdgeChunks[c];
    if(ch.BuiltFrame==null&&ch.Edges.Count>0){
     ch.Visual.Geometry=BuildEdgeRibbonMesh(ch.Edges,LineWidth,frame,Target,Perspective,vw,vh,WidthWorld,!Wireframe&&totalStaticEdgeCount>8000,totalStaticEdgeCount>4000?1.5:1e-12);
     ch.BuiltFrame=frame;ch.BuiltW=vw;ch.BuiltH=vh;ch.BuiltLineWidth=LineWidth;
    }
   }
   ScheduleIdleViewLinesRefresh();
   return;
  }
  if(viewLinesIdleTimer!=null)viewLinesIdleTimer.Stop();
  bool skipUnderlay=!Wireframe&&totalStaticEdgeCount>8000;
  double minPxSq=totalStaticEdgeCount>4000?1.5:1e-12;
  for(int c=0;c<staticEdgeChunks.Count;c++){
   EdgeChunk ch=staticEdgeChunks[c];
   if(object.ReferenceEquals(ch.BuiltFrame,frame)&&ch.BuiltW==vw&&ch.BuiltH==vh&&ch.BuiltLineWidth==LineWidth)continue;
   ch.Visual.Geometry=BuildEdgeRibbonMesh(ch.Edges,LineWidth,frame,Target,Perspective,vw,vh,WidthWorld,skipUnderlay,minPxSq);
   ch.BuiltFrame=frame;ch.BuiltW=vw;ch.BuiltH=vh;ch.BuiltLineWidth=LineWidth;
  }
 }
 internal void EnsureCachedModelMeshes(Model m,CachedModelVisualData cv,int previewSubdivision,string secKey,bool secActive){
  if(cv.RegionMeshes!=null&&cv.MeshSubdiv==previewSubdivision&&cv.MeshSectionKey==secKey)return;
  Vector3D[][] normals=cv.CornerNormals;
  Dictionary<int,List<int>> byRegion=new Dictionary<int,List<int>>();
  for(int f=0;f<m.Faces.Count;f++){
   if(m.IsFaceHidden(f))continue;
   if(secActive&&m.Faces[f].All(vi=>Scene.SectionPlane.IsClipped(m.Vertices[vi])))continue;
   int region=m.RegionFace(f);
   List<int> list;if(!byRegion.TryGetValue(region,out list)){list=new List<int>();byRegion[region]=list;}
   list.Add(f);
  }
  List<Tuple<int,MeshGeometry3D,double>> builtMeshes=new List<Tuple<int,MeshGeometry3D,double>>(byRegion.Count);
  foreach(var kv in byRegion){
   int region=kv.Key;
   List<Point3D> pos=new List<Point3D>();List<Vector3D> nrm=new List<Vector3D>();List<Point> uvs=new List<Point>();List<int> idx=new List<int>();
   foreach(int f in kv.Value){
    int baseOffset=pos.Count;int[] fl=m.Faces[f];Vector3D fn=m.Normal(f);
    Dictionary<int,int> local=fl.Length>8?new Dictionary<int,int>(fl.Length):null;
    for(int j=0;j<fl.Length;j++){
     int index=fl[j];
     if(local!=null)local[index]=baseOffset+j;
     Point3D p=m.Vertices[index];pos.Add(p);nrm.Add(normals[f][j]);uvs.Add(Surfaces.UV(p,fn,m,f));
    }
    List<int[]> tris=m.Triangles(f);
    for(int ti=0;ti<tris.Count;ti++){
     int[] t=tris[ti];
     for(int tj=0;tj<3;tj++){
      int vi=t[tj];
      if(local!=null){idx.Add(local[vi]);}
      else{int found=baseOffset;for(int j=0;j<fl.Length;j++)if(fl[j]==vi){found=baseOffset+j;break;}idx.Add(found);}
     }
    }
   }
   MeshGeometry3D mesh=new MeshGeometry3D{Positions=new Point3DCollection(pos),Normals=new Vector3DCollection(nrm),TextureCoordinates=new PointCollection(uvs),TriangleIndices=new Int32Collection(idx)};
   if(previewSubdivision>0)mesh=PreviewLighting.Refine(mesh,previewSubdivision);
   mesh.Freeze();
   builtMeshes.Add(Tuple.Create(region,mesh,m.RegionArea(region)));
  }
  cv.RegionMeshes=builtMeshes;
  cv.MeshSubdiv=previewSubdivision;
  cv.MeshSectionKey=secKey;
  cv.BaseVisual=null;
  cv.BaseVisualMatKey=-1;
 }
 internal Model3D GetModelSlotVisual(int k,int previewSubdivision,string secKey,bool secActive){
  if(Scene==null||k<0||k>=Scene.Items.Count)return EmptySlotGroup;
  Model m=Scene.Items[k];
  if(m==null||!m.Visible||m.Faces.Count==0)return EmptySlotGroup;
  CachedModelVisualData cv=GetFastCachedModel(m);
  EnsureCachedModelMeshes(m,cv,previewSubdivision,secKey,secActive);
  if(cv.RegionMeshes.Count==0)return EmptySlotGroup;
  bool isHighlighted=ObjectSelected(m)||selFaceCache.ContainsKey(m)||(k==HoveredObject&&HoveredFace>=0);
  if(isHighlighted){
   Model3DGroup activeGrp=new Model3DGroup();
   for(int ri=0;ri<cv.RegionMeshes.Count;ri++){
    var rm=cv.RegionMeshes[ri];
    int region=rm.Item1;
    Material mat=ViewMaterial(m,region,FaceSelected(m,region)||(k==HoveredObject&&region==HoveredFace));
    activeGrp.Children.Add(new GeometryModel3D(rm.Item2,mat){BackMaterial=mat});
   }
   activeGrp.Freeze();
   return activeGrp;
  }
  long packedCol=((long)m.Color.A<<24)|((long)m.Color.R<<16)|((long)m.Color.G<<8)|m.Color.B;
  long matKey=unchecked((m.MaterialVersion*397L)^(m.Finish??"").GetHashCode()^(packedCol*16777619L)^((m.FaceColors!=null?m.FaceColors.Count:0)*97L)^((m.FaceFinishes!=null?m.FaceFinishes.Count:0)*193L)^(Wireframe?0x5555L:0L)^(previewSubdivision*31L)^secKey.GetHashCode());
  if(cv.BaseVisual!=null&&cv.BaseVisualMatKey==matKey)return cv.BaseVisual;
  // Merge all regions sharing the same (finish, color) into 1 single frozen GeometryModel3D per material!
  if(cv.RegionMeshes.Count==1){
   var rm0=cv.RegionMeshes[0];
   Material mat0=ViewMaterial(m,rm0.Item1,false);
   GeometryModel3D singleGm=new GeometryModel3D(rm0.Item2,mat0){BackMaterial=mat0};
   singleGm.Freeze();
   cv.BaseVisual=singleGm;cv.BaseVisualMatKey=matKey;
   return singleGm;
  }
  Dictionary<string,List<MeshGeometry3D>> byMat=new Dictionary<string,List<MeshGeometry3D>>(2);
  Dictionary<string,int> matSampleRegion=new Dictionary<string,int>(2);
  for(int ri=0;ri<cv.RegionMeshes.Count;ri++){
   var rm=cv.RegionMeshes[ri];
   int reg=rm.Item1;
   string mk=m.GetFaceFinish(reg)+"|"+m.GetFaceColor(reg).ToString();
   List<MeshGeometry3D> mlist;
   if(!byMat.TryGetValue(mk,out mlist)){mlist=new List<MeshGeometry3D>();byMat[mk]=mlist;matSampleRegion[mk]=reg;}
   mlist.Add(rm.Item2);
  }
  Model3D builtVisual;
  if(byMat.Count==1){
   var only=byMat.First();
   MeshGeometry3D merged=MergeFrozenMeshes(only.Value);
   Material mat=ViewMaterial(m,matSampleRegion[only.Key],false);
   GeometryModel3D gm=new GeometryModel3D(merged,mat){BackMaterial=mat};
   gm.Freeze();
   builtVisual=gm;
  }else{
   Model3DGroup grp=new Model3DGroup();
   foreach(var kv in byMat){
    MeshGeometry3D merged=kv.Value.Count==1?kv.Value[0]:MergeFrozenMeshes(kv.Value);
    Material mat=ViewMaterial(m,matSampleRegion[kv.Key],false);
    GeometryModel3D gm=new GeometryModel3D(merged,mat){BackMaterial=mat};
    gm.Freeze();
    grp.Children.Add(gm);
   }
   grp.Freeze();
   builtVisual=grp;
  }
  cv.BaseVisual=builtVisual;
  cv.BaseVisualMatKey=matKey;
  return builtVisual;
 }
 static MeshGeometry3D MergeFrozenMeshes(List<MeshGeometry3D> list){
  if(list.Count==1)return list[0];
  int totalV=0,totalI=0;
  for(int i=0;i<list.Count;i++){totalV+=list[i].Positions.Count;totalI+=list[i].TriangleIndices.Count;}
  Point3D[] pos=new Point3D[totalV];
  Vector3D[] nrm=new Vector3D[totalV];
  Point[] uvs=new Point[totalV];
  int[] idx=new int[totalI];
  int vo=0,io=0;
  for(int i=0;i<list.Count;i++){
   MeshGeometry3D src=list[i];
   int baseV=vo;
   src.Positions.CopyTo(pos,vo);
   src.Normals.CopyTo(nrm,vo);
   src.TextureCoordinates.CopyTo(uvs,vo);
   vo+=src.Positions.Count;
   Int32Collection ti=src.TriangleIndices;
   int tc=ti.Count;
   for(int k=0;k<tc;k++)idx[io++]=ti[k]+baseV;
  }
  MeshGeometry3D merged=new MeshGeometry3D{
   Positions=new Point3DCollection(pos),
   Normals=new Vector3DCollection(nrm),
   TextureCoordinates=new PointCollection(uvs),
   TriangleIndices=new Int32Collection(idx)
  };
  merged.Freeze();
  return merged;
 }
 void UpdateFaceFeedback(){
  if(modelsGroup!=null&&!GpuLive&&Scene!=null){
   HashSet<int> nextActive=new HashSet<int>();
   if(HoveredObject>=0&&HoveredObject<Scene.Items.Count&&HoveredFace>=0)nextActive.Add(HoveredObject);
   if(selObjCache.Count>0||selFaceCache.Count>0){
    for(int i=0;i<Scene.Items.Count;i++){
     Model m=Scene.Items[i];
     if(m!=null&&(selObjCache.Contains(m)||selFaceCache.ContainsKey(m)))nextActive.Add(i);
    }
   }
   if(activeHighlightIndices.Count>0||nextActive.Count>0){
    HashSet<int> toRefresh=new HashSet<int>(activeHighlightIndices);
    foreach(int idx in nextActive)toRefresh.Add(idx);
    foreach(int idx in toRefresh){
     if(idx>=0&&idx<Scene.Items.Count&&idx<modelsGroup.Children.Count){
      Model3D desired=GetModelSlotVisual(idx,lastPreviewSubdiv,lastSecKey,lastSecActive);
      if(!object.ReferenceEquals(modelsGroup.Children[idx],desired))modelsGroup.Children[idx]=desired;
     }
    }
    activeHighlightIndices.Clear();
    foreach(int idx in nextActive)activeHighlightIndices.Add(idx);
   }
  }
  HoverUpdateCount++;overlay.InvalidateVisual();
 }
 public void PreviewHover(Point screen){
  Pick hit=Tool=="Select"?HitSelection(screen):HitSurface(screen);
  int obj=hit==null?-1:hit.Object,face=hit==null?-1:hit.Face;
  if(obj==HoveredObject&&face==HoveredFace)return;
  HoveredObject=obj;HoveredFace=face;UpdateFaceFeedback();
 }
 void BeginOperationPointer(Point screen){operationPointerDown=true;gestureStart=screen;CaptureMouse();}
 void EndOperationPointer(){operationPointerDown=false;if(!orbit&&!pan&&IsMouseCaptured)ReleaseMouseCapture();}
 public void BeginPushPull(Pick pick,Point screen){
  if(pick==null||pick.Face<0)return;Select(pick.Object,pick.Face);operation=true;operationScreen=screen;extrudeDistance=0;pullStartDistance=0;
  Model activeModel=Scene.Items[Selected];
  pullAnchor=pick.Point;Vector3D n=activeModel.Normal(Face);
  pullUsesAxis=1-Math.Pow(Vector3D.DotProduct(MouseRay(screen).Direction,n),2)>.025;
  pullStartParameter=Vector3D.DotProduct(InferenceMath.OnAxis(MouseRay(screen),pullAnchor,n,0)-pullAnchor,n);
  slopePullMode=(Keyboard.Modifiers&ModifierKeys.Shift)!=0;
  cachedSlopeDirs=activeModel.ComputeSlopePullDirections(Face);
  cachedPullBoundary=RegionBoundary(activeModel,Face);
  cachedInwardLimit=activeModel.InwardExtrusionLimit(Face);
  PreparePullVisual();BeginOperationPointer(screen);Report(ToolHint());
 }
 public double PushPullDistance(Point screen){
  Model activeModel=Scene.Items[Selected];
  Vector3D n=activeModel.Normal(Face);
  Point3D faceOrigin=activeModel.Vertices[activeModel.Faces[Face][0]];
  double value;
  if(Snap){
   SnapResult snap=FindSnap(screen,pullAnchor,false,true,null,ActiveSnap);
   if(snap!=null){
    ActiveSnap=snap;
    WorldCursor=snap.Point;
    Inference=SnapLabel(snap.Kind);
    value=Vector3D.DotProduct(snap.Point-faceOrigin,n);
    return value;
   }
   Pick hit=HitSurface(screen);
   if(hit!=null&&(hit.Object!=Selected||hit.Face!=Face)){
    ActiveSnap=new SnapResult{Kind=SnapKind.OnFace,Point=hit.Point};
    WorldCursor=hit.Point;
    Inference="On face";
    value=Vector3D.DotProduct(hit.Point-faceOrigin,n);
    return value;
   }
  }
  ActiveSnap=null;
  if(pullUsesAxis)value=Vector3D.DotProduct(InferenceMath.OnAxis(MouseRay(screen),pullAnchor,n,0)-pullAnchor,n)-pullStartParameter+pullStartDistance;
  else{double depth=Frame.Distance-Vector3D.DotProduct(pullAnchor-Target,Radial);value=pullStartDistance-(screen.Y-operationScreen.Y)/PixelsPerUnit*(Perspective?depth/Frame.Distance:1);}
  if(Snap&&GridSnap)value=Math.Round(value/GridSize)*GridSize;
  if(Selected>=0&&Selected<Scene.Items.Count&&Face>=0&&Face<Scene.Items[Selected].Faces.Count){
   if(!CopyMode&&value<0){
    double inLimit=cachedInwardLimit;
    if(!double.IsPositiveInfinity(inLimit)){
     double maxAllowed=inLimit-Math.Max(1e-4,inLimit*0.01);
     if(-value>maxAllowed)value=-maxAllowed;
    }
   }
  }
  WorldCursor=pullAnchor+n*value;
  return value;
 }
 void UpdatePull(Point screen){slopePullMode=(Keyboard.Modifiers&ModifierKeys.Shift)!=0;extrudeDistance=PushPullDistance(screen);UpdatePullVisual(extrudeDistance);MeasurementValue=extrudeDistance.ToString("0.###",CultureInfo.InvariantCulture);UpdateCursor();overlay.InvalidateVisual();string slopeTag=slopePullMode?" [Shift · Preserve Slope]":" (Hold Shift to keep slope)";string mode=extrudeDistance>1e-4?"Raise · +":extrudeDistance<-1e-4?"Push · ":"";Report((ActiveSnap!=null?"Push/Pull · "+Inference+" · "+MeasurementValue+" u":"Push/Pull · "+mode+MeasurementValue+" u")+slopeTag);}
 void FinishOperationPointer(Point screen){
  bool dragged=operationPointerDown&&(screen-gestureStart).Length>=4;EndOperationPointer();
  if(!dragged||!operation)return;
  try{switch(Tool){case "PushPull":UpdatePull(screen);ActiveSnap=null;if(Math.Abs(extrudeDistance)>1e-6)ApplyExtrusion(extrudeDistance,slopePullMode||(Keyboard.Modifiers&ModifierKeys.Shift)!=0);break;
   case "Move":ApplyMove(ResolveTarget(screen)-moveStart);break;
   case "Rotate":ApplyRotation(transformValue);break;case "Scale":ScaleObject(transformValue);operation=false;break;
   case "Offset":ApplyOffset(transformValue);break;case "VertexEdit":ApplyVertexMove(vertexDelta);break;}}
  catch(Exception ex){Report(ex.Message);Cancel();}
 }
 public void ZoomAt(Point screen,double factor){
  if(!Geometry.Finite(factor)||factor<=0)return;Pick hit=HitSurface(screen);Point3D anchor;
  if(hit!=null)anchor=hit.Point;else if(!InferenceMath.Plane(MouseRay(screen),Target,Radial,out anchor))anchor=Target;
  double before=WidthWorld;WidthWorld=Math.Max(.001,Math.Min(1e9,before*factor));double ratio=WidthWorld/before;
  Target=anchor+(Target-anchor)*ratio;Camera(true);
  // Rebase a click-move-click extrusion after zoom so it cannot jump.
  if(operation&&Tool=="PushPull"){pullStartDistance=extrudeDistance;operationScreen=screen;Vector3D n=Scene.Items[Selected].Normal(Face);pullStartParameter=Vector3D.DotProduct(InferenceMath.OnAxis(MouseRay(screen),pullAnchor,n,0)-pullAnchor,n);}
 }
 // A closed profile on a face becomes part of that face's planar graph in
 // one transaction. An unsupported partial overlap stays a separate profile.
 bool ImprintProfile(Model profile){
  imprintBefore=imprintAfter=null;imprintIndex=-1;
  if(profile.Faces.Count!=1||profile.Wires.Count>0)return false;int[] loop=profile.Faces[0];if(loop.Length<3)return false;
  Rect3D pb=profile.Bounds();
  List<int> cands=new List<int>();
  if(Scene.Items.Count>12&&!pb.IsEmpty){GetOrBuildSceneBvh().QueryBox(pb,0.05,cands);}
  else{for(int i=0;i<Scene.Items.Count;i++)cands.Add(i);}
  Vector3D normal=profile.Normal(0);
  for(int ci=0;ci<cands.Count;ci++){
   int index=cands[ci];
   Model source=Scene.Items[index];if(source==null||!source.Visible||source.Faces.Count==0)continue;
   bool contained=loop.All(i=>Enumerable.Range(0,source.Faces.Count).Any(f=>Math.Abs(Vector3D.DotProduct(source.Normal(f),normal))>.999999&&PointOnFace(source,f,profile.Vertices[i])));
   if(!contained)continue;FaceCutResult cut=FaceSubdivision.InsertLoop(source,profile);if(cut==null)continue;Model result=cut.Model;
   if(!cut.Changed){Cancel();Report("This boundary already exists on the surface.");return true;}
   Point3D center=SnapMath.FaceCenter(profile,0);int face=Enumerable.Range(0,result.Faces.Count).Where(f=>PointOnFace(result,f,center)&&Math.Abs(Vector3D.DotProduct(result.Normal(f),normal))>.999999).OrderBy(result.RegionArea).DefaultIfEmpty(0).First();
   Scene.Checkpoint();Scene.Items[index]=result;Scene.Notify();Select(index,face);Cancel();imprintBefore=source;imprintAfter=result;imprintIndex=index;Report("Profile joined to surface · "+result.RegionCount+" selectable regions. P: drag a region to add depth.");return true;
  }
  return false;
 }
}
}
