using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media.Media3D;

namespace CadSketch {
public partial class Model {
 static string ExtrusionBucket(double x,double y,double z){return x.ToString("R",CultureInfo.InvariantCulture)+"/"+y.ToString("R",CultureInfo.InvariantCulture)+"/"+z.ToString("R",CultureInfo.InvariantCulture);}
 static Vector3D ExtrusionNormal(IList<int> polygon,IList<Point3D> points){Vector3D normal=new Vector3D();for(int i=0;i<polygon.Count;i++){Point3D a=points[polygon[i]],b=points[polygon[(i+1)%polygon.Count]];normal.X+=(a.Y-b.Y)*(a.Z+b.Z);normal.Y+=(a.Z-b.Z)*(a.X+b.X);normal.Z+=(a.X-b.X)*(a.Y+b.Y);}return normal;}
 static int[] CleanExtrusionLoop(IEnumerable<int> polygon,IList<Point3D> points,double tolerance){
  List<int> ids=new List<int>();foreach(int i in polygon)if(ids.Count==0||ids[ids.Count-1]!=i)ids.Add(i);if(ids.Count>1&&ids[0]==ids[ids.Count-1])ids.RemoveAt(ids.Count-1);
  bool changed=true;while(changed&&ids.Count>=3){changed=false;for(int i=0;i<ids.Count;i++){int previous=ids[(i+ids.Count-1)%ids.Count],current=ids[i],next=ids[(i+1)%ids.Count];Vector3D a=points[previous]-points[current],b=points[next]-points[current];if(previous==next||Vector3D.CrossProduct(a,b).Length<=tolerance*(a.Length+b.Length)){ids.RemoveAt(i);changed=true;break;}}}
  return ids.Count>=3&&ExtrusionNormal(ids,points).Length>tolerance*tolerance?ids.ToArray():null;
 }
 static void WeldExtrusion(Model model,double tolerance){
  List<Point3D> points=new List<Point3D>();Dictionary<string,List<int>> buckets=new Dictionary<string,List<int>>();int[] map=new int[model.Vertices.Count];
  for(int i=0;i<model.Vertices.Count;i++){
   Point3D point=model.Vertices[i];double x=Math.Floor(point.X/tolerance),y=Math.Floor(point.Y/tolerance),z=Math.Floor(point.Z/tolerance);int match=-1;
   for(int dx=-1;dx<=1&&match<0;dx++)for(int dy=-1;dy<=1&&match<0;dy++)for(int dz=-1;dz<=1&&match<0;dz++){List<int> candidates;if(!buckets.TryGetValue(ExtrusionBucket(x+dx,y+dy,z+dz),out candidates))continue;foreach(int j in candidates)if((points[j]-point).Length<=tolerance){match=j;break;}}
   if(match<0){match=points.Count;points.Add(point);string key=ExtrusionBucket(x,y,z);List<int> bucket;if(!buckets.TryGetValue(key,out bucket)){bucket=new List<int>();buckets[key]=bucket;}bucket.Add(match);}map[i]=match;
  }
  List<int[]> faces=new List<int[]>();foreach(int[] polygon in model.Faces){int[] loop=CleanExtrusionLoop(polygon.Select(i=>map[i]),points,tolerance);if(loop!=null)faces.Add(loop);}
  List<int[]> wires=new List<int[]>();HashSet<string> used=new HashSet<string>();foreach(int[] wire in model.Wires){List<int> chain=new List<int>();foreach(int i in wire){int j=map[i];if(chain.Count==0||chain[chain.Count-1]!=j)chain.Add(j);}if(chain.Count>1){string key=string.Join(",",chain);if(used.Add(key))wires.Add(chain.ToArray());}}
  model.Vertices=points;model.Faces=faces;model.Wires=wires;model.InvalidateRegions();FaceSubdivision.ConformBorders(model);
 }
 // Update the cap and the adjacent boundary polygons together. Perpendicular
 // walls grow or trim in their own plane. Other borders receive side walls.
 // The same construction is used for positive and negative distances.
 bool TryBoundaryExtrusion(int face,double distance,out int cap){
  cap=face;if(!IsClosed())return false;Vector3D normal=Normal(face);double area=RegionArea(face),expected=MeshHealth.Volume(this)+area*distance;
  if(expected<=0)return false;Model planned=Copy();int normalized;planned.SimplifyExtrusionWalls(face,out normalized);face=normalized;int[] region=planned.RegionFaces(face);HashSet<int> selected=new HashSet<int>(region);Dictionary<string,int[]> boundary=planned.RegionBorder(region);Dictionary<string,int> outside=new Dictionary<string,int>();
  int[] sampleTriangle=planned.Triangles(face)[0];Point3D sample=planned.Vertices[sampleTriangle[0]]+(planned.Vertices[sampleTriangle[1]]-planned.Vertices[sampleTriangle[0]])/3+(planned.Vertices[sampleTriangle[2]]-planned.Vertices[sampleTriangle[0]])/3+normal*distance;
  foreach(int f in Enumerable.Range(0,planned.Faces.Count).Where(f=>!selected.Contains(f)))for(int j=0;j<planned.Faces[f].Length;j++){string key=planned.BorderKey(planned.Faces[f][j],planned.Faces[f][(j+1)%planned.Faces[f].Length]);if(boundary.ContainsKey(key)){if(outside.ContainsKey(key))return false;outside[key]=f;}}
  if(outside.Count!=boundary.Count)return false;HashSet<string> extend=new HashSet<string>(outside.Where(p=>Math.Abs(Vector3D.DotProduct(planned.Normal(p.Value),normal))<1e-3).Select(p=>p.Key));
  planned.RetireRegionBorderWires(region);Dictionary<int,int> moved=new Dictionary<int,int>();foreach(int i in region.SelectMany(f=>planned.Faces[f]).Distinct()){moved[i]=planned.Vertices.Count;planned.Vertices.Add(planned.Vertices[i]+normal*distance);}
  List<int[]> original=planned.Faces.Select(p=>(int[])p.Clone()).ToList();
  for(int f=0;f<original.Count;f++){
   if(selected.Contains(f)){planned.Faces[f]=original[f].Select(i=>moved[i]).ToArray();continue;}
   List<int> polygon=new List<int>();for(int j=0;j<original[f].Length;j++){int a=original[f][j],b=original[f][(j+1)%original[f].Length];polygon.Add(a);if(extend.Contains(planned.BorderKey(a,b))){polygon.Add(moved[a]);polygon.Add(moved[b]);}}planned.Faces[f]=polygon.ToArray();
  }
  foreach(var item in boundary){int a=item.Value[0],b=item.Value[1];if(!extend.Contains(item.Key))planned.Faces.Add(new[]{a,b,moved[b],moved[a]});planned.Wires.Add(new[]{moved[a],moved[b]});}
  double tolerance=Math.Max(1e-4,Math.Sqrt(area)*1e-5);WeldExtrusion(planned,tolerance);
  for(int f=0;f<planned.Faces.Count;f++){Vector3D n=planned.Normal(f);Point3D origin=planned.Vertices[planned.Faces[f][0]];if(n.Length<.5||planned.Faces[f].Any(i=>Math.Abs(Vector3D.DotProduct(planned.Vertices[i]-origin,n))>Math.Max(1e-3,tolerance*10))||!Geometry.SimplePolygon(planned.Faces[f].Select(i=>planned.Vertices[i]).ToList(),n))return false;}
  MeshReport report=MeshHealth.Inspect(planned);if(!report.Printable||Math.Abs(report.Volume-expected)>Math.Max(1e-2,Math.Abs(expected)*1e-2)||planned.HasOverlappingCoplanarFaces())return false;
  for(int f=0;f<planned.Faces.Count;f++)if(Vector3D.DotProduct(planned.Normal(f),normal)>.999&&Math.Abs(Vector3D.DotProduct(sample-planned.Vertices[planned.Faces[f][0]],normal))<Math.Max(1e-3,tolerance*10)&&ExtrusionContains(planned,f,sample,normal)){cap=planned.RegionFace(f);Vertices=planned.Vertices;Faces=planned.Faces;Wires=planned.Wires;InvalidateRegions();return true;}
  return false;
 }
 public Dictionary<int,Vector3D> ComputeSlopePullDirections(int face){
  Dictionary<int,Vector3D> dirs=new Dictionary<int,Vector3D>();
  if(face<0||face>=Faces.Count)return dirs;
  Vector3D normal=Normal(face);
  if(normal.LengthSquared<1e-12)return dirs;
  int[] region=RegionFaces(face);
  HashSet<int> selected=new HashSet<int>(region);
  Dictionary<string,int[]> boundary=RegionBorder(region);
  Dictionary<string,List<int>> outsideFaces=new Dictionary<string,List<int>>();
  for(int f=0;f<Faces.Count;f++){
   if(selected.Contains(f))continue;
   int[] fl=Faces[f];
   for(int j=0;j<fl.Length;j++){
    string key=BorderKey(fl[j],fl[(j+1)%fl.Length]);
    if(!boundary.ContainsKey(key))continue;
    List<int> list;if(!outsideFaces.TryGetValue(key,out list)){list=new List<int>(2);outsideFaces[key]=list;}
    list.Add(f);
   }
  }
  Dictionary<int,List<Vector3D>> vertexPlaneNormals=new Dictionary<int,List<Vector3D>>();
  foreach(var item in boundary){
   int a=item.Value[0],b=item.Value[1];
   List<int> adjFaces;
   if(!outsideFaces.TryGetValue(item.Key,out adjFaces))continue;
   foreach(int af in adjFaces){
    Vector3D fn=Normal(af);
    if(fn.LengthSquared<1e-12)continue;
    foreach(int v in new[]{a,b}){
     List<Vector3D> list;if(!vertexPlaneNormals.TryGetValue(v,out list)){list=new List<Vector3D>(4);vertexPlaneNormals[v]=list;}
     bool dup=false;
     for(int k=0;k<list.Count;k++)if(Vector3D.CrossProduct(list[k],fn).Length<1e-4){dup=true;break;}
     if(!dup)list.Add(fn);
    }
   }
  }
  foreach(int f in region){
   foreach(int v in Faces[f]){
    if(dirs.ContainsKey(v))continue;
    Vector3D step=normal;
    List<Vector3D> planes;
    if(vertexPlaneNormals.TryGetValue(v,out planes)&&planes.Count>=1){
     bool solved=false;
     if(planes.Count>=2){
      for(int i=0;i<planes.Count&&!solved;i++){
       for(int j=i+1;j<planes.Count&&!solved;j++){
        Vector3D line=Vector3D.CrossProduct(planes[i],planes[j]);
        if(line.Length<1e-4)continue;
        line.Normalize();
        double denom=Vector3D.DotProduct(line,normal);
        if(Math.Abs(denom)>0.05){
         step=line*(1.0/denom);
         solved=true;
        }
       }
      }
     }
     if(!solved){
      Vector3D n1=planes[0];
      Vector3D inPlane=normal-n1*Vector3D.DotProduct(normal,n1);
      double denom=Vector3D.DotProduct(inPlane,normal);
      if(denom>0.05)step=inPlane*(1.0/denom);
     }
    }
    dirs[v]=step;
   }
  }
  return dirs;
 }
 public bool TrySlopePreservingExtrusion(int face,double distance,out int cap){
  cap=face;
  if(!IsClosed()||face<0||face>=Faces.Count||!Geometry.Finite(distance)||Math.Abs(distance)<1e-6)return false;
  Vector3D normal=Normal(face);
  double area=RegionArea(face);
  Model planned=Copy();
  int normalized;planned.SimplifyExtrusionWalls(face,out normalized);face=normalized;
  int[] region=planned.RegionFaces(face);
  HashSet<int> selected=new HashSet<int>(region);
  Dictionary<int,Vector3D> dirs=planned.ComputeSlopePullDirections(face);
  if(dirs.Count==0)return false;
  int[] sampleTriangle=planned.Triangles(face)[0];
  int st0=sampleTriangle[0],st1=sampleTriangle[1],st2=sampleTriangle[2];
  Vector3D sd0=dirs.ContainsKey(st0)?dirs[st0]:normal;
  Vector3D sd1=dirs.ContainsKey(st1)?dirs[st1]:normal;
  Vector3D sd2=dirs.ContainsKey(st2)?dirs[st2]:normal;
  Point3D p0=planned.Vertices[st0],p1=planned.Vertices[st1],p2=planned.Vertices[st2];
  Point3D sample=new Point3D(
   (p0.X+p1.X+p2.X+(sd0.X+sd1.X+sd2.X)*distance)/3.0,
   (p0.Y+p1.Y+p2.Y+(sd0.Y+sd1.Y+sd2.Y)*distance)/3.0,
   (p0.Z+p1.Z+p2.Z+(sd0.Z+sd1.Z+sd2.Z)*distance)/3.0);

  // Determine which vertices can move in-place (parallel to ALL incident outside faces) vs need a split wall
  List<int>[] vertOutsideFaces=new List<int>[planned.Vertices.Count];
  for(int f=0;f<planned.Faces.Count;f++){
   if(selected.Contains(f))continue;
   foreach(int v in planned.Faces[f]){
    if(vertOutsideFaces[v]==null)vertOutsideFaces[v]=new List<int>(4);
    vertOutsideFaces[v].Add(f);
   }
  }
  Dictionary<int,int> splitMoved=new Dictionary<int,int>();
  HashSet<int> moveInPlace=new HashSet<int>();
  double planeTol=Math.Max(1e-4,Math.Abs(distance)*1e-5);
  foreach(var kv in dirs){
   int v=kv.Key;Vector3D delta=kv.Value*distance;
   bool allParallel=true;
   List<int> outF=vertOutsideFaces[v];
   if(outF!=null){
    for(int i=0;i<outF.Count;i++){
     if(Math.Abs(Vector3D.DotProduct(delta,planned.Normal(outF[i])))>planeTol){allParallel=false;break;}
    }
   }
   if(allParallel){
    moveInPlace.Add(v);
   }else{
    int nv=planned.Vertices.Count;
    planned.Vertices.Add(planned.Vertices[v]+delta);
    splitMoved[v]=nv;
   }
  }
  foreach(int v in moveInPlace)planned.Vertices[v]=planned.Vertices[v]+dirs[v]*distance;

  if(splitMoved.Count>0){
   Dictionary<string,int[]> boundary=planned.RegionBorder(region);
   Dictionary<string,int> outside=new Dictionary<string,int>();
   foreach(int f in Enumerable.Range(0,planned.Faces.Count).Where(f=>!selected.Contains(f))){
    for(int j=0;j<planned.Faces[f].Length;j++){
     string key=planned.BorderKey(planned.Faces[f][j],planned.Faces[f][(j+1)%planned.Faces[f].Length]);
     if(boundary.ContainsKey(key)){if(outside.ContainsKey(key))return false;outside[key]=f;}
    }
   }
   planned.RetireRegionBorderWires(region);
   foreach(int f in region){
    int[] fl=planned.Faces[f];
    for(int j=0;j<fl.Length;j++)if(splitMoved.ContainsKey(fl[j]))fl[j]=splitMoved[fl[j]];
   }
   foreach(var item in boundary){
    int a=item.Value[0],b=item.Value[1];
    int ma=splitMoved.ContainsKey(a)?splitMoved[a]:a;
    int mb=splitMoved.ContainsKey(b)?splitMoved[b]:b;
    if(ma!=a||mb!=b){
     List<int> quad=new List<int>(4){a,b};
     if(mb!=b)quad.Add(mb);
     if(ma!=a)quad.Add(ma);
     if(quad.Count>=3)planned.Faces.Add(quad.ToArray());
    }
    planned.Wires.Add(new[]{ma,mb});
   }
  }

  double tolerance=Math.Max(1e-4,Math.Sqrt(Math.Max(1e-6,area))*1e-5);
  WeldExtrusion(planned,tolerance);
  for(int f=0;f<planned.Faces.Count;f++){
   Vector3D n=planned.Normal(f);
   Point3D origin=planned.Vertices[planned.Faces[f][0]];
   if(n.Length<.5||planned.Faces[f].Any(i=>Math.Abs(Vector3D.DotProduct(planned.Vertices[i]-origin,n))>Math.Max(1e-3,tolerance*10))||!Geometry.SimplePolygon(planned.Faces[f].Select(i=>planned.Vertices[i]).ToList(),n))return false;
  }
  MeshReport report=MeshHealth.Inspect(planned);
  if(!report.Printable||report.Volume<=1e-6||planned.HasOverlappingCoplanarFaces())return false;
  for(int f=0;f<planned.Faces.Count;f++){
   if(Vector3D.DotProduct(planned.Normal(f),normal)>.999&&Math.Abs(Vector3D.DotProduct(sample-planned.Vertices[planned.Faces[f][0]],normal))<Math.Max(1e-3,tolerance*10)&&ExtrusionContains(planned,f,sample,normal)){
    cap=planned.RegionFace(f);
    Vertices=planned.Vertices;Faces=planned.Faces;Wires=planned.Wires;
    InvalidateRegions();
    return true;
   }
  }
  return false;
 }
 public bool HasOverlappingCoplanarFaces(){
  Dictionary<string,List<int>> groups=new Dictionary<string,List<int>>();double tolerance=1e-8;
  for(int f=0;f<Faces.Count;f++){Vector3D n=Normal(f);if(n.Length<.5)continue;double component=Math.Abs(n.X)>=Math.Abs(n.Y)&&Math.Abs(n.X)>=Math.Abs(n.Z)?n.X:Math.Abs(n.Y)>=Math.Abs(n.Z)?n.Y:n.Z;if(component<0)n=-n;double d=Vector3D.DotProduct((Vector3D)Vertices[Faces[f][0]],n);string key=Math.Round(n.X,7).ToString("R",CultureInfo.InvariantCulture)+"/"+Math.Round(n.Y,7).ToString("R",CultureInfo.InvariantCulture)+"/"+Math.Round(n.Z,7).ToString("R",CultureInfo.InvariantCulture)+"/"+Math.Round(d/tolerance).ToString("R",CultureInfo.InvariantCulture);List<int> group;if(!groups.TryGetValue(key,out group)){group=new List<int>();groups[key]=group;}group.Add(f);}
  foreach(List<int> group in groups.Values){
   if(group.Count<2)continue;Vector3D normal=Normal(group[0]);Point3D origin=Vertices[Faces[group[0]][0]];Vector3D u=Vertices[Faces[group[0]][1]]-origin;u.Normalize();Vector3D v=Vector3D.CrossProduct(normal,u);v.Normalize();Func<Point3D,Point> flat=p=>new Point(Vector3D.DotProduct(p-origin,u),Vector3D.DotProduct(p-origin,v));List<ProjectedTriangle> triangles=new List<ProjectedTriangle>();
   foreach(int f in group)foreach(int[] t in Triangles(f)){Point p=flat(Vertices[t[0]]),q=flat(Vertices[t[1]]),r=flat(Vertices[t[2]]);Rect bounds=new Rect(p,q);bounds.Union(r);triangles.Add(new ProjectedTriangle{A=p,B=q,C=r,Bounds=bounds,Face=f});}
   triangles=triangles.OrderBy(t=>t.Bounds.Left).ToList();
   for(int i=0;i<triangles.Count;i++){ProjectedTriangle a=triangles[i];for(int j=i+1;j<triangles.Count&&triangles[j].Bounds.Left<=a.Bounds.Right;j++){ProjectedTriangle b=triangles[j];if(a.Face==b.Face||!a.Bounds.IntersectsWith(b.Bounds))continue;double epsilon=Math.Max(1e-18,Math.Min(Math.Abs(LimitCross(a.A,a.B,a.C)),Math.Abs(LimitCross(b.A,b.B,b.C)))*1e-10);if(LimitArea(LimitOverlap(a,b,epsilon))>epsilon)return true;}}
  }

  return false;
 }
}
}
