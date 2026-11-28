using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
public enum SnapKind { None, Close, Endpoint, Origin, Intersection, Center, Midpoint, Perpendicular, OnEdge, OnFace }
public class SnapResult {public SnapKind Kind;public Point3D Point;public double Pixels;public Point3D? AlignmentRef;public string AlignmentAxis;}
public static class SnapMath {
 public static Point3D Closest(Point3D point,Edge edge){Vector3D d=edge.B-edge.A;double t=d.LengthSquared<1e-20?0:Vector3D.DotProduct(point-edge.A,d)/d.LengthSquared;return edge.A+d*Math.Max(0,Math.Min(1,t));}
 // A true world-space crossing is required. Apparent screen crossings at
 // different elevations must never produce an invented 3D intersection.
 public static bool Intersection(Edge first,Edge second,out Point3D point){point=new Point3D();Vector3D u=first.B-first.A,v=second.B-second.A,w=first.A-second.A;double a=u.LengthSquared,b=Vector3D.DotProduct(u,v),c=v.LengthSquared,d=Vector3D.DotProduct(u,w),e=Vector3D.DotProduct(v,w),den=a*c-b*b;if(a<1e-20||c<1e-20||Math.Abs(den)<a*c*1e-12)return false;double s=(b*e-c*d)/den,t=(a*e-b*d)/den;if(s< -1e-8||s>1+1e-8||t< -1e-8||t>1+1e-8)return false;Point3D p=first.A+u*Math.Max(0,Math.Min(1,s)),q=second.A+v*Math.Max(0,Math.Min(1,t));double tolerance=Math.Max(1e-8,Math.Min(Math.Sqrt(a),Math.Sqrt(c))*1e-8);if((p-q).Length>tolerance)return false;point=p+(q-p)*.5;return true;}
 public static Point3D FaceCenter(Model model,int face){
  int[] fl=model.Faces[face];
  if(fl.Length<=4){
   double sx=0,sy=0,sz=0;
   for(int i=0;i<fl.Length;i++){Point3D p=model.Vertices[fl[i]];sx+=p.X;sy+=p.Y;sz+=p.Z;}
   return new Point3D(sx/fl.Length,sy/fl.Length,sz/fl.Length);
  }
  Point3D origin=model.Vertices[fl[0]];Vector3D sum=new Vector3D();double total=0;
  foreach(int[] tri in model.Triangles(face)){Point3D a=model.Vertices[tri[0]],b=model.Vertices[tri[1]],c=model.Vertices[tri[2]];double area=Vector3D.CrossProduct(b-a,c-a).Length;sum+=((a-origin)+(b-origin)+(c-origin))*(area/3);total+=area;}
  return total>1e-20?origin+sum/total:origin;
 }
}
public partial class Workspace {
 public SnapResult ActiveSnap;
 public bool SnapEndpoints=true,SnapMidpoints=true,SnapCenters=true,SnapIntersections=true,SnapNearest=true,SnapPerpendicular=true;
 public double SnapRadius=24;
 public void SetSnapping(bool enabled){Snap=enabled;ActiveSnap=null;Inference="";overlay.InvalidateVisual();Focus();}
 class SnapGeometry {
  public List<Point3D> CornerEndpoints=new List<Point3D>(),Endpoints=new List<Point3D>(),Centers=new List<Point3D>();
  public List<Edge> Edges=new List<Edge>();
 }
 class PerModelSnapData {
  public long Key;
  public List<Point3D> Corners=new List<Point3D>(),Endpoints=new List<Point3D>(),Centers=new List<Point3D>();
  public List<Edge> Edges=new List<Edge>();
 }
 class SnapScreenGrid {
  public CameraFrame Frame;
  public SnapGeometry Source;
  public double W,H;
  public const double CellSize=32.0;
  public readonly Dictionary<long,List<Point3D>> CornerCells=new Dictionary<long,List<Point3D>>();
  public readonly Dictionary<long,List<Point3D>> EndpointCells=new Dictionary<long,List<Point3D>>();
  public readonly Dictionary<long,List<Point3D>> CenterCells=new Dictionary<long,List<Point3D>>();
  public readonly Dictionary<long,List<Edge>> EdgeCells=new Dictionary<long,List<Edge>>();
  public static long CellKey(int cx,int cy){return ((long)cx<<32)|(uint)cy;}
  static void AddPt(Dictionary<long,List<Point3D>> map,Point sc,Point3D pt){
   if(sc.X<=-99999||double.IsNaN(sc.X)||double.IsNaN(sc.Y))return;
   long k=CellKey((int)Math.Floor(sc.X/CellSize),(int)Math.Floor(sc.Y/CellSize));
   List<Point3D> list;if(!map.TryGetValue(k,out list)){list=new List<Point3D>();map[k]=list;}
   list.Add(pt);
  }
  static void AddEdge(Dictionary<long,List<Edge>> map,Point a,Point b,Edge e,double w,double h){
   if(a.X<=-99999||b.X<=-99999||double.IsNaN(a.X)||double.IsNaN(b.X))return;
   double minX=Math.Max(-CellSize,Math.Min(a.X,b.X)),maxX=Math.Min(w+CellSize,Math.Max(a.X,b.X));
   double minY=Math.Max(-CellSize,Math.Min(a.Y,b.Y)),maxY=Math.Min(h+CellSize,Math.Max(a.Y,b.Y));
   if(maxX<minX||maxY<minY)return;
   int x0=(int)Math.Floor(minX/CellSize),x1=(int)Math.Floor(maxX/CellSize);
   int y0=(int)Math.Floor(minY/CellSize),y1=(int)Math.Floor(maxY/CellSize);
   if((x1-x0+1)*(y1-y0+1)>64){
    // Long edge: rasterize along segment instead of filling whole bounding box
    int steps=Math.Max(2,Math.Min(48,(int)Math.Ceiling((b-a).Length/CellSize)+1));
    HashSet<long> seen=new HashSet<long>();
    for(int s=0;s<=steps;s++){
     double t=s/(double)steps;
     long k=CellKey((int)Math.Floor((a.X+(b.X-a.X)*t)/CellSize),(int)Math.Floor((a.Y+(b.Y-a.Y)*t)/CellSize));
     if(!seen.Add(k))continue;
     List<Edge> list;if(!map.TryGetValue(k,out list)){list=new List<Edge>();map[k]=list;}
     list.Add(e);
    }
    return;
   }
   for(int cy=y0;cy<=y1;cy++){
    for(int cx=x0;cx<=x1;cx++){
     long k=CellKey(cx,cy);
     List<Edge> list;if(!map.TryGetValue(k,out list)){list=new List<Edge>();map[k]=list;}
     list.Add(e);
    }
   }
  }
  public static SnapScreenGrid Build(Workspace ws,SnapGeometry geom){
   SnapScreenGrid g=new SnapScreenGrid{Frame=ws.Frame,Source=geom,W=Math.Max(1,ws.ActualWidth),H=Math.Max(1,ws.ActualHeight)};
   for(int i=0;i<geom.CornerEndpoints.Count;i++){Point3D p=geom.CornerEndpoints[i];AddPt(g.CornerCells,ws.Project(p),p);}
   for(int i=0;i<geom.Endpoints.Count;i++){Point3D p=geom.Endpoints[i];AddPt(g.EndpointCells,ws.Project(p),p);}
   for(int i=0;i<geom.Centers.Count;i++){Point3D p=geom.Centers[i];AddPt(g.CenterCells,ws.Project(p),p);}
   for(int i=0;i<geom.Edges.Count;i++){Edge e=geom.Edges[i];AddEdge(g.EdgeCells,ws.Project(e.A),ws.Project(e.B),e,g.W,g.H);}
   return g;
  }
 }
 SnapGeometry snapGeometry;
 SnapScreenGrid snapScreenGrid;
 readonly Dictionary<string,PerModelSnapData> perModelSnapCache=new Dictionary<string,PerModelSnapData>();
 void InvalidateSnaps(){snapGeometry=null;snapScreenGrid=null;ActiveSnap=null;}
 SnapScreenGrid GetSnapScreenGrid(SnapGeometry geom){
  CameraFrame f=Frame;
  double w=Math.Max(1,ActualWidth),h=Math.Max(1,ActualHeight);
  if(snapScreenGrid!=null&&object.ReferenceEquals(snapScreenGrid.Source,geom)&&object.ReferenceEquals(snapScreenGrid.Frame,f)&&snapScreenGrid.W==w&&snapScreenGrid.H==h)return snapScreenGrid;
  snapScreenGrid=SnapScreenGrid.Build(this,geom);
  return snapScreenGrid;
 }
 SnapGeometry GetSnapGeometry(){
  if(snapGeometry!=null)return snapGeometry;
  SnapGeometry result=new SnapGeometry();
  foreach(Model model in Scene.Items){
   if(model==null||!model.Visible)continue;
   if(string.IsNullOrEmpty(model.PersistentId))model.PersistentId=Guid.NewGuid().ToString("N");
   long mKey=unchecked((model.Vertices.Count*397L)^(model.Faces.Count*7919L)^(model.Wires.Count*131L)^model.GeometryVersion);
   if(model.Vertices.Count>0){Point3D p0=model.Vertices[0],pN=model.Vertices[model.Vertices.Count-1];mKey=unchecked(mKey*31+p0.X.GetHashCode()^pN.Z.GetHashCode());}
   PerModelSnapData md;
   if(!perModelSnapCache.TryGetValue(model.PersistentId,out md)||md.Key!=mKey){
    md=new PerModelSnapData{Key=mKey};
    HashSet<Point3D> corners=new HashSet<Point3D>(),vertices=new HashSet<Point3D>();
    Dictionary<long,List<int>> edgeFaces=new Dictionary<long,List<int>>();
    Dictionary<long,int[]> edgeVerts=new Dictionary<long,int[]>();
    for(int f=0;f<model.Faces.Count;f++){
     int[] fv=model.Faces[f];
     for(int i=0;i<fv.Length;i++){
      int a=fv[i],b=fv[(i+1)%fv.Length];
      long k=((long)Math.Min(a,b)<<32)|(uint)Math.Max(a,b);
      List<int> list;
      if(!edgeFaces.TryGetValue(k,out list)){list=new List<int>();edgeFaces[k]=list;edgeVerts[k]=new[]{a,b};}
      list.Add(f);
     }
    }
    List<Vector3D>[] sharpDirs=new List<Vector3D>[model.Vertices.Count];
    for(int i=0;i<sharpDirs.Length;i++)sharpDirs[i]=new List<Vector3D>();
    foreach(var kv in edgeFaces){
     List<int> owners=kv.Value;
     bool sharp=owners.Count!=2||Vector3D.DotProduct(model.Normal(owners[0]),model.Normal(owners[1]))<0.95;
     if(sharp){
      int[] ev=edgeVerts[kv.Key];
      Vector3D d=model.Vertices[ev[1]]-model.Vertices[ev[0]];
      if(d.Length>1e-6){d.Normalize();sharpDirs[ev[0]].Add(d);sharpDirs[ev[1]].Add(-d);}
     }
    }
    foreach(int[] wire in model.Wires){
     for(int i=1;i<wire.Length;i++){
      int a=wire[i-1],b=wire[i];
      Vector3D d=model.Vertices[b]-model.Vertices[a];
      if(d.Length>1e-6){d.Normalize();sharpDirs[a].Add(d);sharpDirs[b].Add(-d);}
     }
    }
    for(int i=0;i<model.Vertices.Count;i++){
     Point3D p=model.Vertices[i];
     List<Vector3D> dirs=sharpDirs[i];
     bool isCorner=dirs.Count==1||dirs.Count>=3;
     if(!isCorner&&dirs.Count==2&&Math.Abs(Vector3D.DotProduct(dirs[0],dirs[1]))<0.95)isCorner=true;
     if(isCorner){if(corners.Add(p))md.Corners.Add(p);}
     else if(vertices.Add(p))md.Endpoints.Add(p);
    }
    md.Edges.AddRange(CachedEdges(model));
    for(int f=0;f<model.Faces.Count;f++)md.Centers.Add(SnapMath.FaceCenter(model,f));
    foreach(int[] wire in model.Wires)if(wire.Length>=4&&(model.Vertices[wire[0]]-model.Vertices[wire[wire.Length-1]]).Length<1e-7){Point3D start=model.Vertices[wire[0]];Vector3D sum=new Vector3D();foreach(int index in wire.Take(wire.Length-1))sum+=model.Vertices[index]-start;md.Centers.Add(start+sum/(wire.Length-1));}
    if(perModelSnapCache.Count>4096)perModelSnapCache.Clear();
    perModelSnapCache[model.PersistentId]=md;
   }
   result.CornerEndpoints.AddRange(md.Corners);
   result.Endpoints.AddRange(md.Endpoints);
   result.Centers.AddRange(md.Centers);
   result.Edges.AddRange(md.Edges);
  }
  snapGeometry=result;return result;
 }
 bool SnapVisible(Point3D point){if(Wireframe||Tool=="PushPull")return true;Point p=Project(point);if(p.X<=-99999)return false;Pick cover=HitSurface(p);if(cover==null)return true;Ray3 ray=MouseRay(p);return Vector3D.DotProduct(point-cover.Point,ray.Direction)<=Math.Max(1e-6,WidthWorld/Math.Max(1,ActualWidth)*6.0);}
 static string SnapLabel(SnapKind kind){switch(kind){case SnapKind.Close:return "Close shape";case SnapKind.Endpoint:return "Endpoint";case SnapKind.Origin:return "Origin (0, 0, 0)";case SnapKind.Intersection:return "Intersection";case SnapKind.Center:return "Center";case SnapKind.Midpoint:return "Midpoint";case SnapKind.Perpendicular:return "Perpendicular";case SnapKind.OnEdge:return "On edge";case SnapKind.OnFace:return "On face";default:return "";}}
 readonly List<Point3D> inferenceRefs=new List<Point3D>();
 Point3D? lineChainStart;
 public List<Point3D> GetConnectedCloseTargets(Point3D anchor){
  List<Point3D> targets=new List<Point3D>();
  if(lineChainStart.HasValue&&(lineChainStart.Value-anchor).Length>1e-5)targets.Add(lineChainStart.Value);
  List<Point3D> nodes=new List<Point3D>();
  Func<Point3D,int> getNode=pt=>{
   for(int i=0;i<nodes.Count;i++)if((nodes[i]-pt).Length<=1e-3)return i;
   nodes.Add(pt);return nodes.Count-1;
  };
  List<int[]> edges=new List<int[]>();
  HashSet<string> edgeSet=new HashSet<string>();
  Action<Point3D,Point3D> addSeg=(pa,pb)=>{
   if((pa-pb).Length<=1e-6)return;
   int u=getNode(pa),v=getNode(pb);
   if(u==v)return;
   string k=Math.Min(u,v)+":"+Math.Max(u,v);
   if(edgeSet.Add(k))edges.Add(new[]{u,v});
  };
  foreach(Model m in Scene.Items.Where(item=>item.Visible)){
   foreach(int[] w in m.Wires)for(int i=1;i<w.Length;i++)addSeg(m.Vertices[w[i-1]],m.Vertices[w[i]]);
  }
  for(int i=1;i<Draft.Count;i++)addSeg(Draft[i-1],Draft[i]);
  if(edges.Count==0)return targets;
  Dictionary<int,List<int>> adj=new Dictionary<int,List<int>>();
  foreach(int[] e in edges){
   if(!adj.ContainsKey(e[0]))adj[e[0]]=new List<int>();
   if(!adj.ContainsKey(e[1]))adj[e[1]]=new List<int>();
   adj[e[0]].Add(e[1]);adj[e[1]].Add(e[0]);
  }
  List<int> seeds=new List<int>();
  for(int i=0;i<nodes.Count;i++){
   if((nodes[i]-anchor).Length<=1e-3||(Draft.Count>0&&(nodes[i]-Draft[0]).Length<=1e-3)||(lineChainStart.HasValue&&(nodes[i]-lineChainStart.Value).Length<=1e-3))seeds.Add(i);
  }
  int anchorNode=-1;
  for(int i=0;i<nodes.Count;i++)if((nodes[i]-anchor).Length<=1e-3){anchorNode=i;break;}
  Dictionary<int,int> dist=new Dictionary<int,int>();
  Queue<int> q=new Queue<int>();
  if(anchorNode>=0){dist[anchorNode]=0;q.Enqueue(anchorNode);}
  else{foreach(int s in seeds){dist[s]=1;q.Enqueue(s);}}
  while(q.Count>0){
   int cur=q.Dequeue();
   int d=dist[cur];
   List<int> nbs;if(!adj.TryGetValue(cur,out nbs))continue;
   foreach(int nb in nbs){
    if(!dist.ContainsKey(nb)){dist[nb]=d+1;q.Enqueue(nb);}
   }
  }
  foreach(var kv in dist){
   int idx=kv.Key,d=kv.Value;
   Point3D pt=nodes[idx];
   if((pt-anchor).Length<=1e-5)continue;
   bool isOpenEnd=adj.ContainsKey(idx)&&adj[idx].Count==1;
   if(d>=2||(isOpenEnd&&Draft.Count>=2)){
    if(!targets.Any(t=>(t-pt).Length<=1e-4))targets.Add(pt);
   }
  }
  return targets;
 }
 public SnapResult FindSnap(Point screen,Point3D anchor,bool linear,bool hasAnchor,Vector3D? locked,SnapResult previous=null){
  if(!Snap)return null;SnapGeometry geometry=GetSnapGeometry();SnapResult best=null;double bestScore=double.MaxValue;
  Func<SnapKind,double> kindBonus=k=>{
   switch(k){
    case SnapKind.Close:return 20.0;
    case SnapKind.Endpoint:return Tool=="PushPull"?14.0:9.0;
    case SnapKind.Intersection:return 7.0;
    case SnapKind.Midpoint:case SnapKind.Perpendicular:case SnapKind.Center:case SnapKind.Origin:return 5.0;
    default:return 0.0;
   }
  };
  Func<SnapKind,double> kindRadius=k=>{
   switch(k){
    case SnapKind.Close:return Math.Max(28,SnapRadius);
    case SnapKind.Endpoint:return Tool=="PushPull"?Math.Max(28,SnapRadius):Math.Max(24,SnapRadius);
    case SnapKind.Intersection:case SnapKind.Midpoint:case SnapKind.Perpendicular:case SnapKind.Center:return Math.Max(18,SnapRadius-4);
    case SnapKind.OnEdge:return Math.Max(15,SnapRadius-6);
    default:return SnapRadius;
   }
  };
  Action<Point3D,SnapKind,bool,bool,Point3D?,string,double?> offerFull=null;
  offerFull=(point,kind,draft,isCorner,alignRef,alignAxis,customPixels)=>{
   if(hasAnchor&&kind!=SnapKind.Close&&(point-anchor).Length<1e-6)return;
   if(locked.HasValue&&linear&&hasAnchor&&!alignRef.HasValue&&Vector3D.CrossProduct(point-anchor,locked.Value).Length>=.0001){
    Vector3D ld=locked.Value;if(ld.Length>1e-8){
     ld.Normalize();
     double sProj=Vector3D.DotProduct(point-anchor,ld);
     if(Math.Abs(sProj)>1e-5){
      Point3D projPt=anchor+ld*sProj;
      Point scRef=Project(point),scProj=Project(projPt);
      if(scRef.X>-99999&&scProj.X>-99999){
       double px=Math.Min((scRef-screen).Length,(scProj-screen).Length);
       offerFull(projPt,SnapKind.Intersection,true,isCorner,point,AxisConstraint,px);
      }
     }
    }
    return;
   }
   if(!Eligible(point,anchor,linear,locked))return;
   Point p=Project(point);
   if(p.X<=-99999)return;
   double pixels=customPixels.HasValue?customPixels.Value:(p-screen).Length;
   bool retained=previous!=null&&previous.Kind==kind&&(previous.Point-point).Length<1e-7;
   double baseRadius=kind==SnapKind.Endpoint&&!isCorner?Math.Min(14,SnapRadius):kindRadius(kind);
   double radius=baseRadius*(retained?1.25:1.0);
   if(pixels>radius)return;
   double bonus=kind==SnapKind.Endpoint&&!isCorner?4.0:(kindBonus(kind)+(isCorner?6.0:0.0));
   double score=pixels-bonus-(retained?1.5:0.0);
   if(best!=null&&(score>bestScore+1e-6||(Math.Abs(score-bestScore)<=1e-6&&kind>=best.Kind)))return;
   if(!draft&&!alignRef.HasValue&&kind!=SnapKind.Close&&!SnapVisible(point))return;
   best=new SnapResult{Point=point,Kind=kind,Pixels=pixels,AlignmentRef=alignRef,AlignmentAxis=alignAxis};bestScore=score;
  };
  Action<Point3D,SnapKind,bool,bool> offerEx=(point,kind,draft,isCorner)=>offerFull(point,kind,draft,isCorner,null,null,null);
  Action<Point3D,SnapKind,bool> offer=(point,kind,draft)=>offerFull(point,kind,draft,false,null,null,null);
  // Closing a draft is available even when endpoint snapping is switched off.
  if((Tool=="Line"||Tool=="Freehand")&&Draft.Count>=3)for(int i=0;i<(Tool=="Freehand"?1:Draft.Count-2);i++)offerEx(Draft[i],SnapKind.Close,true,true);
  if((Tool=="Line"||Tool=="Freehand")&&hasAnchor){
   foreach(Point3D closePt in GetConnectedCloseTargets(anchor))offerEx(closePt,SnapKind.Close,true,true);
  }
  offerEx(new Point3D(),SnapKind.Origin,false,true);
  // O(1) 2D Screen-Space Uniform Grid lookup (only checks 3x3 cells around mouse cursor instead of 10,000+ scene vertices/edges!)
  bool useGrid=!locked.HasValue&&(geometry.CornerEndpoints.Count+geometry.Endpoints.Count+geometry.Edges.Count)>64;
  SnapScreenGrid sGrid=useGrid?GetSnapScreenGrid(geometry):null;
  int scx=sGrid!=null?(int)Math.Floor(screen.X/SnapScreenGrid.CellSize):0;
  int scy=sGrid!=null?(int)Math.Floor(screen.Y/SnapScreenGrid.CellSize):0;
  int cellRad=sGrid!=null?Math.Max(1,(int)Math.Ceiling(SnapRadius/SnapScreenGrid.CellSize)):1;

  if(SnapEndpoints){
   if(Tool!="Freehand")for(int i=0;i<Draft.Count-1;i++)offerEx(Draft[i],SnapKind.Endpoint,true,true);
   if(sGrid!=null){
    for(int dy=-cellRad;dy<=cellRad;dy++)for(int dx=-cellRad;dx<=cellRad;dx++){
     long ck=SnapScreenGrid.CellKey(scx+dx,scy+dy);
     List<Point3D> list;
     if(sGrid.CornerCells.TryGetValue(ck,out list))for(int i=0;i<list.Count;i++)offerEx(list[i],SnapKind.Endpoint,false,true);
     if(sGrid.EndpointCells.TryGetValue(ck,out list))for(int i=0;i<list.Count;i++)offerEx(list[i],SnapKind.Endpoint,false,false);
    }
   }else{
    foreach(Point3D p in geometry.CornerEndpoints)offerEx(p,SnapKind.Endpoint,false,true);
    foreach(Point3D p in geometry.Endpoints)offerEx(p,SnapKind.Endpoint,false,false);
   }
  }
  if(SnapCenters){
   if(sGrid!=null){
    for(int dy=-cellRad;dy<=cellRad;dy++)for(int dx=-cellRad;dx<=cellRad;dx++){
     List<Point3D> list;
     if(sGrid.CenterCells.TryGetValue(SnapScreenGrid.CellKey(scx+dx,scy+dy),out list))for(int i=0;i<list.Count;i++)offer(list[i],SnapKind.Center,false);
    }
   }else{
    foreach(Point3D p in geometry.Centers)offer(p,SnapKind.Center,false);
   }
  }
  List<Edge> nearby=new List<Edge>();
  Action<Edge> checkEdge=edge=>{Point a=Project(edge.A),b=Project(edge.B);Vector delta=b-a;if(delta.LengthSquared<1e-12)return;double t=Math.Max(0,Math.Min(1,Vector.Multiply(screen-a,delta)/delta.LengthSquared));if((a+delta*t-screen).Length>SnapRadius)return;nearby.Add(edge);
   if(SnapMidpoints)offer(edge.A+(edge.B-edge.A)*.5,SnapKind.Midpoint,false);
   Point3D? perpFoot=null;
   if(SnapPerpendicular&&hasAnchor){Point3D foot=SnapMath.Closest(anchor,edge);if((foot-edge.A).Length>1e-8&&(foot-edge.B).Length>1e-8&&(foot-anchor).Length>1e-8){perpFoot=foot;offer(foot,SnapKind.Perpendicular,false);}}
   if(locked.HasValue&&(SnapIntersections||SnapNearest)){Edge guide=new Edge(anchor-locked.Value*WidthWorld*10,anchor+locked.Value*WidthWorld*10);Point3D cross;if(SnapMath.Intersection(edge,guide,out cross))offer(cross,SnapIntersections?SnapKind.Intersection:SnapKind.OnEdge,false);}
   else if(linear&&hasAnchor&&(SnapIntersections||SnapNearest)){
    foreach(string axName in new[]{"X","Y","Z"}){
     Vector3D ax=InferenceMath.Axis(axName);
     Edge guide=new Edge(anchor-ax*WidthWorld*10,anchor+ax*WidthWorld*10);
     Point3D cross;
     if(SnapMath.Intersection(edge,guide,out cross)&&(cross-anchor).Length>1e-6){
      if(perpFoot.HasValue&&(cross-perpFoot.Value).Length<=1e-5)continue;
      offer(cross,SnapKind.OnEdge,false);
     }
    }
   }
   if(SnapNearest){Point3D nearest=InferenceMath.OnAxis(MouseRay(screen),edge.A,edge.B-edge.A,0);nearest=SnapMath.Closest(nearest,edge);offer(nearest,SnapKind.OnEdge,false);}
  };
  if(sGrid!=null){
   HashSet<Edge> seenEdges=new HashSet<Edge>();
   for(int dy=-cellRad;dy<=cellRad;dy++)for(int dx=-cellRad;dx<=cellRad;dx++){
    List<Edge> list;
    if(sGrid.EdgeCells.TryGetValue(SnapScreenGrid.CellKey(scx+dx,scy+dy),out list)){
     for(int i=0;i<list.Count;i++)if(seenEdges.Add(list[i]))checkEdge(list[i]);
    }
   }
  }else{
   foreach(Edge edge in geometry.Edges)checkEdge(edge);
  }
  for(int i=1;i<Draft.Count;i++)checkEdge(new Edge(Draft[i-1],Draft[i]));
  if(SnapIntersections)for(int i=0;i<nearby.Count;i++)for(int j=i+1;j<nearby.Count;j++){Point3D cross;if(SnapMath.Intersection(nearby[i],nearby[j],out cross))offer(cross,SnapKind.Intersection,false);}

  // Multi-axis & Reference-Point alignment in empty space (capped to 96 candidates so large projects never scan 30,000+ corners per mouse frame!)
  if(linear&&hasAnchor&&!locked.HasValue&&best==null){
   List<Point3D> refCandidates=new List<Point3D>(inferenceRefs);
   if(lineChainStart.HasValue)refCandidates.Add(lineChainStart.Value);
   refCandidates.AddRange(Draft);
   if(geometry.CornerEndpoints.Count<=96){
    refCandidates.AddRange(geometry.CornerEndpoints);
   }else{
    int startIdx=Math.Max(0,geometry.CornerEndpoints.Count-96);
    for(int ci=startIdx;ci<geometry.CornerEndpoints.Count;ci++)refCandidates.Add(geometry.CornerEndpoints[ci]);
   }
   foreach(string axName in new[]{"X","Y","Z"}){
    Vector3D ax=InferenceMath.Axis(axName);
    if((Project(anchor+ax*1000)-Project(anchor)).Length<8)continue;
    foreach(Point3D q in refCandidates){
     if((q-anchor).Length<1e-4)continue;
     double s=Vector3D.DotProduct(q-anchor,ax);
     if(Math.Abs(s)<1e-4)continue;
     Point3D pAlign=anchor+ax*s;
     Vector3D diff=q-pAlign;
     double diffLen=diff.Length;
     if(diffLen<1e-4)continue;
     Vector3D diffDir=diff/diffLen;
     bool orthoRef=Math.Abs(diffDir.X)>0.998||Math.Abs(diffDir.Y)>0.998||Math.Abs(diffDir.Z)>0.998;
     bool hoveredRef=inferenceRefs.Any(r=>(r-q).Length<1e-4);
     if(!orthoRef&&!hoveredRef)continue;
     Point scAlign=Project(pAlign);
     if(scAlign.X<=-99999)continue;
     double px=(scAlign-screen).Length;
     if(px<=Math.Min(20,SnapRadius)){
      offerFull(pAlign,SnapKind.Intersection,true,false,q,axName,px);
     }
    }
   }
  }
  if(best!=null&&!best.AlignmentRef.HasValue&&(best.Kind==SnapKind.Endpoint||best.Kind==SnapKind.Midpoint||best.Kind==SnapKind.Center)){
   inferenceRefs.RemoveAll(r=>(r-best.Point).Length<1e-4);
   inferenceRefs.Insert(0,best.Point);
   if(inferenceRefs.Count>6)inferenceRefs.RemoveAt(inferenceRefs.Count-1);
  }
  return best;
 }
 bool committingLineStep=false;
 public void CommitDraftWires(){
  if(Draft.Count<2)return;
  List<Point3D> pts=new List<Point3D>(Draft);
  Draft.Clear();
  for(int i=1;i<pts.Count;i++){
   Point3D a=pts[i-1],b=pts[i];
   if((b-a).Length>1e-7){
    CommitWireSegment(a,b);
    TryHealOpenFaces(a,b);
   }
  }
 }
 static bool PointNearBounds(Rect3D b,Point3D p,double pad){
  return !b.IsEmpty&&p.X>=b.X-pad&&p.X<=b.X+b.SizeX+pad&&p.Y>=b.Y-pad&&p.Y<=b.Y+b.SizeY+pad&&p.Z>=b.Z-pad&&p.Z<=b.Z+b.SizeZ+pad;
 }
 void MergeTouchingWireModels(Point3D a,Point3D b){
  double tol=1e-2;
  List<Model> touched=new List<Model>();
  for(int mi=0;mi<Scene.Items.Count;mi++){
   Model m=Scene.Items[mi];if(m==null||!m.Visible)continue;
   Rect3D mb=m.Bounds();
   if(!PointNearBounds(mb,a,tol)&&!PointNearBounds(mb,b,tol))continue;
   bool hit=false;
   for(int vi=0;vi<m.Vertices.Count;vi++){Point3D v=m.Vertices[vi];if((v-a).Length<=tol||(v-b).Length<=tol){hit=true;break;}}
   if(!hit){
    foreach(int[] w in m.Wires)for(int i=1;i<w.Length;i++)if(InferenceMath.SegmentDistance(a,m.Vertices[w[i-1]],m.Vertices[w[i]])<=tol||InferenceMath.SegmentDistance(b,m.Vertices[w[i-1]],m.Vertices[w[i]])<=tol){hit=true;break;}
   }
   if(hit)touched.Add(m);
  }
  if(touched.Count<2)return;
  Model primary=touched.FirstOrDefault(m=>m.Faces.Count>0)??touched[0];
  foreach(Model other in touched){
   if(other==primary||other.Faces.Count>0)continue;
   foreach(int[] w in other.Wires){
    for(int i=1;i<w.Length;i++){
     Point3D wa=other.Vertices[w[i-1]],wb=other.Vertices[w[i]];
     int ia=FindOrAddVertex(primary,wa),ib=FindOrAddVertex(primary,wb);
     if(ia!=ib)primary.Wires.Add(new[]{ia,ib});
    }
   }
   Scene.Items.Remove(other);
  }
 }
 void CommitWireSegment(Point3D a,Point3D b){
  MergeTouchingWireModels(a,b);
  Model target=null;
  double tol=1e-2;
  for(int mi=0;mi<Scene.Items.Count;mi++){
   Model m=Scene.Items[mi];if(m==null||!m.Visible)continue;
   Rect3D mb=m.Bounds();
   if(!PointNearBounds(mb,a,tol)&&!PointNearBounds(mb,b,tol))continue;
   for(int vi=0;vi<m.Vertices.Count;vi++){Point3D v=m.Vertices[vi];if((v-a).Length<=tol||(v-b).Length<=tol){target=m;break;}}
   if(target!=null)break;
  }
  bool savedCommitting=committingLineStep;
  committingLineStep=true;
  try{
   Scene.Checkpoint();
   if(target!=null){
    int va=FindOrAddVertex(target,a);
    int vb=FindOrAddVertex(target,b);
    if(va!=vb){
     target.Wires.Add(new[]{va,vb});
     target.InvalidateRegions();
    }
    int idx=Scene.Items.IndexOf(target);
    if(idx>=0)Selected=idx;
   }else{
    Model wireM=new Model{Name="Line "+(Scene.Items.Count+1)};
    wireM.Vertices.Add(a);wireM.Vertices.Add(b);
    wireM.Wires.Add(new[]{0,1});
    Scene.Items.Add(wireM);
    Selected=Scene.Items.Count-1;
   }
   pickEdges.Clear();
   InvalidateSnaps();
   Scene.Notify();
  }finally{committingLineStep=savedCommitting;}
 }
 static int FindOrAddVertex(Model m,Point3D p){
  for(int i=0;i<m.Vertices.Count;i++)if((m.Vertices[i]-p).Length<=1e-4)return i;
  FaceSubdivision.InsertVertexIntoModel(m,p);
  for(int i=0;i<m.Vertices.Count;i++)if((m.Vertices[i]-p).Length<=1e-3)return i;
  m.Vertices.Add(p);
  return m.Vertices.Count-1;
 }
 // The same path is used by mouse clicks and exact numeric coordinates.
 public bool AcceptLinePoint(Point3D point){
  if(!Geometry.Finite(point.X)||!Geometry.Finite(point.Y)||!Geometry.Finite(point.Z))throw new Exception("Invalid line coordinate.");
  bool splitAny=false;
  Point3D? prevDraftPt=Draft.Count>0?(Point3D?)Draft[Draft.Count-1]:null;
  for(int mi=0;mi<Scene.Items.Count;mi++){
   Model m=Scene.Items[mi];if(m==null||!m.Visible)continue;
   Rect3D mb=m.Bounds();
   if(PointNearBounds(mb,point,1e-2)&&FaceSubdivision.InsertVertexIntoModel(m,point))splitAny=true;
   if(prevDraftPt.HasValue&&PointNearBounds(mb,prevDraftPt.Value,1e-2)&&FaceSubdivision.InsertVertexIntoModel(m,prevDraftPt.Value))splitAny=true;
  }
  if(splitAny){pickEdges.Clear();InvalidateSnaps();}
  if(Draft.Count==0){lineChainStart=point;Draft.Add(point);PlaneOrigin=point;WorldCursor=point;overlay.InvalidateVisual();return true;}
  Point3D prev=Draft.Last();
  if((point-prev).Length<1e-7)return false;
  MergeTouchingWireModels(prev,point);
  if(Draft.Count>=2)MergeTouchingWireModels(Draft[0],point);
  if(TryHealOpenFaces(prev,point)){lineChainStart=null;return true;}
  if(ImprintLine(prev,point))return true;
  for(int i=0;i<Draft.Count-2;i++)if((point-Draft[i]).Length<1e-7){CommitLineLoop(Draft.Skip(i).ToList(),Draft.Take(i+1).ToList());lineChainStart=null;return true;}
  // A snapped point inside an earlier segment can close a loop as well.
  for(int i=0;i<Draft.Count-2;i++)if(InferenceMath.SegmentDistance(point,Draft[i],Draft[i+1])<1e-7){List<Point3D> loop=new List<Point3D>{point};loop.AddRange(Draft.Skip(i+1));List<Point3D> prefix=Draft.Take(i+1).Concat(new[]{point}).ToList();CommitLineLoop(loop,prefix);lineChainStart=null;return true;}
  lastDirection=point-prev;
  Draft.Add(point);
  WorldCursor=PlaneOrigin=point;
  MeasurementValue="";
  overlay.InvalidateVisual();
  Report("Line point added. Close the loop to create a face, or press Esc to finish.");
  return true;
 }
 void CommitLineLoop(List<Point3D> points,List<Point3D> prefix){Model face=Model.Profile(points,"Face "+(Scene.Items.Count+1));if(!InferenceMath.Coplanar(points,face.Normal(0)))throw new Exception("A closed face must be planar. Adjust the points or finish an open 3D path with Enter.");Model tail=null;if(prefix.Count>=2){tail=new Model{Name="Polyline "+(Scene.Items.Count+1)};tail.Vertices.AddRange(prefix);tail.Wires.Add(Enumerable.Range(0,prefix.Count).ToArray());}Draft.Clear();lineChainStart=null;Scene.Checkpoint();if(tail!=null)Scene.Items.Add(tail);Scene.Items.Add(face);Scene.Notify();Select(Scene.Items.Count-1,0);WorldCursor=PlaneOrigin=points[0];Cancel();Report("Closed shape created as a separate face. Push/Pull can add depth.");}
 public void CloseLine(){if(Draft.Count>=3)CommitLineLoop(Draft.ToList(),new List<Point3D>());else if(Draft.Count>=1&&lineChainStart.HasValue&&(lineChainStart.Value-Draft.Last()).Length>1e-5)AcceptLinePoint(lineChainStart.Value);}
 public void PreviewSnap(Point screen){mousePosition=screen;mouseInside=true;WorldCursor=ResolveTarget(screen);overlay.InvalidateVisual();}
 // Establish a plane from the actual snapped point, even when the cursor is
 // just outside a face at one of its corners. Preview and click stay identical.
 public Point3D ResolveDrawingClick(Point screen){Point3D point=ResolveTarget(screen);SnapResult snap=ActiveSnap;if(Draft.Count==0&&Tool!="Measure"&&AxisConstraint.Length==0){if(Tool=="Line"&&snap!=null&&snap.Kind<=SnapKind.Midpoint){PlaneOrigin=point;}else{Pick reference=HitSurface(snap==null?screen:Project(point));if(reference==null||!PointOnFace(Scene.Items[reference.Object],reference.Face,point)){reference=SupportingFace(point,screen);}if(reference!=null){Select(reference.Object,reference.Face);UseFacePlane();}else PlaneOrigin=point;}ActiveSnap=snap;if(snap!=null)Inference=SnapLabel(snap.Kind);}WorldCursor=point;return point;}
 Pick SupportingFace(Point3D point,Point screen){
  Pick best=null;double score=-1;
  Vector3D rayDir=MouseRay(screen).Direction;
  List<int> cands=null;
  if(Scene.Items.Count>12){
   cands=new List<int>();
   GetOrBuildSceneBvh().QueryBox(new Rect3D(point.X-0.02,point.Y-0.02,point.Z-0.02,0.04,0.04,0.04),0.02,cands);
  }
  int count=cands!=null?cands.Count:Scene.Items.Count;
  for(int ci=0;ci<count;ci++){
   int idx=cands!=null?cands[ci]:ci;
   Model model=Scene.Items[idx];
   if(model==null||!model.Visible||model.Faces.Count==0)continue;
   Rect3D mb=model.Bounds();
   if(!PointNearBounds(mb,point,1e-3))continue;
   for(int f=0;f<model.Faces.Count;f++){
    if(PointOnFace(model,f,point)){
     Vector3D normal=model.Normal(f);
     double value=Math.Abs(Vector3D.DotProduct(normal,Normal))*.75+Math.Abs(Vector3D.DotProduct(normal,rayDir))*.25;
     if(value>score){score=value;best=new Pick{Object=idx,Face=f,Point=point};}
    }
   }
  }
  return best;
 }
 static bool PointOnFace(Model model,int face,Point3D point){int[] f=model.Faces[face];Vector3D normal=model.Normal(face);double epsilon=Math.Max(1e-7,Math.Max(model.Bounds().SizeX,Math.Max(model.Bounds().SizeY,model.Bounds().SizeZ))*1e-8);if(Math.Abs(Vector3D.DotProduct(point-model.Vertices[f[0]],normal))>epsilon)return false;for(int i=0;i<f.Length;i++)if(InferenceMath.SegmentDistance(point,model.Vertices[f[i]],model.Vertices[f[(i+1)%f.Length]])<=epsilon)return true;Point p=Geometry.Flat(point,normal);bool inside=false;for(int i=0,j=f.Length-1;i<f.Length;j=i++){Point a=Geometry.Flat(model.Vertices[f[i]],normal),b=Geometry.Flat(model.Vertices[f[j]],normal);if((a.Y>p.Y)!=(b.Y>p.Y)&&p.X<(b.X-a.X)*(p.Y-a.Y)/(b.Y-a.Y)+a.X)inside=!inside;}return inside;}
 bool UsesSnapping {get{return new[]{"PushPull","Line","Freehand","Rectangle","Square","RoundedRect","Circle","Ellipse","Polygon","Arc","Spline","Bezier","Move","Measure"}.Contains(Tool);}}
 void DrawSnapFeedback(DrawingContext dc){
  if(!mouseInside||!UsesSnapping)return;
  Point p=Project(ActiveSnap!=null?ActiveSnap.Point:WorldCursor);
  if(operation&&Tool=="PushPull"&&ActiveSnap!=null&&Selected>=0&&Selected<Scene.Items.Count&&Face>=0&&Face<Scene.Items[Selected].Faces.Count){
   Vector3D n=Scene.Items[Selected].Normal(Face);
   Point pulledPt=Project(pullAnchor+n*extrudeDistance);
   Pen guidePen=new Pen(Brushes.SeaGreen,1.4){DashStyle=DashStyles.Dash};
   dc.DrawLine(guidePen,pulledPt,p);
   dc.DrawEllipse(Brushes.SeaGreen,null,pulledPt,3.5,3.5);
  }
  if(ActiveSnap!=null&&ActiveSnap.AlignmentRef.HasValue){
   Point refSc=Project(ActiveSnap.AlignmentRef.Value);
   if(refSc.X>-99999){
    Pen alignPen=new Pen(Brushes.DarkMagenta,1.4){DashStyle=DashStyles.Dash};
    dc.DrawLine(alignPen,refSc,p);
    dc.DrawRectangle(Brushes.White,new Pen(Brushes.DarkMagenta,1.8),new Rect(refSc-new Vector(4,4),new Size(8,8)));
   }
  }
  Brush color=ActiveSnap==null?InferenceBrush:ActiveSnap.AlignmentRef.HasValue?Brushes.DarkMagenta:ActiveSnap.Kind==SnapKind.Close?Brushes.DarkMagenta:ActiveSnap.Kind==SnapKind.Origin?Brushes.DarkOrange:Brushes.SeaGreen;Pen pen=new Pen(color,1.8);dc.DrawLine(new Pen(color,1),p-new Vector(9,0),p+new Vector(9,0));dc.DrawLine(new Pen(color,1),p-new Vector(0,9),p+new Vector(0,9));
  if(ActiveSnap==null)return;double r=5;SnapKind kind=ActiveSnap.Kind;
  if(kind==SnapKind.Endpoint)dc.DrawRectangle(Brushes.White,pen,new Rect(p-new Vector(r,r),new Size(r*2,r*2)));
  else if(kind==SnapKind.Center||kind==SnapKind.Close||kind==SnapKind.Origin){dc.DrawEllipse(Brushes.White,pen,p,6,6);dc.DrawEllipse(color,null,p,2,2);}
  else if(kind==SnapKind.Midpoint){StreamGeometry triangle=new StreamGeometry();using(StreamGeometryContext ctx=triangle.Open()){ctx.BeginFigure(p-new Vector(0,6),true,true);ctx.LineTo(p+new Vector(6,5),true,false);ctx.LineTo(p+new Vector(-6,5),true,false);}dc.DrawGeometry(Brushes.White,pen,triangle);}
  else if(kind==SnapKind.Intersection){dc.DrawLine(new Pen(Brushes.White,4),p-new Vector(r,r),p+new Vector(r,r));dc.DrawLine(pen,p-new Vector(r,r),p+new Vector(r,r));dc.DrawLine(pen,p+new Vector(-r,r),p+new Vector(r,-r));}
  else if(kind==SnapKind.Perpendicular){dc.DrawLine(pen,p+new Vector(-5,-5),p+new Vector(-5,5));dc.DrawLine(pen,p+new Vector(-5,5),p+new Vector(5,5));}
  else dc.DrawEllipse(Brushes.White,pen,p,4,4);
  string label=ActiveSnap.AlignmentRef.HasValue?((ActiveSnap.AlignmentAxis!=null&&ActiveSnap.AlignmentAxis.Length>0?"On "+ActiveSnap.AlignmentAxis+" axis · ":"")+"Aligned with point"):SnapLabel(kind);FormattedText text=new FormattedText(label,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),12,color,VisualTreeHelper.GetDpi(this).PixelsPerDip);Point location=new Point(Math.Max(4,Math.Min(ActualWidth-text.Width-20,p.X+16)),Math.Max(38,Math.Min(ActualHeight-text.Height-12,p.Y+14)));dc.DrawRoundedRectangle(Brushes.White,new Pen(color,.7),new Rect(location-new Vector(5,3),new Size(text.Width+10,text.Height+6)),3,3);dc.DrawText(text,location);
 }
 public void AddSnapSettings(Panel settings){settings.Children.Add(new TextBlock{Text="Object Snaps",Margin=new Thickness(0,9,0,5),FontWeight=FontWeights.SemiBold});AddSnapToggle(settings,"Endpoints",()=>SnapEndpoints,v=>SnapEndpoints=v);AddSnapToggle(settings,"Midpoints",()=>SnapMidpoints,v=>SnapMidpoints=v);AddSnapToggle(settings,"Centers",()=>SnapCenters,v=>SnapCenters=v);AddSnapToggle(settings,"Intersections",()=>SnapIntersections,v=>SnapIntersections=v);AddSnapToggle(settings,"Nearest point on edge",()=>SnapNearest,v=>SnapNearest=v);AddSnapToggle(settings,"Perpendicular",()=>SnapPerpendicular,v=>SnapPerpendicular=v);}
 void AddSnapToggle(Panel panel,string text,Func<bool> read,Action<bool> write){CheckBox toggle=new CheckBox{Content=text,IsChecked=read(),Margin=new Thickness(0,3,0,3)};toggle.Click+=(s,e)=>{write(toggle.IsChecked==true);ActiveSnap=null;Focus();overlay.InvalidateVisual();};panel.Children.Add(toggle);}
}
}
