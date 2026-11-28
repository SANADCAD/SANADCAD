using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
public class FaceCutResult {
 public Model Model;public int Face;public bool Changed;
 public List<double[]> Coverage=new List<double[]>();
}
// A planar straight-line graph. Every crossing and T-junction is noded before
// bounded cells are extracted; existing face borders participate in the graph.
public static class FaceSubdivision {
 class Segment {public Point A,B;public bool Intentional;public Segment(Point a,Point b,bool intentional){A=a;B=b;Intentional=intentional;}}
 class Graph {
  public List<Point> Points=new List<Point>();public HashSet<string> Edges=new HashSet<string>();public HashSet<string> Cuts=new HashSet<string>();public double Epsilon;
  public int Vertex(Point p){for(int i=0;i<Points.Count;i++)if((Points[i]-p).Length<=Epsilon)return i;Points.Add(p);return Points.Count-1;}
  public void Add(int a,int b,bool cut){if(a==b)return;string key=Key(a,b);Edges.Add(key);if(cut)Cuts.Add(key);}
 }
 static string Key(int a,int b){return Math.Min(a,b)+":"+Math.Max(a,b);}
 static int[] Pair(string key){return key.Split(':').Select(int.Parse).ToArray();}
 static double Cross(Vector a,Vector b){return a.X*b.Y-a.Y*b.X;}
 static double Along(Point p,Point a,Point b){Vector d=b-a;return d.LengthSquared<1e-25?0:Vector.Multiply(p-a,d)/d.LengthSquared;}
 static bool On(Point p,Point a,Point b,double epsilon){double t=Along(p,a,b);return t>=-1e-6&&t<=1+1e-6&&(p-(a+(b-a)*Math.Max(0,Math.Min(1,t)))).Length<=epsilon;}
 public static bool Inside(Point p,Point[] polygon,double epsilon){bool inside=false;for(int i=0,j=polygon.Length-1;i<polygon.Length;j=i++){Point a=polygon[i],b=polygon[j];if(On(p,a,b,epsilon))return true;if((a.Y>p.Y)!=(b.Y>p.Y)&&p.X<(b.X-a.X)*(p.Y-a.Y)/(b.Y-a.Y)+a.X)inside=!inside;}return inside;}
 static List<Point> Crossings(Segment a,Segment b,double epsilon){List<Point> points=new List<Point>();Vector u=a.B-a.A,v=b.B-b.A;double den=Cross(u,v);double tTol=Math.Max(1e-6,epsilon/Math.Max(1e-6,u.Length)),sTol=Math.Max(1e-6,epsilon/Math.Max(1e-6,v.Length));if(Math.Abs(den)>Math.Max(1e-20,u.Length*v.Length*1e-12)){double t=Cross(b.A-a.A,v)/den,s=Cross(b.A-a.A,u)/den;if(t>=-tTol&&t<=1+tTol&&s>=-sTol&&s<=1+sTol)points.Add(a.A+u*Math.Max(0,Math.Min(1,t)));}else{foreach(Point p in new[]{a.A,a.B,b.A,b.B})if(On(p,a.A,a.B,epsilon)&&On(p,b.A,b.B,epsilon)&&!points.Any(q=>(q-p).Length<epsilon))points.Add(p);}return points;}
 static List<Segment> Clip(Segment stroke,List<Segment> borders,Func<Point,bool> within,double epsilon,out List<double[]> coverage){List<double> cuts=new List<double>{0,1};foreach(Segment edge in borders)foreach(Point p in Crossings(stroke,edge,epsilon))cuts.Add(Math.Max(0,Math.Min(1,Along(p,stroke.A,stroke.B))));cuts=cuts.OrderBy(t=>t).ToList();List<Segment> result=new List<Segment>();coverage=new List<double[]>();for(int i=1;i<cuts.Count;i++){double a=cuts[i-1],b=cuts[i];if((b-a)*(stroke.B-stroke.A).Length<=epsilon)continue;if(within(stroke.A+(stroke.B-stroke.A)*((a+b)/2))){result.Add(new Segment(stroke.A+(stroke.B-stroke.A)*a,stroke.A+(stroke.B-stroke.A)*b,true));coverage.Add(new[]{a,b});}}return result;}
 static Graph Node(List<Segment> segments,double epsilon){
  if(segments.Count>4096)throw new Exception("This planar face has too many edges to subdivide interactively (limit: 4096).");
  Graph graph=new Graph{Epsilon=epsilon};
  double cell=Math.Max(1e-4,epsilon*4.0);
  Dictionary<long,List<int>> ptGrid=new Dictionary<long,List<int>>(segments.Count*2);
  Func<Point,int> getOrAddPt=p=>{
   int gx=(int)Math.Floor(p.X/cell),gy=(int)Math.Floor(p.Y/cell);
   for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){
    long k=((long)(gx+dx)<<32)|(uint)(gy+dy);
    List<int> bucket;
    if(ptGrid.TryGetValue(k,out bucket)){
     for(int bi=0;bi<bucket.Count;bi++){int idx=bucket[bi];if((graph.Points[idx]-p).Length<=epsilon)return idx;}
    }
   }
   int id=graph.Points.Count;graph.Points.Add(p);
   long ck=((long)gx<<32)|(uint)gy;
   List<int> nb;if(!ptGrid.TryGetValue(ck,out nb)){nb=new List<int>(4);ptGrid[ck]=nb;}
   nb.Add(id);
   return id;
  };
  foreach(Segment edge in segments){getOrAddPt(edge.A);getOrAddPt(edge.B);}
  // Sweep-line X-sorted intersection detection (eliminates O(n^2) all-pairs check!)
  int sc=segments.Count;
  int[] order=new int[sc];
  double[] minX=new double[sc],maxX=new double[sc],minY=new double[sc],maxY=new double[sc];
  for(int i=0;i<sc;i++){
   order[i]=i;
   Segment s=segments[i];
   minX[i]=Math.Min(s.A.X,s.B.X)-epsilon;maxX[i]=Math.Max(s.A.X,s.B.X)+epsilon;
   minY[i]=Math.Min(s.A.Y,s.B.Y)-epsilon;maxY[i]=Math.Max(s.A.Y,s.B.Y)+epsilon;
  }
  Array.Sort(order,(a,b)=>minX[a].CompareTo(minX[b]));
  for(int oi=0;oi<sc;oi++){
   int i=order[oi];double xi1=maxX[i],yi0=minY[i],yi1=maxY[i];
   for(int oj=oi+1;oj<sc;oj++){
    int j=order[oj];
    if(minX[j]>xi1)break;
    if(maxY[j]<yi0||minY[j]>yi1)continue;
    foreach(Point p in Crossings(segments[i],segments[j],epsilon))getOrAddPt(p);
   }
  }
  // Spatial grid point-on-segment lookup (O(N) instead of O(N^2)!)
  for(int i=0;i<sc;i++){
   Segment edge=segments[i];
   int x0=(int)Math.Floor(minX[i]/cell)-1,x1=(int)Math.Floor(maxX[i]/cell)+1;
   int y0=(int)Math.Floor(minY[i]/cell)-1,y1=(int)Math.Floor(maxY[i]/cell)+1;
   List<int> ids=new List<int>(4);
   if((long)(x1-x0+1)*(y1-y0+1)<=256){
    for(int gy=y0;gy<=y1;gy++)for(int gx=x0;gx<=x1;gx++){
     List<int> bucket;
     if(ptGrid.TryGetValue(((long)gx<<32)|(uint)gy,out bucket)){
      for(int bi=0;bi<bucket.Count;bi++){int pid=bucket[bi];if(On(graph.Points[pid],edge.A,edge.B,epsilon))ids.Add(pid);}
     }
    }
   }else{
    for(int pid=0;pid<graph.Points.Count;pid++)if(On(graph.Points[pid],edge.A,edge.B,epsilon))ids.Add(pid);
   }
   ids.Sort((a,b)=>Along(graph.Points[a],edge.A,edge.B).CompareTo(Along(graph.Points[b],edge.A,edge.B)));
   for(int k=1;k<ids.Count;k++)graph.Add(ids[k-1],ids[k],edge.Intentional);
  }
  return graph;
 }
 static Dictionary<int,List<int>> Adjacency(Graph graph){Dictionary<int,List<int>> adjacency=new Dictionary<int,List<int>>();foreach(string key in graph.Edges){int[] edge=Pair(key);foreach(int i in edge)if(!adjacency.ContainsKey(i))adjacency[i]=new List<int>();adjacency[edge[0]].Add(edge[1]);adjacency[edge[1]].Add(edge[0]);}return adjacency;}
 static void RemoveBridges(Graph graph){var adjacency=Adjacency(graph);Dictionary<int,int> visited=new Dictionary<int,int>(),low=new Dictionary<int,int>();List<string> bridges=new List<string>();int time=0;Action<int,int> walk=null;walk=(a,parent)=>{visited[a]=low[a]=++time;foreach(int b in adjacency[a]){if(b==parent)continue;if(!visited.ContainsKey(b)){walk(b,a);low[a]=Math.Min(low[a],low[b]);if(low[b]>visited[a])bridges.Add(Key(a,b));}else low[a]=Math.Min(low[a],visited[b]);}};foreach(int vertex in adjacency.Keys)if(!visited.ContainsKey(vertex))walk(vertex,-1);foreach(string bridge in bridges)graph.Edges.Remove(bridge);}
 static List<HashSet<int>> Components(Graph graph){var adjacency=Adjacency(graph);HashSet<int> seen=new HashSet<int>();List<HashSet<int>> result=new List<HashSet<int>>();foreach(int start in adjacency.Keys){if(!seen.Add(start))continue;HashSet<int> component=new HashSet<int>();Stack<int> queue=new Stack<int>();queue.Push(start);while(queue.Count>0){int a=queue.Pop();component.Add(a);foreach(int b in adjacency[a])if(seen.Add(b))queue.Push(b);}result.Add(component);}return result;}
 static bool BridgeVisible(Graph graph,int a,int b,Func<Point,bool> within){Point p=graph.Points[a],q=graph.Points[b];if((p-q).Length<graph.Epsilon)return false;Segment candidate=new Segment(p,q,false);foreach(string key in graph.Edges){int[] edge=Pair(key);foreach(Point crossing in Crossings(candidate,new Segment(graph.Points[edge[0]],graph.Points[edge[1]],false),graph.Epsilon))if((crossing-p).Length>graph.Epsilon&&(crossing-q).Length>graph.Epsilon)return false;}foreach(double t in new[]{.1,.3,.5,.7,.9})if(!within(p+(q-p)*t))return false;return true;}
 // Two noncrossing, nonintentional connectors turn an annular region into
 // simple polygons. Region grouping hides these connectors from the user.
 static void ConnectLoops(Graph graph,Func<Point,bool> within){for(int guard=0;guard<64;guard++){List<HashSet<int>> groups=Components(graph);if(groups.Count<2)return;bool joined=false;for(int i=0;i<groups.Count&&!joined;i++)for(int j=i+1;j<groups.Count&&!joined;j++){var pairs=groups[i].SelectMany(a=>groups[j].Select(b=>new{A=a,B=b,D=(graph.Points[a]-graph.Points[b]).LengthSquared})).OrderBy(p=>p.D).ToList();foreach(var first in pairs){if(!BridgeVisible(graph,first.A,first.B,within))continue;string firstKey=Key(first.A,first.B);graph.Add(first.A,first.B,false);var second=pairs.FirstOrDefault(p=>p.A!=first.A&&p.B!=first.B&&BridgeVisible(graph,p.A,p.B,within));if(second!=null){graph.Add(second.A,second.B,false);joined=true;break;}graph.Edges.Remove(firstKey);}}if(!joined)return;}throw new Exception("Too many disconnected loops on this face.");}
 static List<int[]> Cells(Graph graph){var adjacency=Adjacency(graph);foreach(var item in adjacency){Point origin=graph.Points[item.Key];item.Value.Sort((a,b)=>Math.Atan2(graph.Points[a].Y-origin.Y,graph.Points[a].X-origin.X).CompareTo(Math.Atan2(graph.Points[b].Y-origin.Y,graph.Points[b].X-origin.X)));}HashSet<string> used=new HashSet<string>();List<int[]> cells=new List<int[]>();foreach(var item in adjacency)foreach(int neighbor in item.Value){int a=item.Key,b=neighbor;if(used.Contains(a+">"+b))continue;List<int> cycle=new List<int>();int startA=a,startB=b;bool closed=false;for(int guard=0;guard<=graph.Edges.Count*2;guard++){if(!used.Add(a+">"+b))break;cycle.Add(a);List<int> next=adjacency[b];int c=next[(next.IndexOf(a)+next.Count-1)%next.Count];a=b;b=c;if(a==startA&&b==startB){closed=true;break;}}if(!closed||cycle.Count<3)continue;double area=0;for(int k=0;k<cycle.Count;k++){Point p=graph.Points[cycle[k]],q=graph.Points[cycle[(k+1)%cycle.Count]];area+=p.X*q.Y-q.X*p.Y;}if(area>graph.Epsilon*graph.Epsilon)cells.Add(cycle.ToArray());}return cells;}
 public static FaceCutResult Insert(Model source,Edge stroke,Vector3D preferredNormal){return InsertStrokes(source,new[]{stroke},preferredNormal,false);}
 public static FaceCutResult InsertLoop(Model source,Model profile){int[] loop=profile.Faces[0];List<Edge> strokes=new List<Edge>();for(int i=0;i<loop.Length;i++)strokes.Add(new Edge(profile.Vertices[loop[i]],profile.Vertices[loop[(i+1)%loop.Length]]));return InsertStrokes(source,strokes,profile.Normal(0),true);}
 static FaceCutResult InsertStrokes(Model source,IList<Edge> strokes,Vector3D preferredNormal,bool requireFull){Edge stroke=strokes[0];
  bool preserveClosure=source.IsClosed();HashSet<int> active=new HashSet<int>(source.Faces.Concat(source.Wires).SelectMany(f=>f));if(active.Count<source.Vertices.Count){source=source.Copy();source.CompactVertices();}
  Vector3D delta=stroke.B-stroke.A;if(delta.Length<1e-7)return null;int seed=-1;double best=-1;
  for(int f=0;f<source.Faces.Count;f++){Vector3D n=source.Normal(f);Point3D o=source.Vertices[source.Faces[f][0]];if(strokes.Any(e=>Math.Abs(Vector3D.DotProduct(e.A-o,n))>1e-3||Math.Abs(Vector3D.DotProduct(e.B-o,n))>1e-3))continue;double score=Math.Abs(Vector3D.DotProduct(n,preferredNormal));if(score>best){seed=f;best=score;}}
  if(seed<0)return null;Vector3D normal=source.Normal(seed);Point3D origin=source.Vertices[source.Faces[seed][0]];Vector3D u=source.Vertices[source.Faces[seed][1]]-origin;u.Normalize();Vector3D v=Vector3D.CrossProduct(normal,u);v.Normalize();Func<Point3D,Point> flat=p=>new Point(Vector3D.DotProduct(p-origin,u),Vector3D.DotProduct(p-origin,v));Func<Point,Point3D> world=p=>origin+u*p.X+v*p.Y;
  List<int> patch=Enumerable.Range(0,source.Faces.Count).Where(f=>Vector3D.DotProduct(source.Normal(f),normal)>.9999&&source.Faces[f].All(i=>Math.Abs(Vector3D.DotProduct(source.Vertices[i]-origin,normal))<1e-3)).ToList();List<Point[]> footprint=patch.Select(f=>source.Faces[f].Select(i=>flat(source.Vertices[i])).ToArray()).ToList();double span=footprint.SelectMany(p=>p).Select(p=>(p-new Point()).Length).DefaultIfEmpty(1).Max(),epsilon=Math.Max(1e-5,span*1e-6);Func<Point,bool> within=p=>footprint.Any(polygon=>Inside(p,polygon,epsilon));
  Dictionary<string,int> uses=new Dictionary<string,int>();Dictionary<string,int[]> pairIds=new Dictionary<string,int[]>();foreach(int f in patch){int[] face=source.Faces[f];for(int j=0;j<face.Length;j++){int a=face[j],b=face[(j+1)%face.Length];string key=Key(a,b);if(!uses.ContainsKey(key)){uses[key]=0;pairIds[key]=new[]{a,b};}uses[key]++;}}
  List<int[]> borderPairs=uses.Where(p=>p.Value==1).Select(p=>pairIds[p.Key]).ToList();
  List<Segment> borders=borderPairs.Select(p=>new Segment(flat(source.Vertices[p[0]]),flat(source.Vertices[p[1]]),false)).ToList();
  List<Segment> existing=new List<Segment>(borders);foreach(int[] wire in source.Wires)for(int j=1;j<wire.Length;j++){Point3D a=source.Vertices[wire[j-1]],b=source.Vertices[wire[j]];if(Math.Abs(Vector3D.DotProduct(a-origin,normal))>1e-3||Math.Abs(Vector3D.DotProduct(b-origin,normal))>1e-3)continue;List<double[]> ignored;existing.AddRange(Clip(new Segment(flat(a),flat(b),true),borders,within,epsilon,out ignored));}
  double snapTol=Math.Max(1e-3,span*2e-3);
  Func<Point,Vector,Point> snapEndpoint=(pt,dir)=>{
   double bestV=snapTol;Point snapped=pt;bool foundV=false;
   foreach(Segment seg in existing){
    if((seg.A-pt).Length<bestV){bestV=(seg.A-pt).Length;snapped=seg.A;foundV=true;}
    if((seg.B-pt).Length<bestV){bestV=(seg.B-pt).Length;snapped=seg.B;foundV=true;}
   }
   if(foundV)return snapped;
   double bestE=snapTol;
   foreach(Segment seg in existing){
    double t=Math.Max(0,Math.Min(1,Along(pt,seg.A,seg.B)));
    Point proj=seg.A+(seg.B-seg.A)*t;
    double d=(proj-pt).Length;
    if(d<bestE){bestE=d;snapped=proj;}
   }
   return snapped;
  };
  List<double[]> coverage=new List<double[]>();List<Segment> drawn=new List<Segment>();foreach(Edge edge in strokes){Point sA=flat(edge.A),sB=flat(edge.B);if(!requireFull){Vector d=sB-sA;sA=snapEndpoint(sA,-d);sB=snapEndpoint(sB,d);}List<double[]> ranges;List<Segment> clipped=Clip(new Segment(sA,sB,true),borders,within,epsilon,out ranges);if(requireFull&&ranges.Sum(r=>r[1]-r[0])<1-1e-5)return null;coverage.AddRange(ranges);drawn.AddRange(clipped);}if(drawn.Count==0)return null;
  bool newEdge=drawn.Any(segment=>!existing.Any(e=>On(segment.A,e.A,e.B,epsilon)&&On(segment.B,e.A,e.B,epsilon)));if(!newEdge)return new FaceCutResult{Model=source,Face=seed,Changed=false,Coverage=coverage};List<Segment> all=new List<Segment>(existing);all.AddRange(drawn);Graph graph=Node(all,epsilon);HashSet<string> intentional=new HashSet<string>(graph.Cuts);RemoveBridges(graph);ConnectLoops(graph,within);List<int[]> cycles=Cells(graph);
  Model result=source.Copy();
  Func<Point,Point3D> worldSnapped=p2=>{
   Point3D p3=world(p2);
   for(int i=0;i<result.Vertices.Count;i++)if((result.Vertices[i]-p3).Length<=epsilon*2)return result.Vertices[i];
   foreach(int[] bp in borderPairs){
    Point3D ba=source.Vertices[bp[0]],bb=source.Vertices[bp[1]];
    if(InferenceMath.SegmentDistance(p3,ba,bb)<=snapTol){
     return SnapMath.Closest(p3,new Edge(ba,bb));
    }
   }
   return p3;
  };
  Func<Point3D,int> vertex=p=>{for(int i=0;i<result.Vertices.Count;i++)if((result.Vertices[i]-p).Length<=epsilon*2)return i;result.Vertices.Add(p);return result.Vertices.Count-1;};int[] indices=graph.Points.Select(p=>vertex(worldSnapped(p))).ToArray();List<int[]> faces=new List<int[]>();foreach(int[] cycle in cycles){int[] ids=cycle.Select(i=>indices[i]).ToArray();List<Point3D> points=ids.Select(i=>result.Vertices[i]).ToList();if(!Geometry.SimplePolygon(points,normal))throw new Exception("Cannot subdivide this face into simple regions.");List<int[]> triangles=Geometry.Triangulate(result.Vertices,ids,normal);int[] triangle=triangles[0];Point3D center=result.Vertices[triangle[0]]+(result.Vertices[triangle[1]]-result.Vertices[triangle[0]])/3+(result.Vertices[triangle[2]]-result.Vertices[triangle[0]])/3;if(within(flat(center)))faces.Add(ids);}
  double oldArea=patch.Sum(f=>source.FaceArea(f)),newArea=faces.Sum(f=>Geometry.Triangulate(result.Vertices,f,normal).Sum(t=>Vector3D.CrossProduct(result.Vertices[t[1]]-result.Vertices[t[0]],result.Vertices[t[2]]-result.Vertices[t[0]]).Length/2));if(faces.Count==0||Math.Abs(oldArea-newArea)>Math.Max(1e-3,oldArea*1e-3))throw new Exception("Face subdivision could not preserve the original surface area. No change was applied.");
  result.Faces=source.Faces.Where((f,i)=>!patch.Contains(i)).Select(f=>(int[])f.Clone()).ToList();int first=result.Faces.Count;result.Faces.AddRange(faces);List<int[]> wires=new List<int[]>();foreach(int[] wire in source.Wires)for(int j=1;j<wire.Length;j++){int[] split=SplitEdge(wire[j-1],wire[j],result.Vertices,epsilon*2);for(int k=1;k<split.Length;k++)wires.Add(new[]{split[k-1],split[k]});}foreach(string key in intentional){int[] edge=Pair(key);wires.Add(new[]{indices[edge[0]],indices[edge[1]]});}HashSet<string> unique=new HashSet<string>();result.Wires=wires.Where(e=>e[0]!=e[1]&&unique.Add(Key(e[0],e[1]))).ToList();ConformBorders(result);if(preserveClosure&&!result.IsClosed())throw new Exception("The profile could not preserve the solid's shared borders. No change was applied.");int selected=Enumerable.Range(first,faces.Count).OrderBy(result.RegionArea).First();return new FaceCutResult{Model=result,Face=result.RegionFace(selected),Changed=true,Coverage=coverage};
 }
 // Every incident face must use the same segments of a shared edge. This
 // only inserts existing collinear vertices; it never fills a missing face.
 public static bool BoundsTouch(Model m1,Model m2,double tol=1e-2){
  if(m1==null||m2==null||m1.Vertices.Count==0||m2.Vertices.Count==0)return false;
  Rect3D b1=m1.Bounds(),b2=m2.Bounds();
  if(b1.IsEmpty||b2.IsEmpty)return false;
  return b2.X<=b1.X+b1.SizeX+tol&&b2.X+b2.SizeX+tol>=b1.X&&
         b2.Y<=b1.Y+b1.SizeY+tol&&b2.Y+b2.SizeY+tol>=b1.Y&&
         b2.Z<=b1.Z+b1.SizeZ+tol&&b2.Z+b2.SizeZ+tol>=b1.Z;
 }
 public static void ConformTouching(Model m1,Model m2){
  if(m1==null||m2==null)return;
  if(!BoundsTouch(m1,m2,1e-2))return;
  Rect3D b1=m1.Bounds(),b2=m2.Bounds();
  double pad=1e-2;
  double iMinX=Math.Max(b1.X,b2.X)-pad,iMaxX=Math.Min(b1.X+b1.SizeX,b2.X+b2.SizeX)+pad;
  double iMinY=Math.Max(b1.Y,b2.Y)-pad,iMaxY=Math.Min(b1.Y+b1.SizeY,b2.Y+b2.SizeY)+pad;
  double iMinZ=Math.Max(b1.Z,b2.Z)-pad,iMaxZ=Math.Min(b1.Z+b1.SizeZ,b2.Z+b2.SizeZ)+pad;
  if(iMinX>iMaxX||iMinY>iMaxY||iMinZ>iMaxZ)return;
  bool c1=false,c2=false;
  for(int i=0;i<m2.Vertices.Count;i++){
   Point3D p2=m2.Vertices[i];
   if(p2.X<iMinX||p2.X>iMaxX||p2.Y<iMinY||p2.Y>iMaxY||p2.Z<iMinZ||p2.Z>iMaxZ)continue;
   for(int j=0;j<m1.Vertices.Count;j++){
    Point3D p1=m1.Vertices[j];
    if((p1-p2).LengthSquared<1e-6){if(p1!=p2){m2.Vertices[i]=p1;c2=true;}break;}
   }
  }
  bool ix1,ix2;
  InsertEdgeIntersections(m1,m2,out ix1,out ix2);
  if(ix1)c1=true;if(ix2)c2=true;
  if(InsertCollinearVerticesTracked(m1,m2))c1=true;
  if(InsertCollinearVerticesTracked(m2,m1))c2=true;
  if(c1)ConformBorders(m1);
  if(c2)ConformBorders(m2);
 }
 static void CollectEdgesInBox(Model m,double minX,double maxX,double minY,double maxY,double minZ,double maxZ,List<Edge> list){
  HashSet<long> seen=new HashSet<long>();
  for(int f=0;f<m.Faces.Count;f++){
   int[] fl=m.Faces[f];
   for(int i=0;i<fl.Length;i++){
    int a=fl[i],b=fl[(i+1)%fl.Length];
    long k=a<b?(((long)a<<32)|(uint)b):(((long)b<<32)|(uint)a);
    if(!seen.Add(k))continue;
    Point3D pa=m.Vertices[a],pb=m.Vertices[b];
    if(Math.Max(pa.X,pb.X)<minX||Math.Min(pa.X,pb.X)>maxX)continue;
    if(Math.Max(pa.Y,pb.Y)<minY||Math.Min(pa.Y,pb.Y)>maxY)continue;
    if(Math.Max(pa.Z,pb.Z)<minZ||Math.Min(pa.Z,pb.Z)>maxZ)continue;
    list.Add(new Edge(pa,pb));
   }
  }
  for(int w=0;w<m.Wires.Count;w++){
   int[] wl=m.Wires[w];
   for(int i=1;i<wl.Length;i++){
    int a=wl[i-1],b=wl[i];
    long k=a<b?(((long)a<<32)|(uint)b):(((long)b<<32)|(uint)a);
    if(!seen.Add(k))continue;
    Point3D pa=m.Vertices[a],pb=m.Vertices[b];
    if(Math.Max(pa.X,pb.X)<minX||Math.Min(pa.X,pb.X)>maxX)continue;
    if(Math.Max(pa.Y,pb.Y)<minY||Math.Min(pa.Y,pb.Y)>maxY)continue;
    if(Math.Max(pa.Z,pb.Z)<minZ||Math.Min(pa.Z,pb.Z)>maxZ)continue;
    list.Add(new Edge(pa,pb));
   }
  }
 }
 static void InsertEdgeIntersections(Model m1,Model m2,out bool c1,out bool c2){
  c1=false;c2=false;
  Rect3D b1=m1.Bounds(),b2=m2.Bounds();
  double pad=1e-3;
  double iMinX=Math.Max(b1.X,b2.X)-pad,iMaxX=Math.Min(b1.X+b1.SizeX,b2.X+b2.SizeX)+pad;
  double iMinY=Math.Max(b1.Y,b2.Y)-pad,iMaxY=Math.Min(b1.Y+b1.SizeY,b2.Y+b2.SizeY)+pad;
  double iMinZ=Math.Max(b1.Z,b2.Z)-pad,iMaxZ=Math.Min(b1.Z+b1.SizeZ,b2.Z+b2.SizeZ)+pad;
  if(iMinX>iMaxX||iMinY>iMaxY||iMinZ>iMaxZ)return;
  List<Edge> e1List=new List<Edge>(),e2List=new List<Edge>();
  CollectEdgesInBox(m1,iMinX,iMaxX,iMinY,iMaxY,iMinZ,iMaxZ,e1List);
  if(e1List.Count==0)return;
  CollectEdgesInBox(m2,iMinX,iMaxX,iMinY,iMaxY,iMinZ,iMaxZ,e2List);
  if(e2List.Count==0)return;
  List<Point3D> crosses=new List<Point3D>();
  for(int i=0;i<e1List.Count;i++){
   Edge ea=e1List[i];
   double ax0=Math.Min(ea.A.X,ea.B.X)-pad,ax1=Math.Max(ea.A.X,ea.B.X)+pad;
   double ay0=Math.Min(ea.A.Y,ea.B.Y)-pad,ay1=Math.Max(ea.A.Y,ea.B.Y)+pad;
   double az0=Math.Min(ea.A.Z,ea.B.Z)-pad,az1=Math.Max(ea.A.Z,ea.B.Z)+pad;
   for(int j=0;j<e2List.Count;j++){
    Edge eb=e2List[j];
    if(Math.Max(eb.A.X,eb.B.X)<ax0||Math.Min(eb.A.X,eb.B.X)>ax1)continue;
    if(Math.Max(eb.A.Y,eb.B.Y)<ay0||Math.Min(eb.A.Y,eb.B.Y)>ay1)continue;
    if(Math.Max(eb.A.Z,eb.B.Z)<az0||Math.Min(eb.A.Z,eb.B.Z)>az1)continue;
    Point3D cross;
    if(SnapMath.Intersection(ea,eb,out cross))crosses.Add(cross);
   }
  }
  foreach(Point3D cp in crosses){
   if(InsertVertexIntoModel(m1,cp))c1=true;
   if(InsertVertexIntoModel(m2,cp))c2=true;
  }
 }
 public static void ConformSelf(Model m){
  if(m==null)return;
  List<Point3D> verts=m.Vertices.ToList();
  foreach(Point3D p in verts)InsertVertexIntoModel(m,p);
  ConformBorders(m);
 }
 static bool InsertCollinearVerticesTracked(Model target,Model source){
  if(target==null||source==null||target.Vertices.Count==0||source.Vertices.Count==0)return false;
  Rect3D tb=target.Bounds();
  double pad=1e-4;
  double tMinX=tb.X-pad,tMaxX=tb.X+tb.SizeX+pad;
  double tMinY=tb.Y-pad,tMaxY=tb.Y+tb.SizeY+pad;
  double tMinZ=tb.Z-pad,tMaxZ=tb.Z+tb.SizeZ+pad;
  bool any=false;
  int sc=source.Vertices.Count;
  for(int i=0;i<sc;i++){
   Point3D p=source.Vertices[i];
   if(p.X<tMinX||p.X>tMaxX||p.Y<tMinY||p.Y>tMaxY||p.Z<tMinZ||p.Z>tMaxZ)continue;
   if(InsertVertexIntoModel(target,p))any=true;
  }
  return any;
 }
 static void InsertCollinearVertices(Model target,Model source){InsertCollinearVerticesTracked(target,source);}
 public static bool InsertVertexIntoModel(Model m,Point3D p){
  int existingIdx=-1;
  double tolSq=1e-6;
  for(int i=0;i<m.Vertices.Count;i++){
   if((m.Vertices[i]-p).LengthSquared<tolSq){existingIdx=i;break;}
  }
  bool insertedAny=false;
  for(int f=0;f<m.Faces.Count;f++){
   int[] face=m.Faces[f];
   List<int> newFace=null;
   for(int i=0;i<face.Length;i++){
    int i1=face[i];
    int i2=face[(i+1)%face.Length];
    if(newFace!=null)newFace.Add(i1);
    if(i1==existingIdx||i2==existingIdx)continue;
    Point3D a=m.Vertices[i1],b=m.Vertices[i2];
    double minX=Math.Min(a.X,b.X)-1e-3,maxX=Math.Max(a.X,b.X)+1e-3;
    if(p.X<minX||p.X>maxX)continue;
    double minY=Math.Min(a.Y,b.Y)-1e-3,maxY=Math.Max(a.Y,b.Y)+1e-3;
    if(p.Y<minY||p.Y>maxY)continue;
    double minZ=Math.Min(a.Z,b.Z)-1e-3,maxZ=Math.Max(a.Z,b.Z)+1e-3;
    if(p.Z<minZ||p.Z>maxZ)continue;
    Vector3D ab=b-a;
    double lenSq=ab.LengthSquared;
    if(lenSq<1e-8)continue;
    Vector3D ap=p-a;
    double t=Vector3D.DotProduct(ap,ab)/lenSq;
    if(t>1e-4&&t<1.0-1e-4){
     Point3D proj=a+ab*t;
     if((p-proj).Length<1e-3){
      if(newFace==null){
       newFace=new List<int>(face.Length+2);
       for(int k=0;k<=i;k++)newFace.Add(face[k]);
      }
      if(existingIdx<0){existingIdx=m.Vertices.Count;m.Vertices.Add(proj);}
      newFace.Add(existingIdx);
      insertedAny=true;
     }
    }
   }
   if(newFace!=null)m.Faces[f]=newFace.ToArray();
  }
  for(int w=0;w<m.Wires.Count;w++){
   int[] wire=m.Wires[w];
   List<int> newWire=null;
   for(int i=0;i<wire.Length;i++){
    if(newWire!=null)newWire.Add(wire[i]);
    if(i+1<wire.Length){
     int i1=wire[i],i2=wire[i+1];
     Point3D a=m.Vertices[i1],b=m.Vertices[i2];
     if(p.X<Math.Min(a.X,b.X)-1e-3||p.X>Math.Max(a.X,b.X)+1e-3)continue;
     if(p.Y<Math.Min(a.Y,b.Y)-1e-3||p.Y>Math.Max(a.Y,b.Y)+1e-3)continue;
     if(p.Z<Math.Min(a.Z,b.Z)-1e-3||p.Z>Math.Max(a.Z,b.Z)+1e-3)continue;
     Vector3D ab=b-a;
     double lenSq=ab.LengthSquared;
     if(lenSq>=1e-8){
      double t=Vector3D.DotProduct(p-a,ab)/lenSq;
      if(t>1e-4&&t<1.0-1e-4&&(p-(a+ab*t)).Length<1e-3){
       if(newWire==null){
        newWire=new List<int>(wire.Length+2);
        for(int k=0;k<=i;k++)newWire.Add(wire[k]);
       }
       if(existingIdx<0){existingIdx=m.Vertices.Count;m.Vertices.Add(a+ab*t);}
       newWire.Add(existingIdx);
       insertedAny=true;
      }
     }
    }
   }
   if(newWire!=null)m.Wires[w]=newWire.ToArray();
  }
  if(insertedAny){pickEdges_Clear(m);m.InvalidateRegions();}
  return insertedAny;
 }
 static void pickEdges_Clear(Model m){}
 public static void ConformBorders(Model model){
  model.CompactVertices();
  if(model.Vertices.Count==0)return;
  Rect3D bounds=model.Bounds();
  double epsilon=Math.Max(1e-5,Math.Max(bounds.SizeX,Math.Max(bounds.SizeY,bounds.SizeZ))*1e-6);
  int vc=model.Vertices.Count;
  int[] byX=new int[vc];
  for(int i=0;i<vc;i++)byX[i]=i;
  Array.Sort(byX,(i1,i2)=>model.Vertices[i1].X.CompareTo(model.Vertices[i2].X));
  model.Faces=model.Faces.Select(f=>SplitBoundaryFast(f,model.Vertices,byX,epsilon)).ToList();
  List<int[]> wires=new List<int[]>();
  foreach(int[] wire in model.Wires){
   List<int> points=new List<int>();
   for(int i=1;i<wire.Length;i++){
    int[] split=SplitEdgeFast(wire[i-1],wire[i],model.Vertices,byX,epsilon);
    if(points.Count==0)points.Add(split[0]);
    for(int s=1;s<split.Length;s++)points.Add(split[s]);
   }
   if(points.Count>1)wires.Add(points.ToArray());
  }
  model.Wires=wires;model.CompactVertices();model.InvalidateRegions();
 }
 static int[] SplitEdgeFast(int a,int b,List<Point3D> vertices,int[] byX,double epsilon){
  Point3D pa=vertices[a],pb=vertices[b];
  double minX=Math.Min(pa.X,pb.X)-epsilon,maxX=Math.Max(pa.X,pb.X)+epsilon;
  double minY=Math.Min(pa.Y,pb.Y)-epsilon,maxY=Math.Max(pa.Y,pb.Y)+epsilon;
  double minZ=Math.Min(pa.Z,pb.Z)-epsilon,maxZ=Math.Max(pa.Z,pb.Z)+epsilon;
  int lo=0,hi=byX.Length-1,start=byX.Length;
  while(lo<=hi){
   int mid=(lo+hi)>>1;
   if(vertices[byX[mid]].X>=minX){start=mid;hi=mid-1;}
   else lo=mid+1;
  }
  List<int> hits=null;
  for(int k=start;k<byX.Length;k++){
   int idx=byX[k];
   Point3D p=vertices[idx];
   if(p.X>maxX)break;
   if(p.Y<minY||p.Y>maxY||p.Z<minZ||p.Z>maxZ)continue;
   if(idx==a||idx==b)continue;
   if(InferenceMath.SegmentDistance(p,pa,pb)<=epsilon){
    if(hits==null)hits=new List<int>{a,b};
    hits.Add(idx);
   }
  }
  if(hits==null)return new[]{a,b};
  Vector3D d=pb-pa;
  hits.Sort((i1,i2)=>Vector3D.DotProduct(vertices[i1]-pa,d).CompareTo(Vector3D.DotProduct(vertices[i2]-pa,d)));
  return hits.ToArray();
 }
 static int[] SplitBoundaryFast(int[] face,List<Point3D> vertices,int[] byX,double epsilon){
  List<int> ids=null;
  for(int i=0;i<face.Length;i++){
   int a=face[i],b=face[(i+1)%face.Length];
   int[] split=SplitEdgeFast(a,b,vertices,byX,epsilon);
   if(split.Length>2&&ids==null){
    ids=new List<int>(face.Length+split.Length);
    for(int k=0;k<i;k++)ids.Add(face[k]);
   }
   if(ids!=null){
    for(int k=0;k<split.Length-1;k++)ids.Add(split[k]);
   }
  }
  return ids!=null?ids.ToArray():face;
 }
 static int[] SplitEdge(int a,int b,List<Point3D> vertices,double epsilon){Vector3D d=vertices[b]-vertices[a];return Enumerable.Range(0,vertices.Count).Where(i=>InferenceMath.SegmentDistance(vertices[i],vertices[a],vertices[b])<=epsilon).OrderBy(i=>Vector3D.DotProduct(vertices[i]-vertices[a],d)).ToArray();}
 static int[] SplitBoundary(int[] face,List<Point3D> vertices,double epsilon){List<int> ids=new List<int>();for(int i=0;i<face.Length;i++){int[] split=SplitEdge(face[i],face[(i+1)%face.Length],vertices,epsilon);ids.AddRange(split.Take(split.Length-1));}return ids.ToArray();}
 public static void SimplifyGeometry(Model m){
  if(m==null||m.Faces.Count==0)return;
  ConformSelf(m);
  MergeCoplanarFaces(m);
  SimplifyCollinearEdges(m);
 }
 public static void MergeCoplanarFaces(Model m){
  if(m==null||m.Faces.Count<2)return;
  HashSet<string> wireEdges=new HashSet<string>();
  foreach(int[] w in m.Wires)for(int i=1;i<w.Length;i++)wireEdges.Add(Math.Min(w[i-1],w[i])+":"+Math.Max(w[i-1],w[i]));
  bool merged=true;
  while(merged){
   merged=false;
   Dictionary<string,List<int>> edgeFaces=new Dictionary<string,List<int>>();
   for(int f=0;f<m.Faces.Count;f++){
    int[] poly=m.Faces[f];
    for(int i=0;i<poly.Length;i++){
     int a=poly[i],b=poly[(i+1)%poly.Length];
     string k=Math.Min(a,b)+":"+Math.Max(a,b);
     if(!edgeFaces.ContainsKey(k))edgeFaces[k]=new List<int>();
     edgeFaces[k].Add(f);
    }
   }
   for(int f1=0;f1<m.Faces.Count&&!merged;f1++){
    Vector3D n1=m.Normal(f1);
    if(n1.Length<0.5)continue;
    int[] p1=m.Faces[f1];
    HashSet<int> candidates=new HashSet<int>();
    for(int i=0;i<p1.Length;i++){
     int a=p1[i],b=p1[(i+1)%p1.Length];
     string k=Math.Min(a,b)+":"+Math.Max(a,b);
     if(wireEdges.Contains(k))continue;
     List<int> owners;
     if(edgeFaces.TryGetValue(k,out owners)){
      foreach(int f2 in owners)if(f2>f1)candidates.Add(f2);
     }
    }
    foreach(int f2 in candidates){
     Vector3D n2=m.Normal(f2);
     if(n2.Length<0.5||Vector3D.DotProduct(n1,n2)<0.9999)continue;
     int[] p2=m.Faces[f2];
     List<long> directed=new List<long>();
     HashSet<long> set1=new HashSet<long>();
     for(int i=0;i<p1.Length;i++){int a=p1[i],b=p1[(i+1)%p1.Length];long key=((long)a<<32)|(uint)b;directed.Add(key);set1.Add(key);}
     bool badWire=false;
     int cancelled=0;
     for(int i=0;i<p2.Length;i++){
      int a=p2[i],b=p2[(i+1)%p2.Length];
      long opp=((long)b<<32)|(uint)a;
      if(set1.Contains(opp)){
       if(wireEdges.Contains(Math.Min(a,b)+":"+Math.Max(a,b))){badWire=true;break;}
       directed.Remove(opp);set1.Remove(opp);cancelled++;
      }else{
       directed.Add(((long)a<<32)|(uint)b);
      }
     }
     if(badWire||cancelled==0||directed.Count<3)continue;
     Dictionary<int,int> next=new Dictionary<int,int>();
     Dictionary<int,int> inDeg=new Dictionary<int,int>();
     bool simpleDegree=true;
     foreach(long edge in directed){
      int u=(int)(edge>>32),v=(int)(edge&0xFFFFFFFFL);
      if(next.ContainsKey(u)){simpleDegree=false;break;}
      next[u]=v;
      inDeg[v]=inDeg.ContainsKey(v)?inDeg[v]+1:1;
     }
     if(!simpleDegree||next.Count!=directed.Count||inDeg.Values.Any(d=>d!=1))continue;
     List<int> cycle=new List<int>();
     int start=(int)(directed[0]>>32),cur=start;
     do{cycle.Add(cur);cur=next[cur];}while(cur!=start&&cycle.Count<=directed.Count);
     if(cur!=start||cycle.Count!=directed.Count)continue;
     try{
      double expectedArea=m.FaceArea(f1)+m.FaceArea(f2);
      List<int[]> tris=Geometry.Triangulate(m.Vertices,cycle.ToArray(),n1);
      double mergedArea=tris.Sum(t=>Vector3D.CrossProduct(m.Vertices[t[1]]-m.Vertices[t[0]],m.Vertices[t[2]]-m.Vertices[t[0]]).Length/2);
      if(Math.Abs(expectedArea-mergedArea)>Math.Max(1e-4,expectedArea*1e-4))continue;
      m.Faces[f1]=cycle.ToArray();
      m.Faces.RemoveAt(f2);
      merged=true;
      break;
     }catch{continue;}
    }
   }
  }
  m.CompactVertices();
  m.InvalidateRegions();
 }
 public static void SimplifyCollinearEdges(Model m){
  if(m==null||m.Faces.Count==0)return;
  HashSet<int> wireVerts=new HashSet<int>();
  foreach(int[] w in m.Wires)foreach(int v in w)wireVerts.Add(v);
  bool changed=true;
  while(changed){
   changed=false;
   Dictionary<int,HashSet<int>> adj=new Dictionary<int,HashSet<int>>();
   for(int f=0;f<m.Faces.Count;f++){
    int[] poly=m.Faces[f];
    for(int i=0;i<poly.Length;i++){
     int a=poly[i],b=poly[(i+1)%poly.Length];
     if(!adj.ContainsKey(a))adj[a]=new HashSet<int>();
     if(!adj.ContainsKey(b))adj[b]=new HashSet<int>();
     adj[a].Add(b);adj[b].Add(a);
    }
   }
   int removeV=-1;
   foreach(var kv in adj){
    int v=kv.Key;
    if(wireVerts.Contains(v)||kv.Value.Count!=2)continue;
    int[] nbrs=kv.Value.ToArray();
    int p=nbrs[0],q=nbrs[1];
    Vector3D d1=m.Vertices[v]-m.Vertices[p],d2=m.Vertices[q]-m.Vertices[v];
    if(d1.Length<1e-8||d2.Length<1e-8)continue;
    d1.Normalize();d2.Normalize();
    if(Vector3D.DotProduct(d1,d2)>0.99999&&InferenceMath.SegmentDistance(m.Vertices[v],m.Vertices[p],m.Vertices[q])<1e-5){
     bool safe=true;
     for(int f=0;f<m.Faces.Count;f++)if(m.Faces[f].Contains(v)&&m.Faces[f].Count(x=>x!=v)<3){safe=false;break;}
     if(safe){removeV=v;break;}
    }
   }
   if(removeV>=0){
    for(int f=0;f<m.Faces.Count;f++){
     if(m.Faces[f].Contains(removeV))m.Faces[f]=m.Faces[f].Where(x=>x!=removeV).ToArray();
    }
    changed=true;
   }
  }
  m.CompactVertices();
  m.InvalidateRegions();
 }
}
public partial class Model {
  public static bool BoundsTouch(Model m1,Model m2,double tol=1e-2){return FaceSubdivision.BoundsTouch(m1,m2,tol);}
  public static void ConformTouching(Model m1,Model m2){FaceSubdivision.ConformTouching(m1,m2);}
  public void ConformSelf(){FaceSubdivision.ConformSelf(this);}
  public void SimplifyGeometry(){FaceSubdivision.SimplifyGeometry(this);}

 int[][] regions;
 public void InvalidateRegions(){regions=null;TouchGeometry();}
 void BuildRegions(){
  int fc=Faces.Count;
  if(regions!=null&&regions.Length==fc)return;
  regions=new int[fc][];
  Dictionary<long,List<int>> uses=new Dictionary<long,List<int>>(fc*2);
  HashSet<long> intentional=Wires.Count>0?new HashSet<long>():null;
  if(intentional!=null)foreach(int[] wire in Wires)for(int j=1;j<wire.Length;j++)intentional.Add(wire[j-1]<wire[j]?(((long)wire[j-1]<<32)|(uint)wire[j]):(((long)wire[j]<<32)|(uint)wire[j-1]));
  for(int f=0;f<fc;f++){
   int[] fl=Faces[f];
   for(int i=0;i<fl.Length;i++){
    int a=fl[i],b=fl[(i+1)%fl.Length];
    long key=a<b?(((long)a<<32)|(uint)b):(((long)b<<32)|(uint)a);
    List<int> u;if(!uses.TryGetValue(key,out u)){u=new List<int>(2);uses[key]=u;}
    u.Add(f);
   }
  }
  List<int>[] neighbors=new List<int>[fc];
  Vector3D[] normals=new Vector3D[fc];
  for(int f=0;f<fc;f++)normals[f]=Normal(f);
  foreach(var edge in uses){
   if(edge.Value.Count==2&&(intentional==null||!intentional.Contains(edge.Key))){
    int a=edge.Value[0],b=edge.Value[1];
    if(Vector3D.DotProduct(normals[a],normals[b])>.999999){
     if(neighbors[a]==null)neighbors[a]=new List<int>(2);
     if(neighbors[b]==null)neighbors[b]=new List<int>(2);
     neighbors[a].Add(b);neighbors[b].Add(a);
    }
   }
  }
  Stack<int> queue=null;
  for(int f=0;f<fc;f++){
   if(regions[f]!=null)continue;
   if(neighbors[f]==null){regions[f]=new[]{f};continue;}
   if(queue==null)queue=new Stack<int>();
   List<int> visited=new List<int>{f};
   queue.Push(f);
   while(queue.Count>0){
    int cur=queue.Pop();
    List<int> nbs=neighbors[cur];
    if(nbs==null)continue;
    for(int ni=0;ni<nbs.Count;ni++){
     int nb=nbs[ni];
     if(!visited.Contains(nb)){visited.Add(nb);queue.Push(nb);}
    }
   }
   visited.Sort();
   int[] group=visited.ToArray();
   for(int gi=0;gi<group.Length;gi++)regions[group[gi]]=group;
  }
 }
 public int[] RegionFaces(int face){if(face<0||face>=Faces.Count)return new int[0];BuildRegions();return regions[face];}
 public int RegionFace(int face){int[] group=RegionFaces(face);return group.Length==0?-1:group[0];}
 public double RegionArea(int face){return RegionFaces(face).Sum(f=>FaceArea(f));}
 public int RegionCount {get{BuildRegions();return regions.Select(g=>g[0]).Distinct().Count();}}
 public bool IsPlanarSurface {get{if(Faces.Count==0)return false;Vector3D n=Normal(0);Point3D origin=Vertices[Faces[0][0]];return Faces.All(f=>f.All(i=>Math.Abs(Vector3D.DotProduct(Vertices[i]-origin,n))<1e-5));}}
 // Divider wires describe a planar partition. Once its cap is extruded,
 // boundary edges come from the adjoining faces instead. Keeping the former
 // wires lets later edits stretch obsolete borders across coplanar walls.
 string BorderKey(int a,int b){return Math.Min(a,b)+":"+Math.Max(a,b);}
 Dictionary<string,int[]> RegionBorder(IEnumerable<int> faces){Dictionary<string,int[]> edges=new Dictionary<string,int[]>();HashSet<string> internalEdges=new HashSet<string>();foreach(int f in faces){int[] polygon=Faces[f];for(int i=0;i<polygon.Length;i++){int a=polygon[i],b=polygon[(i+1)%polygon.Length];string key=BorderKey(a,b);if(edges.ContainsKey(key))internalEdges.Add(key);else edges[key]=new[]{a,b};}}foreach(string key in internalEdges)edges.Remove(key);return edges;}
 public void RetireRegionBorderWires(IEnumerable<int> faces){HashSet<string> boundary=new HashSet<string>(RegionBorder(faces).Keys);FilterWireSegments((a,b)=>!boundary.Contains(BorderKey(a,b)));}
 void FilterWireSegments(Func<int,int,bool> keep){List<int[]> result=new List<int[]>();HashSet<string> unique=new HashSet<string>();foreach(int[] wire in Wires){List<int> run=new List<int>();for(int i=1;i<wire.Length;i++){int a=wire[i-1],b=wire[i];if(a!=b&&keep(a,b)&&unique.Add(BorderKey(a,b))){if(run.Count==0)run.Add(a);run.Add(b);}else{if(run.Count>1)result.Add(run.ToArray());run.Clear();}}if(run.Count>1)result.Add(run.ToArray());}Wires=result;InvalidateRegions();}
 // Explicit repair for older models. Normal drawing keeps intentional
 // coplanar dividers; opening a file never invokes this repair implicitly.
 public int DissolveCoplanarWires(){Dictionary<string,List<int>> uses=new Dictionary<string,List<int>>();for(int f=0;f<Faces.Count;f++)for(int i=0;i<Faces[f].Length;i++){string key=BorderKey(Faces[f][i],Faces[f][(i+1)%Faces[f].Length]);if(!uses.ContainsKey(key))uses[key]=new List<int>();uses[key].Add(f);}int removed=0;FilterWireSegments((a,b)=>{List<int> owners;if(uses.TryGetValue(BorderKey(a,b),out owners)&&owners.Count==2&&Vector3D.DotProduct(Normal(owners[0]),Normal(owners[1]))>.999999){removed++;return false;}return true;});return removed;}
 // Coplanar wall pieces left by earlier edits may contain an obsolete
 // junction. Dissolve those pieces before moving a cap past another level.
 bool SimplifyExtrusionWalls(int face,out int selectedFace){
  selectedFace=face;HashSet<int> cap=new HashSet<int>(RegionFaces(face));HashSet<int> visited=new HashSet<int>();List<int[]> faces=new List<int[]>();bool changed=false;
  for(int f=0;f<Faces.Count;f++){
   if(visited.Contains(f))continue;int[] region=RegionFaces(f);foreach(int i in region)visited.Add(i);int[] loop=null;
   if(region.Length>1&&!region.Any(cap.Contains)){
    Dictionary<string,int[]> border=RegionBorder(region);Dictionary<int,int> next=new Dictionary<int,int>();bool simple=true;
    foreach(int[] edge in border.Values){if(next.ContainsKey(edge[0])){simple=false;break;}next[edge[0]]=edge[1];}
    if(simple&&next.Count>2){List<int> chain=new List<int>();int start=next.Keys.First(),v=start;do{if(chain.Contains(v)||!next.ContainsKey(v)){simple=false;break;}chain.Add(v);v=next[v];}while(v!=start&&chain.Count<=next.Count);if(simple&&chain.Count==next.Count&&Geometry.SimplePolygon(chain.Select(i=>Vertices[i]).ToList(),Normal(f)))loop=chain.ToArray();}
   }
   if(loop!=null){faces.Add(loop);changed=true;}else foreach(int i in region){if(i==face)selectedFace=faces.Count;faces.Add(Faces[i]);}
  }
  if(!changed)return false;Faces=faces;InvalidateRegions();
  // A former seam endpoint can be removed only if every incident border
  // continues on the same straight edge and no intentional wire uses it.
  Dictionary<int,HashSet<int>> neighbors=new Dictionary<int,HashSet<int>>();foreach(int[] polygon in Faces)for(int j=0;j<polygon.Length;j++){int a=polygon[j],b=polygon[(j+1)%polygon.Length];if(!neighbors.ContainsKey(a))neighbors[a]=new HashSet<int>();if(!neighbors.ContainsKey(b))neighbors[b]=new HashSet<int>();neighbors[a].Add(b);neighbors[b].Add(a);}
  HashSet<int> wired=new HashSet<int>(Wires.SelectMany(w=>w)),remove=new HashSet<int>();Rect3D bounds=Bounds();double tolerance=Math.Max(1e-10,Math.Max(bounds.SizeX,Math.Max(bounds.SizeY,bounds.SizeZ))*1e-10);
  foreach(var pair in neighbors){if(pair.Value.Count!=2||wired.Contains(pair.Key))continue;int[] ids=pair.Value.ToArray();Vector3D a=Vertices[ids[0]]-Vertices[pair.Key],b=Vertices[ids[1]]-Vertices[pair.Key];if(Vector3D.DotProduct(a,b)<0&&Vector3D.CrossProduct(a,b).Length<=tolerance*(a.Length+b.Length))remove.Add(pair.Key);}
  for(int f=0;f<Faces.Count;f++){int[] remaining=Faces[f].Where(i=>!remove.Contains(i)).ToArray();if(remaining.Length>=3)Faces[f]=remaining;}InvalidateRegions();return true;
 }
 static bool ExtrusionContains(Model model,int face,Point3D point,Vector3D normal){
  Point p=Geometry.Flat(point,normal);foreach(int[] triangle in model.Triangles(face)){Point a=Geometry.Flat(model.Vertices[triangle[0]],normal),b=Geometry.Flat(model.Vertices[triangle[1]],normal),c=Geometry.Flat(model.Vertices[triangle[2]],normal);double x=(b.X-a.X)*(p.Y-a.Y)-(b.Y-a.Y)*(p.X-a.X),y=(c.X-b.X)*(p.Y-b.Y)-(c.Y-b.Y)*(p.X-b.X),z=(a.X-c.X)*(p.Y-c.Y)-(a.Y-c.Y)*(p.X-c.X);if(x>=-1e-8&&y>=-1e-8&&z>=-1e-8||x<=1e-8&&y<=1e-8&&z<=1e-8)return true;}return false;
 }
 // Closed solids use one validated boundary construction in both directions.
 // Open planar regions are used internally to build the caps of RegionSolid.
 public int ExtrudeRegion(int face,double distance){
  ValidateExtrusionDistance(face,distance);
  if(IsClosed()){int cap;if(!TryBoundaryExtrusion(face,distance,out cap))throw new Exception("This edit could not preserve a consistent solid at the requested distance.");return cap;}
  if(!IsPlanarSurface)throw new Exception("Repair the open mesh boundary before Push/Pull.");
  int[] group=RegionFaces(face);Vector3D normal=Normal(face);Dictionary<string,int[]> boundary=RegionBorder(group);Dictionary<int,int> moved=new Dictionary<int,int>();
  foreach(int i in group.SelectMany(f=>Faces[f]).Distinct()){moved[i]=Vertices.Count;Vertices.Add(Vertices[i]+normal*distance);}
  RetireRegionBorderWires(group);foreach(int f in group)Faces[f]=Faces[f].Select(i=>moved[i]).ToArray();foreach(int[] edge in boundary.Values)Faces.Add(new[]{edge[0],edge[1],moved[edge[1]],moved[edge[0]]});InvalidateRegions();return face;
 }
 public Model RegionSolid(int face,double distance,out int cap){int[] group=RegionFaces(face);Vector3D n=Normal(face);Model result=Copy();result.Faces=group.Select(f=>(int[])Faces[f].Clone()).ToList();result.Wires.Clear();List<int[]> original=result.Faces.Select(f=>(int[])f.Clone()).ToList();result.InvalidateRegions();cap=result.ExtrudeRegion(0,distance);foreach(int[] f in original){Array.Reverse(f);result.Faces.Add(f);}if(distance<0)foreach(int[] f in result.Faces)Array.Reverse(f);result.CompactVertices();result.InvalidateRegions();return result;}
 public void CompactVertices(){HashSet<int> used=new HashSet<int>(Faces.Concat(Wires).SelectMany(f=>f));List<int> ordered=used.OrderBy(i=>i).ToList();Dictionary<int,int> map=new Dictionary<int,int>();for(int i=0;i<ordered.Count;i++)map[ordered[i]]=i;Vertices=ordered.Select(i=>Vertices[i]).ToList();Faces=Faces.Select(f=>f.Select(i=>map[i]).ToArray()).ToList();Wires=Wires.Where(w=>w.All(map.ContainsKey)).Select(w=>w.Select(i=>map[i]).ToArray()).ToList();InvalidateRegions();}
 public static Model MergeExtension(Model source,int face,Model solid,out int newCap){
  newCap=-1;if(source==null||solid==null||face<0||face>=source.Faces.Count)return null;
  Model merged=source.Copy();Vector3D normal=source.Normal(face);int[] group=source.RegionFaces(face);HashSet<int> groupSet=new HashSet<int>(group);
  Point3D refPoint=source.Vertices[source.Faces[face][0]];HashSet<int> backFaces=new HashSet<int>();
  for(int f=0;f<solid.Faces.Count;f++){
   Vector3D sn=solid.Normal(f);
   if(Vector3D.DotProduct(sn,normal)<-0.99){
    bool onPlane=true;foreach(int vi in solid.Faces[f])if(Math.Abs(Vector3D.DotProduct(solid.Vertices[vi]-refPoint,normal))>1e-5){onPlane=false;break;}
    if(onPlane)backFaces.Add(f);
   }
  }
  List<int[]> remainingFaces=new List<int[]>();for(int f=0;f<merged.Faces.Count;f++)if(!groupSet.Contains(f))remainingFaces.Add(merged.Faces[f]);
  merged.Faces=remainingFaces;
  Dictionary<int,int> vertMap=new Dictionary<int,int>(solid.Vertices.Count);
  double cell=1e-3;
  Dictionary<long,List<int>> vGrid=new Dictionary<long,List<int>>(merged.Vertices.Count);
  for(int mv=0;mv<merged.Vertices.Count;mv++){
   Point3D mp=merged.Vertices[mv];
   long k=((long)(int)Math.Floor(mp.X/cell)*73856093L)^((long)(int)Math.Floor(mp.Y/cell)*19349663L)^((long)(int)Math.Floor(mp.Z/cell)*83492791L);
   List<int> bl;if(!vGrid.TryGetValue(k,out bl)){bl=new List<int>(2);vGrid[k]=bl;}
   bl.Add(mv);
  }
  for(int sv=0;sv<solid.Vertices.Count;sv++){
   Point3D sp=solid.Vertices[sv];int found=-1;
   int gx=(int)Math.Floor(sp.X/cell),gy=(int)Math.Floor(sp.Y/cell),gz=(int)Math.Floor(sp.Z/cell);
   for(int dx=-1;dx<=1&&found<0;dx++)for(int dy=-1;dy<=1&&found<0;dy++)for(int dz=-1;dz<=1&&found<0;dz++){
    long k=((long)(gx+dx)*73856093L)^((long)(gy+dy)*19349663L)^((long)(gz+dz)*83492791L);
    List<int> bl;if(!vGrid.TryGetValue(k,out bl))continue;
    for(int bi=0;bi<bl.Count;bi++){int mv=bl[bi];if((merged.Vertices[mv]-sp).Length<1e-5){found=mv;break;}}
   }
   if(found>=0)vertMap[sv]=found;
   else{
    int nv=merged.Vertices.Count;vertMap[sv]=nv;merged.Vertices.Add(sp);
    long k=((long)gx*73856093L)^((long)gy*19349663L)^((long)gz*83492791L);
    List<int> bl;if(!vGrid.TryGetValue(k,out bl)){bl=new List<int>(2);vGrid[k]=bl;}
    bl.Add(nv);
   }
  }
  int solidCapIndex=-1;double maxDot=double.MinValue;
  for(int f=0;f<solid.Faces.Count;f++){
   if(backFaces.Contains(f))continue;Vector3D sn=solid.Normal(f);
   if(Vector3D.DotProduct(sn,normal)>0.99){
    double dot=Vector3D.DotProduct(solid.Vertices[solid.Faces[f][0]]-refPoint,normal);
    if(dot>maxDot){maxDot=dot;solidCapIndex=f;}
   }
  }
  for(int f=0;f<solid.Faces.Count;f++){
   if(backFaces.Contains(f))continue;
   int[] mappedFace=solid.Faces[f].Select(vi=>vertMap[vi]).ToArray();
   if(f==solidCapIndex)newCap=merged.Faces.Count;
   merged.Faces.Add(mappedFace);
  }
  merged.CompactVertices();merged.InvalidateRegions();
  if(newCap<0)newCap=merged.Faces.Count-1;
  return merged;
 }
 public static bool DissolveEdge(Model model,int vA,int vB){
  if(vA<0||vB<0||vA>=model.Vertices.Count||vB>=model.Vertices.Count)return false;
  Point3D pa=model.Vertices[vA],pb=model.Vertices[vB];
  Vector3D lineDir=pb-pa;double lineLen=lineDir.Length;
  if(lineLen<1e-6)return false;
  lineDir/=lineLen;
  List<int> incident=new List<int>();
  for(int f=0;f<model.Faces.Count;f++){
   int[] verts=model.Faces[f];
   for(int i=0;i<verts.Length;i++){
    int a=verts[i],b=verts[(i+1)%verts.Length];
    if((a==vA&&b==vB)||(a==vB&&b==vA)||
       ((model.Vertices[a]-pa).Length<1e-3&&(model.Vertices[b]-pb).Length<1e-3)||
       ((model.Vertices[a]-pb).Length<1e-3&&(model.Vertices[b]-pa).Length<1e-3)){
     incident.Add(f);break;
    }
   }
  }
  int wiresBefore=model.Wires.Count;
  model.FilterWireSegments((a,b)=>!((a==vA&&b==vB)||(a==vB&&b==vA)));
  bool wireRemoved=model.Wires.Count<wiresBefore;
  int f1=-1,f2=-1;
  for(int idx1=0;idx1<incident.Count&&f1<0;idx1++){
   Vector3D n1=model.Normal(incident[idx1]);
   if(n1.Length<0.5)continue;
   for(int idx2=idx1+1;idx2<incident.Count;idx2++){
    Vector3D n2=model.Normal(incident[idx2]);
    if(n2.Length<0.5)continue;
    if(Math.Abs(Vector3D.DotProduct(n1,n2))>0.995){
     f1=incident[idx1];f2=incident[idx2];break;
    }
   }
  }
  // Also check if two coplanar faces in model share any segment collinear with (pa, pb)
  if(f1<0||f2<0){
   List<int> lineFaces=new List<int>();
   List<double[]> lineIntervals=new List<double[]>();
   for(int f=0;f<model.Faces.Count;f++){
    int[] fv=model.Faces[f];
    double fMin=double.MaxValue,fMax=double.MinValue;
    bool hasCollinear=false;
    for(int i=0;i<fv.Length;i++){
     Point3D p1=model.Vertices[fv[i]],p2=model.Vertices[fv[(i+1)%fv.Length]];
     if((p2-p1).Length<1e-5)continue;
     if(Vector3D.CrossProduct(p1-pa,lineDir).Length<1e-2&&Vector3D.CrossProduct(p2-pa,lineDir).Length<1e-2){
      double t1=Vector3D.DotProduct(p1-pa,lineDir),t2=Vector3D.DotProduct(p2-pa,lineDir);
      fMin=Math.Min(fMin,Math.Min(t1,t2));
      fMax=Math.Max(fMax,Math.Max(t1,t2));
      hasCollinear=true;
     }
    }
    if(hasCollinear){lineFaces.Add(f);lineIntervals.Add(new[]{fMin,fMax});}
   }
   for(int i1=0;i1<lineFaces.Count&&f1<0;i1++){
    int cand1=lineFaces[i1];Vector3D n1=model.Normal(cand1);if(n1.Length<0.5)continue;
    Point3D o1=model.Vertices[model.Faces[cand1][0]];
    for(int i2=i1+1;i2<lineFaces.Count;i2++){
     int cand2=lineFaces[i2];Vector3D n2=model.Normal(cand2);if(n2.Length<0.5)continue;
     if(Math.Abs(Vector3D.DotProduct(n1,n2))>0.995&&Math.Abs(Vector3D.DotProduct(model.Vertices[model.Faces[cand2][0]]-o1,n1))<1e-2){
      double ovMin=Math.Max(lineIntervals[i1][0],lineIntervals[i2][0]);
      double ovMax=Math.Min(lineIntervals[i1][1],lineIntervals[i2][1]);
      if(ovMax-ovMin>-1e-2){f1=cand1;f2=cand2;break;}
     }
    }
   }
  }
  if(f1>=0&&f2>=0){
   Vector3D n1=model.Normal(f1),n2=model.Normal(f2);
   if(Vector3D.DotProduct(n1,n2)<0)Array.Reverse(model.Faces[f2]);
   List<Point3D> pts1=model.Faces[f1].Select(v=>model.Vertices[v]).ToList();
   List<Point3D> pts2=model.Faces[f2].Select(v=>model.Vertices[v]).ToList();
   Model prof1=new Model{Name="F1"};prof1.Vertices.AddRange(pts1);prof1.Faces.Add(Enumerable.Range(0,pts1.Count).ToArray());
   Model prof2=new Model{Name="F2"};prof2.Vertices.AddRange(pts2);prof2.Faces.Add(Enumerable.Range(0,pts2.Count).ToArray());
   Model united2D=Model.Union2DProfiles(prof1,prof2);
   if(united2D!=null&&united2D.Faces.Count==1){
    if(Vector3D.DotProduct(united2D.Normal(0),n1)<0)Array.Reverse(united2D.Faces[0]);
    Dictionary<int,int> vMap=new Dictionary<int,int>();
    for(int i=0;i<united2D.Vertices.Count;i++){
     Point3D p=united2D.Vertices[i];int match=-1;
     for(int j=0;j<model.Vertices.Count;j++){if((model.Vertices[j]-p).Length<1e-4){match=j;break;}}
     if(match>=0)vMap[i]=match;else{vMap[i]=model.Vertices.Count;model.Vertices.Add(p);}
    }
    int keepF=Math.Min(f1,f2),remF=Math.Max(f1,f2);
    model.Faces[keepF]=united2D.Faces[0].Select(vi=>vMap[vi]).ToArray();
    model.Faces.RemoveAt(remF);
    FaceSubdivision.ConformBorders(model);
    if(model.Faces.Count==1)FaceSubdivision.SimplifyCollinearEdges(model);
    model.CompactVertices();model.InvalidateRegions();
    return true;
   }
   int[] poly1=model.Faces[f1],poly2=model.Faces[f2];
   int i1=-1;
   for(int i=0;i<poly1.Length;i++){
    int a=poly1[i],b=poly1[(i+1)%poly1.Length];
    if((a==vA&&b==vB)||(a==vB&&b==vA)){i1=i;break;}
   }
   if(i1>=0){
    int dir1Start=poly1[i1],dir1End=poly1[(i1+1)%poly1.Length];
    int i2=-1;
    for(int i=0;i<poly2.Length;i++){
     int a=poly2[i],b=poly2[(i+1)%poly2.Length];
     if(a==dir1End&&b==dir1Start){i2=i;break;}
    }
    if(i2>=0){
     List<int> mergedPoly=new List<int>();
     int n=poly1.Length;for(int k=1;k<n;k++)mergedPoly.Add(poly1[(i1+k)%n]);
     int m=poly2.Length;for(int k=1;k<m;k++)mergedPoly.Add(poly2[(i2+k)%m]);
     int keepF=Math.Min(f1,f2),remF=Math.Max(f1,f2);
     model.Faces[keepF]=mergedPoly.ToArray();
     model.Faces.RemoveAt(remF);
     FaceSubdivision.ConformBorders(model);
     if(model.Faces.Count==1)FaceSubdivision.SimplifyCollinearEdges(model);
     model.CompactVertices();model.InvalidateRegions();
     return true;
    }
   }
  }
  if(wireRemoved)return true;
  if(incident.Count==1){
   for(int f=0;f<model.Faces.Count;f++){
    if(f==incident[0])continue;
    int[] fv=model.Faces[f];
    if(fv.Contains(vA)&&fv.Contains(vB))return true;
   }
  }
  return false;
 }
 public static Model MergeTouchingModels(Model m1,Model m2){
  Model a=m1.Copy(),b=m2.Copy();
  FaceSubdivision.ConformTouching(a,b);
  Model result=a;
  Dictionary<int,int> vertMap=new Dictionary<int,int>();
  for(int i2=0;i2<b.Vertices.Count;i2++){
   Point3D p2=b.Vertices[i2];int match=-1;
   for(int i1=0;i1<result.Vertices.Count;i1++){if((result.Vertices[i1]-p2).Length<1e-4){match=i1;break;}}
   if(match>=0)vertMap[i2]=match;else{vertMap[i2]=result.Vertices.Count;result.Vertices.Add(p2);}
  }
  HashSet<int> m1Internal=new HashSet<int>(),m2Internal=new HashSet<int>();
  for(int f1=0;f1<result.Faces.Count;f1++){
   Vector3D n1=result.Normal(f1);
   for(int f2=0;f2<b.Faces.Count;f2++){
    Vector3D n2=b.Normal(f2);
    if(Vector3D.DotProduct(n1,n2)<-0.99){
     int[] mapped2=b.Faces[f2].Select(v=>vertMap[v]).ToArray();
     HashSet<int> set1=new HashSet<int>(result.Faces[f1]);
     if(set1.SetEquals(mapped2)){m1Internal.Add(f1);m2Internal.Add(f2);break;}
    }
   }
  }
  List<int[]> combinedFaces=new List<int[]>();
  for(int f1=0;f1<result.Faces.Count;f1++)if(!m1Internal.Contains(f1))combinedFaces.Add(result.Faces[f1]);
  for(int f2=0;f2<b.Faces.Count;f2++)if(!m2Internal.Contains(f2))combinedFaces.Add(b.Faces[f2].Select(v=>vertMap[v]).ToArray());
  result.Faces=combinedFaces;
  foreach(int[] wire in b.Wires)result.Wires.Add(wire.Select(v=>vertMap[v]).ToArray());
  result.CompactVertices();result.InvalidateRegions();
  return result;
 }
  public static Model Union2DProfiles(Model m1,Model m2){
   if(m1==null||m2==null||m1.Faces.Count==0||m2.Faces.Count==0)return null;
   Vector3D n1=m1.Normal(0);
   Model c1=m1.Copy(),c2=m2.Copy();
   c1.Wires.Clear();c2.Wires.Clear();
   for(int f=0;f<c1.Faces.Count;f++)if(Vector3D.DotProduct(c1.Normal(f),n1)<0)Array.Reverse(c1.Faces[f]);
   for(int f=0;f<c2.Faces.Count;f++)if(Vector3D.DotProduct(c2.Normal(f),n1)<0)Array.Reverse(c2.Faces[f]);
   FaceSubdivision.ConformTouching(c1,c2);
   Model topo=MergeTouchingModels(c1,c2);
   topo.Wires.Clear();
   FaceSubdivision.MergeCoplanarFaces(topo);
   FaceSubdivision.SimplifyCollinearEdges(topo);
   if(topo.Faces.Count==1){
    topo.Name=m1.Name+" + "+m2.Name;
    return topo;
   }
   Point3D origin=c1.Vertices[c1.Faces[0][0]];
   Vector3D u=c1.Vertices[c1.Faces[0][1]]-origin;
   if(u.Length<1e-6)u=new Vector3D(1,0,0);else u.Normalize();
   Vector3D v=Vector3D.CrossProduct(n1,u);
   if(v.Length<1e-6)v=new Vector3D(0,1,0);else v.Normalize();
   Func<Point3D,Point> to2D=p=>new Point(Vector3D.DotProduct(p-origin,u),Vector3D.DotProduct(p-origin,v));
   Func<Point,Point3D> to3D=p=>origin+u*p.X+v*p.Y;
   PathGeometry g1=new PathGeometry();
   foreach(int[] f in c1.Faces){
    PathFigure fig=new PathFigure{StartPoint=to2D(c1.Vertices[f[0]]),IsClosed=true};
    for(int i=1;i<f.Length;i++)fig.Segments.Add(new LineSegment(to2D(c1.Vertices[f[i]]),true));
    g1.Figures.Add(fig);
   }
   PathGeometry g2=new PathGeometry();
   foreach(int[] f in c2.Faces){
    PathFigure fig=new PathFigure{StartPoint=to2D(c2.Vertices[f[0]]),IsClosed=true};
    for(int i=1;i<f.Length;i++)fig.Segments.Add(new LineSegment(to2D(c2.Vertices[f[i]]),true));
    g2.Figures.Add(fig);
   }
   CombinedGeometry comb=new CombinedGeometry(GeometryCombineMode.Union,g1,g2);
   PathGeometry flat=comb.GetFlattenedPathGeometry();
   if(flat.Figures.Count!=1)return null;
   PathFigure resFig=flat.Figures[0];
   List<Point3D> points3D=new List<Point3D>{to3D(resFig.StartPoint)};
   foreach(PathSegment seg in resFig.Segments){
    PolyLineSegment pls=seg as PolyLineSegment;LineSegment ls=seg as LineSegment;
    if(pls!=null)foreach(Point pt in pls.Points)points3D.Add(to3D(pt));
    else if(ls!=null)points3D.Add(to3D(ls.Point));
   }
   if(points3D.Count>3&&(points3D[points3D.Count-1]-points3D[0]).Length<1e-5)points3D.RemoveAt(points3D.Count-1);
   if(points3D.Count<3)return null;
   Model unitedRes=Model.Profile(points3D,m1.Name+" + "+m2.Name);
   FaceSubdivision.SimplifyCollinearEdges(unitedRes);
   return unitedRes;
  }
  public static bool HealFacesWithLine(Model source,IList<Edge> strokes,Vector3D preferredNormal,out Model healedModel,out int healedFace){
   healedModel=null;healedFace=-1;
   if(source==null||strokes==null||strokes.Count==0)return false;
   Rect3D bounds=source.Bounds();
   if(bounds.IsEmpty)return false;
   double pad=0.1;
   bool touches=false;
   foreach(Edge s in strokes){
    if((s.A.X>=bounds.X-pad&&s.A.X<=bounds.X+bounds.SizeX+pad&&s.A.Y>=bounds.Y-pad&&s.A.Y<=bounds.Y+bounds.SizeY+pad&&s.A.Z>=bounds.Z-pad&&s.A.Z<=bounds.Z+bounds.SizeZ+pad)||
       (s.B.X>=bounds.X-pad&&s.B.X<=bounds.X+bounds.SizeX+pad&&s.B.Y>=bounds.Y-pad&&s.B.Y<=bounds.Y+bounds.SizeY+pad&&s.B.Z>=bounds.Z-pad&&s.B.Z<=bounds.Z+bounds.SizeZ+pad)){
     touches=true;break;
    }
   }
   if(!touches)return false;
   Model work=source.Copy();
   Func<Point3D,int> resolveVert=pt=>{
    int best=-1;double bestD=1e-2;
    for(int i=0;i<work.Vertices.Count;i++){
     double d=(work.Vertices[i]-pt).Length;
     if(d<bestD){bestD=d;best=i;}
    }
    if(best>=0)return best;
    FaceSubdivision.InsertVertexIntoModel(work,pt);
    for(int i=0;i<work.Vertices.Count;i++){
     double d=(work.Vertices[i]-pt).Length;
     if(d<bestD){bestD=d;best=i;}
    }
    if(best>=0)return best;
    work.Vertices.Add(pt);
    return work.Vertices.Count-1;
   };
   List<int[]> drawnSubSegments=new List<int[]>();
   HashSet<int> drawnVerts=new HashSet<int>();
   foreach(Edge s in strokes){
    int ia=resolveVert(s.A),ib=resolveVert(s.B);
    if(ia==ib)continue;
    Point3D pa=work.Vertices[ia],pb=work.Vertices[ib];
    Vector3D dir=pb-pa;double len=dir.Length;
    if(len<1e-6)continue;
    List<int> onStroke=new List<int>{ia,ib};
    for(int v=0;v<work.Vertices.Count;v++){
     if(v==ia||v==ib)continue;
     if(InferenceMath.SegmentDistance(work.Vertices[v],pa,pb)<=1e-3)onStroke.Add(v);
    }
    onStroke=onStroke.Distinct().OrderBy(v=>Vector3D.DotProduct(work.Vertices[v]-pa,dir)).ToList();
    for(int k=1;k<onStroke.Count;k++){
     int u=onStroke[k-1],v=onStroke[k];
     if(u!=v){
      drawnSubSegments.Add(new[]{u,v});
      drawnVerts.Add(u);drawnVerts.Add(v);
      work.Wires.Add(new[]{u,v});
     }
    }
   }
   if(drawnSubSegments.Count==0)return false;

   // Build full undirected edge list of work to discover candidate planes
   List<int[]> allEdges=new List<int[]>();
   foreach(int[] f in work.Faces)for(int i=0;i<f.Length;i++)allEdges.Add(new[]{f[i],f[(i+1)%f.Length]});
   foreach(int[] w in work.Wires)for(int i=1;i<w.Length;i++)allEdges.Add(new[]{w[i-1],w[i]});

   List<Tuple<Point3D,Vector3D>> candidatePlanes=new List<Tuple<Point3D,Vector3D>>();
   Action<Point3D,Vector3D> addPlane=(origin,n)=>{
    if(n.Length<1e-5)return;
    n.Normalize();
    foreach(var ex in candidatePlanes){
     if(Math.Abs(Vector3D.DotProduct(ex.Item2,n))>0.998&&Math.Abs(Vector3D.DotProduct(origin-ex.Item1,ex.Item2))<2e-3)return;
    }
    candidatePlanes.Add(Tuple.Create(origin,n));
   };
   foreach(int[] seg in drawnSubSegments){
    Point3D pa=work.Vertices[seg[0]],pb=work.Vertices[seg[1]];
    Vector3D d1=pb-pa;if(d1.Length<1e-6)continue;d1.Normalize();
    foreach(int[] e in allEdges){
     int other=-1;
     if(e[0]==seg[0]||e[0]==seg[1])other=e[1];
     else if(e[1]==seg[0]||e[1]==seg[1])other=e[0];
     if(other>=0&&other!=seg[0]&&other!=seg[1]){
      Vector3D cr=Vector3D.CrossProduct(d1,work.Vertices[other]-pa);
      if(cr.Length>1e-5)addPlane(pa,cr);
     }
    }
    for(int f=0;f<work.Faces.Count;f++){
     int[] fv=work.Faces[f];
     if(fv.Contains(seg[0])||fv.Contains(seg[1])){
      Vector3D fn=work.Normal(f);
      if(Math.Abs(Vector3D.DotProduct(d1,fn))<1e-2)addPlane(pa,fn);
     }
    }
    foreach(Vector3D ax in new[]{preferredNormal,new Vector3D(1,0,0),new Vector3D(0,1,0),new Vector3D(0,0,1)}){
     if(ax.Length>0.5&&Math.Abs(Vector3D.DotProduct(d1,ax))<1e-2)addPlane(pa,ax);
    }
   }

   int addedCount=0;
   foreach(var plane in candidatePlanes){
    Point3D p0=plane.Item1;Vector3D nPi=plane.Item2;
    List<int> planeVerts=new List<int>();
    int[] canon=new int[work.Vertices.Count];
    for(int i=0;i<canon.Length;i++)canon[i]=-1;
    for(int i=0;i<work.Vertices.Count;i++){
     if(Math.Abs(Vector3D.DotProduct(work.Vertices[i]-p0,nPi))<=2e-3){
      int match=-1;
      for(int j=0;j<planeVerts.Count;j++){
       if((work.Vertices[planeVerts[j]]-work.Vertices[i]).Length<1e-4){match=planeVerts[j];break;}
      }
      if(match>=0)canon[i]=match;
      else{canon[i]=i;planeVerts.Add(i);}
     }
    }
    if(planeVerts.Count<3)continue;
    HashSet<string> coplanarEdgeKeys=new HashSet<string>();
    List<int[]> coplanarEdges=new List<int[]>();
    foreach(int[] e in allEdges){
     int ca=canon[e[0]],cb=canon[e[1]];
     if(ca<0||cb<0||ca==cb)continue;
     Point3D pa=work.Vertices[ca],pb=work.Vertices[cb];
     Vector3D dir=pb-pa;
     List<int> split=new List<int>{ca,cb};
     for(int k=0;k<planeVerts.Count;k++){
      int pv=planeVerts[k];if(pv==ca||pv==cb)continue;
      if(InferenceMath.SegmentDistance(work.Vertices[pv],pa,pb)<=1e-3)split.Add(pv);
     }
     if(split.Count>2)split=split.Distinct().OrderBy(v=>Vector3D.DotProduct(work.Vertices[v]-pa,dir)).ToList();
     for(int k=1;k<split.Count;k++){
      int u=split[k-1],v=split[k];
      if(u==v)continue;
      string key=Math.Min(u,v)+":"+Math.Max(u,v);
      if(coplanarEdgeKeys.Add(key))coplanarEdges.Add(new[]{u,v});
     }
    }
    if(coplanarEdges.Count<3)continue;
    Dictionary<int,List<int>> adj=new Dictionary<int,List<int>>();
    foreach(int[] e in coplanarEdges){
     if(!adj.ContainsKey(e[0]))adj[e[0]]=new List<int>();
     if(!adj.ContainsKey(e[1]))adj[e[1]]=new List<int>();
     adj[e[0]].Add(e[1]);
     adj[e[1]].Add(e[0]);
    }
    // Prune degree < 2 vertices iteratively
    bool pruned=true;
    while(pruned){
     pruned=false;
     foreach(int v in adj.Keys.ToList()){
      if(adj[v].Count<2){
       foreach(int nb in adj[v])adj[nb].Remove(v);
       adj.Remove(v);
       pruned=true;
      }
     }
    }
    if(adj.Count<3||!drawnVerts.Any(dv=>canon[dv]>=0&&adj.ContainsKey(canon[dv])))continue;

    Vector3D uPi=Vector3D.CrossProduct(nPi,Math.Abs(nPi.Z)<0.9?new Vector3D(0,0,1):new Vector3D(0,1,0));
    uPi.Normalize();
    Vector3D vPi=Vector3D.CrossProduct(nPi,uPi);
    vPi.Normalize();
    Dictionary<int,Point> pt2D=new Dictionary<int,Point>();
    foreach(int v in adj.Keys){
     Vector3D d=work.Vertices[v]-p0;
     pt2D[v]=new Point(Vector3D.DotProduct(d,uPi),Vector3D.DotProduct(d,vPi));
    }
    foreach(var kv in adj){
     Point o=pt2D[kv.Key];
     kv.Value.Sort((a,b)=>Math.Atan2(pt2D[a].Y-o.Y,pt2D[a].X-o.X).CompareTo(Math.Atan2(pt2D[b].Y-o.Y,pt2D[b].X-o.X)));
    }
    HashSet<string> usedHalfEdges=new HashSet<string>();
    foreach(var kv in adj){
     foreach(int nb in kv.Value){
      int a=kv.Key,b=nb;
      if(usedHalfEdges.Contains(a+">"+b))continue;
      List<int> cycle=new List<int>();
      int startA=a,startB=b;bool closed=false;
      for(int guard=0;guard<=coplanarEdges.Count*2+4;guard++){
       if(!usedHalfEdges.Add(a+">"+b))break;
       cycle.Add(a);
       List<int> nextList=adj[b];
       int idx=nextList.IndexOf(a);
       if(idx<0)break;
       int c=nextList[(idx+nextList.Count-1)%nextList.Count];
       a=b;b=c;
       if(a==startA&&b==startB){closed=true;break;}
      }
      if(!closed||cycle.Count<3)continue;
      if(!cycle.Any(v=>drawnVerts.Any(dv=>canon[dv]==v)))continue;
      double area2=0;
      for(int k=0;k<cycle.Count;k++){
       Point pA=pt2D[cycle[k]],pB=pt2D[cycle[(k+1)%cycle.Count]];
       area2+=pA.X*pB.Y-pB.X*pA.Y;
      }
      if(area2<=1e-4)continue;
      // Compute an interior point of cycle to check if an existing coplanar face already covers it
      Point sample2D=new Point();
      try{
       List<int[]> tris=Geometry.Triangulate(work.Vertices,cycle.ToArray(),nPi);
       if(tris.Count==0)continue;
       int[] bestT=tris[0];double bestTArea=-1;
       foreach(int[] t in tris){
        Point t0=pt2D[t[0]],t1=pt2D[t[1]],t2=pt2D[t[2]];
        double ta=Math.Abs((t1.X-t0.X)*(t2.Y-t0.Y)-(t1.Y-t0.Y)*(t2.X-t0.X));
        if(ta>bestTArea){bestTArea=ta;bestT=t;}
       }
       sample2D=new Point((pt2D[bestT[0]].X+pt2D[bestT[1]].X+pt2D[bestT[2]].X)/3.0,(pt2D[bestT[0]].Y+pt2D[bestT[1]].Y+pt2D[bestT[2]].Y)/3.0);
      }catch{continue;}

      bool alreadyCovered=false;
      for(int f=0;f<work.Faces.Count;f++){
       Vector3D fn=work.Normal(f);
       if(Math.Abs(Vector3D.DotProduct(fn,nPi))<0.99)continue;
       if(Math.Abs(Vector3D.DotProduct(work.Vertices[work.Faces[f][0]]-p0,nPi))>2e-3)continue;
       Point[] existingPoly=work.Faces[f].Select(vi=>{Vector3D d=work.Vertices[vi]-p0;return new Point(Vector3D.DotProduct(d,uPi),Vector3D.DotProduct(d,vPi));}).ToArray();
       if(FaceSubdivision.Inside(sample2D,existingPoly,1e-5)){alreadyCovered=true;break;}
      }
      if(alreadyCovered)continue;

      int[] newFace=cycle.ToArray();
      // Orient newFace consistently with neighboring 3D faces
      int sameDir=0,oppDir=0;
      for(int k=0;k<newFace.Length;k++){
       int u=newFace[k],v=newFace[(k+1)%newFace.Length];
       for(int f=0;f<work.Faces.Count;f++){
        int[] fv=work.Faces[f];
        for(int j=0;j<fv.Length;j++){
         int fu=canon[fv[j]]>=0?canon[fv[j]]:fv[j];
         int fv2=canon[fv[(j+1)%fv.Length]]>=0?canon[fv[(j+1)%fv.Length]]:fv[(j+1)%fv.Length];
         if(fu==u&&fv2==v)sameDir++;
         else if(fu==v&&fv2==u)oppDir++;
        }
       }
      }
      if(sameDir>oppDir)Array.Reverse(newFace);
      else if(sameDir==0&&oppDir==0&&preferredNormal.Length>0.5&&Vector3D.DotProduct(nPi,preferredNormal)<0)Array.Reverse(newFace);

      work.Faces.Add(newFace);
      healedFace=work.Faces.Count-1;
      addedCount++;
     }
    }
   }
   if(addedCount==0)return false;
   // Remove any wire segments that are now part of a face boundary
   HashSet<string> faceEdges=new HashSet<string>();
   foreach(int[] f in work.Faces)for(int i=0;i<f.Length;i++)faceEdges.Add(Math.Min(f[i],f[(i+1)%f.Length])+":"+Math.Max(f[i],f[(i+1)%f.Length]));
   work.FilterWireSegments((a,b)=>!faceEdges.Contains(Math.Min(a,b)+":"+Math.Max(a,b)));
   FaceSubdivision.ConformBorders(work);
   work.CompactVertices();
   work.InvalidateRegions();
   healedFace=Math.Min(healedFace,work.Faces.Count-1);
   healedModel=work;
   return true;
  }
}
public partial class Workspace {
 public bool TryHealOpenFaces(Point3D a,Point3D b){
  List<Edge> strokes=new List<Edge>();
  if(Draft.Count>=2){
   for(int i=1;i<Draft.Count;i++)strokes.Add(new Edge(Draft[i-1],Draft[i]));
  }
  if(strokes.Count==0||(strokes[strokes.Count-1].A-a).Length>1e-6||(strokes[strokes.Count-1].B-b).Length>1e-6){
   strokes.Add(new Edge(a,b));
  }
  for(int i=0;i<Scene.Items.Count;i++){
   Model item=Scene.Items[i];
   if(!item.Visible)continue;
   Model healed;int faceIdx;
   if(Model.HealFacesWithLine(item,strokes,Normal,out healed,out faceIdx)){
    bool savedCommitting=committingLineStep;committingLineStep=true;
    try{
     Scene.Checkpoint();
     Scene.Items[i]=healed;
     Scene.Notify();
    }finally{committingLineStep=savedCommitting;}
    Select(i,healed.RegionFace(faceIdx));
    Draft.Clear();
    lineChainStart=null;
    WorldCursor=PlaneOrigin=b;
    overlay.InvalidateVisual();
    Report("Closed and healed surface on "+healed.Name+".");
    return true;
   }
  }
  return false;
 }
 bool ImprintLine(Point3D a,Point3D b){
  string axis=AxisConstraint;Vector3D? held=shiftDirection;Point3D? savedStart=lineChainStart;
  Rect3D segBox=new Rect3D(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Min(a.Z,b.Z),Math.Abs(b.X-a.X),Math.Abs(b.Y-a.Y),Math.Abs(b.Z-a.Z));
  List<int> cands=new List<int>();
  if(Scene.Items.Count>16){GetOrBuildSceneBvh().QueryBox(segBox,0.05,cands);}
  else{for(int i=0;i<Scene.Items.Count;i++)cands.Add(i);}
  List<Tuple<int,FaceCutResult>> changes=new List<Tuple<int,FaceCutResult>>();
  for(int ci=0;ci<cands.Count;ci++){
   int i=cands[ci];
   Model m=Scene.Items[i];
   if(m==null||!m.Visible||m.Faces.Count==0)continue;
   Rect3D mb=m.Bounds();
   if(mb.IsEmpty||mb.X>segBox.X+segBox.SizeX+0.05||mb.X+mb.SizeX<segBox.X-0.05||mb.Y>segBox.Y+segBox.SizeY+0.05||mb.Y+mb.SizeY<segBox.Y-0.05||mb.Z>segBox.Z+segBox.SizeZ+0.05||mb.Z+mb.SizeZ<segBox.Z-0.05)continue;
   FaceCutResult cut=FaceSubdivision.Insert(m,new Edge(a,b),Normal);
   if(cut!=null)changes.Add(Tuple.Create(i,cut));
  }
  if(!changes.Any(c=>c.Item2.Changed))return false;
  List<double> ticks=new List<double>{0,1};foreach(var change in changes)foreach(double[] range in change.Item2.Coverage){ticks.Add(range[0]);ticks.Add(range[1]);}ticks=ticks.OrderBy(t=>t).ToList();Model free=new Model{Name="Line path"};if(Draft.Count>=2){free.Vertices.AddRange(Draft);free.Wires.Add(Enumerable.Range(0,Draft.Count).ToArray());}for(int i=1;i<ticks.Count;i++){double s=ticks[i-1],e=ticks[i],mid=(s+e)/2;if(e-s<1e-9||changes.Any(c=>c.Item2.Coverage.Any(r=>mid>=r[0]-1e-9&&mid<=r[1]+1e-9)))continue;int k=free.Vertices.Count;free.Vertices.Add(a+(b-a)*s);free.Vertices.Add(a+(b-a)*e);free.Wires.Add(new[]{k,k+1});}
  if(changes.Any(c=>c.Item2.Changed)||free.Wires.Count>0){bool savedCommitting=committingLineStep;committingLineStep=true;try{Scene.Checkpoint();foreach(var change in changes)if(change.Item2.Changed)Scene.Items[change.Item1]=change.Item2.Model;if(free.Wires.Count>0)Scene.Items.Add(free);Scene.Notify();}finally{committingLineStep=savedCommitting;}}
  var active=changes.FirstOrDefault(c=>c.Item2.Changed)??changes[0];Select(active.Item1,active.Item2.Face);Draft.Clear();Draft.Add(b);lineChainStart=savedStart;AxisConstraint=axis;shiftDirection=held;WorldCursor=PlaneOrigin=b;lastDirection=b-a;InvalidateSnaps();overlay.InvalidateVisual();Report("Line joined to the surface · "+Scene.Items[active.Item1].RegionCount+" selectable regions. Space selects a region; P extrudes it.");return true;
 }
 bool ExtrudePartition(double distance,Model source){if(Selected<0||Face<0)return false;int[] region=source.RegionFaces(Face);if(region.Length==1&&source.Faces.Count==1&&source.Wires.Count==0)return false;if(source.IsPlanarSurface){int cap;Model solid=source.RegionSolid(Face,distance,out cap);Model remainder=source.Copy();HashSet<int> removed=new HashSet<int>(region);remainder.Faces=remainder.Faces.Where((f,i)=>!removed.Contains(i)).ToList();HashSet<int> used=new HashSet<int>(remainder.Faces.SelectMany(f=>f));remainder.Wires=remainder.Wires.Where(w=>w.All(used.Contains)).ToList();remainder.CompactVertices();Scene.Checkpoint();int index=Selected;if(remainder.Faces.Count==0){Scene.Items[index]=solid;}else{Scene.Items[index]=remainder;Scene.Items.Add(solid);index=Scene.Items.Count-1;}Scene.Notify();Select(index,cap);Cancel();EnsureMeasuredVisible(solid);Report("Selected region extruded as a closed solid; surrounding regions preserved.");return true;}
  if(region.Length==1&&!source.HasCoplanarNeighbor(Face))return false;if(!source.IsClosed())throw new Exception("This face belongs to an open non-planar mesh. Repair its boundary before Push/Pull.");Model changed=source.Copy();int selectedFace=changed.ExtrudeRegion(Face,distance);changed.CompactVertices();if(!changed.IsClosed())throw new Exception("Push/Pull would open the solid. No change was applied.");Scene.Checkpoint();int selected=Selected;Scene.Items[selected]=changed;Scene.Notify();Select(selected,selectedFace);Cancel();Report("Selected surface region extruded; the solid remains closed.");return true;
 }
}
public partial class Model {
public bool HasCoplanarNeighbor(int face){int[] polygon=Faces[face];HashSet<string> edges=new HashSet<string>();for(int i=0;i<polygon.Length;i++)edges.Add(Math.Min(polygon[i],polygon[(i+1)%polygon.Length])+":"+Math.Max(polygon[i],polygon[(i+1)%polygon.Length]));for(int f=0;f<Faces.Count;f++)if(f!=face&&Vector3D.DotProduct(Normal(face),Normal(f))>.999999)for(int j=0;j<Faces[f].Length;j++)if(edges.Contains(Math.Min(Faces[f][j],Faces[f][(j+1)%Faces[f].Length])+":"+Math.Max(Faces[f][j],Faces[f][(j+1)%Faces[f].Length])))return true;return false;}}
}
