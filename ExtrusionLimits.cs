using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media.Media3D;

namespace CadSketch {
public partial class Model {
 struct ProjectedTriangle {public Point A,B,C;public Point3D Origin;public Vector3D Normal;public Rect Bounds;public int Face;}
 static double LimitCross(Point a,Point b,Point p){return (b.X-a.X)*(p.Y-a.Y)-(b.Y-a.Y)*(p.X-a.X);}
 static List<Point> LimitOverlap(ProjectedTriangle subject,ProjectedTriangle clip,double epsilon){
  List<Point> polygon=new List<Point>{subject.A,subject.B,subject.C};Point[] border={clip.A,clip.B,clip.C};double sign=LimitCross(clip.A,clip.B,clip.C)>=0?1:-1;
  for(int i=0;i<3&&polygon.Count>0;i++){
   Point a=border[i],b=border[(i+1)%3],previous=polygon[polygon.Count-1];double before=sign*LimitCross(a,b,previous);List<Point> output=new List<Point>();
   foreach(Point current in polygon){double after=sign*LimitCross(a,b,current);bool inside=after>=-epsilon,wasInside=before>=-epsilon;if(inside!=wasInside){double divisor=before-after;if(Math.Abs(divisor)>1e-30)output.Add(previous+(current-previous)*(before/divisor));}if(inside)output.Add(current);previous=current;before=after;}
   polygon=output;
  }
  return polygon;
 }
 static double LimitArea(IList<Point> polygon){if(polygon.Count<3)return 0;double area=0;for(int i=1;i<polygon.Count-1;i++)area+=LimitCross(polygon[0],polygon[i],polygon[i+1]);return Math.Abs(area)*.5;}
 // Compute the first opposing surface over the whole cap footprint. Nearby
 // vertices and steps outside that footprint cannot limit this movement.
 public double InwardExtrusionLimit(int face){
  if(face<0||face>=Faces.Count)throw new ArgumentOutOfRangeException("face");int[] region=RegionFaces(face);HashSet<int> selected=new HashSet<int>(region);Vector3D normal=Normal(face);Point3D origin=Vertices[Faces[face][0]];Vector3D u=Vertices[Faces[face][1]]-origin;u.Normalize();Vector3D v=Vector3D.CrossProduct(normal,u);v.Normalize();
  Func<Point3D,Point> project=p=>new Point(Vector3D.DotProduct(p-origin,u),Vector3D.DotProduct(p-origin,v));
  Func<int[],Vector3D,ProjectedTriangle> triangle=(ids,n)=>{Point a=project(Vertices[ids[0]]),b=project(Vertices[ids[1]]),c=project(Vertices[ids[2]]);Rect bounds=new Rect(a,b);bounds.Union(c);return new ProjectedTriangle{A=a,B=b,C=c,Origin=Vertices[ids[0]],Normal=n,Bounds=bounds};};
  List<ProjectedTriangle> caps=new List<ProjectedTriangle>(),opposites=new List<ProjectedTriangle>();foreach(int f in region)foreach(int[] t in Triangles(f))caps.Add(triangle(t,normal));
  for(int f=0;f<Faces.Count;f++){if(selected.Contains(f))continue;Vector3D n=Normal(f);if(Vector3D.DotProduct(n,normal)>=-1e-8)continue;foreach(int[] t in Triangles(f))opposites.Add(triangle(t,n));}
  Rect footprint=Rect.Empty;foreach(ProjectedTriangle cap in caps)footprint.Union(cap.Bounds);double scale=Math.Max(footprint.Width,footprint.Height),areaTolerance=Math.Max(1e-20,scale*scale*1e-12),distanceTolerance=Math.Max(1e-10,scale*1e-10),limit=double.PositiveInfinity;
  foreach(ProjectedTriangle cap in caps)foreach(ProjectedTriangle opposite in opposites){
   if(!cap.Bounds.IntersectsWith(opposite.Bounds))continue;List<Point> overlap=LimitOverlap(cap,opposite,areaTolerance);if(LimitArea(overlap)<=areaTolerance)continue;
   double denominator=Vector3D.DotProduct(-normal,opposite.Normal),nearest=double.PositiveInfinity,farthest=double.NegativeInfinity;
   foreach(Point p in overlap){Point3D start=origin+u*p.X+v*p.Y;double depth=Vector3D.DotProduct(opposite.Origin-start,opposite.Normal)/denominator;nearest=Math.Min(nearest,depth);farthest=Math.Max(farthest,depth);}
   if(farthest< -distanceTolerance)continue;limit=Math.Min(limit,Math.Max(0,nearest));
  }
  return limit;
 }
 public double OutwardExtrusionLimit(int face){
  if(face<0||face>=Faces.Count)throw new ArgumentOutOfRangeException("face");
  Vector3D normal=Normal(face);Point3D origin=Vertices[Faces[face][0]];int[] region=RegionFaces(face);
  HashSet<int> selected=new HashSet<int>(region);Dictionary<string,int[]> boundary=RegionBorder(region);double limit=double.PositiveInfinity;
  foreach(int f in Enumerable.Range(0,Faces.Count).Where(f=>!selected.Contains(f))){
   bool touches=false;for(int j=0;j<Faces[f].Length;j++)if(boundary.ContainsKey(BorderKey(Faces[f][j],Faces[f][(j+1)%Faces[f].Length]))){touches=true;break;}
   if(!touches)continue;Vector3D n=Normal(f);if(Math.Abs(Vector3D.DotProduct(n,normal))>1e-6)continue;
   double maxForward=0;foreach(int v in Faces[f]){double dist=Vector3D.DotProduct(Vertices[v]-origin,normal);if(dist>maxForward)maxForward=dist;}
   if(maxForward>1e-6&&maxForward<limit)limit=maxForward;
  }
  return limit;
 }
 internal void ValidateExtrusionDistance(int face,double distance){
  if(face<0||face>=Faces.Count||!Geometry.Finite(distance)||Math.Abs(distance)<1e-6)throw new Exception("Select a face and enter a non-zero distance.");
  if(distance>=0||!IsClosed())return;double limit=InwardExtrusionLimit(face);if(double.IsPositiveInfinity(limit))throw new Exception("Cannot locate an opposing surface beneath the selected face.");double tolerance=Math.Max(1e-8,limit*1e-9);
  if(-distance>=limit-tolerance)throw new Exception("This distance reaches the opposing surface beneath the selected face. Use a smaller depth.");
 }
}
}
