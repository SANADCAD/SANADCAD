using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
// WPF does not trace shadows from lights. These bounded point lights make
// emissive surfaces visible in the interactive preview as an approximation.
public static class PreviewLighting {
 internal class Lamp {public Point3D Center;public Vector3D Normal;public Color Color;public double Area;}
 internal static bool ModelMayHaveEmissive(Model m){
  if(m==null||!m.Visible||m.Faces.Count==0)return false;
  if(MaterialProfiles.Emissive(m.Finish))return true;
  if(m.FaceFinishes==null||m.FaceFinishes.Count==0)return false;
  foreach(var kv in m.FaceFinishes)if(MaterialProfiles.Emissive(kv.Value))return true;
  return false;
 }
 internal static List<Lamp> Candidates(IEnumerable<Model> source,int limit=4,bool perFace=false){
  List<Lamp> lamps=new List<Lamp>();
  foreach(Model model in source){
   if(!ModelMayHaveEmissive(model))continue;
   Lamp largest=null;
   for(int f=0;f<model.Faces.Count;f++){
    if(model.IsFaceHidden(f)||!MaterialProfiles.Emissive(model.GetFaceFinish(f)))continue;
    double area=0;Vector3D weighted=new Vector3D();
    foreach(int[] triangle in model.Triangles(f)){
     Point3D a=model.Vertices[triangle[0]],b=model.Vertices[triangle[1]],c=model.Vertices[triangle[2]];
     double size=Vector3D.CrossProduct(b-a,c-a).Length*.5;if(size<=0)continue;
     weighted+=((Vector3D)a+(Vector3D)b+(Vector3D)c)*(size/3);area+=size;
    }
    if(area<=0)continue;
    Lamp candidate=new Lamp{Area=area,Center=(Point3D)(weighted/area),Normal=model.Normal(f),Color=model.GetFaceColor(f)};
    if(perFace)lamps.Add(candidate);
    else if(largest==null||candidate.Area>largest.Area)largest=candidate;
   }
   if(largest!=null)lamps.Add(largest);
  }
  if(lamps.Count==0)return lamps;
  return lamps.OrderByDescending(l=>l.Area).Take(limit).ToList();
 }
 public static int Update(Model3DGroup group,IEnumerable<Model> models,double sceneSize,double strength){
  group.Children.Clear();if(strength<=0)return 0;
  List<Lamp> cands=Candidates(models);
  if(cands.Count==0)return 0;
  double size=Math.Max(.0001,sceneSize),power=Math.Min(4,Math.Max(.01,strength));
  foreach(Lamp lamp in cands){
   double falloff=Math.Max(size*.30,Math.Sqrt(lamp.Area)*4),offset=Math.Max(size*.0002,Math.Sqrt(lamp.Area)*.01);
   PointLight light=new PointLight(lamp.Color,lamp.Center+lamp.Normal*offset){
    Range=Math.Max(size*2,falloff*2),ConstantAttenuation=.65/power,
    LinearAttenuation=.35/(falloff*power),QuadraticAttenuation=.65/(falloff*falloff*power)
   };
   group.Children.Add(light);
  }return group.Children.Count;
 }
 public static int SubdivisionLevels(IEnumerable<Model> models){
  bool anyEmissive=false;int faces=0;
  foreach(Model m in models){
   if(m==null||!m.Visible)continue;
   faces+=m.Faces.Count;
   if(!anyEmissive&&ModelMayHaveEmissive(m))anyEmissive=true;
  }
  if(!anyEmissive)return 0;
  return faces<=250?3:faces<=1500?2:faces<=5000?1:0;
 }
 public static MeshGeometry3D Refine(MeshGeometry3D mesh,int levels){
  if(levels<=0)return mesh;
  List<Point3D> p=mesh.Positions.ToList();List<Vector3D> n=mesh.Normals.ToList();List<Point> uv=mesh.TextureCoordinates.ToList();List<int> indices=mesh.TriangleIndices.ToList();
  if(n.Count!=p.Count||uv.Count!=p.Count)return mesh;
  for(int level=0;level<levels;level++){
   List<int> next=new List<int>(indices.Count*4);
   for(int i=0;i<indices.Count;i+=3){int a=indices[i],b=indices[i+1],c=indices[i+2];
    int ab=Mid(a,b,p,n,uv),bc=Mid(b,c,p,n,uv),ca=Mid(c,a,p,n,uv);
    next.AddRange(new[]{a,ab,ca,ab,b,bc,ca,bc,c,ab,bc,ca});
   }indices=next;
  }
  return new MeshGeometry3D{Positions=new Point3DCollection(p),Normals=new Vector3DCollection(n),TextureCoordinates=new PointCollection(uv),TriangleIndices=new Int32Collection(indices)};
 }
 static int Mid(int a,int b,List<Point3D> p,List<Vector3D> n,List<Point> uv){
  int index=p.Count;p.Add(p[a]+(p[b]-p[a])*.5);Vector3D normal=n[a]+n[b];if(normal.LengthSquared>1e-20)normal.Normalize();else normal=n[a];n.Add(normal);uv.Add(new Point((uv[a].X+uv[b].X)*.5,(uv[a].Y+uv[b].Y)*.5));return index;
 }
}

public partial class Workspace {
 // Create a real emissive face that remains editable and is saved with the model.
 public void AddAreaLight(string finish){
  if(!MaterialProfiles.Emissive(finish))throw new ArgumentException("Select an emissive light material.");
  Rect3D bounds=Selected>=0&&Selected<Scene.Items.Count?Scene.Items[Selected].Bounds():Geometry.Bounds(Scene.Items);
  double size=bounds.IsEmpty?10:Math.Max(.001,Math.Sqrt(bounds.SizeX*bounds.SizeX+bounds.SizeY*bounds.SizeY+bounds.SizeZ*bounds.SizeZ));
  Point3D center=bounds.IsEmpty?new Point3D(0,0,2):new Point3D(bounds.X+bounds.SizeX*.5,bounds.Y+bounds.SizeY*.5,bounds.Z+bounds.SizeZ+size*.12);
  double width=size*.18,depth=size*.08;
  Model lamp=Model.Profile(new[]{center+new Vector3D(-width/2,-depth/2,0),center+new Vector3D(-width/2,depth/2,0),center+new Vector3D(width/2,depth/2,0),center+new Vector3D(width/2,-depth/2,0)},finish=="Emissive · Cool LED"?"Cool area light":"Warm area light");
  lamp.Finish=finish;lamp.Color=Surfaces.DefaultColor(finish);Scene.Add(lamp);Select(Scene.Items.Count-1,0);
  Report("Area light added. Use Move (M) to position it; adjust strength in Render.");
 }
}
}
