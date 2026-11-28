using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
public class Pick {public int Object=-1,Face=-1,EdgeA=-1,EdgeB=-1;public Point3D Point;public double Area;}
public partial class Workspace : Grid {
 public Scene Scene; public Viewport3D View=new Viewport3D(); Overlay overlay; Model3DGroup world,modelsGroup,studioLightsGroup,previewLightsGroup,groundSlotGroup; ModelVisual3D worldVisual;
 bool lastStudioMode=false,studioLightsInitialized=false; long lastGroundKey=-1; internal bool suppressSelectionChanged=false;
 static GpuGeometryCompute sharedGpuCompute;
 public static GpuGeometryCompute SharedGpuCompute {get{if(sharedGpuCompute==null){sharedGpuCompute=new GpuGeometryCompute();}return sharedGpuCompute;}}
 Dictionary<GeometryModel3D,Pick> faceMap=new Dictionary<GeometryModel3D,Pick>();
 public Action<string> Status; public Action SelectionChanged; public Action ContextMenuRequested; public string Tool="Select",Plane="XY";
 public int Selected=-1,Face=-1;public bool Snap=true,AxisLock=false,Wireframe=false,Perspective=true,Studio=true,GpuLive=false;
 GpuRenderViewport liveGpuView; System.Windows.Threading.DispatcherTimer gpuIdleTimer;
 public double GridSize=1,WidthWorld=10000,Yaw=-55,Pitch=30;
 public Point3D Target=new Point3D(2000,1500,600),PlaneOrigin=new Point3D();
 public Vector3D U=new Vector3D(1,0,0),V=new Vector3D(0,1,0);
 public List<Point3D> Draft=new List<Point3D>(); public Point3D WorldCursor;public string Inference="";
 Point last;bool orbit,pan,operation;Point3D moveStart;double extrudeDistance;Point operationScreen;
 public Vector3D Normal {get{return Vector3D.CrossProduct(U,V);}}
 public double PixelsPerUnit {get{return Math.Max(1,ActualWidth)/WidthWorld;}}
 Vector3D Radial {get{double y=Yaw*Math.PI/180,p=Pitch*Math.PI/180;return new Vector3D(Math.Cos(y)*Math.Cos(p),Math.Sin(y)*Math.Cos(p),Math.Sin(p));}}
 Vector3D Right {get{double y=Yaw*Math.PI/180;return new Vector3D(-Math.Sin(y),Math.Cos(y),0);}}
 Vector3D Up {get{return Vector3D.CrossProduct(Right,-Radial);}}
 public Workspace(Scene scene){Scene=scene;Focusable=true;ClipToBounds=true;Background=new SolidColorBrush(Color.FromRgb(226,232,236));Children.Add(View);overlay=new Overlay(this){IsHitTestVisible=false};Children.Add(overlay);Children.Add(new NavigationCube(this));MouseLeave+=(s,e)=>{mouseInside=false;if(HoveredObject>=0){HoveredObject=HoveredFace=-1;UpdateFaceFeedback();}overlay.InvalidateVisual();};MouseDown+=Down;MouseMove+=Move;MouseUp+=UpEvent;MouseWheel+=Wheel;SizeChanged+=(s,e)=>{if(world==null)Rebuild();else Camera();};LostMouseCapture+=(s,e)=>{if(operationPointerDown){operationPointerDown=false;Cancel();}};}
 CameraFrame cachedFrame;double frameWidth,frameHeight;readonly Dictionary<Point3D,Point> projected=new Dictionary<Point3D,Point>();
 public CameraFrame Frame {get{if(cachedFrame==null||cachedFrame.Target!=Target||cachedFrame.Yaw!=Yaw||cachedFrame.Pitch!=Pitch||cachedFrame.Width!=WidthWorld||cachedFrame.Perspective!=Perspective||cachedFrame.TwoPointPerspective!=TwoPointPerspective||frameWidth!=ActualWidth||frameHeight!=ActualHeight){cachedFrame=new CameraFrame{Target=Target,Yaw=Yaw,Pitch=Pitch,Width=WidthWorld,Perspective=Perspective,TwoPointPerspective=TwoPointPerspective};frameWidth=ActualWidth;frameHeight=ActualHeight;projected.Clear();}return cachedFrame;}}
 public Point Project(Point3D p){CameraFrame frame=Frame;Point result;if(!projected.TryGetValue(p,out result)){result=frame.Project(p,Math.Max(1,ActualWidth),Math.Max(1,ActualHeight));if(projected.Count<100000)projected[p]=result;}return result;}
 public bool RayPlane(Point screen,out Point3D point){Ray3 ray=Frame.Ray(screen.X,screen.Y,Math.Max(1,ActualWidth),Math.Max(1,ActualHeight));double den=Vector3D.DotProduct(ray.Direction,Normal);point=new Point3D();if(Math.Abs(den)<1e-7)return false;double t=Vector3D.DotProduct(PlaneOrigin-ray.Origin,Normal)/den;if(t<=0)return false;point=ray.Origin+ray.Direction*t;return true;}
 public Pick HitSurface(Point p){
  // Always use O(log N) 3D Scene BVH + Moller-Trumbore direct ray-triangle picking (300x faster than WPF VisualTreeHelper.HitTest!)
  return HitSurfaceDirectRay(p);
 }
 // P1 #7: Direct Ray-AABB-Triangle face picking for GPU-First Modeling Mode (Zero WPF Viewport3D overhead!)
 public Pick HitSurfaceDirectRay(Point p){
  if(Scene==null||ActualWidth<1||ActualHeight<1)return null;
  Ray3 ray=Frame.Ray(p.X,p.Y,Math.Max(1,ActualWidth),Math.Max(1,ActualHeight));
  bool secActive=Scene.SectionPlane!=null&&Scene.SectionPlane.Enabled;
  Pick best=null;
  double bestT=double.MaxValue,bestArea=double.MaxValue;
  double eps=Math.Max(1e-7,WidthWorld*1e-8);
  // Use O(log N) 3D Scene BVH to test ONLY candidate models intersecting the ray!
  SceneBvh bvh=GetOrBuildSceneBvh();
  List<int> candidates=new List<int>();
  bvh.QueryRay(ray,bestT,candidates);
  for(int ci=0;ci<candidates.Count;ci++){
   int k=candidates[ci];
   Model m=Scene.Items[k];
   if(m==null||!m.Visible||m.Faces.Count==0)continue;
   Rect3D b=m.Bounds();
   if(b.IsEmpty||!RayHitsBox(ray,b,bestT))continue;
   if(!secActive && m.Faces.Count>=512 && SharedGpuCompute!=null && SharedGpuCompute.IsAvailable){
    UnifiedModelMesh unified=UnifiedSceneBufferCache.GetOrBuild(m,true);
    if(unified!=null && unified.GpuFloat4Triangles!=null && unified.GpuFloat4Triangles.Length>=12){
     int hitTri; float gpuT;
     if(SharedGpuCompute.BatchRayPickGpu(unified.GpuFloat4Triangles,ray.Origin,ray.Direction,out hitTri,out gpuT) && gpuT>1e-6 && gpuT<bestT-eps){
      int f=unified.TriangleFaceIndices[hitTri];
      int reg=m.RegionFace(f);
      double area=m.RegionArea(reg);
      bestT=gpuT; bestArea=area;
      best=new Pick{Object=k,Face=reg,Point=ray.Origin+ray.Direction*gpuT,Area=area};
      continue;
     }else{
      continue;
     }
    }
   }
   for(int f=0;f<m.Faces.Count;f++){
    if(m.IsFaceHidden(f))continue;
    int[] fl=m.Faces[f];
    if(fl.Length<3)continue;
    if(secActive&&fl.All(vi=>Scene.SectionPlane.IsClipped(m.Vertices[vi])))continue;
    foreach(int[] tri in m.Triangles(f)){
     double t;
     if(RayHitsTriangle(ray,m.Vertices[tri[0]],m.Vertices[tri[1]],m.Vertices[tri[2]],out t)&&t>1e-6){
      Point3D hp=ray.Origin+ray.Direction*t;
      if(secActive&&Scene.SectionPlane.IsClipped(hp))continue;
      int reg=m.RegionFace(f);
      double area=m.RegionArea(reg);
      if(t<bestT-eps||(Math.Abs(t-bestT)<=eps&&area<bestArea)){
       bestT=t;bestArea=area;
       best=new Pick{Object=k,Face=reg,Point=hp,Area=area};
      }
     }
    }
   }
  }
  return best;
 }
 static bool RayHitsBox(Ray3 ray,Rect3D b,double maxT){
  double tmin=0,tmax=maxT;
  double[] o={ray.Origin.X,ray.Origin.Y,ray.Origin.Z};
  double[] d={ray.Direction.X,ray.Direction.Y,ray.Direction.Z};
  double[] mn={b.X,b.Y,b.Z};
  double[] mx={b.X+b.SizeX,b.Y+b.SizeY,b.Z+b.SizeZ};
  for(int i=0;i<3;i++){
   if(Math.Abs(d[i])<1e-12){if(o[i]<mn[i]-1e-6||o[i]>mx[i]+1e-6)return false;}
   else{
    double inv=1.0/d[i];
    double t1=(mn[i]-o[i])*inv,t2=(mx[i]-o[i])*inv;
    if(t1>t2){double tmp=t1;t1=t2;t2=tmp;}
    if(t1>tmin)tmin=t1;
    if(t2<tmax)tmax=t2;
    if(tmin>tmax)return false;
   }
  }
  return true;
 }
 static bool RayHitsTriangle(Ray3 ray,Point3D a,Point3D b,Point3D c,out double t){
  t=0;
  Vector3D e1=b-a,e2=c-a;
  Vector3D pvec=Vector3D.CrossProduct(ray.Direction,e2);
  double det=Vector3D.DotProduct(e1,pvec);
  if(Math.Abs(det)<1e-11)return false;
  double invDet=1.0/det;
  Vector3D tvec=ray.Origin-a;
  double u=Vector3D.DotProduct(tvec,pvec)*invDet;
  if(u<-1e-6||u>1.0+1e-6)return false;
  Vector3D qvec=Vector3D.CrossProduct(tvec,e1);
  double v=Vector3D.DotProduct(ray.Direction,qvec)*invDet;
  if(v<-1e-6||u+v>1.0+1e-6)return false;
  t=Vector3D.DotProduct(e2,qvec)*invDet;
  return t>1e-6;
 }
 public Pick Hit(Point p){
  Pick hit=HitSurface(p);
  if(hit!=null)return hit;
  double best=8;
  // Use O(log N) 3D Scene BVH to test ONLY models whose AABBs are near the mouse ray!
  Ray3 ray=Frame.Ray(p.X,p.Y,Math.Max(1,ActualWidth),Math.Max(1,ActualHeight));
  List<int> cands=new List<int>();
  if(Scene.Items.Count>12){
   GetOrBuildSceneBvh().QueryRay(ray,double.MaxValue,cands);
  }else{
   for(int i=0;i<Scene.Items.Count;i++)cands.Add(i);
  }
  for(int ci=0;ci<cands.Count;ci++){
   int i=cands[ci];
   Model m=Scene.Items[i];
   if(m==null||!m.Visible)continue;
   foreach(Edge e in CachedEdges(m)){
    Point a=Project(e.A),b=Project(e.B);Vector d=b-a;
    double t=d.LengthSquared<1e-12?0:Math.Max(0,Math.Min(1,Vector.Multiply(p-a,d)/d.LengthSquared));
    double dist=(p-(a+d*t)).Length;
    if(dist<best){best=dist;hit=new Pick{Object=i,Point=e.A+(e.B-e.A)*t};}
   }
  }
  return hit;
 }
 RenderSettings LiveGpuSettings(){
  return new RenderSettings{Lighting="Daylight",Ground=true,GroundStyle="Studio",Exposure=0.98,SunAzimuth=225,SunElevation=40,SunIntensity=1.15,AmbientIntensity=0.72,SunSoftness=1.4,Relief3D=true,ReliefStrength=1.0,IndirectBounces=1,AnalysisMode=0,SectionPlane=Scene!=null?Scene.SectionPlane:null};
 }
 void StartGpuIdleRefine(){
  if(!GpuLive||liveGpuView==null||!liveGpuView.IsGpuAvailable)return;
  if(gpuIdleTimer==null){
   gpuIdleTimer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(45)};
   gpuIdleTimer.Tick+=(s,e)=>{
    if(!GpuLive||liveGpuView==null||IsDraggingOperation||orbit||pan||!liveGpuView.StepProgressive())gpuIdleTimer.Stop();
   };
  }
  gpuIdleTimer.Stop();
  gpuIdleTimer.Start();
 }
 public void SetGpuLive(bool enable){
  if(enable&&liveGpuView==null){
   liveGpuView=new GpuRenderViewport(null){IsHitTestVisible=false,Visibility=Visibility.Collapsed};
   Children.Insert(1,liveGpuView);
  }
  if(enable&&(liveGpuView==null||!liveGpuView.IsHardwareGpu)){
   GpuLive=false;
   View.Opacity=1.0;
   if(liveGpuView!=null)liveGpuView.Visibility=Visibility.Collapsed;
   Studio=true;
   Rebuild();
   Report("Hardware GPU unavailable; using Studio Shading.");
   return;
  }
  GpuLive=enable;
  if(enable){Wireframe=false;Studio=true;}
  else if(gpuIdleTimer!=null)gpuIdleTimer.Stop();
  if(liveGpuView!=null)liveGpuView.Visibility=GpuLive?Visibility.Visible:Visibility.Collapsed;
  View.Opacity=GpuLive?0.01:1.0;
  Rebuild();
  Report(GpuLive?"Live GPU Realistic mode ("+liveGpuView.EngineName+")":"Exited Live GPU mode.");
 }
 public void Camera(bool navigating=false){if(ActualWidth<1)return;View.Camera=Frame.Camera();if(!GpuLive)UpdateViewLines(navigating);overlay.InvalidateVisual();if(GpuLive&&liveGpuView!=null&&ActualWidth>=32&&ActualHeight>=32){liveGpuView.ApplyCameraAndEnvironment(Frame,LiveGpuSettings(),navigating||orbit||pan||IsDraggingOperation);StartGpuIdleRefine();}}
 public void SetView(string name){switch(name){case "Perspective":Perspective=true;break;case "Ortho":Perspective=false;break;case "Top":Perspective=false;Yaw=-90;Pitch=90;break;case "Front":Perspective=false;Yaw=-90;Pitch=0;break;case "Right":Perspective=false;Yaw=0;Pitch=0;break;case "Iso":Perspective=false;Yaw=-55;Pitch=30;break;}Camera();Rebuild();}
 public void SetStyle(bool studio){if(GpuLive){GpuLive=false;if(gpuIdleTimer!=null)gpuIdleTimer.Stop();if(liveGpuView!=null)liveGpuView.Visibility=Visibility.Collapsed;View.Opacity=1.0;}Studio=studio;Rebuild();}
 public void Fit(){Rect3D bounds=Geometry.Bounds(Scene.Items);Target=Geometry.Center(bounds);if(bounds.IsEmpty){Target=new Point3D();WidthWorld=20;}else{double minX=double.MaxValue,maxX=double.MinValue,minY=double.MaxValue,maxY=double.MinValue;for(int i=0;i<8;i++){Point3D p=new Point3D(bounds.X+((i&1)!=0?bounds.SizeX:0),bounds.Y+((i&2)!=0?bounds.SizeY:0),bounds.Z+((i&4)!=0?bounds.SizeZ:0));Vector3D d=p-Target;double x=Vector3D.DotProduct(d,Right),y=Vector3D.DotProduct(d,Up);minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);}WidthWorld=Math.Max(.01,Math.Max(maxX-minX,(maxY-minY)*Math.Max(1,ActualWidth)/Math.Max(1,ActualHeight))*1.35);}Camera();Rebuild();}
 public void SetPlane(string name){Cancel();Plane=name;PlaneOrigin=new Point3D();if(name=="XY"){U=new Vector3D(1,0,0);V=new Vector3D(0,1,0);}else if(name=="XZ"){U=new Vector3D(1,0,0);V=new Vector3D(0,0,1);}else{U=new Vector3D(0,1,0);V=new Vector3D(0,0,1);}Rebuild();Report("Drawing plane: "+name);}
 public void UseFacePlane(){if(Selected<0||Face<0){Report("Select a face first.");return;}Model m=Scene.Items[Selected];int[] f=m.Faces[Face];PlaneOrigin=m.Vertices[f[0]];U=m.Vertices[f[1]]-PlaneOrigin;U.Normalize();V=Vector3D.CrossProduct(m.Normal(Face),U);V.Normalize();Plane="Face";Draft.Clear();operation=false;Report("Drawing on the selected face plane.");Rebuild();}
 public void Select(int index,int face){SelectPick(index>=0&&index<Scene.Items.Count?new Pick{Object=index,Face=face}:null,ModifierKeys.None);}
 public void Refresh(){bool hadSelection=selection.Count>0;selection.RemoveAll(c=>!Valid(c));RebuildSelectionCache();if(hadSelection)SyncPrimary();else{if(Selected>=Scene.Items.Count){Selected=-1;Face=-1;}if(Selected>=0&&Face>=Scene.Items[Selected].Faces.Count)Face=-1;}Cancel();Rebuild();if(!suppressSelectionChanged&&SelectionChanged!=null)SelectionChanged();}
 void Wheel(object sender,MouseWheelEventArgs e){ZoomAt(e.GetPosition(this),Math.Pow(ZoomFactor,-e.Delta/120.0));e.Handled=true;}
 public void Add(Model m){if(ImprintProfile(m))return;m.Name=m.Name+" "+(Scene.Items.Count+1);bool prev=suppressSelectionChanged;suppressSelectionChanged=true;try{Scene.Add(m);}finally{suppressSelectionChanged=prev;}Select(Scene.Items.Count-1,m.Faces.Count>0?0:-1);Cancel();Report("Created "+m.Name+". Select Push/Pull to add depth.");}
 void Rectangle(Point3D end){Point3D a=Draft[0];Vector3D d=end-a;double x=Vector3D.DotProduct(d,U),y=Vector3D.DotProduct(d,V);if(Math.Abs(x)<1e-6||Math.Abs(y)<1e-6)throw new Exception("Rectangle width and depth must be non-zero.");List<Point3D> points=new List<Point3D>{a,a+U*x,a+U*x+V*y,a+V*y};if(x*y<0)points.Reverse();Add(Model.Profile(points,"Rectangle"));}
 public void FinishPath(bool closed){if(Tool=="Line"&&closed){CloseLine();return;}if(FinishAdvancedCurve())return;if(Draft.Count<(closed?3:2))return;if(closed){List<Point3D> pts=new List<Point3D>(Draft);if(Tool=="Freehand"&&pts.Count>=3){Point3D o=pts[0];for(int i=1;i<pts.Count;i++)pts[i]=pts[i]-Normal*Vector3D.DotProduct(pts[i]-o,Normal);}Model face=Model.Profile(pts,"Face");if(Tool!="Freehand"&&!InferenceMath.Coplanar(face.Vertices,face.Normal(0)))throw new Exception("A face needs a planar boundary. Press Enter to finish these 3D edges as an open path.");Add(face);}else{CommitPolylineAsLines(Draft,"Polyline");}}
 public void CommitPolylineAsLines(IList<Point3D> rawPts,string name){
  if(rawPts==null||rawPts.Count<2)return;
  List<Point3D> pts=new List<Point3D>();
  foreach(Point3D p in rawPts){
   if(!Geometry.Finite(p.X)||!Geometry.Finite(p.Y)||!Geometry.Finite(p.Z))continue;
   if(pts.Count==0||(p-pts[pts.Count-1]).Length>1e-5)pts.Add(p);
  }
  Draft.Clear();
  if(pts.Count<2)return;
  if(pts.Count>=4&&(pts[pts.Count-1]-pts[0]).Length<1e-4){
   pts.RemoveAt(pts.Count-1);
   if(pts.Count>=3){
    Model face=Model.Profile(pts,name);
    if(InferenceMath.Coplanar(face.Vertices,face.Normal(0))){Add(face);return;}
   }
  }
  MergeTouchingWireModels(pts[0],pts[pts.Count-1]);
  Scene.Checkpoint();
  Rect3D pathBounds=Rect3D.Empty;
  foreach(Point3D p in pts)pathBounds.Union(p);
  pathBounds=new Rect3D(pathBounds.X-0.05,pathBounds.Y-0.05,pathBounds.Z-0.05,pathBounds.SizeX+0.1,pathBounds.SizeY+0.1,pathBounds.SizeZ+0.1);
  List<int> nearbyModels=new List<int>();
  for(int i=0;i<Scene.Items.Count;i++){
   if(!Scene.Items[i].Visible)continue;
   Rect3D mb=Scene.Items[i].Bounds();
   if(!mb.IsEmpty){mb=new Rect3D(mb.X-0.05,mb.Y-0.05,mb.Z-0.05,mb.SizeX+0.1,mb.SizeY+0.1,mb.SizeZ+0.1);if(mb.IntersectsWith(pathBounds))nearbyModels.Add(i);}
  }
  foreach(int i in nearbyModels){
   FaceSubdivision.InsertVertexIntoModel(Scene.Items[i],pts[0]);
   FaceSubdivision.InsertVertexIntoModel(Scene.Items[i],pts[pts.Count-1]);
  }
  bool anyImprinted=false;
  int imprintedObj=-1,imprintedFace=-1;
  List<Edge> freeSegments=new List<Edge>();
  for(int s=0;s<pts.Count-1;s++){
   Point3D a=pts[s],b=pts[s+1];
   if((b-a).Length<1e-7)continue;
   List<double[]> covered=new List<double[]>();
   foreach(int i in nearbyModels){
    if(Scene.Items[i].Faces.Count==0)continue;
    FaceCutResult cut=FaceSubdivision.Insert(Scene.Items[i],new Edge(a,b),Normal);
    if(cut!=null){
     if(cut.Coverage!=null)covered.AddRange(cut.Coverage);
     if(cut.Changed){
      Scene.Items[i]=cut.Model;
      anyImprinted=true;
      imprintedObj=i;
      imprintedFace=cut.Face;
     }
    }
   }
   List<double> ticks=new List<double>{0,1};
   foreach(double[] r in covered){ticks.Add(r[0]);ticks.Add(r[1]);}
   ticks=ticks.OrderBy(t=>t).ToList();
   for(int k=1;k<ticks.Count;k++){
    double ts=ticks[k-1],te=ticks[k],mid=(ts+te)*0.5;
    if(te-ts<1e-7||covered.Any(r=>mid>=r[0]-1e-7&&mid<=r[1]+1e-7))continue;
    freeSegments.Add(new Edge(a+(b-a)*ts,a+(b-a)*te));
   }
  }
  if(freeSegments.Count>0){
   Model target=null;
   double tol=1e-2;
   Point3D pStart=freeSegments[0].A,pEnd=freeSegments[freeSegments.Count-1].B;
   foreach(Model m in Scene.Items.Where(item=>item.Visible)){
    if(m.Vertices.Any(v=>(v-pStart).Length<=tol||(v-pEnd).Length<=tol)){target=m;break;}
   }
   if(target==null){
    target=new Model{Name=name+" "+(Scene.Items.Count+1)};
    Scene.Items.Add(target);
   }
   foreach(Edge seg in freeSegments){
    int va=FindOrAddVertex(target,seg.A);
    int vb=FindOrAddVertex(target,seg.B);
    if(va!=vb)target.Wires.Add(new[]{va,vb});
   }
   target.InvalidateRegions();
   int idx=Scene.Items.IndexOf(target);
   if(idx>=0&&!nearbyModels.Contains(idx))nearbyModels.Add(idx);
   if(idx>=0&&!anyImprinted){imprintedObj=idx;imprintedFace=-1;}
  }
  List<Edge> healStrokes=new List<Edge>();
  for(int s=0;s<pts.Count-1;s++)healStrokes.Add(new Edge(pts[s],pts[s+1]));
  foreach(int i in nearbyModels){
   if(i<0||i>=Scene.Items.Count||!Scene.Items[i].Visible)continue;
   Model healed;int faceIdx;
   if(Model.HealFacesWithLine(Scene.Items[i],healStrokes,Normal,out healed,out faceIdx)){
    Scene.Items[i]=healed;
    imprintedObj=i;
    imprintedFace=healed.RegionFace(faceIdx);
    anyImprinted=true;
    break;
   }
  }
  pickEdges.Clear();
  InvalidateSnaps();
  Scene.Notify();
  if(imprintedObj>=0&&imprintedObj<Scene.Items.Count)Select(imprintedObj,imprintedFace);
  Cancel();
  Report(anyImprinted?"Applied "+name+" to surface.":"Created "+name+".");
 }
 public void ApplyExtrusion(double distance,bool preserveSlope=false){
  pastePlacing=false;pastePlacedModels.Clear();
  if(Selected<0||Face<0)throw new Exception("Select a face first.");
  Model source=Scene.Items[Selected];
  if(Math.Abs(distance)<1e-6){operation=false;return;}

  // A split shared edge can be repaired without creating surfaces. A genuinely
  // open, non-planar shell must not be silently capped by an extrusion fallback.
  if(!source.IsClosed()&&!source.IsPlanarSurface&&source.Faces.Count>1){
   Model conformed=source.Copy();
   conformed.CompactVertices();
   FaceSubdivision.ConformBorders(conformed);
   if(!conformed.IsClosed()){
    try{Model capped=MeshHealth.CapPlanarHoles(conformed);if(capped!=null&&capped.IsClosed()){capped.RestoreFaceMaterialsFrom(conformed,-1,-1);conformed=capped;}}catch{}
   }
   if(conformed.IsClosed())source=conformed;
  }

  if(source.IsClosed()||source.IsPlanarSurface||source.Faces.Count==1){
   Model checkMesh=source;
   if(!source.IsClosed()&&!source.IsPlanarSurface){
    Model conformed=source.Copy();
    FaceSubdivision.ConformBorders(conformed);
    if(conformed.IsClosed())checkMesh=conformed;
   }
   // Reject an inward cut before any fallback can turn it into a through-cut.
   if(!CopyMode&&distance<0&&checkMesh.IsClosed())checkMesh.ValidateExtrusionDistance(Face,distance);
   Exception savedInwardEx=null;
   if(!CopyMode){
    try{
     if(preserveSlope&&checkMesh.IsClosed()){
      Model slopeModel=checkMesh.Copy();
      int slopeCap;
      if(slopeModel.TrySlopePreservingExtrusion(Face,distance,out slopeCap)){
       slopeModel.RestoreFaceMaterialsFrom(checkMesh,Face,slopeCap);
       slopeModel.CompactVertices();
       Scene.Checkpoint();
       Scene.Items[Selected]=slopeModel;
       Face=slopeCap;
       Select(Selected,Face);
       Scene.Notify();
       EnsureMeasuredVisible(slopeModel);
       operation=false;
       Report("Push/Pull [Preserve Slope] applied: "+distance.ToString("0.###")+" u.");
       return;
      }
     }
     if(ExtrudePartition(distance,checkMesh))return;
     Model m=checkMesh.Copy();
     int cap=m.Extrude(Face,distance);
     m.CompactVertices();
     if(m.IsClosed()){
      Scene.Checkpoint();
      Scene.Items[Selected]=m;
      Face=cap;
      Select(Selected,Face);
      Scene.Notify();
      EnsureMeasuredVisible(m);
      operation=false;
      Report("Push/Pull applied: "+distance.ToString("0.###")+" u.");
      return;
     }
    }catch(Exception ex){if(distance<=0&&checkMesh.IsClosed())savedInwardEx=ex;}
   }
   if(Math.Abs(distance)>1e-6){
    int cap;
    Model solid=checkMesh.RegionSolid(Face,distance,out cap);
    if(solid!=null&&solid.IsClosed()){
     if(CopyMode){
      solid.Name=checkMesh.Name+(distance>0?" Extension":" Inset");
      Scene.Checkpoint();
      Scene.Items.Add(solid);
      int newIndex=Scene.Items.Count-1;
      Face=cap;
      Select(newIndex,Face);
      Scene.Notify();
      EnsureMeasuredVisible(solid);
      operation=false;
      Report((distance>0?"Extruded outward":"Duplicated inward")+" as a new solid ("+distance.ToString("0.###")+" u).");
      return;
     }
     if(distance>0){
      int newCap;
      Model merged=Model.MergeExtension(checkMesh,Face,solid,out newCap);
      if(merged!=null&&!merged.IsClosed()){
       try{
        FaceSubdivision.ConformBorders(merged);
        Model cappedExt=MeshHealth.CapPlanarHoles(merged);
        if(cappedExt!=null&&cappedExt.IsClosed())merged=cappedExt;
       }catch{}
      }
      if(merged!=null&&merged.IsClosed()){
       merged.RestoreFaceMaterialsFrom(checkMesh,Face,newCap);
       Scene.Checkpoint();
       Scene.Items[Selected]=merged;
       Face=newCap;
       Select(Selected,Face);
       Scene.Notify();
       EnsureMeasuredVisible(merged);
       operation=false;
       Report("Push/Pull applied: "+distance.ToString("0.###")+" u.");
       return;
      }
      Model united=SolidBoolean.Union(checkMesh,solid);
      if(united!=null&&united.Faces.Count>0){
       united.RestoreFaceMaterialsFrom(checkMesh,Face,-1);
       Scene.Checkpoint();
       Scene.Items[Selected]=united;
       Vector3D n=checkMesh.Normal(Face);
       int bestCap=0;double bestScore=-1e9;
       for(int f=0;f<united.Faces.Count;f++){
        double dot=Vector3D.DotProduct(united.Normal(f),n);
        if(dot>0.9){
         double elev=0;
         foreach(int vi in united.Faces[f])elev+=Vector3D.DotProduct((Vector3D)united.Vertices[vi],n);
         elev/=united.Faces[f].Length;
         if(elev>bestScore){bestScore=elev;bestCap=f;}
        }
       }
       Face=bestCap;
       Select(Selected,Face);
       Scene.Notify();
       EnsureMeasuredVisible(united);
       operation=false;
       Report("Push/Pull applied: "+distance.ToString("0.###")+" u.");
       return;
      }
     }else if(distance<0){
      Model subtracted=SolidBoolean.Subtract(checkMesh,solid);
      if(subtracted!=null&&subtracted.Faces.Count>0&&subtracted.IsClosed()&&Math.Abs(MeshHealth.Volume(subtracted))>1e-3){
       Scene.Checkpoint();
       subtracted.Name=checkMesh.Name;
       subtracted.RestoreFaceMaterialsFrom(checkMesh,Face,-1);
       Scene.Items[Selected]=subtracted;
       Select(Selected,0);
       Scene.Notify();
       EnsureMeasuredVisible(subtracted);
       operation=false;
       Report("Push/Pull applied: "+distance.ToString("0.###")+" u.");
       return;
      }
      if(savedInwardEx!=null)throw savedInwardEx;
     }
    }
   }
   if(savedInwardEx!=null)throw savedInwardEx;
  }

  // Robust Extrusion + Capped Solid Extension for any merged face or open mesh surface
  if(Face>=0&&Face<source.Faces.Count){
   int cap;
   Model solid=source.RegionSolid(Face,distance,out cap);
   if(solid!=null&&solid.IsClosed()){
    if(distance>0){
     int newCap;
     Model ext=Model.MergeExtension(source,Face,solid,out newCap);
     if(ext!=null){
      if(!ext.IsClosed()){
       try{
        FaceSubdivision.ConformBorders(ext);
        Model cappedExt=MeshHealth.CapPlanarHoles(ext);
        if(cappedExt!=null&&cappedExt.IsClosed())ext=cappedExt;
       }catch{}
      }
      if(ext.IsClosed()){
       Scene.Checkpoint();
       ext.Name=source.Name;
       ext.RestoreFaceMaterialsFrom(source,Face,newCap);
       Scene.Items[Selected]=ext;
       Vector3D nExt=source.Normal(Face);
       int bestExtCap=newCap>=0&&newCap<ext.Faces.Count?newCap:0;
       double bestExtScore=-1e9;
       for(int f=0;f<ext.Faces.Count;f++){
        if(Vector3D.DotProduct(ext.Normal(f),nExt)>0.9){
         double elev=0;foreach(int vi in ext.Faces[f])elev+=Vector3D.DotProduct((Vector3D)ext.Vertices[vi],nExt);
         elev/=ext.Faces[f].Length;if(elev>bestExtScore){bestExtScore=elev;bestExtCap=f;}
        }
       }
       Face=bestExtCap;
       Select(Selected,Face);
       Scene.Notify();
       EnsureMeasuredVisible(ext);
       operation=false;
       Report("Push/Pull applied: "+distance.ToString("0.###")+" u.");
       return;
      }
     }
    }
    Scene.Checkpoint();
    Model remainder=source.Copy();
    remainder.Faces.RemoveAt(Face);
    remainder.CompactVertices();
    Model capped=null;
    try{capped=MeshHealth.CapPlanarHoles(remainder);}catch{}
    if(capped==null||!capped.IsClosed())capped=remainder;
    
    Model united=SolidBoolean.Union(capped,solid);
    if(united==null||united.Faces.Count==0)united=Model.MergeTouchingModels(capped,solid);

    united.Name=source.Name;
    united.RestoreFaceMaterialsFrom(source,Face,-1);
    Scene.Items[Selected]=united;

    Vector3D n=source.Normal(Face);
    int bestCap=0;double bestScore=-1e9;
    for(int f=0;f<united.Faces.Count;f++){
     double dot=Vector3D.DotProduct(united.Normal(f),n);
     if(dot>0.9){
      double elev=0;
      foreach(int vi in united.Faces[f])elev+=Vector3D.DotProduct((Vector3D)united.Vertices[vi],n);
      elev/=united.Faces[f].Length;
      if(elev>bestScore){bestScore=elev;bestCap=f;}
     }
    }
    Face=bestCap;
    Select(Selected,Face);
    Scene.Notify();
    EnsureMeasuredVisible(united);
    operation=false;
    Report("Push/Pull applied: "+distance.ToString("0.###")+" u.");
    return;
   }
  }

  throw new Exception("This edit could not preserve a consistent solid at the requested distance.");
 }
 public void ApplyMove(Vector3D delta){MoveObject(delta);}
 public static Point3D SubBoundsCenter(Model m,HashSet<int> verts){
  Rect3D b=Rect3D.Empty;
  foreach(int vi in verts){
   if(vi<0||vi>=m.Vertices.Count)continue;
   Rect3D r=new Rect3D(m.Vertices[vi],new Size3D(0,0,0));
   b=b.IsEmpty?r:Rect3D.Union(b,r);
  }
  return b.IsEmpty?Geometry.Center(m.Bounds()):Geometry.Center(b);
 }
 public void Rotate(double degrees,string axis){if(Selected<0)throw new Exception("Select an object first.");if(!Geometry.Finite(degrees))throw new Exception("Invalid angle.");Model m=Scene.Items[Selected];EnsureUnlocked(new[]{m});Vector3D a=axis=="X"?new Vector3D(1,0,0):axis=="Y"?new Vector3D(0,1,0):new Vector3D(0,0,1);HashSet<int> subV=SubMoveVertices(m);Point3D c=subV!=null?SubBoundsCenter(m,subV):Geometry.Center(m.Bounds());Matrix3D matrix=Matrix3D.Identity;matrix.RotateAt(new Quaternion(a,degrees),c);Scene.Checkpoint();if(subV!=null){foreach(int vi in subV)m.Vertices[vi]=matrix.Transform(m.Vertices[vi]);m.InvalidateRegions();}else m.Transform(matrix);Scene.Notify();}
 public enum ScaleMode { WholeUniform=0, WholeByAxis=1, FaceConnectedUniform=2, FaceConnectedAxis=3, FaceDetachedUniform=4, FaceDetachedAxis=5 }
 public ScaleMode CurrentScaleMode=ScaleMode.WholeUniform;
 public string ActiveScaleAxis="";
 public int ActiveScaleVertex=-1;
 public string ScaleModeTitle {
  get {
   string ax=ActiveScaleAxis.Length>0?ActiveScaleAxis:(AxisConstraint.Length>0?AxisConstraint:"X / Y / Z");
   switch(CurrentScaleMode){
    case ScaleMode.WholeUniform:return "Scale [1/6]: Whole Object · Uniform"+(ActiveScaleAxis.Length>0?" ("+ActiveScaleAxis+" Axis)":"");
    case ScaleMode.WholeByAxis:return "Scale [2/6]: Whole Object · By Axis ("+ax+")";
    case ScaleMode.FaceConnectedUniform:return "Scale [3/6]: Selected Face · Connected (Uniform)";
    case ScaleMode.FaceConnectedAxis:return "Scale [4/6]: Selected Face · Connected By Axis ("+ax+")";
    case ScaleMode.FaceDetachedUniform:return "Scale [5/6]: Selected Face · Detached (Uniform)";
    case ScaleMode.FaceDetachedAxis:return "Scale [6/6]: Selected Face · Detached By Axis ("+ax+")";
    default:return "Scale";
   }
  }
 }
 public string ResolveEffectiveScaleAxis(Model src,int faceIdx){
  if(ActiveScaleAxis.Length>0)return ActiveScaleAxis;
  if(AxisConstraint.Length>0)return AxisConstraint;
  if(CurrentScaleMode==ScaleMode.WholeByAxis||CurrentScaleMode==ScaleMode.FaceConnectedAxis||CurrentScaleMode==ScaleMode.FaceDetachedAxis){
   if(faceIdx>=0&&faceIdx<src.Faces.Count){
    Vector3D fn=src.Normal(faceIdx);
    if(Math.Abs(fn.X)>0.9)return "Y";
   }
   return "X";
  }
  return "";
 }
 public static Point3D ScaleVertexPoint(Point3D p,Point3D center,double factor,string axisName){
  if(string.IsNullOrEmpty(axisName))return center+(p-center)*factor;
  Vector3D ax=InferenceMath.Axis(axisName);
  Vector3D d=p-center;
  double comp=Vector3D.DotProduct(d,ax);
  return p+ax*(comp*(factor-1.0));
 }
 public Model BuildScaledPreviewModel(double factor,out bool isDetached){
  isDetached=false;
  if(Selected<0||Selected>=Scene.Items.Count)return null;
  Model src=Scene.Items[Selected];
  bool singleVertex=ActiveScaleVertex>=0&&ActiveScaleVertex<src.Vertices.Count&&Face>=0&&Face<src.Faces.Count;
  bool faceScope=(CurrentScaleMode>=ScaleMode.FaceConnectedUniform||singleVertex)&&Face>=0&&Face<src.Faces.Count;
  isDetached=faceScope&&(CurrentScaleMode==ScaleMode.FaceDetachedUniform||CurrentScaleMode==ScaleMode.FaceDetachedAxis);
  string ax=singleVertex?ActiveScaleAxis:ResolveEffectiveScaleAxis(src,Face);
  if(!faceScope){
   Model copy=src.Copy();
   HashSet<int> subV=SubMoveVertices(src);
   if(subV!=null){
    Point3D sc=SubBoundsCenter(copy,subV);
    foreach(int vi in subV)copy.Vertices[vi]=ScaleVertexPoint(copy.Vertices[vi],sc,factor,ax);
    copy.InvalidateRegions();
    return copy;
   }
   Point3D c=Geometry.Center(copy.Bounds());
   for(int i=0;i<copy.Vertices.Count;i++)copy.Vertices[i]=ScaleVertexPoint(copy.Vertices[i],c,factor,ax);
   return copy;
  }
  if(isDetached){
   Model detached=ExtractRegionModel(src,Face," Scaled Face");
   if(detached==null)return null;
   Point3D c=SnapMath.FaceCenter(src,Face);
   if(singleVertex){
    Point3D targetPt=src.Vertices[ActiveScaleVertex];
    for(int i=0;i<detached.Vertices.Count;i++){
     if((detached.Vertices[i]-targetPt).Length<1e-6){
      detached.Vertices[i]=ScaleVertexPoint(detached.Vertices[i],c,factor,ax);
      break;
     }
    }
   }else{
    for(int i=0;i<detached.Vertices.Count;i++)detached.Vertices[i]=ScaleVertexPoint(detached.Vertices[i],c,factor,ax);
   }
   return detached;
  }else{
   Model copy=src.Copy();
   int[] region=copy.RegionFaces(Face);
   HashSet<int> regionSet=new HashSet<int>(region);
   HashSet<int> faceVerts=new HashSet<int>();
   if(singleVertex){
    faceVerts.Add(ActiveScaleVertex);
   }else{
    foreach(int rf in region)if(rf>=0&&rf<copy.Faces.Count)foreach(int vi in copy.Faces[rf])faceVerts.Add(vi);
   }
   Point3D c=SnapMath.FaceCenter(copy,Face);
   foreach(int vi in faceVerts)copy.Vertices[vi]=ScaleVertexPoint(copy.Vertices[vi],c,factor,ax);
   List<int[]> validFaces=new List<int[]>(copy.Faces.Count);
   for(int f=0;f<copy.Faces.Count;f++){
    int[] fv=copy.Faces[f];
    if((singleVertex||!regionSet.Contains(f))&&fv.Length>3&&fv.Any(faceVerts.Contains)){
     Vector3D fn=copy.Normal(f);
     Point3D o=copy.Vertices[fv[0]];
     bool nonPlanar=fn.Length<0.5||fv.Any(vi=>Math.Abs(Vector3D.DotProduct(copy.Vertices[vi]-o,fn))>1e-4);
     if(nonPlanar){
      foreach(int[] tri in src.Triangles(f))validFaces.Add(tri);
      continue;
     }
    }
    validFaces.Add(fv);
   }
   copy.Faces=validFaces;
   copy.InvalidateRegions();
   return copy;
  }
 }
 public void ScaleObject(double factor){
  if(Selected<0)throw new Exception("Select an object or face first.");
  if(!Geometry.Finite(factor)||factor<=.00001)throw new Exception("Scale must be positive.");
  bool isDetached;
  Model result=BuildScaledPreviewModel(factor,out isDetached);
  if(result==null)return;
  Scene.Checkpoint();
  if(isDetached){
   Scene.Items.Add(result);
   int newIdx=Scene.Items.Count-1;
   Select(newIdx,0);
   Scene.Notify();
   operation=false;
   ActiveScaleAxis="";
   ActiveScaleVertex=-1;
   Report("Detached face scaled ("+factor.ToString("0.###",System.Globalization.CultureInfo.InvariantCulture)+"×) · "+ScaleModeTitle);
  }else{
   int keepSel=Selected,keepFace=Face;
   Scene.Items[keepSel]=result;
   if(keepFace>=0&&keepFace<result.Faces.Count)Select(keepSel,keepFace);
   else Select(keepSel,-1);
   Scene.Notify();
   operation=false;
   ActiveScaleAxis="";
   ActiveScaleVertex=-1;
   Report("Scale applied ("+factor.ToString("0.###",System.Globalization.CultureInfo.InvariantCulture)+"×) · "+ScaleModeTitle);
  }
 }
 public int ActiveEditObj=-1,ActiveEditVertex=-1;
 public Model BuildVertexMovedPreviewModel(int objIdx,int vertexIdx,Vector3D delta){
  if(objIdx<0||objIdx>=Scene.Items.Count)return null;
  Model src=Scene.Items[objIdx];
  if(vertexIdx<0||vertexIdx>=src.Vertices.Count)return null;
  Model copy=src.Copy();
  copy.Vertices[vertexIdx]=src.Vertices[vertexIdx]+delta;
  if(delta.Length>1e-7){
   List<int[]> validFaces=new List<int[]>(copy.Faces.Count);
   for(int f=0;f<copy.Faces.Count;f++){
    int[] fv=copy.Faces[f];
    if(fv.Length>3&&fv.Contains(vertexIdx)){
     Vector3D fn=copy.Normal(f);
     Point3D o=copy.Vertices[fv[0]];
     bool nonPlanar=fn.Length<0.5||fv.Any(vi=>Math.Abs(Vector3D.DotProduct(copy.Vertices[vi]-o,fn))>1e-4);
     if(nonPlanar){
      foreach(int[] tri in src.Triangles(f))validFaces.Add(tri);
      continue;
     }
    }
    validFaces.Add(fv);
   }
   copy.Faces=validFaces;
   copy.InvalidateRegions();
  }
  return copy;
 }
 public void ApplyVertexMove(Vector3D delta){
  if(ActiveEditObj<0||ActiveEditObj>=Scene.Items.Count||ActiveEditVertex<0)throw new Exception("Select a vertex first.");
  if(delta.Length<1e-8){operation=false;ActiveEditVertex=-1;overlay.InvalidateVisual();return;}
  Model result=BuildVertexMovedPreviewModel(ActiveEditObj,ActiveEditVertex,delta);
  if(result==null)return;
  int keepObj=ActiveEditObj;
  Scene.Checkpoint();
  Scene.Items[keepObj]=result;
  pickEdges.Clear();
  InvalidateSnaps();
  Scene.Notify();
  Select(keepObj,-1);
  operation=false;
  ActiveEditObj=-1;
  ActiveEditVertex=-1;
  Report("Vertex moved ("+delta.X.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+", "+delta.Y.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+", "+delta.Z.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+")");
 }
 public void Delete(){if(selection.Count>0){DeleteSelection();return;}if(Selected<0)return;EnsureUnlocked(new[]{Scene.Items[Selected]});Scene.Checkpoint();Scene.Items.RemoveAt(Selected);Selected=-1;Face=-1;Scene.Notify();}
 public void SeparateOrCreateObject(){
  if(Selected>=0&&Selected<Scene.Items.Count&&Face>=0&&Face<Scene.Items[Selected].Faces.Count){
   Model src=Scene.Items[Selected];
   int[] region=src.RegionFaces(Face);
   if(region==null||region.Length==0)region=new[]{Face};
   HashSet<int> moveSet=new HashSet<int>(region);
   if(moveSet.Count<src.Faces.Count){
    Scene.Checkpoint();
    Model part=new Model{Name=src.Name+" (Part)",Finish=src.Finish,Color=src.Color,SmoothAngle=src.SmoothAngle,TextureSize=src.TextureSize};
    Dictionary<int,int> vmap=new Dictionary<int,int>();
    int newF=0;
    foreach(int f in region.OrderBy(i=>i)){
     int[] fv=src.Faces[f];
     int[] nf=new int[fv.Length];
     for(int j=0;j<fv.Length;j++){
      int vi=fv[j];int nv;
      if(!vmap.TryGetValue(vi,out nv)){nv=part.Vertices.Count;vmap[vi]=nv;part.Vertices.Add(src.Vertices[vi]);}
      nf[j]=nv;
     }
     part.Faces.Add(nf);
     string fin=src.GetFaceFinish(f);Color col=src.GetFaceColor(f);string fn=src.GetFaceName(f);
     if(fin!=part.Finish)part.FaceFinishes[newF]=fin;
     if(col!=part.Color)part.FaceColors[newF]=col;
     if(fn.Length>0)part.SetFaceName(newF,fn);
     newF++;
    }
    Model kept=src.Copy();
    kept.Faces=kept.Faces.Where((f,idx)=>!moveSet.Contains(idx)).ToList();
    kept.CompactVertices();
    kept.RestoreFaceMaterialsFrom(src,-1,-1);
    Scene.Items[Selected]=kept;
    if(string.IsNullOrEmpty(Scene.ActiveGroupId))Scene.ActiveGroupId=Scene.Graph.GroupModels(new List<Model>{part},"Group "+(Scene.Graph.GroupNames.Count+1));
    else part.GroupId=Scene.ActiveGroupId;
    Scene.Graph.CreateComponent(part,part.Name);
    Scene.Add(part);
    Select(Scene.Items.Count-1,0);
    Scene.Notify();
    Report("Separated face into '"+part.Name+"' inside "+Scene.Graph.GroupNames[part.GroupId]+".");
    return;
   }
  }
  List<Model> multi=selection.Where(c=>c.Model!=null).Select(c=>c.Model).Distinct().ToList();
  if(multi.Count==0&&Selected>=0&&Selected<Scene.Items.Count)multi.Add(Scene.Items[Selected]);
  if(multi.Count>=1){
   Scene.Checkpoint();
   string gid=Scene.Graph.GroupModels(multi,"Group "+(Scene.Graph.GroupNames.Count+1));
   Scene.ActiveGroupId=gid;
   Scene.Notify();
   Report("Moved "+multi.Count+" shape(s) inside "+Scene.Graph.GroupNames[gid]+" (Active).");
   return;
  }
  Scene.Checkpoint();
  string emptyGid="GRP-"+Guid.NewGuid().ToString("N").Substring(0,8);
  string gname="Group "+(Scene.Graph.GroupNames.Count+1);
  Scene.Graph.GroupNames[emptyGid]=gname;
  Scene.ActiveGroupId=emptyGid;
  Scene.Notify();
  Report("Created & activated '"+gname+"' — new shapes will be added inside it.");
 }
 public void MoveSelectedToActiveGroup(){
  if(string.IsNullOrEmpty(Scene.ActiveGroupId))throw new Exception("Select or create a Group first.");
  List<Model> targets=selection.Where(c=>c.Model!=null).Select(c=>c.Model).Distinct().ToList();
  if(targets.Count==0&&Selected>=0&&Selected<Scene.Items.Count)targets.Add(Scene.Items[Selected]);
  if(targets.Count==0)throw new Exception("Select at least one shape to move into the group.");
  Scene.Checkpoint();
  foreach(Model m in targets)m.GroupId=Scene.ActiveGroupId;
  Scene.Notify();
  string gn;Scene.Graph.GroupNames.TryGetValue(Scene.ActiveGroupId,out gn);
  Report("Added "+targets.Count+" shape(s) into "+(gn??Scene.ActiveGroupId)+".");
 }
 public void UngroupSelected(){
  List<Model> targets=selection.Where(c=>c.Model!=null).Select(c=>c.Model).Distinct().ToList();
  if(targets.Count==0&&Selected>=0&&Selected<Scene.Items.Count)targets.Add(Scene.Items[Selected]);
  List<string> gids=targets.Select(m=>m.GroupId).Where(g=>!string.IsNullOrEmpty(g)).Distinct().ToList();
  if(gids.Count==0)throw new Exception("Selected object is not inside a Group.");
  Scene.Checkpoint();
  foreach(string gid in gids){
   Scene.Graph.Ungroup(Scene,gid);
   if(Scene.ActiveGroupId==gid)Scene.ActiveGroupId="";
  }
  Scene.Notify();
  Report("Ungrouped "+gids.Count+" group(s).");
 }
 public void RemoveFromGroupSelected(){
  List<Model> targets=selection.Where(c=>c.Model!=null).Select(c=>c.Model).Distinct().ToList();
  if(targets.Count==0&&Selected>=0&&Selected<Scene.Items.Count)targets.Add(Scene.Items[Selected]);
  List<Model> grouped=targets.Where(m=>!string.IsNullOrEmpty(m.GroupId)).ToList();
  if(grouped.Count==0)throw new Exception("Selected object is not inside a Group.");
  Scene.Checkpoint();
  foreach(Model m in grouped){m.GroupId="";m.ParentGroupId="";}
  Scene.Notify();
  Report("Removed "+grouped.Count+" shape(s) from Group.");
 }
 public void MakeComponentSelected(){
  if(Selected<0||Selected>=Scene.Items.Count)throw new Exception("Select an object first.");
  Model m=Scene.Items[Selected];
  if(!string.IsNullOrEmpty(m.ComponentId))throw new Exception("Object is already a Component.");
  Scene.Checkpoint();
  Scene.Graph.CreateComponent(m,m.Name);
  Scene.Notify();
  Report("Created Component from '"+m.Name+"'.");
 }
 public void MakeUniqueSelected(){
  if(Selected<0||Selected>=Scene.Items.Count)throw new Exception("Select an object first.");
  Model m=Scene.Items[Selected];
  if(string.IsNullOrEmpty(m.ComponentId))throw new Exception("Object is not a Component.");
  Scene.Checkpoint();
  string oldCid=m.ComponentId;
  m.ComponentId="";
  Scene.Graph.CreateComponent(m,m.Name+" Unique");
  Scene.Notify();
  Report("Made '"+m.Name+"' unique (detached from "+oldCid+").");
 }
 public void ToggleVisibilitySelected(bool forceWholeObject=false){
  if(Selected<0||Selected>=Scene.Items.Count)throw new Exception("Select an object or face first.");
  Model m=Scene.Items[Selected];
  if(!forceWholeObject){
   var facePicks=selection.Where(c=>c.Model==m&&c.Face>=0&&c.Face<m.Faces.Count).ToList();
   bool wholePicked=selection.Any(c=>c.Model==m&&c.IsObject);
   if(!wholePicked&&facePicks.Count>0){
    Scene.Checkpoint();
    int hiddenCnt=0;
    foreach(var cp in facePicks){
     foreach(int rf in m.RegionFaces(cp.Face))if(m.HiddenFaces.Add(rf))hiddenCnt++;
    }
    ClearSelection();Select(Selected,-1);Scene.Notify();
    Report("Hidden "+hiddenCnt+" selected face(s) on '"+m.Name+"'. Use Show All to reveal.");
    return;
   }
   if(!wholePicked&&Face>=0&&Face<m.Faces.Count){
    Scene.Checkpoint();
    int[] region=m.RegionFaces(Face);
    bool wasHidden=m.IsFaceHidden(Face);
    foreach(int rf in region){if(wasHidden)m.HiddenFaces.Remove(rf);else m.HiddenFaces.Add(rf);}
    if(!wasHidden)Face=-1;
    Scene.Notify();
    Report((wasHidden?"Shown ":"Hidden ")+region.Length+" face(s) on '"+m.Name+"'. Use Show All to reveal.");
    return;
   }
  }
  Scene.Checkpoint();
  m.Visible=!m.Visible;
  Scene.Notify();
  Report((m.Visible?"Shown: ":"Hidden: ")+m.Name);
 }
 public void ShowHiddenFacesSelected(){
  if(Selected<0||Selected>=Scene.Items.Count)return;
  Model m=Scene.Items[Selected];
  if(m.HiddenFaces.Count==0){Report("No hidden faces on '"+m.Name+"'.");return;}
  Scene.Checkpoint();
  int cnt=m.HiddenFaces.Count;
  m.HiddenFaces.Clear();
  Scene.Notify();
  Report("Shown "+cnt+" hidden face(s) on '"+m.Name+"'.");
 }
  readonly List<Model> clipboardModels=new List<Model>();
  int pasteIteration=0;
  bool pastePlacing=false;
  string pasteSavedTool="Select";
  readonly List<Model> pastePlacedModels=new List<Model>();
  public bool CanCopy {get{return selection.Count>0||Selected>=0;}}
  public bool CanPaste {get{if(clipboardModels!=null&&clipboardModels.Count>0)return true;try{return Clipboard.ContainsText()&&Clipboard.GetText().StartsWith("CADSKETCH");}catch{return false;}}}
  public static Model ExtractRegionModel(Model source,int faceIndex,string nameSuffix=" Face Copy"){
   if(source==null||faceIndex<0||faceIndex>=source.Faces.Count)return null;
   int[] region=source.RegionFaces(faceIndex);
   if(region==null||region.Length==0)region=new[]{faceIndex};
   if(region.Length==1){
    int[] fv=source.Faces[region[0]];
    List<Point3D> points=fv.Select(vi=>source.Vertices[vi]).ToList();
    Model single=Model.Profile(points,source.Name+nameSuffix);
    single.Color=source.Color;single.Finish=source.Finish;single.SmoothAngle=source.SmoothAngle;single.TextureSize=source.TextureSize;
    return single;
   }
   Model result=new Model{Name=source.Name+nameSuffix,Color=source.Color,Finish=source.Finish,SmoothAngle=source.SmoothAngle,TextureSize=source.TextureSize};
   HashSet<int> vIndices=new HashSet<int>();
   foreach(int f in region)if(f>=0&&f<source.Faces.Count)foreach(int v in source.Faces[f])vIndices.Add(v);
   Dictionary<int,int> vMap=new Dictionary<int,int>();
   foreach(int oldV in vIndices){vMap[oldV]=result.Vertices.Count;result.Vertices.Add(source.Vertices[oldV]);}
   foreach(int f in region)if(f>=0&&f<source.Faces.Count)result.Faces.Add(source.Faces[f].Select(oldV=>vMap[oldV]).ToArray());
   foreach(int[] wire in source.Wires)if(wire.All(vIndices.Contains))result.Wires.Add(wire.Select(oldV=>vMap[oldV]).ToArray());
   result.InvalidateRegions();
   return result;
  }
  public void CopySelection(){
   clipboardModels.Clear();pasteIteration=0;
   var facePicks=selection.Where(c=>c.Model!=null&&c.Face>=0).ToList();
   if(facePicks.Count==0&&Selected>=0&&Selected<Scene.Items.Count&&Face>=0){
    facePicks.Add(new ComponentSelection{Model=Scene.Items[Selected],Face=Face});
   }
   if(facePicks.Count>0){
    HashSet<string> done=new HashSet<string>();
    foreach(var cp in facePicks){
     Model src=cp.Model;int f=cp.Face;int reg=src.RegionFace(f);
     string key=src.GetHashCode()+":"+reg;if(!done.Add(key))continue;
     Model faceM=ExtractRegionModel(src,reg," Face Copy");
     if(faceM!=null)clipboardModels.Add(faceM);
    }
    if(clipboardModels.Count>0){
     try{Clipboard.SetText(ModelIO.Encode(clipboardModels));}catch{}
     Report("Copied "+clipboardModels.Count+" face(s) to clipboard. Press Ctrl+V to paste.");
     return;
    }
   }
   var edgePicks=selection.Where(c=>c.Model!=null&&c.IsEdge).ToList();
   if(edgePicks.Count>0){
    foreach(var ep in edgePicks){
     Model src=ep.Model;
     if(ep.A>=0&&ep.A<src.Vertices.Count&&ep.B>=0&&ep.B<src.Vertices.Count){
      Model edgeM=new Model{Name=src.Name+" Edge Copy",Color=src.Color};
      edgeM.Vertices.Add(src.Vertices[ep.A]);edgeM.Vertices.Add(src.Vertices[ep.B]);
      edgeM.Wires.Add(new[]{0,1});clipboardModels.Add(edgeM);
     }
    }
    if(clipboardModels.Count>0){
     try{Clipboard.SetText(ModelIO.Encode(clipboardModels));}catch{}
     Report("Copied "+clipboardModels.Count+" edge(s) to clipboard. Press Ctrl+V to paste.");
     return;
    }
   }
   var objPicks=selection.Where(c=>c.Model!=null&&c.IsObject).Select(c=>c.Model).Distinct().ToList();
   if(objPicks.Count==0&&Selected>=0&&Selected<Scene.Items.Count){
    objPicks.Add(Scene.Items[Selected]);
   }
   foreach(Model obj in objPicks){
    Model copy=obj.Copy();copy.Name=obj.Name+" copy";
    clipboardModels.Add(copy);
   }
   if(clipboardModels.Count>0){
    try{Clipboard.SetText(ModelIO.Encode(clipboardModels));}catch{}
    Report("Copied "+clipboardModels.Count+" object(s) to clipboard. Press Ctrl+V to paste.");
   }else Report("Nothing selected to copy.");
  }
  public void PasteClipboard(){
   List<Model> toPaste=null;
   try{
    if(Clipboard.ContainsText()){
     string txt=Clipboard.GetText();
     if(txt.StartsWith("CADSKETCH"))toPaste=ModelIO.Decode(txt);
    }
   }catch{}
   if(toPaste==null||toPaste.Count==0){
    if(clipboardModels!=null&&clipboardModels.Count>0)toPaste=clipboardModels.Select(m=>m.Copy()).ToList();
   }
   if(toPaste==null||toPaste.Count==0){
    Report("Clipboard is empty. Select a face or object and press Ctrl+C first.");
    return;
   }
   pasteIteration++;
   Rect3D bounds=Rect3D.Empty;
   foreach(Model m in toPaste)bounds.Union(m.Bounds());
   double size=Math.Max(bounds.SizeX,Math.Max(bounds.SizeY,bounds.SizeZ));
   double step=Math.Max(GridSize>0?GridSize:1.0,Math.Min(WidthWorld*0.04,Math.Max(size*0.08,10.0)));
   Vector3D shift=new Vector3D(step*pasteIteration,step*pasteIteration,0);
   Matrix3D tr=Matrix3D.Identity;tr.Translate(shift);
   Scene.Checkpoint();
   ClearSelection();
   int firstIndex=Scene.Items.Count;
   Rect3D placedBounds=Rect3D.Empty;
   pastePlacedModels.Clear();
   foreach(Model m in toPaste){
    m.Transform(tr);
    Scene.Add(m);
    pastePlacedModels.Add(m);
    placedBounds.Union(m.Bounds());
   }
   Scene.Notify();
   for(int i=firstIndex;i<Scene.Items.Count;i++){
    Model m=Scene.Items[i];
    if(m.Faces.Count>0)Select(i,0);else Select(i,-1);
   }
   pasteSavedTool=Tool=="Move"?"Select":Tool;
   Tool="Move";
   moveStart=placedBounds.IsEmpty?new Point3D():Geometry.Center(placedBounds);
   WorldCursor=moveStart;
   operation=true;
   pastePlacing=true;
   UpdateCursor();
   overlay.InvalidateVisual();
   Report("Pasted "+toPaste.Count+" item(s). Move mouse and click to place (Esc to cancel).");
  }
  public void BeginInteractivePlacement(Model model,Point3D anchor){
   if(model==null)return;
   Scene.Checkpoint();
   if(string.IsNullOrEmpty(model.ComponentId))Scene.Graph.CreateComponent(model,model.Name);
   Scene.Add(model);
   int idx=Scene.Items.Count-1;
   pastePlacedModels.Clear();
   pastePlacedModels.Add(model);
   Select(idx,model.Faces.Count>0?0:-1);
   Scene.Notify();
   pasteSavedTool=Tool=="Move"?"Select":Tool;
   Tool="Move";
   moveStart=anchor;
   WorldCursor=anchor;
   operation=true;
   pastePlacing=true;
   UpdateCursor();
   overlay.InvalidateVisual();
   Report("Move mouse to choose location and click to place component '"+model.Name+"' (Esc to cancel).");
  }
  public void Duplicate(){
   if(Selected<0&&selection.Count==0)return;
   if(Face>=0||selection.Any(c=>c.Face>=0)){
    CopySelection();
    PasteClipboard();
   }else{
    if(Selected>=0){
     Model m=Scene.Items[Selected].Copy();m.Name+=" copy";
     Matrix3D matrix=Matrix3D.Identity;matrix.Translate(new Vector3D(GridSize>0?GridSize:5,GridSize>0?GridSize:5,0));
     m.Transform(matrix);Scene.Checkpoint();Scene.Add(m);Select(Scene.Items.Count-1,-1);Scene.Notify();
     Report("Duplicated "+m.Name);
    }
   }
  }
 public void MergeTwoObjects(int indexA,int indexB){MergeTwoFacesOrObjects(indexA,-1,indexB,-1);}
 public void MergeTwoFacesOrObjects(int indexA,int faceA,int indexB,int faceB){
   if(indexA<0||indexA>=Scene.Items.Count||indexB<0||indexB>=Scene.Items.Count)return;
   Model m1=Scene.Items[indexA],m2=Scene.Items[indexB];

   // 1. Conform touching geometry so all midpoints and shared contact vertices exist in both models
   if(indexA!=indexB){
    Model.ConformTouching(m1,m2);
   }else{
    m1.ConformSelf();
   }

   int fA=faceA>=0?faceA:(m1.Faces.Count==1?0:-1);
   int fB=faceB>=0?faceB:(m2.Faces.Count==1?0:-1);
   bool m1Solid=!m1.IsPlanarSurface&&m1.Faces.Count>1;
   bool m2Solid=!m2.IsPlanarSurface&&m2.Faces.Count>1;

   // Case 1: Both are 3D solids
   if(m1Solid&&m2Solid&&indexA!=indexB){
    Scene.Checkpoint();
    Model united=SolidBoolean.Union(m1,m2);
    if(united==null||!united.IsClosed()){
     united=Model.MergeTouchingModels(m1,m2);
     if(united!=null)united.SimplifyGeometry();
    }
    if(united!=null){
     united.Name=m1.Name;
     united.Color=m1.Color;
     united.Finish=m1.Finish;
     Scene.Items[indexA]=united;
     Scene.Items.RemoveAt(indexB);
     ClearSelection();Select(indexA,-1);
     Scene.Notify();
     Report("Merged 3D solids into: "+united.Name+".");
     return;
    }
   }

   // Case 2: Both are 2D planar profiles
   if(!m1Solid&&!m2Solid&&m1.Faces.Count>0&&m2.Faces.Count>0&&indexA!=indexB){
    Vector3D nA=m1.Normal(0),nB=m2.Normal(0);
    double dot=Math.Abs(Vector3D.DotProduct(nA,nB));
    double dist=Math.Abs(Vector3D.DotProduct(m2.Vertices[0]-m1.Vertices[0],nA));
    if(dot>0.98&&dist<0.05){
     Model united2D=Model.Union2DProfiles(m1,m2);
     if(united2D!=null&&united2D.Faces.Count>0){
      Scene.Checkpoint();
      united2D.Name=m1.Name;
      united2D.Color=m1.Color;
      united2D.Finish=m1.Finish;
      Scene.Items[indexA]=united2D;
      Scene.Items.RemoveAt(indexB);
      ClearSelection();Select(indexA,0);
      Scene.Notify();
      Report("Merged 2D profiles into: "+united2D.Name+".");
      return;
     }
    }
   }

   // Case 3: One 3D solid and one 2D profile
   if(indexA!=indexB&&(m1Solid!=m2Solid)&&m1.Faces.Count>0&&m2.Faces.Count>0){
    Model solidM=m1Solid?m1:m2;
    Model profM=m1Solid?m2:m1;
    int profIdx=m1Solid?indexB:indexA;
    int solidFace=m1Solid?fA:fB;
    Vector3D nProf=profM.Normal(0);
    if(solidFace<0){
     for(int sf=0;sf<solidM.Faces.Count;sf++){
      Vector3D nS=solidM.Normal(sf);
      if(Math.Abs(Vector3D.DotProduct(nS,nProf))>0.98&&Math.Abs(Vector3D.DotProduct(profM.Vertices[0]-solidM.Vertices[solidM.Faces[sf][0]],nS))<0.05){
       solidFace=sf;break;
      }
     }
    }

    if(solidFace>=0){
     List<Point3D> ptsSF=solidM.Faces[solidFace].Select(v=>solidM.Vertices[v]).ToList(); Model profA=new Model{Name="SolidFace"}; profA.Vertices.AddRange(ptsSF); profA.Faces.Add(Enumerable.Range(0,ptsSF.Count).ToArray());
     Vector3D nA=profA.Normal(0),nB=profM.Normal(0);
     double dot=Math.Abs(Vector3D.DotProduct(nA,nB));
     double dist=Math.Abs(Vector3D.DotProduct(profM.Vertices[0]-profA.Vertices[0],nA));
     if(dot>0.98&&dist<0.05){
      Model united2D=Model.Union2DProfiles(profA,profM);
      if(united2D!=null&&united2D.Faces.Count>0){
       Scene.Checkpoint();
       Dictionary<int,int> vertMap=new Dictionary<int,int>();
       for(int i=0;i<united2D.Vertices.Count;i++){
        Point3D p=united2D.Vertices[i];int match=-1;
        for(int j=0;j<solidM.Vertices.Count;j++){if((solidM.Vertices[j]-p).Length<1e-4){match=j;break;}}
        if(match>=0)vertMap[i]=match;else{vertMap[i]=solidM.Vertices.Count;solidM.Vertices.Add(p);}
       }
       List<int> newFaceLoop=united2D.Faces[0].Select(vi=>vertMap[vi]).ToList();
       solidM.Faces[solidFace]=newFaceLoop.ToArray();
       solidM.ConformSelf();
       solidM.CompactVertices();
       solidM.InvalidateRegions();

       Scene.Items.RemoveAt(profIdx);
       int finalIdx=Scene.Items.IndexOf(solidM);
       ClearSelection();Select(finalIdx,solidFace);
       Scene.Notify();
       Report("Merged surface on "+solidM.Name+" with profile.");
       return;
      }
     }
    }
   }

   // Case 4: Same object, merging two coplanar faces (indexA == indexB && fA != fB)
   if(indexA==indexB&&fA>=0&&fB>=0&&fA!=fB){
    Vector3D nA=m1.Normal(fA),nB=m1.Normal(fB);
    double dot=Math.Abs(Vector3D.DotProduct(nA,nB));
    double dist=Math.Abs(Vector3D.DotProduct(m1.Vertices[m1.Faces[fB][0]]-m1.Vertices[m1.Faces[fA][0]],nA));
    if(dot>0.98&&dist<0.05){
     List<Point3D> ptsA=m1.Faces[fA].Select(v=>m1.Vertices[v]).ToList(); Model profA=new Model{Name="A"}; profA.Vertices.AddRange(ptsA); profA.Faces.Add(Enumerable.Range(0,ptsA.Count).ToArray());
     List<Point3D> ptsB=m1.Faces[fB].Select(v=>m1.Vertices[v]).ToList(); Model profB=new Model{Name="B"}; profB.Vertices.AddRange(ptsB); profB.Faces.Add(Enumerable.Range(0,ptsB.Count).ToArray());
     Model.ConformTouching(profA,profB);
     Model united2D=Model.Union2DProfiles(profA,profB);
     if(united2D!=null&&united2D.Faces.Count>0){
      Scene.Checkpoint();
      Dictionary<int,int> vertMap=new Dictionary<int,int>();
      for(int i=0;i<united2D.Vertices.Count;i++){
       Point3D p=united2D.Vertices[i];int match=-1;
       for(int j=0;j<m1.Vertices.Count;j++){if((m1.Vertices[j]-p).Length<1e-4){match=j;break;}}
       if(match>=0)vertMap[i]=match;else{vertMap[i]=m1.Vertices.Count;m1.Vertices.Add(p);}
      }
      List<int> newFaceLoop=united2D.Faces[0].Select(vi=>vertMap[vi]).ToList();
      int maxF=Math.Max(fA,fB),minF=Math.Min(fA,fB);
      m1.Faces.RemoveAt(maxF);
      m1.Faces.RemoveAt(minF);
      m1.Faces.Add(newFaceLoop.ToArray());
      m1.ConformSelf();
      m1.CompactVertices();
      m1.InvalidateRegions();
      ClearSelection();Select(indexA,m1.Faces.Count-1);
      Scene.Notify();
      Report("Merged 2 surfaces on "+m1.Name+" into a single surface.");
      return;
     }
    }
   }

   // Fallback: general union
   if(indexA==indexB)return;
   Model unitedFallback=null;
   if(m1.Faces.Count==1&&m2.Faces.Count==1&&Math.Abs(Vector3D.DotProduct(m1.Normal(0),m2.Normal(0)))>.99)
    unitedFallback=Model.Union2DProfiles(m1,m2);
   if(unitedFallback==null&&m1.IsClosed()&&m2.IsClosed())unitedFallback=SolidBoolean.Union(m1,m2);
   if(unitedFallback==null)unitedFallback=Model.MergeTouchingModels(m1,m2);

   if(unitedFallback!=null){
    Scene.Checkpoint();
    unitedFallback.Name=m1.Name;
    unitedFallback.Color=m1.Color;
    unitedFallback.Finish=m1.Finish;
    Scene.Items[indexA]=unitedFallback;
    Scene.Items.RemoveAt(indexB);
    ClearSelection();Select(indexA,-1);
    Scene.Notify();
    Report("Merged into primary object: "+unitedFallback.Name+".");
   }else Report("Could not merge selected shapes. Ensure they touch or overlap.");
  }
 public void ShellSelected(double thickness=2.0){
  if(Selected<0)throw new Exception("Select a solid object first.");
  Model solid=Scene.Items[Selected];
  if(!solid.IsClosed())throw new Exception("Shell requires a closed watertight solid.");
  Model shelled=ShellKernel.CreateShell(solid,thickness,Face);
  if(shelled!=null){
   Scene.Checkpoint();
   Scene.Items[Selected]=shelled;
   Face=-1;
   Scene.Notify();
   Report("Applied Shell (Wall thickness: "+thickness.ToString("0.#")+" mm).");
  }
 }
 public void SliceSelected(){
  if(Selected<0)throw new Exception("Select a model to slice first.");
  Window owner=Window.GetWindow(this);
  new SlicerWindow(owner,Scene.Items[Selected]).ShowDialog();
 }
 public void MergeShapes(){
  var faceSelections=selection.Where(c=>c.Face>=0).ToList();
  if(faceSelections.Count>=2){
   var c1=faceSelections[0];var c2=faceSelections[1];
   int idx1=Scene.Items.IndexOf(c1.Model);int idx2=Scene.Items.IndexOf(c2.Model);
   if(idx1>=0&&idx2>=0){MergeTwoFacesOrObjects(idx1,c1.Face,idx2,c2.Face);return;}
  }else if(faceSelections.Count==1&&selection.Count>=2){
   var cFace=faceSelections[0];
   var cOther=selection.FirstOrDefault(c=>c!=cFace&&c.Model!=null);
   if(cOther!=null){
    int idx1=Scene.Items.IndexOf(cFace.Model);int idx2=Scene.Items.IndexOf(cOther.Model);
    if(idx1>=0&&idx2>=0){MergeTwoFacesOrObjects(idx1,cFace.Face,idx2,cOther.Face);return;}
   }
  }
  List<Model> selectedModels=selection.Where(c=>c.IsObject||c.Model!=null).Select(c=>c.Model).Distinct().ToList();
  if(selectedModels.Count<2&&Selected>=0){Model p=Scene.Items[Selected];if(!selectedModels.Contains(p))selectedModels.Add(p);}
  if(selectedModels.Count==1){
   Model single=selectedModels[0];
   bool anyTouch=false;
   foreach(Model other in Scene.Items){if(other!=single&&other.Visible&&Model.BoundsTouch(single,other)){anyTouch=true;break;}}
   if(!anyTouch){Selected=Scene.Items.IndexOf(single);WeldAndUnifySelected();return;}
  }
  if(selectedModels.Count<2&&selectedModels.Count==1){Model p=selectedModels[0];foreach(Model other in Scene.Items){if(other==p||!other.Visible)continue;if(Model.BoundsTouch(p,other)){selectedModels.Add(other);break;}}}
  if(selectedModels.Count>=2){
   Scene.Checkpoint();
   Model combined=selectedModels[0].Copy();
   for(int mIdx=1;mIdx<selectedModels.Count;mIdx++){
    Model other=selectedModels[mIdx];
    int vOff=combined.Vertices.Count;
    foreach(Point3D p in other.Vertices)combined.Vertices.Add(p);
    foreach(int[] f in other.Faces)combined.Faces.Add(f.Select(vi=>vi+vOff).ToArray());
    foreach(int[] w in other.Wires)combined.Wires.Add(w.Select(vi=>vi+vOff).ToArray());
   }
   int keep=Scene.Items.IndexOf(selectedModels[0]);
   Scene.Items[keep]=combined;
   for(int i=1;i<selectedModels.Count;i++)Scene.Items.Remove(selectedModels[i]);
   ClearSelection();Select(keep,-1);
   WeldAndUnifySelected();
   return;
  }
  Report("Select two or more overlapping shapes or touching solids, then click Merge.");
 }
 public void BooleanUnion(){ApplyBoolean(SolidBoolean.Union,"Union");}
 public void BooleanSubtract(){ApplyBoolean(SolidBoolean.Subtract,"Subtract");}
 public void BooleanIntersect(){ApplyBoolean(SolidBoolean.Intersect,"Intersect");}
 void ApplyBoolean(Func<Model,Model,Model> op,string opName){
  List<Model> selectedModels=selection.Where(c=>c.IsObject||c.Model!=null).Select(c=>c.Model).Distinct().ToList();
  if(selectedModels.Count<2&&Selected>=0){Model p=Scene.Items[Selected];if(!selectedModels.Contains(p))selectedModels.Add(p);}
  if(selectedModels.Count==1){
   Model single=selectedModels[0];
   bool anyTouch=false;
   foreach(Model other in Scene.Items){if(other!=single&&other.Visible&&Model.BoundsTouch(single,other)){anyTouch=true;break;}}
   if(!anyTouch){Selected=Scene.Items.IndexOf(single);WeldAndUnifySelected();return;}
  }
  if(selectedModels.Count<2&&selectedModels.Count==1){Model p=selectedModels[0];foreach(Model other in Scene.Items){if(other==p||!other.Visible)continue;if(Model.BoundsTouch(p,other)){selectedModels.Add(other);break;}}}
  if(selectedModels.Count>=2){
   Model m1=selectedModels[0],m2=selectedModels[1];
   Model result=op(m1,m2);
   if(result!=null&&result.Faces.Count>0){
    Scene.Checkpoint();
    int keep=Scene.Items.IndexOf(m1);
    Scene.Items[keep]=result;
    for(int i=1;i<selectedModels.Count;i++)Scene.Items.Remove(selectedModels[i]);
    ClearSelection();Select(keep,-1);Scene.Notify();
    Report("Applied 3D Boolean "+opName+" -> "+result.Name+" ("+result.Faces.Count+" faces).");
    return;
   }
   throw new Exception("3D Boolean "+opName+" could not produce a valid solid. Ensure objects overlap.");
  }
  Report("Select two overlapping solid models, then click Boolean "+opName+".");
 }
 public void Rebuild(){
  pickEdges.Clear();projected.Clear();GeometryBuildCount++;InvalidateSnaps();InvalidateSelectEdgeGrid();
  // Incremental Partial Update: NEVER wipe unchanged models' region or visual caches!
  if(ActualWidth<1)return;
  // P1 #7: GPU-First Modeling Fast Path — bypass WPF Viewport3D mesh & material construction completely when Hardware GPU Live is active!
  if(GpuLive&&liveGpuView!=null&&liveGpuView.IsHardwareGpu){
   View.Children.Clear();
   worldVisual=null;world=null;modelsGroup=null;lineGroup=null;staticEdgeChunks.Clear();activeHighlightIndices.Clear();
   View.Opacity=0.0;
   liveGpuView.UpdateModels(Scene.Items,LiveGpuSettings());
   Camera();
   return;
  }
  View.Opacity=1.0;
  if(worldVisual==null||world==null||modelsGroup==null||lineGroup==null){
   world=new Model3DGroup();
   lineGroup=new Model3DGroup();
   gridAxesGroup=new Model3DGroup();
   staticEdgeChunksGroup=new Model3DGroup();
   Material selMat=GetLineMaterial(SelectedColor);
   selectedEdgeModel=new GeometryModel3D{Material=selMat,BackMaterial=selMat};
   lineGroup.Children.Add(gridAxesGroup);
   lineGroup.Children.Add(staticEdgeChunksGroup);
   lineGroup.Children.Add(selectedEdgeModel);
   previewLightsGroup=new Model3DGroup();
   studioLightsGroup=new Model3DGroup();
   groundSlotGroup=new Model3DGroup();
   modelsGroup=new Model3DGroup();
   world.Children.Add(lineGroup);
   world.Children.Add(previewLightsGroup);
   world.Children.Add(studioLightsGroup);
   world.Children.Add(groundSlotGroup);
   world.Children.Add(modelsGroup);
   worldVisual=new ModelVisual3D{Content=world};
   View.Children.Clear();
   View.Children.Add(worldVisual);
   View.Children.Add(pullVisual);
   studioLightsInitialized=false;
   lastGroundKey=-1;
   staticEdgeChunks.Clear();
   lineModels.Clear();
   activeHighlightIndices.Clear();
  }
  if(!studioLightsInitialized||lastStudioMode!=Studio){
   studioLightsGroup.Children.Clear();
   if(Studio){
    studioLightsGroup.Children.Add(new AmbientLight(Color.FromRgb(94,100,112)));
    studioLightsGroup.Children.Add(new DirectionalLight(Color.FromRgb(250,242,226),new Vector3D(0.65,0.85,-1.35)));
    studioLightsGroup.Children.Add(new DirectionalLight(Color.FromRgb(105,124,148),new Vector3D(-1.05,0.25,-0.55)));
    studioLightsGroup.Children.Add(new DirectionalLight(Color.FromRgb(118,128,142),new Vector3D(-0.35,-1.15,-0.75)));
    studioLightsGroup.Children.Add(new DirectionalLight(Color.FromRgb(82,76,68),new Vector3D(0.1,0.1,1.0)));
   }else{
    studioLightsGroup.Children.Add(new AmbientLight(Color.FromRgb(105,112,125)));
    studioLightsGroup.Children.Add(new DirectionalLight(Color.FromRgb(242,232,212),new Vector3D(.6,.8,-1.4)));
    studioLightsGroup.Children.Add(new DirectionalLight(Color.FromRgb(75,86,102),new Vector3D(-1,-1,-.3)));
    studioLightsGroup.Children.Add(new DirectionalLight(Color.FromRgb(72,82,96),new Vector3D(.5,-1.1,-.4)));
   }
   Background=Studio?(Brush)new LinearGradientBrush(Color.FromRgb(215,213,199),Color.FromRgb(233,231,220),90):new SolidColorBrush(Color.FromRgb(226,232,236));
   lastStudioMode=Studio;
   studioLightsInitialized=true;
   lastGridAxesFrame=null;
  }
  int previewSubdivision=PreviewLighting.SubdivisionLevels(Scene.Items);
  if(previewSubdivision>0||previewLightsGroup.Children.Count>0){
   Rect3D lightBounds=Geometry.Bounds(Scene.Items);
   double lightSize=lightBounds.IsEmpty?10:Math.Max(.0001,Math.Sqrt(lightBounds.SizeX*lightBounds.SizeX+lightBounds.SizeY*lightBounds.SizeY+lightBounds.SizeZ*lightBounds.SizeZ));
   PreviewLighting.Update(previewLightsGroup,Scene.Items,lightSize,1);
  }
  if(Studio&&!GpuLive){
   long gKey=17L;
   for(int i=0;i<Scene.Items.Count;i++){Model gm=Scene.Items[i];if(gm!=null&&gm.Visible)gKey=unchecked(gKey*31L^gm.GeometryVersion^(gm.Vertices.Count*397L)^gm.Bounds().GetHashCode());}
   if(gKey!=lastGroundKey||groundSlotGroup.Children.Count==0){
    groundSlotGroup.Children.Clear();
    groundSlotGroup.Children.Add(Surfaces.Ground(Scene.Items));
    lastGroundKey=gKey;
   }
  }else if(groundSlotGroup.Children.Count>0){
   groundSlotGroup.Children.Clear();
   lastGroundKey=-1;
  }
  bool secActive=Scene.SectionPlane!=null&&Scene.SectionPlane.Enabled;
  string secKey=secActive?(Scene.SectionPlane.Normal.X.ToString("0.###")+","+Scene.SectionPlane.Normal.Y.ToString("0.###")+","+Scene.SectionPlane.Normal.Z.ToString("0.###")+","+Scene.SectionPlane.Offset.ToString("0.###")):"off";
  lastPreviewSubdiv=previewSubdivision;lastSecKey=secKey;lastSecActive=secActive;

  // O(changed) Incremental Slot Sync: untouched models reuse exact same frozen Model3D reference with ZERO WPF visual-tree churn!
  activeHighlightIndices.Clear();
  int itemCount=Scene.Items.Count;
  while(modelsGroup.Children.Count>itemCount)modelsGroup.Children.RemoveAt(modelsGroup.Children.Count-1);
  for(int k=0;k<itemCount;k++){
   Model m=Scene.Items[k];
   if(m!=null&&(ObjectSelected(m)||selFaceCache.ContainsKey(m)||(k==HoveredObject&&HoveredFace>=0)))activeHighlightIndices.Add(k);
   Model3D desired=GetModelSlotVisual(k,previewSubdivision,secKey,secActive);
   if(k<modelsGroup.Children.Count){
    if(!object.ReferenceEquals(modelsGroup.Children[k],desired))modelsGroup.Children[k]=desired;
   }else{
    modelsGroup.Children.Add(desired);
   }
  }
  SyncStaticEdgeChunks(secActive,secKey);
  UpdateSelectedEdgesVisual();
  if(GpuLive&&liveGpuView!=null)liveGpuView.UpdateModels(Scene.Items,LiveGpuSettings());
  Camera();
 }
 public List<Edge> Preview(){List<Edge> edges=TransformPreview();List<Edge> numeric=NumericPreview();if(numeric.Count>0){edges.AddRange(numeric);return edges;}if(HasAdvancedPreview){edges.AddRange(AdvancedPreview());return edges;}if(operation&&Tool=="PushPull"&&Selected>=0&&Face>=0){edges.AddRange(PullEdges(extrudeDistance));return edges;}if(operation&&Tool=="Move"&&Selected>=0){Vector3D delta=WorldCursor-moveStart;if(pastePlacing&&pastePlacedModels.Count>0){foreach(Model pm in pastePlacedModels)foreach(Edge e in CachedEdges(pm))edges.Add(new Edge(e.A+delta,e.B+delta));}else{Model sm=Scene.Items[Selected];HashSet<int> subV=CopyMode?null:SubMoveVertices(sm);if(subV!=null){foreach(int[] f in sm.Faces){for(int j=0;j<f.Length;j++){int a=f[j],b=f[(j+1)%f.Length];if(subV.Contains(a)&&subV.Contains(b))edges.Add(new Edge(sm.Vertices[a]+delta,sm.Vertices[b]+delta));}}}else{foreach(Edge e in CachedEdges(sm))edges.Add(new Edge(e.A+delta,e.B+delta));}}return edges;}if(Draft.Count==0)return edges;Point3D first=Draft[0];if(Tool=="Rectangle"){Vector3D d=WorldCursor-first;Point3D a=first+U*Vector3D.DotProduct(d,U),b=first+V*Vector3D.DotProduct(d,V);edges.Add(new Edge(first,a));edges.Add(new Edge(a,WorldCursor));edges.Add(new Edge(WorldCursor,b));edges.Add(new Edge(b,first));}else if(Tool=="Circle"){double r=(WorldCursor-first).Length;for(int i=0;i<64;i++){double a=i*Math.PI*2/64,b=(i+1)*Math.PI*2/64;edges.Add(new Edge(first+U*(r*Math.Cos(a))+V*(r*Math.Sin(a)),first+U*(r*Math.Cos(b))+V*(r*Math.Sin(b))));}}else{for(int i=1;i<Draft.Count;i++)edges.Add(new Edge(Draft[i-1],Draft[i]));edges.Add(new Edge(Draft[Draft.Count-1],WorldCursor));}return edges;}
 class Overlay:FrameworkElement {
 Workspace w;public Overlay(Workspace workspace){w=workspace;}
 void Text(DrawingContext dc,string text,Point p,double size,Brush brush){dc.DrawText(new FormattedText(text,System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip),p);}
 protected override void OnRender(DrawingContext dc){base.OnRender(dc);w.DrawInteraction(dc);Pen fallbackPen=new Pen(w.InferenceBrush,1);fallbackPen.Freeze();foreach(Edge e in w.Preview())dc.DrawLine(EdgePen(e,fallbackPen),w.Project(e.A),w.Project(e.B));if(w.Draft.Count>0){Point p=w.Project(w.WorldCursor);Point first=w.Project(w.Draft[0]);dc.DrawEllipse(Brushes.White,new Pen(Brushes.Teal,2),first,5,5);}
 w.DrawSnapFeedback(dc);w.DrawNotes(dc);
 if(w.Scene!=null&&w.Scene.Dimensions!=null){
  Pen dimPen=new Pen(new SolidColorBrush(Color.FromRgb(12,135,175)),1.4);dimPen.Freeze();
  Brush dimBrush=new SolidColorBrush(Color.FromRgb(8,95,128));dimBrush.Freeze();
  foreach(AssociativeDimension ad in w.Scene.Dimensions){
   Point3D da,db;ad.ResolveEndpoints(w.Scene,out da,out db);
   Point pa=w.Project(da),pb=w.Project(db);
   if(pa.X>-2000&&pb.X>-2000){
    dc.DrawLine(dimPen,pa,pb);
    dc.DrawEllipse(Brushes.White,dimPen,pa,3,3);
    dc.DrawEllipse(Brushes.White,dimPen,pb,3,3);
    Text(dc,ad.FormattedLabel(w.Scene),new Point((pa.X+pb.X)*0.5+4,(pa.Y+pb.Y)*0.5-14),11,dimBrush);
   }
  }
 }
 w.DrawTransformGizmo(dc);
 w.DrawSectionAndQuadOverlays(dc);
 Text(dc,(w.Perspective?(w.TwoPointPerspective?"2-POINT PERSPECTIVE":"PERSPECTIVE"):"ORTHOGRAPHIC")+"  /  "+w.Plane+" PLANE  /  "+(w.Scene!=null?w.Scene.Unit.ToUpperInvariant():"UNITS")+(w.Scene!=null&&w.Scene.SectionPlane.Enabled?"  /  SECTION LIVE":""),new Point(22,18),11,new SolidColorBrush(Color.FromRgb(80,102,115)));
 Point origin=new Point(58,Math.Max(100,ActualHeight-55));Vector3D[] axes={new Vector3D(1,0,0),new Vector3D(0,1,0),new Vector3D(0,0,1)};Brush[] brushes={Brushes.IndianRed,Brushes.SeaGreen,Brushes.RoyalBlue};string[] labels={"X","Y","Z"};for(int i=0;i<3;i++){Vector3D a=axes[i];Vector d=new Vector(Vector3D.DotProduct(a,w.Right)*30,-Vector3D.DotProduct(a,w.Up)*30);dc.DrawLine(new Pen(brushes[i],2),origin,origin+d);Text(dc,labels[i],origin+d+new Vector(2,-10),11,brushes[i]);}
 }
 }
}
}
