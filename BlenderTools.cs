using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;

namespace CadSketch {
public static class BlenderTools {
 public static List<List<Point3D>> ChainEdges(IList<Edge> rawEdges,double tol=1e-4){
  List<Edge> remaining=new List<Edge>();
  foreach(Edge e in rawEdges)if((e.B-e.A).Length>1e-7)remaining.Add(e);
  List<List<Point3D>> chains=new List<List<Point3D>>();
  while(remaining.Count>0){
   Edge seed=remaining[0];remaining.RemoveAt(0);
   List<Point3D> chain=new List<Point3D>{seed.A,seed.B};
   bool extended=true;
   while(extended){
    extended=false;
    for(int i=0;i<remaining.Count;i++){
     Edge e=remaining[i];
     if((e.A-chain[chain.Count-1]).Length<=tol){chain.Add(e.B);remaining.RemoveAt(i);extended=true;break;}
     if((e.B-chain[chain.Count-1]).Length<=tol){chain.Add(e.A);remaining.RemoveAt(i);extended=true;break;}
     if((e.B-chain[0]).Length<=tol){chain.Insert(0,e.A);remaining.RemoveAt(i);extended=true;break;}
     if((e.A-chain[0]).Length<=tol){chain.Insert(0,e.B);remaining.RemoveAt(i);extended=true;break;}
    }
   }
   chains.Add(chain);
  }
  return chains;
 }

 public static Model Subdivide(Model source){
  if(source==null||source.Faces.Count==0)throw new Exception("Select a solid or face to subdivide.");
  Model res=new Model{Name=source.Name+" Subdivided",Color=source.Color,Finish=source.Finish,SmoothAngle=source.SmoothAngle,TextureSize=source.TextureSize};
  res.Vertices.AddRange(source.Vertices);
  Dictionary<string,int> midCache=new Dictionary<string,int>();
  Func<int,int,int> getMid=(a,b)=>{
   string key=Math.Min(a,b)+":"+Math.Max(a,b);
   int idx;
   if(midCache.TryGetValue(key,out idx))return idx;
   idx=res.Vertices.Count;
   Point3D ma=res.Vertices[a],mb=res.Vertices[b];
   res.Vertices.Add(new Point3D((ma.X+mb.X)*0.5,(ma.Y+mb.Y)*0.5,(ma.Z+mb.Z)*0.5));
   midCache[key]=idx;
   return idx;
  };
  for(int f=0;f<source.Faces.Count;f++){
   int[] fv=source.Faces[f];
   if(fv.Length<3)continue;
   double cx=0,cy=0,cz=0;
   for(int i=0;i<fv.Length;i++){Point3D p=res.Vertices[fv[i]];cx+=p.X;cy+=p.Y;cz+=p.Z;}
   int centerIdx=res.Vertices.Count;
   res.Vertices.Add(new Point3D(cx/fv.Length,cy/fv.Length,cz/fv.Length));
   int[] mids=new int[fv.Length];
   for(int i=0;i<fv.Length;i++)mids[i]=getMid(fv[i],fv[(i+1)%fv.Length]);
   for(int i=0;i<fv.Length;i++){
    int prevMid=mids[(i+fv.Length-1)%fv.Length];
    res.Faces.Add(new[]{fv[i],mids[i],centerIdx,prevMid});
   }
  }
  res.InvalidateRegions();
  return res;
 }

 public static Model Mirror(Model source,string axis,bool keepOriginalOffset=false){
  if(source==null)throw new Exception("Select an object to mirror.");
  Model res=source.Copy();
  res.Name=source.Name+" Mirror "+axis;
  Rect3D b=source.Bounds();
  Point3D c=keepOriginalOffset?new Point3D(0,0,0):Geometry.Center(b);
  for(int i=0;i<res.Vertices.Count;i++){
   Point3D p=res.Vertices[i];
   if(axis=="X")p.X=2*c.X-p.X;
   else if(axis=="Y")p.Y=2*c.Y-p.Y;
   else p.Z=2*c.Z-p.Z;
   res.Vertices[i]=p;
  }
  for(int f=0;f<res.Faces.Count;f++)Array.Reverse(res.Faces[f]);
  res.InvalidateRegions();
  return res;
 }

 public static Model ExtrudePath(IList<Point3D> path,Vector3D delta,string name="Extruded Edges"){
  if(path==null||path.Count<2)throw new Exception("Select at least one edge or curve.");
  if(delta.Length<1e-6)throw new Exception("Extrude offset must be non-zero.");
  Model m=new Model{Name=name};
  int n=path.Count;
  for(int i=0;i<n;i++)m.Vertices.Add(path[i]);
  for(int i=0;i<n;i++)m.Vertices.Add(path[i]+delta);
  for(int i=0;i<n-1;i++){
   m.Faces.Add(new[]{i,i+1,n+i+1,n+i});
  }
  m.InvalidateRegions();
  return m;
 }

 public static Model WireframeToTubes(IList<Edge> edges,double radius,int segments,string name="Wireframe Tubes"){
  if(edges==null||edges.Count==0)throw new Exception("No edges found.");
  List<List<Point3D>> chains=ChainEdges(edges);
  Model combined=new Model{Name=name,SmoothAngle=45};
  int segs=Math.Max(6,Math.Min(24,segments));
  foreach(List<Point3D> ch in chains){
   if(ch.Count<2)continue;
   Model t=Shapes.Tube(ch,radius,segs);
   int offset=combined.Vertices.Count;
   combined.Vertices.AddRange(t.Vertices);
   foreach(int[] f in t.Faces)combined.Faces.Add(f.Select(vi=>vi+offset).ToArray());
  }
  if(combined.Faces.Count==0)throw new Exception("Could not generate tubes from selected edges.");
  combined.InvalidateRegions();
  return combined;
 }
}
}
