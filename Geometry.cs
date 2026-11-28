using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
public class Edge {
 public Point3D A,B; public bool Underlay; public Edge(Point3D a,Point3D b){A=a;B=b;}
}
public partial class Model {
 public string Name="Object",Finish="Paint"; public Color Color=Color.FromRgb(190,205,214); public bool Visible=true;
 public Dictionary<int,string> FaceFinishes=new Dictionary<int,string>();
 public Dictionary<int,Color> FaceColors=new Dictionary<int,Color>();
 public string GetFaceFinish(int face){
  string f;
  if(face>=0&&FaceFinishes!=null){
   if(FaceFinishes.TryGetValue(face,out f))return f;
   if(face<Faces.Count&&FaceFinishes.TryGetValue(RegionFace(face),out f))return f;
  }
  return Finish;
 }
 public Color GetFaceColor(int face){
  Color c;
  if(face>=0&&FaceColors!=null){
   if(FaceColors.TryGetValue(face,out c))return c;
   if(face<Faces.Count&&FaceColors.TryGetValue(RegionFace(face),out c))return c;
  }
  return Color;
 }
 public void SetFaceMaterial(int face,string finish,Color color){
  if(face<0||face>=Faces.Count)return;
  foreach(int rf in RegionFaces(face)){FaceFinishes[rf]=finish;FaceColors[rf]=color;}
  TouchMaterial();
 }
 public void SetFaceColor(int face,Color color){
  if(face<0||face>=Faces.Count)return;
  foreach(int rf in RegionFaces(face))FaceColors[rf]=color;
  TouchMaterial();
 }
 public string GetFaceName(int face){
  if(face<0||face>=Faces.Count||BimMetadata==null)return "";
  string fn;
  if(BimMetadata.TryGetValue("FaceName:"+face,out fn)&&!string.IsNullOrWhiteSpace(fn))return fn;
  if(BimMetadata.TryGetValue("FaceName:"+RegionFace(face),out fn)&&!string.IsNullOrWhiteSpace(fn))return fn;
  return "";
 }
 public void SetFaceName(int face,string faceName){
  if(face<0||face>=Faces.Count)return;
  if(BimMetadata==null)BimMetadata=new Dictionary<string,string>();
  string clean=(faceName??"").Trim();
  foreach(int rf in RegionFaces(face)){
   string key="FaceName:"+rf;
   if(clean.Length==0)BimMetadata.Remove(key);else BimMetadata[key]=clean;
  }
 }
 public void ClearFaceMaterials(){FaceFinishes.Clear();FaceColors.Clear();TouchMaterial();}
 public void RestoreFaceMaterialsFrom(Model source,int extrudedFace=-1,int capFace=-1){
  if(source==null)return;
  Finish=source.Finish;Color=source.Color;SmoothAngle=source.SmoothAngle;TextureSize=source.TextureSize;
  UvMode=source.UvMode;UvScaleU=source.UvScaleU;UvScaleV=source.UvScaleV;UvOffsetU=source.UvOffsetU;UvOffsetV=source.UvOffsetV;UvRotationDeg=source.UvRotationDeg;
  if((source.FaceFinishes==null||source.FaceFinishes.Count==0)&&(source.FaceColors==null||source.FaceColors.Count==0))return;
  FaceFinishes.Clear();FaceColors.Clear();
  int sc=source.Faces.Count;
  if(sc==0)return;
  Point3D[] srcC=new Point3D[sc];Vector3D[] srcN=new Vector3D[sc];
  for(int i=0;i<sc;i++){
   int[] fv=source.Faces[i];
   Point3D sum=new Point3D();
   foreach(int vi in fv){Point3D p=source.Vertices[vi];sum.X+=p.X;sum.Y+=p.Y;sum.Z+=p.Z;}
   srcC[i]=new Point3D(sum.X/fv.Length,sum.Y/fv.Length,sum.Z/fv.Length);
   srcN[i]=source.Normal(i);
  }
  Vector3D extN=(extrudedFace>=0&&extrudedFace<sc)?srcN[extrudedFace]:new Vector3D(0,0,1);
  for(int f=0;f<Faces.Count;f++){
   string fin=source.Finish;Color col=source.Color;
   if(f==capFace&&extrudedFace>=0&&extrudedFace<sc){
    fin=source.GetFaceFinish(extrudedFace);col=source.GetFaceColor(extrudedFace);
   }else{
    int[] fv=Faces[f];
    Point3D sum=new Point3D();
    foreach(int vi in fv){Point3D p=Vertices[vi];sum.X+=p.X;sum.Y+=p.Y;sum.Z+=p.Z;}
    Point3D c=new Point3D(sum.X/fv.Length,sum.Y/fv.Length,sum.Z/fv.Length);
    Vector3D n=Normal(f);
    int best=-1;double bestD2=double.PositiveInfinity;
    for(int si=0;si<sc;si++){
     if(Vector3D.DotProduct(n,srcN[si])>0.99&&Math.Abs(Vector3D.DotProduct(c-srcC[si],srcN[si]))<1e-2){
      double d2=(c-srcC[si]).LengthSquared;
      if(d2<bestD2){bestD2=d2;best=si;}
     }
    }
    if(best>=0){fin=source.GetFaceFinish(best);col=source.GetFaceColor(best);}
    else if(extrudedFace>=0&&extrudedFace<sc&&(Vector3D.DotProduct(n,extN)>0.99||Math.Abs(Vector3D.DotProduct(n,extN))<0.15)){
     fin=source.GetFaceFinish(extrudedFace);col=source.GetFaceColor(extrudedFace);
    }
   }
   if(fin!=Finish)FaceFinishes[f]=fin;
   if(col!=Color)FaceColors[f]=col;
  }
 }
 public List<Point3D> Vertices=new List<Point3D>();
 public List<int[]> Faces=new List<int[]>(); public List<int[]> Wires=new List<int[]>();
 public HashSet<int> HiddenFaces=new HashSet<int>();
 public bool IsFaceHidden(int face){return HiddenFaces!=null&&HiddenFaces.Contains(face);}
 public Model Copy(){Model m=new Model{Name=Name,Finish=Finish,Color=Color,Visible=Visible,Locked=Locked,SmoothAngle=SmoothAngle,TextureSize=TextureSize,UvMode=UvMode,UvScaleU=UvScaleU,UvScaleV=UvScaleV,UvOffsetU=UvOffsetU,UvOffsetV=UvOffsetV,UvRotationDeg=UvRotationDeg,GeometryVersion=GeometryVersion,MaterialVersion=MaterialVersion,PersistentId=PersistentId,LayerName=LayerName,GroupId=GroupId,ParentGroupId=ParentGroupId,ComponentId=ComponentId,BimCategory=BimCategory,ExternalRefPath=ExternalRefPath,Parametric=Parametric};if(FaceFinishes!=null)foreach(var kv in FaceFinishes)m.FaceFinishes[kv.Key]=kv.Value;if(FaceColors!=null)foreach(var kv in FaceColors)m.FaceColors[kv.Key]=kv.Value;if(FaceUvs!=null)foreach(var kv in FaceUvs)if(kv.Value!=null)m.FaceUvs[kv.Key]=kv.Value.Copy();if(FaceIds!=null)foreach(var kv in FaceIds)m.FaceIds[kv.Key]=kv.Value;if(EdgeIds!=null)foreach(var kv in EdgeIds)m.EdgeIds[kv.Key]=kv.Value;if(BimMetadata!=null)foreach(var kv in BimMetadata)m.BimMetadata[kv.Key]=kv.Value;if(HiddenFaces!=null)foreach(int hf in HiddenFaces)m.HiddenFaces.Add(hf);m.Vertices.AddRange(Vertices);foreach(int[] f in Faces)m.Faces.Add((int[])f.Clone());foreach(int[] e in Wires)m.Wires.Add((int[])e.Clone());if(BaseSnapshot!=null)m.BaseSnapshot=BaseSnapshot.CopyGeometrySnapshot();if(Modifiers!=null&&Modifiers.Count>0)m.Modifiers.AddRange(Modifiers);return m;}
 static string PosEdgeKey(Point3D a,Point3D b){
  string ka=Math.Round(a.X,4)+","+Math.Round(a.Y,4)+","+Math.Round(a.Z,4);
  string kb=Math.Round(b.X,4)+","+Math.Round(b.Y,4)+","+Math.Round(b.Z,4);
  return string.CompareOrdinal(ka,kb)<=0?ka+"|"+kb:kb+"|"+ka;
 }
 static long UndirectedEdgeKey(int a,int b){return a<b?(((long)a<<32)|(uint)b):(((long)b<<32)|(uint)a);}
 public List<Edge> Edges(){
  List<Edge> result=new List<Edge>();HashSet<long> seen=new HashSet<long>();
  int vc=Vertices.Count,fc=Faces.Count;
  Dictionary<long,List<int>> adjacent=new Dictionary<long,List<int>>(fc*2);
  List<int>[] vertFaces=new List<int>[vc];
  Vector3D[] normals=new Vector3D[fc];
  for(int fi=0;fi<fc;fi++){
   normals[fi]=Normal(fi);
   int[] f=Faces[fi];
   for(int i=0;i<f.Length;i++){
    int v=f[i];
    if(v>=0&&v<vc){if(vertFaces[v]==null)vertFaces[v]=new List<int>(4);vertFaces[v].Add(fi);}
    int a=v,b=f[(i+1)%f.Length];long key=UndirectedEdgeKey(a,b);
    List<int> list;if(!adjacent.TryGetValue(key,out list)){list=new List<int>(2);adjacent[key]=list;}
    list.Add(fi);
   }
  }
  for(int fi=0;fi<fc;fi++){
   int[] face=Faces[fi];
   Dictionary<string,int> faceEdgePos=face.Length>4?new Dictionary<string,int>(face.Length):null;
   if(faceEdgePos!=null){
    for(int i=0;i<face.Length;i++){
     string pk=PosEdgeKey(Vertices[face[i]],Vertices[face[(i+1)%face.Length]]);
     int cnt;faceEdgePos.TryGetValue(pk,out cnt);faceEdgePos[pk]=cnt+1;
    }
   }
   for(int i=0;i<face.Length;i++){
    int a=face[i],b=face[(i+1)%face.Length];
    if(faceEdgePos!=null&&faceEdgePos[PosEdgeKey(Vertices[a],Vertices[b])]>=2)continue;
    long key=UndirectedEdgeKey(a,b);
    List<int> owners=adjacent[key];
    if(owners.Count==2&&Vector3D.DotProduct(normals[owners[0]],normals[owners[1]])>.999999)continue;
    bool underlay=false;
    if(owners.Count==1&&a>=0&&a<vc&&b>=0&&b<vc){
     List<int> fa=vertFaces[a],fb=vertFaces[b];
     if(fa!=null&&fb!=null){
      List<int> small=fa.Count<=fb.Count?fa:fb;
      List<int> large=fa.Count<=fb.Count?fb:fa;
      for(int s=0;s<small.Count;s++){
       int candF=small[s];
       if(candF!=owners[0]&&large.Contains(candF)){underlay=true;break;}
      }
     }
    }
    AddEdgeFast(result,seen,a,b,underlay);
   }
  }
  foreach(int[] e in Wires)for(int i=1;i<e.Length;i++)AddEdgeFast(result,seen,e[i-1],e[i],false);
  return result;
 }
 void AddEdgeFast(List<Edge> result,HashSet<long> seen,int a,int b,bool underlay=false){if(a!=b&&seen.Add(UndirectedEdgeKey(a,b)))result.Add(new Edge(Vertices[a],Vertices[b]){Underlay=underlay});}
 public Vector3D Normal(int index){int[] f=Faces[index];Vector3D n=new Vector3D();for(int i=0;i<f.Length;i++){Point3D a=Vertices[f[i]],b=Vertices[f[(i+1)%f.Length]];n.X+=(a.Y-b.Y)*(a.Z+b.Z);n.Y+=(a.Z-b.Z)*(a.X+b.X);n.Z+=(a.X-b.X)*(a.Y+b.Y);}if(n.Length>1e-9)n.Normalize();return n;}
 public double FaceArea(int index){double area=0;foreach(int[] t in Triangles(index))area+=Vector3D.CrossProduct(Vertices[t[1]]-Vertices[t[0]],Vertices[t[2]]-Vertices[t[0]]).Length/2;return area;}
 Rect3D cachedBounds;long cachedBoundsVer=-1;int cachedBoundsCount=-1;Point3D cachedBoundsP0,cachedBoundsPN;
 public Rect3D Bounds(){
  int n=Vertices.Count;
  if(n==0)return Rect3D.Empty;
  if(n>=24&&cachedBoundsVer==GeometryVersion&&cachedBoundsCount==n&&cachedBoundsP0==Vertices[0]&&cachedBoundsPN==Vertices[n-1])return cachedBounds;
  Point3D p0=Vertices[0];
  double minX=p0.X,minY=p0.Y,minZ=p0.Z,maxX=p0.X,maxY=p0.Y,maxZ=p0.Z;
  for(int i=1;i<n;i++){
   Point3D p=Vertices[i];
   if(p.X<minX)minX=p.X;else if(p.X>maxX)maxX=p.X;
   if(p.Y<minY)minY=p.Y;else if(p.Y>maxY)maxY=p.Y;
   if(p.Z<minZ)minZ=p.Z;else if(p.Z>maxZ)maxZ=p.Z;
  }
  Rect3D b=new Rect3D(minX,minY,minZ,maxX-minX,maxY-minY,maxZ-minZ);
  if(n>=24){cachedBounds=b;cachedBoundsVer=GeometryVersion;cachedBoundsCount=n;cachedBoundsP0=p0;cachedBoundsPN=Vertices[n-1];}
  return b;
 }
 public void Transform(Matrix3D matrix){
  TextureSize*=Math.Sqrt(matrix.M11*matrix.M11+matrix.M12*matrix.M12+matrix.M13*matrix.M13);
  if(Vertices.Count>=4096){
   SoaPointCloud soa=SoaPointCloud.FromModel(this);
   soa.TransformHybrid(matrix,false,Workspace.SharedGpuCompute);
   for(int i=0;i<Vertices.Count;i++)Vertices[i]=new Point3D(soa.X[i],soa.Y[i],soa.Z[i]);
  }else{
   for(int i=0;i<Vertices.Count;i++)Vertices[i]=matrix.Transform(Vertices[i]);
  }
  TouchGeometry();
 }
 public List<int[]> Triangles(int face){return Geometry.Triangulate(Vertices,Faces[face],Normal(face));}
 public bool IsClosed(){if(Faces.Count==0)return false;Dictionary<long,int> counts=new Dictionary<long,int>(Faces.Count*2);for(int fi=0;fi<Faces.Count;fi++){int[] f=Faces[fi];for(int i=0;i<f.Length;i++){long k=UndirectedEdgeKey(f[i],f[(i+1)%f.Length]);int c;counts.TryGetValue(k,out c);counts[k]=c+1;}}if(counts.Count==0)return false;foreach(var kv in counts)if(kv.Value!=2)return false;return true;}
 public static Model Profile(IList<Point3D> points,string name){
  if(points==null||points.Count<3)throw new Exception("A face needs at least three points.");
  List<Point3D> clean=new List<Point3D>(points.Count);
  foreach(Point3D p in points){
   if(clean.Count==0||(p-clean[clean.Count-1]).Length>1e-5)clean.Add(p);
  }
  while(clean.Count>3&&(clean[clean.Count-1]-clean[0]).Length<=1e-5)clean.RemoveAt(clean.Count-1);
  if(clean.Count<3)throw new Exception("A face needs at least three distinct points.");
  Model m=new Model{Name=name};
  m.Vertices.AddRange(clean);
  m.Faces.Add(Enumerable.Range(0,clean.Count).ToArray());
  Vector3D n=m.Normal(0);
  if(n.Length<.5)throw new Exception("The face is degenerate or collinear.");
  if(!Geometry.SimplePolygon(clean,n)){
   Point3D origin=clean[0];
   Vector3D u=Vector3D.CrossProduct(n,Math.Abs(n.Z)<0.9?new Vector3D(0,0,1):new Vector3D(0,1,0));
   u.Normalize();
   Vector3D v=Vector3D.CrossProduct(n,u);
   v.Normalize();
   PathFigure fig=new PathFigure{StartPoint=new Point(0,0),IsClosed=true,IsFilled=true};
   for(int i=1;i<clean.Count;i++){
    Vector3D d=clean[i]-origin;
    fig.Segments.Add(new LineSegment(new Point(Vector3D.DotProduct(d,u),Vector3D.DotProduct(d,v)),true));
   }
   PathGeometry pg=new PathGeometry(new[]{fig}){FillRule=FillRule.Nonzero};
   PathGeometry outlined=pg.GetOutlinedPathGeometry();
   if(outlined!=null&&outlined.Figures.Count>0){
    PathFigure bestFig=null;double bestArea=-1;
    foreach(PathFigure f in outlined.Figures){
     List<Point> pts2=new List<Point>{f.StartPoint};
     foreach(PathSegment seg in f.Segments){
      PolyLineSegment pls=seg as PolyLineSegment;LineSegment ls=seg as LineSegment;
      if(pls!=null)pts2.AddRange(pls.Points);
      else if(ls!=null)pts2.Add(ls.Point);
     }
     double a2=0;
     for(int i=0;i<pts2.Count;i++)a2+=pts2[i].X*pts2[(i+1)%pts2.Count].Y-pts2[(i+1)%pts2.Count].X*pts2[i].Y;
     if(Math.Abs(a2)>bestArea&&pts2.Count>=3){bestArea=Math.Abs(a2);bestFig=f;}
    }
    if(bestFig!=null){
     List<Point3D> untangled=new List<Point3D>();
     Action<Point> addPt2=p2=>{
      Point3D p3=origin+u*p2.X+v*p2.Y;
      if(untangled.Count==0||(p3-untangled[untangled.Count-1]).Length>1e-5)untangled.Add(p3);
     };
     addPt2(bestFig.StartPoint);
     foreach(PathSegment seg in bestFig.Segments){
      PolyLineSegment pls=seg as PolyLineSegment;LineSegment ls=seg as LineSegment;
      if(pls!=null)foreach(Point pt in pls.Points)addPt2(pt);
      else if(ls!=null)addPt2(ls.Point);
     }
     while(untangled.Count>3&&(untangled[untangled.Count-1]-untangled[0]).Length<=1e-5)untangled.RemoveAt(untangled.Count-1);
     if(untangled.Count>=3){
      m=new Model{Name=name};
      m.Vertices.AddRange(untangled);
      m.Faces.Add(Enumerable.Range(0,untangled.Count).ToArray());
      if(Vector3D.DotProduct(m.Normal(0),n)<0)Array.Reverse(m.Faces[0]);
     }
    }
   }
  }
  if(m.Normal(0).Length<.5||m.FaceArea(0)<1e-6)throw new Exception("The face is degenerate or has crossing edges.");
  return m;
 }
 public int[] RegionOuterLoop(int face){
  if(face<0||face>=Faces.Count)return new int[0];
  int[] region=RegionFaces(face);
  if(region==null||region.Length<=1)return Faces[face];
  // Collect directed half-edges whose reverse is not present in the region
  HashSet<long> dirSet=new HashSet<long>();
  List<int[]> allEdges=new List<int[]>();
  foreach(int rf in region){
   int[] fl=Faces[rf];
   for(int i=0;i<fl.Length;i++){
    int a=fl[i],b=fl[(i+1)%fl.Length];
    dirSet.Add(((long)a<<32)|(uint)b);
    allEdges.Add(new[]{a,b});
   }
  }
  Dictionary<int,List<int>> nextMap=new Dictionary<int,List<int>>();
  foreach(int[] e in allEdges){
   long rev=((long)e[1]<<32)|(uint)e[0];
   if(dirSet.Contains(rev))continue;
   List<int> list;if(!nextMap.TryGetValue(e[0],out list)){list=new List<int>();nextMap[e[0]]=list;}
   list.Add(e[1]);
  }
  // Chain boundary loops and pick the one with largest projected area (outer perimeter)
  Vector3D n=Normal(face);
  Vector3D u=Vector3D.CrossProduct(Math.Abs(n.Z)<0.9?new Vector3D(0,0,1):new Vector3D(1,0,0),n);if(u.Length>1e-9)u.Normalize();
  Vector3D v=Vector3D.CrossProduct(n,u);
  int[] bestLoop=Faces[face];double bestArea=-1;
  HashSet<long> used=new HashSet<long>();
  foreach(var kv in nextMap){
   foreach(int nxt in kv.Value){
    long ek=((long)kv.Key<<32)|(uint)nxt;
    if(!used.Add(ek))continue;
    List<int> loop=new List<int>{kv.Key};
    int cur=nxt,guard=0;
    while(cur!=kv.Key&&guard++<allEdges.Count+5){
     loop.Add(cur);
     List<int> outs;
     if(!nextMap.TryGetValue(cur,out outs)||outs.Count==0)break;
     int chosen=-1;
     foreach(int cand in outs){
      long ck=((long)cur<<32)|(uint)cand;
      if(used.Add(ck)){chosen=cand;break;}
     }
     if(chosen<0)break;
     cur=chosen;
    }
    if(cur==kv.Key&&loop.Count>=3){
     // Remove collinear vertices along merged boundary
     List<int> simp=new List<int>(loop.Count);
     for(int i=0;i<loop.Count;i++){
      Point3D pa=Vertices[loop[(i-1+loop.Count)%loop.Count]],pb=Vertices[loop[i]],pc=Vertices[loop[(i+1)%loop.Count]];
      Vector3D ab=pb-pa,bc=pc-pb;
      if(ab.Length>1e-7&&bc.Length>1e-7){
       ab.Normalize();bc.Normalize();
       if(Vector3D.DotProduct(ab,bc)>0.9999)continue;
      }
      simp.Add(loop[i]);
     }
     if(simp.Count>=3)loop=simp;
     double a2=0;
     for(int i=0;i<loop.Count;i++){
      Point3D p0=Vertices[loop[i]],p1=Vertices[loop[(i+1)%loop.Count]];
      double x0=Vector3D.DotProduct(p0-new Point3D(),u),y0=Vector3D.DotProduct(p0-new Point3D(),v);
      double x1=Vector3D.DotProduct(p1-new Point3D(),u),y1=Vector3D.DotProduct(p1-new Point3D(),v);
      a2+=x0*y1-x1*y0;
     }
     if(Math.Abs(a2)>bestArea){bestArea=Math.Abs(a2);bestLoop=loop.ToArray();}
    }
   }
  }
  return bestLoop;
 }
 public List<Point3D> OffsetPolygon(int face,double distance){
  if(face<0||face>=Faces.Count||!Geometry.Finite(distance)||Math.Abs(distance)<=.000001)throw new Exception("Enter a non-zero offset distance (+ inward, - outward).");
  int[] f=RegionOuterLoop(face);Point3D origin=Vertices[f[0]];Vector3D n=Normal(face),u=Vertices[f[1]]-origin;if(u.Length<1e-9){for(int k=1;k<f.Length;k++){u=Vertices[f[k]]-origin;if(u.Length>=1e-9)break;}}if(u.Length<1e-9)throw new Exception("Degenerate face edge.");u.Normalize();Vector3D v=Vector3D.CrossProduct(n,u);
  List<Point> points=f.Select(i=>new Point(Vector3D.DotProduct(Vertices[i]-origin,u),Vector3D.DotProduct(Vertices[i]-origin,v))).ToList();
  double area2=0;for(int i=0;i<points.Count;i++){Point p0=points[i],p1=points[(i+1)%points.Count];area2+=p0.X*p1.Y-p1.X*p0.Y;}
  double sign=area2>=0?1.0:-1.0;
  bool miterOk=true;
  List<Point> offsets=new List<Point>(points.Count);
  for(int i=0;i<points.Count;i++){
   Point prev=points[(i+points.Count-1)%points.Count],p=points[i],next=points[(i+1)%points.Count];
   Vector a=p-prev,b=next-p;
   if(a.Length<1e-8||b.Length<1e-8){offsets.Add(p);continue;}
   a.Normalize();b.Normalize();
   Vector inA=new Vector(-a.Y*sign,a.X*sign),inB=new Vector(-b.Y*sign,b.X*sign);
   double den=a.X*b.Y-a.Y*b.X;
   if(Math.Abs(den)<1e-6){
    if(Vector.Multiply(a,b)<-0.999){miterOk=false;break;}
    offsets.Add(p+inA*distance);
   }else{
    Point q=prev+inA*distance,r=p+inB*distance;
    double t=((r.X-q.X)*b.Y-(r.Y-q.Y)*b.X)/den;
    Point cand=q+a*t;
    if((cand-p).Length>Math.Abs(distance)*8.0){miterOk=false;break;}
    offsets.Add(cand);
   }
  }
  if(miterOk){
   double newArea2=0;
   for(int i=0;i<offsets.Count;i++){
    Point o0=offsets[i],o1=offsets[(i+1)%offsets.Count];
    newArea2+=o0.X*o1.Y-o1.X*o0.Y;
    Vector origE=points[(i+1)%points.Count]-points[i],offE=o1-o0;
    if(origE.Length>1e-7&&(offE.Length<1e-7||Vector.Multiply(origE,offE)<=0)){miterOk=false;break;}
   }
   if(miterOk&&newArea2*area2<=1e-12)miterOk=false;
   if(miterOk){
    List<Point3D> result=offsets.Select(p=>origin+u*p.X+v*p.Y).ToList();
    if(Geometry.SimplePolygon(result,n))return result;
   }
  }
  // Exact 2D Boolean offset fallback for concave shapes, stars, arches, gears, and letters
  PathFigure pf=new PathFigure{StartPoint=points[0],IsClosed=true,IsFilled=true};
  for(int i=1;i<points.Count;i++)pf.Segments.Add(new LineSegment(points[i],true));
  PathGeometry baseGeo=new PathGeometry();baseGeo.Figures.Add(pf);
  Pen pen=new Pen(Brushes.Black,Math.Abs(distance)*2.0){LineJoin=PenLineJoin.Miter,MiterLimit=3.0};
  PathGeometry stroke=baseGeo.GetWidenedPathGeometry(pen,0.05,ToleranceType.Absolute);
  PathGeometry combined=System.Windows.Media.Geometry.Combine(baseGeo,stroke,distance<0?GeometryCombineMode.Union:GeometryCombineMode.Exclude,null);
  PathGeometry flat=combined.GetFlattenedPathGeometry(0.15,ToleranceType.Absolute);
  List<Point> bestPts=null;double bestArea=0;
  foreach(PathFigure fig in flat.Figures){
   List<Point> cand=new List<Point>();
   Action<Point> addPt=pt=>{if(cand.Count==0||(cand[cand.Count-1]-pt).Length>1e-4)cand.Add(pt);};
   addPt(fig.StartPoint);
   foreach(PathSegment seg in fig.Segments){
    PolyLineSegment pls=seg as PolyLineSegment;
    if(pls!=null){foreach(Point pt in pls.Points)addPt(pt);}
    else if(seg is LineSegment)addPt(((LineSegment)seg).Point);
   }
   if(cand.Count>=3&&(cand[cand.Count-1]-cand[0]).Length<=1e-4)cand.RemoveAt(cand.Count-1);
   if(cand.Count<3)continue;
   double a2=0;for(int i=0;i<cand.Count;i++){Point p0=cand[i],p1=cand[(i+1)%cand.Count];a2+=p0.X*p1.Y-p1.X*p0.Y;}
   if(Math.Abs(a2)>bestArea){bestArea=Math.Abs(a2);bestPts=cand;if(a2*area2<0)bestPts.Reverse();}
  }
  if(bestPts==null||bestArea<1e-8)throw new Exception("The offset would collapse or invert the face.");
  return bestPts.Select(p=>origin+u*p.X+v*p.Y).ToList();
 }
 public void InsetFace(int face,double distance){
  int[] region=RegionFaces(face);
  int[] outer=RegionOuterLoop(face);
  List<Point3D> points=OffsetPolygon(face,distance);
  int first=Vertices.Count;
  Vertices.AddRange(points);
  if(distance>0){
   Faces[face]=Enumerable.Range(first,points.Count).ToArray();
   if(region!=null&&region.Length>1){
    HashSet<int> extra=new HashSet<int>(region);extra.Remove(face);
    List<int[]> kept=new List<int[]>(Faces.Count);
    for(int fi=0;fi<Faces.Count;fi++)if(!extra.Contains(fi))kept.Add(Faces[fi]);
    Faces=kept;
   }
   if(points.Count==outer.Length){
    for(int i=0;i<outer.Length;i++){int j=(i+1)%outer.Length;Faces.Add(new[]{outer[i],outer[j],first+j,first+i});Wires.Add(new[]{first+i,first+j});}
   }else{
    for(int i=0;i<points.Count;i++){int j=(i+1)%points.Count;Wires.Add(new[]{first+i,first+j});}
   }
  }else{
   // Outward offset: keep original face, preserve old boundary wires, and add outer flange/border ring
   for(int i=0;i<outer.Length;i++){int j=(i+1)%outer.Length;Wires.Add(new[]{outer[i],outer[j]});}
   if(points.Count==outer.Length){
    for(int i=0;i<outer.Length;i++){int j=(i+1)%outer.Length;Faces.Add(new[]{first+i,first+j,outer[j],outer[i]});Wires.Add(new[]{first+i,first+j});}
   }else{
    Faces.Add(Enumerable.Range(first,points.Count).ToArray());
    for(int i=0;i<points.Count;i++){int j=(i+1)%points.Count;Wires.Add(new[]{first+i,first+j});}
   }
  }
  InvalidateRegions();
 }
 public void Opening(int face,double width,double height,double offsetU,double offsetV){
 if(Faces.Count!=6||Vertices.Count!=8||!IsClosed()||face<0||face>=Faces.Count||Faces[face].Length!=4)throw new Exception("Rectangular openings currently require a six-face box without previous openings.");
 if(!new[]{width,height,offsetU,offsetV}.All(Geometry.Finite)||width<=0||height<=0)throw new Exception("Opening width and height must be positive.");
 int[] outer=Faces[face];Point3D origin=Vertices[outer[0]];Vector3D n=Normal(face),u=Vertices[outer[1]]-origin;double w=u.Length;u.Normalize();Vector3D v=Vector3D.CrossProduct(n,u);double h=Vector3D.DotProduct(Vertices[outer[3]]-origin,v);
 if(h<=0||(Vertices[outer[2]]-(origin+u*w+v*h)).Length>1e-4||Math.Abs(Vector3D.DotProduct(Vertices[outer[3]]-origin,u))>1e-4)throw new Exception("Select a rectangular face.");
 if(offsetU<=.001||offsetV<=.001||offsetU+width>=w-.001||offsetV+height>=h-.001)throw new Exception("Keep the opening strictly inside the face. Offsets and remaining borders must be positive.");
 int opposite=-1;int[] back=null;double depth=0;for(int f=0;f<Faces.Count;f++){if(f==face||Vector3D.DotProduct(Normal(f),n)>-.999999)continue;int[] candidate=new int[4];bool matches=true;double candidateDepth=Vector3D.DotProduct(Vertices[Faces[f][0]]-origin,n);if(candidateDepth>=-1e-5)continue;for(int i=0;i<4;i++){Point3D target=Vertices[outer[i]]+n*candidateDepth;int idx=Faces[f].FirstOrDefault(j=>(Vertices[j]-target).Length<1e-4);if((Vertices[idx]-target).Length>=1e-4){matches=false;break;}candidate[i]=idx;}if(matches){opposite=f;back=candidate;depth=candidateDepth;break;}}
 if(opposite<0)throw new Exception("Cannot find a matching parallel back face. Use an unmodified box.");
 int first=Vertices.Count;Point3D[] inner={origin+u*offsetU+v*offsetV,origin+u*(offsetU+width)+v*offsetV,origin+u*(offsetU+width)+v*(offsetV+height),origin+u*offsetU+v*(offsetV+height)};Vertices.AddRange(inner);Vertices.AddRange(inner.Select(p=>p+n*depth));
 Faces.RemoveAt(Math.Max(face,opposite));Faces.RemoveAt(Math.Min(face,opposite));for(int i=0;i<4;i++){int j=(i+1)%4;Faces.Add(new[]{outer[i],outer[j],first+j,first+i});Faces.Add(new[]{back[j],back[i],first+4+i,first+4+j});Faces.Add(new[]{first+i,first+j,first+4+j,first+4+i});}
 }
 public int Extrude(int face,double distance){
  if(face<0||face>=Faces.Count||!Geometry.Finite(distance)||Math.Abs(distance)<1e-6)throw new Exception("Select a face and enter a non-zero distance.");
  if(Faces.Count!=1){
   if(!IsClosed()){
    Vector3D n=Normal(face);int[] f=Faces[face];int count=Vertices.Count;
    foreach(int i in f)Vertices.Add(Vertices[i]+n*distance);
    int[] cap=Enumerable.Range(count,f.Length).ToArray();
    for(int i=0;i<f.Length;i++){int j=(i+1)%f.Length;Faces.Add(new[]{f[i],f[j],count+j,count+i});}
    Faces[face]=cap;InvalidateRegions();return face;
   }
   return ExtrudeRegion(face,distance);
  }
  Wires.Clear();
  string f0=null;bool hasF0=FaceFinishes!=null&&FaceFinishes.TryGetValue(face,out f0);
  Color c0=default(Color);bool hasC0=FaceColors!=null&&FaceColors.TryGetValue(face,out c0);
  Vector3D n1=Normal(face);int[] f1=Faces[face];int count1=Vertices.Count;foreach(int i in f1)Vertices.Add(Vertices[i]+n1*distance);int[] cap1=Enumerable.Range(count1,f1.Length).ToArray();Faces[face]=(int[])f1.Clone();Array.Reverse(Faces[face]);Faces.Add(cap1);for(int i=0;i<f1.Length;i++){int j=(i+1)%f1.Length;Faces.Add(new[]{f1[i],f1[j],count1+j,count1+i});}if(distance<0)foreach(int[] p in Faces)Array.Reverse(p);
  if(hasF0)for(int fi=0;fi<Faces.Count;fi++)FaceFinishes[fi]=f0;
  if(hasC0)for(int fi=0;fi<Faces.Count;fi++)FaceColors[fi]=c0;
  InvalidateRegions();return 1;
 }

}
public static class Geometry {
 public static bool Finite(double n){return !double.IsNaN(n)&&!double.IsInfinity(n)&&Math.Abs(n)<1e12;}
 public static string N(double n){return n.ToString("R",CultureInfo.InvariantCulture);}
 public static double Parse(string s){double n=double.Parse(s,CultureInfo.InvariantCulture);if(!Finite(n))throw new Exception("Invalid or out-of-range coordinate.");return n;}
 public static Point Flat(Point3D p,Vector3D n){if(Math.Abs(n.Z)>=Math.Abs(n.X)&&Math.Abs(n.Z)>=Math.Abs(n.Y))return new Point(p.X,p.Y);if(Math.Abs(n.Y)>=Math.Abs(n.X))return new Point(p.X,p.Z);return new Point(p.Y,p.Z);}
 static double Cross(Point a,Point b,Point c){return (b.X-a.X)*(c.Y-a.Y)-(b.Y-a.Y)*(c.X-a.X);}
 public static List<int[]> Triangulate(IList<Point3D> verts,int[] face,Vector3D normal){
  List<int[]> result=new List<int[]>();
  if(face==null||face.Length<3)return result;
  List<int> ids=new List<int>(face.Length);
  for(int i=0;i<face.Length;i++){
   int curr=face[i];
   if(ids.Count>0&&(verts[curr]-verts[ids[ids.Count-1]]).Length<1e-6)continue;
   ids.Add(curr);
  }
  while(ids.Count>3&&(verts[ids[0]]-verts[ids[ids.Count-1]]).Length<1e-6)ids.RemoveAt(ids.Count-1);
  bool cleaned=true;
  while(cleaned&&ids.Count>3){
   cleaned=false;
   for(int i=0;i<ids.Count;i++){
    int prev=(i+ids.Count-1)%ids.Count,next=(i+1)%ids.Count;
    Point a=Flat(verts[ids[prev]],normal),b=Flat(verts[ids[i]],normal),c=Flat(verts[ids[next]],normal);
    if((b-a).Length<1e-6||(c-a).Length<1e-6){ids.RemoveAt(i);cleaned=true;break;}
    Vector u=b-a,v=c-b;
    if(u.Length>1e-6&&v.Length>1e-6&&Math.Abs(u.X*v.Y-u.Y*v.X)<=(u.Length*v.Length)*1e-5&&Vector.Multiply(u,v)>0){
     ids.RemoveAt(i);cleaned=true;break;
    }
   }
  }
  if(ids.Count<3){
   if(face.Length>=3)result.Add(new[]{face[0],face[1],face[2]});
   return result;
  }
  List<Point> points=ids.Select(i=>Flat(verts[i],normal)).ToList();
  double area=0;for(int i=0;i<points.Count;i++){Point a=points[i],b=points[(i+1)%points.Count];area+=a.X*b.Y-b.X*a.Y;}
  double sign=area>=0?1:-1;int guard=0,maxGuard=ids.Count*ids.Count+16;
  while(ids.Count>3&&guard++<maxGuard){
   bool cut=false;
   for(int i=0;i<ids.Count;i++){
    int prev=(i+ids.Count-1)%ids.Count,next=(i+1)%ids.Count;
    Point a=Flat(verts[ids[prev]],normal),b=Flat(verts[ids[i]],normal),c=Flat(verts[ids[next]],normal);
    if(sign*Cross(a,b,c)<=1e-9)continue;
    bool inside=false;
    for(int j=0;j<ids.Count;j++){
     if(j==i||j==prev||j==next)continue;
     Point p=Flat(verts[ids[j]],normal);
     if((p-a).Length<1e-6||(p-b).Length<1e-6||(p-c).Length<1e-6)continue;
     if(sign*Cross(a,b,p)>=-1e-8&&sign*Cross(b,c,p)>=-1e-8&&sign*Cross(c,a,p)>=-1e-8){inside=true;break;}
    }
    if(inside)continue;
    result.Add(new[]{ids[prev],ids[i],ids[next]});ids.RemoveAt(i);cut=true;break;
   }
   if(!cut){
    for(int i=0;i<ids.Count;i++){
     int prev=(i+ids.Count-1)%ids.Count,next=(i+1)%ids.Count;
     Point a=Flat(verts[ids[prev]],normal),b=Flat(verts[ids[i]],normal),c=Flat(verts[ids[next]],normal);
     if(sign*Cross(a,b,c)<=1e-11)continue;
     bool inside=false;
     for(int j=0;j<ids.Count;j++){
      if(j==i||j==prev||j==next)continue;
      Point p=Flat(verts[ids[j]],normal);
      if((p-a).Length<1e-5||(p-b).Length<1e-5||(p-c).Length<1e-5)continue;
      if(sign*Cross(a,b,p)>1e-6&&sign*Cross(b,c,p)>1e-6&&sign*Cross(c,a,p)>1e-6){inside=true;break;}
     }
     if(inside)continue;
     result.Add(new[]{ids[prev],ids[i],ids[next]});ids.RemoveAt(i);cut=true;break;
    }
   }
   if(!cut){
    int bestI=0;double bestCross=-1e30;
    for(int i=0;i<ids.Count;i++){
     int prev=(i+ids.Count-1)%ids.Count,next=(i+1)%ids.Count;
     Point a=Flat(verts[ids[prev]],normal),b=Flat(verts[ids[i]],normal),c=Flat(verts[ids[next]],normal);
     double cr=sign*Cross(a,b,c);
     if(cr>bestCross){bestCross=cr;bestI=i;}
    }
    int pIdx=(bestI+ids.Count-1)%ids.Count,nIdx=(bestI+1)%ids.Count;
    result.Add(new[]{ids[pIdx],ids[bestI],ids[nIdx]});
    ids.RemoveAt(bestI);
   }
  }
  if(ids.Count==3)result.Add(ids.ToArray());
  return result;
 }
 public static bool SimplePolygon(IList<Point3D> points,Vector3D normal){for(int i=0;i<points.Count;i++){Point a=Flat(points[i],normal),b=Flat(points[(i+1)%points.Count],normal);if((a-b).Length<1e-6)return false;for(int j=i+1;j<points.Count;j++){if(j==i||(j+1)%points.Count==i||(i+1)%points.Count==j)continue;Point c=Flat(points[j],normal),d=Flat(points[(j+1)%points.Count],normal);double ab1=Cross(a,b,c),ab2=Cross(a,b,d),cd1=Cross(c,d,a),cd2=Cross(c,d,b);if(ab1*ab2<=1e-12&&cd1*cd2<=1e-12&&Math.Max(Math.Min(a.X,b.X),Math.Min(c.X,d.X))<=Math.Min(Math.Max(a.X,b.X),Math.Max(c.X,d.X))+1e-8&&Math.Max(Math.Min(a.Y,b.Y),Math.Min(c.Y,d.Y))<=Math.Min(Math.Max(a.Y,b.Y),Math.Max(c.Y,d.Y))+1e-8)return false;}}return true;}
 public static Rect3D Bounds(IEnumerable<Model> models){Rect3D b=Rect3D.Empty;foreach(Model m in models)if(m.Visible)b.Union(m.Bounds());return b;}
 public static Point3D Center(Rect3D b){return b.IsEmpty?new Point3D():new Point3D(b.X+b.SizeX/2,b.Y+b.SizeY/2,b.Z+b.SizeZ/2);}
 public static string PointKey(Point3D p){return Math.Round(p.X,5).ToString(CultureInfo.InvariantCulture)+","+Math.Round(p.Y,5).ToString(CultureInfo.InvariantCulture)+","+Math.Round(p.Z,5).ToString(CultureInfo.InvariantCulture);}
 public static List<Edge> UniqueEdges(IEnumerable<Edge> edges){List<Edge> r=new List<Edge>();HashSet<string> seen=new HashSet<string>();foreach(Edge e in edges){if((e.B-e.A).Length<1e-6)continue;string a=PointKey(e.A),b=PointKey(e.B);string k=string.CompareOrdinal(a,b)<0?a+"|"+b:b+"|"+a;if(seen.Add(k))r.Add(e);}return r;}
 public static List<Edge> Section(IEnumerable<Model> models,double z){List<Edge> edges=new List<Edge>();foreach(Model m in models.Where(v=>v.Visible))foreach(int[] f in m.Faces){bool coplanar=f.All(i=>Math.Abs(m.Vertices[i].Z-z)<1e-7);if(coplanar){for(int i=0;i<f.Length;i++)edges.Add(new Edge(m.Vertices[f[i]],m.Vertices[f[(i+1)%f.Length]]));continue;}List<Point3D> hits=new List<Point3D>();for(int i=0;i<f.Length;i++){Point3D a=m.Vertices[f[i]],b=m.Vertices[f[(i+1)%f.Length]];if(Math.Abs(a.Z-z)<1e-7)AddUnique(hits,a);if((a.Z-z)*(b.Z-z)<-1e-12)AddUnique(hits,a+(b-a)*((z-a.Z)/(b.Z-a.Z)));}if(hits.Count>=2){Vector3D axis=hits[1]-hits[0];Point3D origin=hits[0];hits=hits.OrderBy(p=>Vector3D.DotProduct(p-origin,axis)).ToList();for(int j=1;j<hits.Count;j+=2)edges.Add(new Edge(hits[j-1],hits[j]));}}return UniqueEdges(edges);}
 static void AddUnique(List<Point3D> list,Point3D p){if(!list.Any(q=>(q-p).Length<1e-6))list.Add(p);}
}
public partial class Scene {
 public List<Model> Items=new List<Model>(); public bool Dirty; public Action Changed;
 public string Unit="mm";
 public string ActiveGroupId="";
 public readonly SceneGraphManager Graph = new SceneGraphManager();
 public void SetUnit(string unit){if(string.IsNullOrWhiteSpace(unit))return;Unit=unit.Trim();Notify();}
 public void Checkpoint(){RecordUndoStep("Edit");}
 public void Notify(){Dirty=true;if(Changed!=null)Changed();}
 public void Add(Model m){
  RecordUndoStep(m!=null&&!string.IsNullOrEmpty(m.Name)?"Add "+m.Name:"Add Object");
  if(m!=null){
   if(string.IsNullOrEmpty(m.GroupId)&&!string.IsNullOrEmpty(ActiveGroupId))m.GroupId=ActiveGroupId;
   Rect3D mb=m.Bounds();
   if(!mb.IsEmpty&&m.Faces.Count<=256){
    double mx0=mb.X-1e-2,mx1=mb.X+mb.SizeX+1e-2,my0=mb.Y-1e-2,my1=mb.Y+mb.SizeY+1e-2,mz0=mb.Z-1e-2,mz1=mb.Z+mb.SizeZ+1e-2;
    for(int i=0;i<Items.Count;i++){
     Model other=Items[i];
     if(other==null||other==m||!other.Visible||other.Faces.Count>256)continue;
     Rect3D ob=other.Bounds();
     if(ob.IsEmpty||ob.X>mx1||ob.X+ob.SizeX<mx0||ob.Y>my1||ob.Y+ob.SizeY<my0||ob.Z>mz1||ob.Z+ob.SizeZ<mz0)continue;
     Model.ConformTouching(m,other);
    }
   }
  }
  Items.Add(m);Notify();
 }
 public void Undo(){PerformUndo();}
 public void Redo(){PerformRedo();}
 public void Replace(List<Model> items){RecordUndoStep("Replace Scene");Items=items;Notify();}
}
}
