using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
public class RenderSettings {
 internal volatile ProbeFrame CachedProbe;
 public string Lighting="Daylight",GroundStyle="Concrete";
 public double Exposure=0.95,SunAzimuth=225,SunElevation=38,SunSoftness=1.5,SunIntensity=1.15,AmbientIntensity=0.65,Aperture=0,Bloom=0.22,Saturation=1.08,EmissiveStrength=1,ReliefStrength=1;
 public bool Denoise=true,Ground=true,Transparent=false,Relief3D=true;public int IndirectBounces=1,MaxDepth=4,AnalysisMode=0;
 public SectionPlaneSpec SectionPlane;
}
public struct Rgb {
 public double R,G,B;public Rgb(double r,double g,double b){R=r;G=g;B=b;}
 public static Rgb operator+(Rgb a,Rgb b){return new Rgb(a.R+b.R,a.G+b.G,a.B+b.B);}
 public static Rgb operator-(Rgb a,Rgb b){return new Rgb(a.R-b.R,a.G-b.G,a.B-b.B);}
 public static Rgb operator*(Rgb a,double b){return new Rgb(a.R*b,a.G*b,a.B*b);}
 public static Rgb operator*(Rgb a,Rgb b){return new Rgb(a.R*b.R,a.G*b.G,a.B*b.B);}
 public static Rgb From(Color c){return new Rgb(Math.Pow(c.R/255.0,2.2),Math.Pow(c.G/255.0,2.2),Math.Pow(c.B/255.0,2.2));}
 public byte Byte(double x){x=Math.Max(0,x);x=(x*(2.51*x+.03))/(x*(2.43*x+.59)+.14);return (byte)Math.Round(255*Math.Pow(Math.Max(0,Math.Min(1,x)),1/2.2));}
}
public class RenderTriangle {
 public Point3D A;public Vector3D E1,E2,Normal,NA,NB,NC,MappingNormal;public Model Model;public int FaceIndex=-1;public bool Edge01,Edge12,Edge20,UseVertexNormals,IsDisplaced,IsGrassBlade;public Rect3D Bounds;public Point3D Center;
 public RenderTriangle(Point3D a,Point3D b,Point3D c,Vector3D n,Model model){A=a;E1=b-a;E2=c-a;Normal=NA=NB=NC=MappingNormal=n;Model=model;Bounds=Rect3D.Empty;Bounds.Union(a);Bounds.Union(b);Bounds.Union(c);Center=new Point3D((a.X+b.X+c.X)/3,(a.Y+b.Y+c.Y)/3,(a.Z+b.Z+c.Z)/3);}
 public Vector3D ShadeNormal(Point3D p){
  Vector3D d=p-A;double a=Vector3D.DotProduct(E1,E1),b=Vector3D.DotProduct(E1,E2),c=Vector3D.DotProduct(E2,E2),d1=Vector3D.DotProduct(d,E1),d2=Vector3D.DotProduct(d,E2),den=a*c-b*b;
  if(Math.Abs(den)<1e-20)return Normal;
  double u=(c*d1-b*d2)/den,v=(a*d2-b*d1)/den,w=1-u-v;
  if(Model.SmoothAngle>0||UseVertexNormals){
   Vector3D normal=NA*w+NB*u+NC*v;if(normal.Length<1e-9)return Normal;normal.Normalize();return normal;
  }
  double bw=0.028;
  Vector3D bev=new Vector3D();
  if(Edge01&&v<bw&&v>=0){Vector3D n01=Vector3D.CrossProduct(E1,Normal);if(Vector3D.DotProduct(n01,E2)>0)n01=-n01;if(n01.Length>1e-9){n01.Normalize();bev+=n01*((1-v/bw)*0.22);}}
  if(Edge20&&u<bw&&u>=0){Vector3D n20=Vector3D.CrossProduct(Normal,E2);if(Vector3D.DotProduct(n20,E1)>0)n20=-n20;if(n20.Length>1e-9){n20.Normalize();bev+=n20*((1-u/bw)*0.22);}}
  if(Edge12&&w<bw&&w>=0){Vector3D e12=E2-E1,n12=Vector3D.CrossProduct(e12,Normal);if(Vector3D.DotProduct(n12,-E1)>0)n12=-n12;if(n12.Length>1e-9){n12.Normalize();bev+=n12*((1-w/bw)*0.22);}}
  if(bev.LengthSquared>1e-12){Vector3D rn=Normal+bev;rn.Normalize();return rn;}
  return Normal;
 }
 public bool Intersect(Ray3 ray,double min,double max,out double t){t=0;Vector3D p=Vector3D.CrossProduct(ray.Direction,E2);double det=Vector3D.DotProduct(E1,p);if(Math.Abs(det)<1e-18)return false;double inv=1/det;Vector3D q=ray.Origin-A;double u=Vector3D.DotProduct(q,p)*inv;if(u<-.00000001||u>1.00000001)return false;Vector3D cross=Vector3D.CrossProduct(q,E1);double v=Vector3D.DotProduct(ray.Direction,cross)*inv;if(v<-.00000001||u+v>1.00000001)return false;t=Vector3D.DotProduct(E2,cross)*inv;return t>min&&t<max;}
}
public class RenderHit {public double T;public Point3D Point;public Vector3D Normal,GeometricNormal,MappingNormal;public Model Model;public int FaceIndex=-1;public bool IsDisplaced,IsGrassBlade;}
public class RenderWorld {
 class Node {public Rect3D Bounds;public Node Left,Right;public int Start,Count;}
 List<RenderTriangle> triangles=new List<RenderTriangle>();Node root;public double GroundZ,Size,Epsilon;public Point3D Center;public RenderSettings Settings;public Dictionary<Model,int> MaterialIds=new Dictionary<Model,int>();
 readonly List<RenderTriangle> emitters=new List<RenderTriangle>();readonly List<double> emitterAreas=new List<double>();double totalEmitterArea;
 readonly bool builtRelief,builtGrassGround;readonly double builtReliefStrength;
 readonly CancellationToken buildCancellation;
 internal void CheckBuildCancellation(){buildCancellation.ThrowIfCancellationRequested();}
 public int ReliefTriangleCount {get;private set;}
 public int GrassBladeCount {get;private set;}
 internal void CountGrassBlade(){GrassBladeCount++;}
 public bool MatchesGeometry(RenderSettings settings){return builtRelief==settings.Relief3D&&(!builtRelief||builtReliefStrength==settings.ReliefStrength)&&builtGrassGround==(settings.Relief3D&&settings.Ground&&!settings.Transparent&&settings.GroundStyle=="Grass");}
 public int EmissiveTriangleCount {get{return emitters.Count;}}
 internal void AddRenderMaterial(Model model){if(!MaterialIds.ContainsKey(model))MaterialIds.Add(model,MaterialIds.Count);}
 internal void AddTriangle(RenderTriangle triangle){
  triangles.Add(triangle);
  if(triangle.IsDisplaced)ReliefTriangleCount++;
  if(!MaterialProfiles.Emissive(triangle.Model.GetFaceFinish(triangle.FaceIndex)))return;
  double area=Vector3D.CrossProduct(triangle.E1,triangle.E2).Length*.5;
  if(area<=0)return;totalEmitterArea+=area;emitters.Add(triangle);emitterAreas.Add(totalEmitterArea);
 }
 public Rgb EmissiveDirect(Point3D origin,Vector3D n,Vector3D view,Rgb color,bool metal,double roughness,Random rng){
  if(emitters.Count==0||Settings.EmissiveStrength<=0)return new Rgb();
  double choice=rng.NextDouble()*totalEmitterArea;int lo=0,hi=emitterAreas.Count-1;
  while(lo<hi){int mid=(lo+hi)/2;if(choice<emitterAreas[mid])hi=mid;else lo=mid+1;}
  RenderTriangle light=emitters[lo];double r=Math.Sqrt(rng.NextDouble()),s=rng.NextDouble();
  Point3D point=light.A+light.E1*(r*(1-s))+light.E2*(r*s);Vector3D toward=point-origin;double distance=toward.Length;
  if(distance<=Epsilon*10)return new Rgb();toward/=distance;
  double face=Math.Abs(Vector3D.DotProduct(light.Normal,-toward));if(face<=0)return new Rgb();
  double visible=Visibility(origin,toward,distance-Epsilon*6);if(visible<=0)return new Rgb();
  Rgb radiance=Rgb.From(light.Model.GetFaceColor(light.FaceIndex))*(4.5*Settings.EmissiveStrength);
  return Renderer.Brdf(color,metal,roughness,n,view,toward)*radiance*(visible*face*totalEmitterArea/(distance*distance));
 }
 Model ground=new Model{Finish="Paint",Color=Color.FromRgb(211,210,204)};
 public RenderWorld(IList<Model> models,RenderSettings settings=null):this(models,settings,CancellationToken.None){}
 public RenderWorld(IList<Model> models,RenderSettings settings,CancellationToken cancellation){
  buildCancellation=cancellation;cancellation.ThrowIfCancellationRequested();
  Settings=settings??new RenderSettings();if(Settings.Relief3D&&(!Geometry.Finite(Settings.ReliefStrength)||Settings.ReliefStrength<.25||Settings.ReliefStrength>3))throw new ArgumentException("3D relief depth must be between 0.25 and 3.");builtRelief=Settings.Relief3D;builtReliefStrength=Settings.ReliefStrength;
  builtGrassGround=builtRelief&&Settings.Ground&&!Settings.Transparent&&Settings.GroundStyle=="Grass";
  Rect3D bounds=Geometry.Bounds(models);Center=Geometry.Center(bounds);
  Size=bounds.IsEmpty?10:Math.Max(.00001,Math.Sqrt(bounds.SizeX*bounds.SizeX+bounds.SizeY*bounds.SizeY+bounds.SizeZ*bounds.SizeZ));
  Epsilon=Math.Max(1e-9,Size*1e-6);GroundZ=(bounds.IsEmpty?0:Math.Min(0,bounds.Z))-Epsilon*4;
  int reliefBudget=120000,bladeBudget=15000,objectIndex=0;
  foreach(Model model in models.Where(m=>m.Visible)){
   AddRenderMaterial(model);Vector3D[][] normals=model.CornerNormals();
   for(int f=0;f<model.Faces.Count;f++){
    cancellation.ThrowIfCancellationRequested();
    if(!builtRelief||!RenderGeometry.AddRelief(this,model,f,ref reliefBudget))AddOriginalFace(model,f,normals[f]);
    if(builtRelief)RenderGeometry.AddGrassFace(this,model,f,ref bladeBudget,unchecked(7019+objectIndex*10007+f*251));
   }objectIndex++;
  }
  if(builtGrassGround)RenderGeometry.AddGroundGrass(this,ref bladeBudget);
  MaterialIds[ground]=-1;if(triangles.Count>0)root=Build(0,triangles.Count);
 }
 void AddOriginalFace(Model model,int f,Vector3D[] normals){
  int[] face=model.Faces[f];Dictionary<int,int> corner=new Dictionary<int,int>();HashSet<long> polyEdges=new HashSet<long>();
  for(int j=0;j<face.Length;j++){corner[face[j]]=j;int u=face[j],v=face[(j+1)%face.Length];polyEdges.Add(((long)Math.Min(u,v)<<32)|(uint)Math.Max(u,v));}
  foreach(int[] t in model.Triangles(f)){
   long e01=((long)Math.Min(t[0],t[1])<<32)|(uint)Math.Max(t[0],t[1]),e12=((long)Math.Min(t[1],t[2])<<32)|(uint)Math.Max(t[1],t[2]),e20=((long)Math.Min(t[2],t[0])<<32)|(uint)Math.Max(t[2],t[0]);
   AddTriangle(new RenderTriangle(model.Vertices[t[0]],model.Vertices[t[1]],model.Vertices[t[2]],model.Normal(f),model){FaceIndex=f,NA=normals[corner[t[0]]],NB=normals[corner[t[1]]],NC=normals[corner[t[2]]],Edge01=polyEdges.Contains(e01),Edge12=polyEdges.Contains(e12),Edge20=polyEdges.Contains(e20)});
  }
 }
 Node Build(int start,int count){CheckBuildCancellation();Node n=new Node{Start=start,Count=count,Bounds=Rect3D.Empty};Rect3D centers=Rect3D.Empty;for(int i=start;i<start+count;i++){n.Bounds.Union(triangles[i].Bounds);centers.Union(triangles[i].Center);}if(count<=6)return n;int axis=centers.SizeX>=centers.SizeY&&centers.SizeX>=centers.SizeZ?0:centers.SizeY>=centers.SizeZ?1:2;triangles.Sort(start,count,Comparer<RenderTriangle>.Create((a,b)=>Coord(a.Center,axis).CompareTo(Coord(b.Center,axis))));int half=count/2;n.Left=Build(start,half);n.Right=Build(start+half,count-half);n.Count=0;return n;}
 static double Coord(Point3D p,int axis){return axis==0?p.X:axis==1?p.Y:p.Z;}
 static bool Slab(double origin,double dir,double min,double max,ref double lo,ref double hi){if(Math.Abs(dir)<1e-14)return origin>=min-1e-9&&origin<=max+1e-9;double a=(min-origin)/dir,b=(max-origin)/dir;if(a>b){double temp=a;a=b;b=temp;}lo=Math.Max(lo,a);hi=Math.Min(hi,b);return hi>=lo;}
 static bool BoundsHit(Rect3D b,Ray3 r,double max){double lo=0,hi=max;return Slab(r.Origin.X,r.Direction.X,b.X,b.X+b.SizeX,ref lo,ref hi)&&Slab(r.Origin.Y,r.Direction.Y,b.Y,b.Y+b.SizeY,ref lo,ref hi)&&Slab(r.Origin.Z,r.Direction.Z,b.Z,b.Z+b.SizeZ,ref lo,ref hi);}
 void Search(Node n,Ray3 ray,ref double distance,ref RenderTriangle found){if(n==null||!BoundsHit(n.Bounds,ray,distance))return;if(n.Count>0){for(int i=n.Start;i<n.Start+n.Count;i++){double t;if(triangles[i].Intersect(ray,Epsilon,distance,out t)){if(Settings!=null&&Settings.SectionPlane!=null&&Settings.SectionPlane.Enabled&&Settings.SectionPlane.IsClipped(ray.Origin+ray.Direction*t))continue;distance=t;found=triangles[i];}}}else{Search(n.Left,ray,ref distance,ref found);Search(n.Right,ray,ref distance,ref found);}}
 public RenderHit Cast(Ray3 ray,double max,bool includeGround){double distance=max;RenderTriangle found=null;Search(root,ray,ref distance,ref found);Point3D point=ray.Origin+ray.Direction*distance;RenderHit hit=found==null?null:new RenderHit{T=distance,Point=point,Normal=found.ShadeNormal(point),GeometricNormal=found.Normal,MappingNormal=found.MappingNormal,Model=found.Model,FaceIndex=found.FaceIndex,IsDisplaced=found.IsDisplaced,IsGrassBlade=found.IsGrassBlade};if(includeGround&&Math.Abs(ray.Direction.Z)>1e-10){double t=(GroundZ-ray.Origin.Z)/ray.Direction.Z;if(t>Epsilon&&t<distance)hit=new RenderHit{T=t,Point=ray.Origin+ray.Direction*t,Normal=new Vector3D(0,0,1),GeometricNormal=new Vector3D(0,0,1),MappingNormal=new Vector3D(0,0,1),Model=ground};}return hit;}
 public double Visibility(Point3D origin,Vector3D direction,double max){double amount=1;for(int i=0;i<8;i++){if(max<=Epsilon)return amount;RenderHit hit=Cast(new Ray3(origin,direction),max,false);if(hit==null)return amount;string finish=hit.Model.GetFaceFinish(hit.FaceIndex);if(!MaterialProfiles.Transparent(finish))return 0;amount*=.88;max-=hit.T+Epsilon*3;origin=hit.Point+direction*(Epsilon*3);}return amount;}
}
public static class Renderer {
 static Vector3D Unit(Vector3D d){if(d.Length<1e-12)return new Vector3D(0,0,1);d.Normalize();return d;}
 static Vector3D SunDirection(RenderSettings s){double a=s.SunAzimuth*Math.PI/180,e=s.SunElevation*Math.PI/180;return Unit(new Vector3D(Math.Cos(a)*Math.Cos(e),Math.Sin(a)*Math.Cos(e),Math.Sin(e)));}
 static double Hash2(int x,int y){int n=unchecked(x*374761393+y*668265263);n=(n^(n>>13))*1274126177;return ((n^(n>>16))&0x7fffffff)/(double)0x7fffffff;}
 static double Noise2(double x,double y){int ix=(int)Math.Floor(x),iy=(int)Math.Floor(y);double fx=x-ix,fy=y-iy;fx=fx*fx*(3-2*fx);fy=fy*fy*(3-2*fy);double a=Hash2(ix,iy),b=Hash2(ix+1,iy),c=Hash2(ix,iy+1),d=Hash2(ix+1,iy+1);return a+(b-a)*fx+(c-a)*fy+(a-b-c+d)*fx*fy;}
 static double Fbm2(double x,double y){double v=0,amp=0.5;for(int i=0;i<4;i++){v+=amp*Noise2(x,y);x*=2.03;y*=2.07;amp*=0.5;}return v;}
 static Vector3D Hemisphere(Vector3D n,Random rng){double a=rng.NextDouble()*Math.PI*2,r=Math.Sqrt(rng.NextDouble());Vector3D u=Unit(Vector3D.CrossProduct(n,Math.Abs(n.Z)<.9?new Vector3D(0,0,1):new Vector3D(0,1,0))),v=Vector3D.CrossProduct(n,u);return Unit(u*(r*Math.Cos(a))+v*(r*Math.Sin(a))+n*Math.Sqrt(1-r*r));}
 static Rgb Environment(Vector3D d,RenderSettings settings,bool includeSunDisc=true){
  if(settings.Lighting=="Studio"){
   double ceiling=Math.Max(0,d.Z),soft=Math.Pow(Math.Max(0,Vector3D.DotProduct(d,Unit(new Vector3D(-.4,-.6,1)))),10);
   double rim=Math.Pow(Math.Max(0,Vector3D.DotProduct(d,Unit(new Vector3D(.6,.7,.4)))),6);
   if(d.Z<0)return new Rgb(.22,.22,.23)*(1+0.4*d.Z);
   return new Rgb(.45,.49,.55)*(.38+.62*ceiling)+new Rgb(1.45,1.35,1.22)*soft+new Rgb(.65,.75,.92)*rim;
  }
  Vector3D sun=SunDirection(settings);
  double sunDot=Math.Max(0,Vector3D.DotProduct(d,sun));
  bool golden=settings.Lighting=="Golden";
  bool overcast=settings.Lighting=="Overcast";
  bool night=settings.Lighting=="Night";
  if(d.Z<0){
   Rgb gBounce=night?new Rgb(.03,.04,.07):golden?new Rgb(.38,.26,.18):new Rgb(.34,.32,.29);
   return gBounce*Math.Max(0.25,1.0+d.Z*0.6);
  }
  double t=Math.Max(0,Math.Min(1,d.Z));
  Rgb horizon=night?new Rgb(.07,.10,.17):golden?new Rgb(.95,.56,.34):overcast?new Rgb(.68,.72,.76):new Rgb(.82,.87,.93);
  Rgb zenith=night?new Rgb(.02,.04,.09):golden?new Rgb(.18,.28,.54):overcast?new Rgb(.44,.49,.55):new Rgb(.24,.46,.78);
  Rgb sky=horizon*Math.Pow(1-t,1.5)+zenith*(1-Math.Pow(1-t,1.5));
  if(!overcast&&!night){
   double mie=Math.Pow(sunDot,8)*0.45+Math.Pow(sunDot,70)*1.1;
   Rgb sunGlow=golden?new Rgb(1.5,.68,.26):new Rgb(1.25,1.15,0.98);
   sky+=sunGlow*mie;
   if(includeSunDisc&&sunDot>0.9992){double disc=(sunDot-0.9992)/0.0008;sky+=sunGlow*(20.0*disc);}
  }else if(night&&includeSunDisc&&sunDot>0.9994){
   sky+=new Rgb(1.6,1.8,2.2)*6.0;
  }
  if(d.Z>0.03&&!night){
   double scale=1.0/(d.Z+0.16);
   double cl=Fbm2(d.X*scale*1.35+3.1,d.Y*scale*1.35+7.4);
   double density=overcast?Math.Max(0,Math.Min(1,(cl-0.32)*2.4)):Math.Max(0,Math.Min(1,(cl-0.50)*3.2));
   double fade=Math.Min(1,(d.Z-0.03)*6.0);
   Rgb cloudCol=golden?new Rgb(1.05,.68,.48)*(0.5+0.5*sunDot):overcast?new Rgb(.75,.78,.82):new Rgb(1.08,1.06,1.04)*(0.72+0.35*sunDot);
   sky=sky*(1-density*fade*0.72)+cloudCol*(density*fade*0.72);
  }
  return sky;
 }
 static Rgb Fresnel(Rgb f0,double cosine){double weight=Math.Pow(Math.Max(0,1-cosine),5);return f0+(new Rgb(1,1,1)-f0)*weight;}
 internal static Rgb Brdf(Rgb color,bool metal,double roughness,Vector3D n,Vector3D view,Vector3D light){double nv=Math.Max(.0001,Vector3D.DotProduct(n,view)),nl=Math.Max(0,Vector3D.DotProduct(n,light));if(nl<=0)return new Rgb();Vector3D half=Unit(view+light);double nh=Math.Max(0,Vector3D.DotProduct(n,half)),vh=Math.Max(0,Vector3D.DotProduct(view,half)),alpha=roughness*roughness,a2=alpha*alpha,den=nh*nh*(a2-1)+1,distribution=a2/(Math.PI*den*den+.00000001),k=(roughness+1)*(roughness+1)/8,visibility=(nv/(nv*(1-k)+k))*(nl/(nl*(1-k)+k));Rgb f=Fresnel(metal?color:new Rgb(.04,.04,.04),vh),specular=f*(distribution*visibility/(4*nv*nl+.00001));Rgb diffuse=metal?new Rgb():color*(new Rgb(1,1,1)-f)*(1/Math.PI);return (diffuse+specular)*nl;}
 static Rgb Direct(RenderWorld world,RenderHit hit,Point3D origin,Vector3D n,Vector3D view,Rgb color,bool metal,double roughness,Random rng){Rgb result=new Rgb();if(world.Settings.Lighting=="Studio"){Vector3D[] positions={new Vector3D(-1.7,-2.2,2.7),new Vector3D(2,-.3,1.4),new Vector3D(.8,2.2,2.2)};Rgb[] colors={new Rgb(5,4.65,4.05),new Rgb(1.5,1.8,2.2),new Rgb(3.2,3.4,3.8)};for(int i=0;i<3;i++){Point3D center=world.Center+positions[i]*world.Size;Vector3D facing=Unit(world.Center-center),u=Unit(Vector3D.CrossProduct(facing,new Vector3D(0,0,1))),v=Vector3D.CrossProduct(facing,u);Point3D sample=center+u*((rng.NextDouble()-.5)*world.Size*1.2)+v*((rng.NextDouble()-.5)*world.Size*1.2);Vector3D to=sample-hit.Point;double distance=to.Length;Vector3D light=Unit(to);double visible=world.Visibility(origin,light,distance);double effVis=hit.IsGrassBlade?(0.48+0.52*visible):visible;if(effVis>0)result+=Brdf(color,metal,roughness,n,view,light)*colors[i]*effVis;}}else{Vector3D sunDir=SunDirection(world.Settings);double soft=world.Settings.Lighting=="Overcast"?0.18:(world.Settings.SunSoftness*.017);Vector3D direction=Unit(sunDir+Hemisphere(sunDir,rng)*soft);double visible=world.Visibility(origin,direction,world.Size*100);double effVis=hit.IsGrassBlade?(0.48+0.52*visible):visible;Rgb sunCol=world.Settings.Lighting=="Golden"?new Rgb(4.0,2.3,1.2):world.Settings.Lighting=="Overcast"?new Rgb(1.5,1.58,1.65):world.Settings.Lighting=="Night"?new Rgb(0.6,0.75,1.2):new Rgb(3.4,3.15,2.75);result+=Brdf(color,metal,roughness,n,view,direction)*sunCol*effVis;if(hit.IsGrassBlade){double backLit=Math.Max(0,Vector3D.DotProduct(Unit(new Vector3D(-n.X,-n.Y,Math.Max(0.35,n.Z))),direction));Rgb sss=new Rgb(color.R*1.18,color.G*1.28,color.B*0.64);result+=sss*sunCol*(backLit*0.26*effVis);}}return result;}
 static Rgb GroundColor(RenderWorld world,Point3D p,out double roughness,out bool isPlaza){
  roughness=0.72;isPlaza=false;
  string gs=world.Settings.GroundStyle??"Concrete";
  double s=Math.Max(0.1,world.Size*0.18);
  if(gs=="Grass"){
   roughness=0.92;
   return Rgb.From(GrassMaterial.Texel(Surfaces.DefaultColor("Grass"),p.X/s,p.Y/s));
  }
  if(gs=="Plaza"){
   roughness=0.14;isPlaza=true;
   double gx=Math.Abs((p.X/s)%1.0),gy=Math.Abs((p.Y/s)%1.0);
   bool seam=(gx<0.02||gx>0.98||gy<0.02||gy>0.98);
   double n=Noise2(p.X/s*4,p.Y/s*4);
   return seam?new Rgb(0.28,0.29,0.31):new Rgb(0.52+0.05*n,0.53+0.05*n,0.54+0.05*n);
  }
  if(gs=="Studio"){
   roughness=0.45;
   return new Rgb(0.72,0.72,0.70);
  }
  double cn=Fbm2(p.X/s*2.2,p.Y/s*2.2);
  roughness=0.58;
  return new Rgb(0.46+0.08*cn,0.46+0.08*cn,0.45+0.07*cn);
 }
 static Vector3D ApplyBump(string finish,Point uv,Vector3D n,Vector3D geomN){
  if(!Surfaces.Textured(finish))return n;
  double eps=0.0025;
  double h0=Surfaces.Height(finish,uv.X,uv.Y);
  double hu=Surfaces.Height(finish,uv.X+eps,uv.Y);
  double hv=Surfaces.Height(finish,uv.X,uv.Y+eps);
  double strength=finish.StartsWith("Brick")||finish.StartsWith("Tile")?0.42:MaterialProfiles.Water(finish)?0.28:finish=="Asphalt"||finish=="Grass"?0.32:0.18;
  // Match the dominant-axis planar UV projection used by Surfaces.UV.
  Vector3D uAxis,vAxis;
  if(Math.Abs(geomN.Z)>=Math.Abs(geomN.X)&&Math.Abs(geomN.Z)>=Math.Abs(geomN.Y)){uAxis=new Vector3D(1,0,0);vAxis=new Vector3D(0,1,0);}
  else if(Math.Abs(geomN.Y)>=Math.Abs(geomN.X)){uAxis=new Vector3D(1,0,0);vAxis=new Vector3D(0,0,1);}
  else{uAxis=new Vector3D(0,1,0);vAxis=new Vector3D(0,0,1);}
  Vector3D slope=uAxis*((h0-hu)/eps)+vAxis*((h0-hv)/eps);
  slope-=geomN*Vector3D.DotProduct(slope,geomN);
  Vector3D perturbed=n+slope*(0.004*strength);
  return Unit(perturbed);
 }
 static Rgb Trace(RenderWorld world,Ray3 ray,Random rng,int depth,int indirect){RenderSettings settings=world.Settings;if(depth>=settings.MaxDepth)return Environment(ray.Direction,settings,false);RenderHit hit=world.Cast(ray,world.Size*1000,settings.Ground&&!settings.Transparent);if(hit==null)return Environment(ray.Direction,settings,depth==0);bool entering=Vector3D.DotProduct(hit.GeometricNormal,ray.Direction)<0;Vector3D n=entering?hit.Normal:-hit.Normal,geometric=entering?hit.GeometricNormal:-hit.GeometricNormal;double bladeTip=1;if(hit.IsGrassBlade){bladeTip=Math.Max(0,Math.Min(1,(Math.Abs(Vector3D.DotProduct(hit.Normal,hit.MappingNormal))-0.44)/0.52));n=Unit(new Vector3D(n.X,n.Y,Math.Abs(n.Z)*0.78+0.45));}Point3D origin=hit.Point+geometric*(world.Epsilon*4);Model model=hit.Model;bool isGround=world.MaterialIds[model]==-1;bool grassGround=isGround&&settings.GroundStyle=="Grass";double groundScale=Math.Max(.1,world.Size*.18);Point uv=grassGround?new Point(hit.Point.X/groundScale,hit.Point.Y/groundScale):Surfaces.UV(hit.Point,hit.MappingNormal,model,hit.FaceIndex);string hitFinish=grassGround?"Grass":model.GetFaceFinish(hit.FaceIndex);Color hitColor=model.GetFaceColor(hit.FaceIndex);Rgb color=isGround?new Rgb():Rgb.From((!grassGround&&model.EffectiveUvMode(hit.FaceIndex)==UvMappingMode.Triplanar)?UvMappingEngine.SampleTriplanarTexel(hitFinish,hitColor,hit.Point,hit.MappingNormal,model,hit.FaceIndex):Surfaces.Texel(hitFinish,hitColor,uv.X,uv.Y));if(hit.IsGrassBlade)color=new Rgb(color.R*(0.52+0.68*bladeTip),color.G*(0.56+0.58*bladeTip),color.B*(0.46+0.54*bladeTip));if(depth==0&&!hit.IsDisplaced)n=ApplyBump(hitFinish,uv,n,geometric);Vector3D reflect=Unit(ray.Direction-n*(2*Vector3D.DotProduct(ray.Direction,n)));
  if(MaterialProfiles.Emissive(hitFinish))return color*(4.5*Math.Max(0,settings.EmissiveStrength));
  if(MaterialProfiles.Transparent(hitFinish)){
   bool water=MaterialProfiles.Water(hitFinish);double ior=water?1.333:1.5;
   double cosine=Math.Max(0,-Vector3D.DotProduct(ray.Direction,n)),eta=entering?1/ior:ior,k=1-eta*eta*(1-cosine*cosine),f0=(ior-1)*(ior-1)/((ior+1)*(ior+1)),f=f0+(1-f0)*Math.Pow(1-cosine,5);
   Rgb reflected=Trace(world,new Ray3(origin,reflect),rng,depth+1,indirect);if(k<0)return reflected;
   Vector3D refract=Unit(ray.Direction*eta+n*(eta*cosine-Math.Sqrt(k)));
   if(hitFinish=="Glass · Frosted")refract=Unit(refract+Hemisphere(-n,rng)*.18);
   Rgb transmitted=Trace(world,new Ray3(hit.Point+refract*(world.Epsilon*4),refract),rng,depth+1,indirect);
   Rgb tint=water?new Rgb(.78+.22*color.R,.88+.12*color.G,.92+.08*color.B):hitFinish=="Glass · Smoked"?new Rgb(.68+.32*color.R,.68+.32*color.G,.68+.32*color.B):new Rgb(.96+.04*color.R,.96+.04*color.G,.96+.04*color.B);
   return reflected*f+transmitted*tint*(1-f);
  }
  bool isMortar=!isGround&&Surfaces.IsMortarOrSeam(hitFinish,uv.X,uv.Y);
  bool metal=MaterialProfiles.Metal(hitFinish);
  double roughness=isMortar?0.88:MaterialProfiles.Roughness(hitFinish);
  var scanned=ScannedMaterial.For(hitFinish);if(scanned!=null)roughness=scanned.Roughness(uv.X,uv.Y);
  bool isPlaza=false;
  if(isGround)color=GroundColor(world,hit.Point,out roughness,out isPlaza);
  Rgb result=Direct(world,hit,origin,n,-ray.Direction,color,metal,roughness,rng)+world.EmissiveDirect(origin,n,-ray.Direction,color,metal,roughness,rng);
  double ao=1;if(depth==0){double aoSum=0;for(int k=0;k<4;k++)aoSum+=world.Visibility(origin,Hemisphere(n,rng),world.Size*(k<2?0.07:0.18));ao=.22+.78*(aoSum*0.25);}
  // Thin grass blades transmit some skylight; a fully opaque, one-sided diffuse
  // response made every back-facing blade look like a black spike.
  result+=color*Environment(n,settings,false)*(hit.IsGrassBlade?.75*(.8+.2*ao):.18*ao);
  double nv=Math.Max(0,Vector3D.DotProduct(-ray.Direction,n));
  if(metal){Vector3D reflected=Unit(reflect+Hemisphere(n,rng)*roughness*roughness);if(Vector3D.DotProduct(reflected,geometric)<=0)reflected=reflect;Rgb envRefl=Trace(world,new Ray3(origin,reflected),rng,depth+1,indirect);double lumR=(envRefl.R+envRefl.G+envRefl.B)/3.0;envRefl=new Rgb(envRefl.R*0.65+lumR*0.35,envRefl.G*0.65+lumR*0.35,envRefl.B*0.65+lumR*0.35);result+=envRefl*Fresnel(color,nv)*.88;}
  else{
   if(indirect>0){Vector3D bounce=Hemisphere(n,rng);if(Vector3D.DotProduct(bounce,geometric)>0){
    // Direct emitter sampling already accounts for a diffuse path to a lamp.
    RenderHit bounceHit=world.EmissiveTriangleCount>0?world.Cast(new Ray3(origin,bounce),world.Size*1000,settings.Ground&&!settings.Transparent):null;
    if(bounceHit==null||!MaterialProfiles.Emissive(bounceHit.Model.GetFaceFinish(bounceHit.FaceIndex)))result+=Trace(world,new Ray3(origin,bounce),rng,depth+1,indirect-1)*color*.68;
   }}
   if(!isMortar&&depth<2&&(isPlaza||hitFinish=="Paint"||MaterialProfiles.Plastic(hitFinish)||hitFinish.StartsWith("Wood")||hitFinish.StartsWith("Marble")||hitFinish.StartsWith("Tile"))){
    double specWeight=(isPlaza||hitFinish.StartsWith("Marble")||hitFinish.StartsWith("Tile"))?0.84:0.48;
    Rgb fSpec=Fresnel(new Rgb(0.04,0.04,0.04),nv)*specWeight;
    Vector3D specDir=Unit(reflect+Hemisphere(n,rng)*(roughness*roughness*0.6));
    if(Vector3D.DotProduct(specDir,geometric)<=0)specDir=reflect;
    result+=Trace(world,new Ray3(origin,specDir),rng,depth+1,0)*fSpec;
   }
  }
  if(depth==0&&settings.Lighting!="Studio"){
   double distRatio=Math.Min(1.0,hit.T/(world.Size*18.0));
   double fog=distRatio*distRatio*0.55;
   if(fog>0.001)result=result*(1-fog)+Environment(ray.Direction,settings,false)*fog;
  }
  return result;
 }
 static byte[] Filter(byte[] source,int width,int height,int[] objects,Vector3D[] normals,double[] depths,double scale,CancellationToken cancellation){byte[] target=new byte[source.Length];Parallel.For(0,height,new ParallelOptions{CancellationToken=cancellation,MaxDegreeOfParallelism=Math.Max(1,Math.Min(6,System.Environment.ProcessorCount-1))},y=>{for(int x=0;x<width;x++){int index=y*width+x,offset=index*4;double b=0,g=0,r=0,weight=0;for(int dy=-2;dy<=2;dy++)for(int dx=-2;dx<=2;dx++){int yy=y+dy,xx=x+dx;if(xx<0||xx>=width||yy<0||yy>=height)continue;int neighbor=yy*width+xx,q=neighbor*4;if(objects[index]!=objects[neighbor])continue;double cosine=Vector3D.DotProduct(normals[index],normals[neighbor]);if(objects[index]!=-2&&(cosine<.85||Math.Abs(depths[index]-depths[neighbor])>scale*.02))continue;double db=source[q]-source[offset],dg=source[q+1]-source[offset+1],dr=source[q+2]-source[offset+2],w=1/(1+(dx*dx+dy*dy)*.65)/(1+(db*db+dg*dg+dr*dr)/900);b+=source[q]*w;g+=source[q+1]*w;r+=source[q+2]*w;weight+=w;}target[offset]=(byte)Math.Round(b/weight);target[offset+1]=(byte)Math.Round(g/weight);target[offset+2]=(byte)Math.Round(r/weight);target[offset+3]=source[offset+3];}});return target;}
 static byte[] ApplyBloom(byte[] pixels,int width,int height,double amount){
  if(amount<=0.001)return pixels;
  int bw=Math.Max(1,width/4),bh=Math.Max(1,height/4);
  double[] r=new double[bw*bh],g=new double[bw*bh],b=new double[bw*bh];
  for(int y=0;y<bh;y++)for(int x=0;x<bw;x++){
   int sx=Math.Min(width-1,x*4+2),sy=Math.Min(height-1,y*4+2),si=(sy*width+sx)*4,di=y*bw+x;
   double pb=pixels[si]/255.0,pg=pixels[si+1]/255.0,pr=pixels[si+2]/255.0;
   double lum=0.2126*pr+0.7152*pg+0.0722*pb;
   double w=Math.Max(0,lum-0.78)*3.2;
   r[di]=pr*w;g[di]=pg*w;b[di]=pb*w;
  }
  double[] r2=new double[bw*bh],g2=new double[bw*bh],b2=new double[bw*bh];
  for(int pass=0;pass<2;pass++){
   for(int y=0;y<bh;y++)for(int x=0;x<bw;x++){
    double sr=0,sg=0,sb=0,wt=0;
    for(int dx=-4;dx<=4;dx++){int xx=Math.Max(0,Math.Min(bw-1,x+dx));double w=1.0/(1+dx*dx*0.35);int idx=y*bw+xx;sr+=r[idx]*w;sg+=g[idx]*w;sb+=b[idx]*w;wt+=w;}
    int di=y*bw+x;r2[di]=sr/wt;g2[di]=sg/wt;b2[di]=sb/wt;
   }
   for(int y=0;y<bh;y++)for(int x=0;x<bw;x++){
    double sr=0,sg=0,sb=0,wt=0;
    for(int dy=-4;dy<=4;dy++){int yy=Math.Max(0,Math.Min(bh-1,y+dy));double w=1.0/(1+dy*dy*0.35);int idx=yy*bw+x;sr+=r2[idx]*w;sg+=g2[idx]*w;sb+=b2[idx]*w;wt+=w;}
    int di=y*bw+x;r[di]=sr/wt;g[di]=sg/wt;b[di]=sb/wt;
   }
  }
  byte[] outPx=(byte[])pixels.Clone();
  for(int y=0;y<height;y++)for(int x=0;x<width;x++){
   int bx=Math.Min(bw-1,x/4),by=Math.Min(bh-1,y/4),bi=by*bw+bx,pi=(y*width+x)*4;
   outPx[pi]=(byte)Math.Min(255,(int)Math.Round(pixels[pi]+b[bi]*255*amount));
   outPx[pi+1]=(byte)Math.Min(255,(int)Math.Round(pixels[pi+1]+g[bi]*255*amount));
   outPx[pi+2]=(byte)Math.Min(255,(int)Math.Round(pixels[pi+2]+r[bi]*255*amount));
  }
  return outPx;
 }
 static Rgb[] FilterHdrLighting(Rgb[] hdr,Rgb[] albedos,int width,int height,int[] objects,Vector3D[] normals,double[] depths,double scale,CancellationToken cancellation){
  Rgb[] lighting=new Rgb[hdr.Length];
  for(int i=0;i<hdr.Length;i++){
   Rgb a=albedos[i];
   lighting[i]=new Rgb(hdr[i].R/Math.Max(0.05,a.R),hdr[i].G/Math.Max(0.05,a.G),hdr[i].B/Math.Max(0.05,a.B));
  }
  Rgb[] target=new Rgb[hdr.Length];
  Parallel.For(0,height,new ParallelOptions{CancellationToken=cancellation,MaxDegreeOfParallelism=Math.Max(1,Math.Min(6,System.Environment.ProcessorCount-1))},y=>{
   for(int x=0;x<width;x++){
    int index=y*width+x;
    if(objects[index]==-2){target[index]=hdr[index];continue;}
    double sr=0,sg=0,sb=0,weight=0;
    Rgb cur=lighting[index];
    for(int dy=-2;dy<=2;dy++)for(int dx=-2;dx<=2;dx++){
     int yy=y+dy,xx=x+dx;if(xx<0||xx>=width||yy<0||yy>=height)continue;
     int nb=yy*width+xx;
     if(objects[index]!=objects[nb])continue;
     double cosine=Vector3D.DotProduct(normals[index],normals[nb]);
     if(cosine<0.88||Math.Abs(depths[index]-depths[nb])>scale*0.02)continue;
     Rgb nl=lighting[nb];
     double dr=nl.R-cur.R,dg=nl.G-cur.G,db=nl.B-cur.B;
     double w=1.0/(1+(dx*dx+dy*dy)*0.5)/(1+(dr*dr+dg*dg+db*db)*4.0);
     sr+=nl.R*w;sg+=nl.G*w;sb+=nl.B*w;weight+=w;
    }
    Rgb filteredL=weight>0?new Rgb(sr/weight,sg/weight,sb/weight):cur;
    Rgb a=albedos[index];
    target[index]=new Rgb(filteredL.R*Math.Max(0.05,a.R),filteredL.G*Math.Max(0.05,a.G),filteredL.B*Math.Max(0.05,a.B));
   }
  });
  return target;
 }
 public static byte[] Render(IList<Model> models,CameraFrame camera,int width,int height,int samples,CancellationToken cancellation,Action<int> progress,RenderSettings settings=null){
  RenderSettings options=settings??new RenderSettings();
  RenderWorld world=new RenderWorld(models,options,cancellation);
  return RenderWorldFrame(world,camera,width,height,samples,cancellation,progress,options);
 }
 public static byte[] RenderWorldFrame(RenderWorld world,CameraFrame camera,int width,int height,int samples,CancellationToken cancellation,Action<int> progress,RenderSettings settings=null){
  if(width<1||height<1||width>8192||height>8192||samples<1)throw new ArgumentException("Invalid render dimensions or samples.");
  RenderSettings options=settings??world.Settings??new RenderSettings();
  if(!world.MatchesGeometry(options))throw new ArgumentException("3D relief or grass ground settings changed; rebuild the render world.");
  world.Settings=options;
  byte[] pixels=new byte[checked(width*height*4)];
  Rgb[] hdr=new Rgb[width*height];
  Rgb[] albedos=new Rgb[width*height];
  int[] coverages=new int[width*height];
  int[] objects=new int[width*height];Vector3D[] normals=new Vector3D[width*height];double[] depths=new double[width*height];int done=0;
  ParallelOptions parallel=new ParallelOptions{CancellationToken=cancellation,MaxDegreeOfParallelism=Math.Max(1,Math.Min(6,System.Environment.ProcessorCount-1))};
  Parallel.For(0,height,parallel,y=>{
   Random rng=new Random(unchecked(7919+y*104729));
   for(int x=0;x<width;x++){
    if((x&31)==0)cancellation.ThrowIfCancellationRequested();
    int pixel=y*width+x;
    RenderHit guide=world.Cast(camera.Ray(x+.5,y+.5,width,height),world.Size*1000,options.Ground&&!options.Transparent);
    objects[pixel]=guide==null?-2:world.MaterialIds[guide.Model];
    normals[pixel]=guide==null?new Vector3D(0,0,1):guide.Normal;
    depths[pixel]=guide==null?0:guide.T;
    if(guide==null){albedos[pixel]=new Rgb(1,1,1);}
    else{
     string gf=guide.Model.GetFaceFinish(guide.FaceIndex);
     if(MaterialProfiles.Transparent(gf)||MaterialProfiles.Metal(gf)||MaterialProfiles.Emissive(gf)){albedos[pixel]=new Rgb(1,1,1);}
     else if(world.MaterialIds[guide.Model]==-1){double gr;bool ip;albedos[pixel]=GroundColor(world,guide.Point,out gr,out ip);}
     else{Point guv=Surfaces.UV(guide.Point,guide.MappingNormal,guide.Model);albedos[pixel]=Rgb.From(Surfaces.Texel(gf,guide.Model.GetFaceColor(guide.FaceIndex),guv.X,guv.Y));}
    }
    Rgb total=new Rgb();int coverage=0;
    for(int s=0;s<samples;s++){
     Ray3 ray=camera.Ray(x+rng.NextDouble(),y+rng.NextDouble(),width,height);
     if(options.Aperture>0&&camera.Perspective){double angle=rng.NextDouble()*Math.PI*2,radius=Math.Sqrt(rng.NextDouble())*options.Aperture*camera.Width;double focus=Vector3D.DotProduct(camera.Target-ray.Origin,-camera.Radial)/Vector3D.DotProduct(ray.Direction,-camera.Radial);Point3D destination=ray.Origin+ray.Direction*focus,origin=ray.Origin+camera.Right*(radius*Math.Cos(angle))+camera.Up*(radius*Math.Sin(angle));ray=new Ray3(origin,destination-origin);}
     if(options.Transparent&&world.Cast(ray,world.Size*1000,false)==null)continue;
     coverage++;
     total+=Trace(world,ray,rng,0,options.IndirectBounces);
    }
    coverages[pixel]=coverage;
    if(coverage>0){
     total*=options.Exposure/coverage;
     double lum=0.2126*total.R+0.7152*total.G+0.0722*total.B;
     total=new Rgb(lum+(total.R-lum)*options.Saturation,lum+(total.G-lum)*options.Saturation,lum+(total.B-lum)*options.Saturation);
    }
    hdr[pixel]=total;
   }
   int row=Interlocked.Increment(ref done);
   if(progress!=null&&(row%8==0||row==height))progress(row*(options.Denoise?88:96)/height);
  });
  if(options.Denoise){
   hdr=FilterHdrLighting(hdr,albedos,width,height,objects,normals,depths,world.Size,cancellation);
   if(progress!=null)progress(94);
  }
  for(int i=0;i<hdr.Length;i++){
   Rgb c=hdr[i];int idx=i*4;
   pixels[idx]=c.Byte(c.B);pixels[idx+1]=c.Byte(c.G);pixels[idx+2]=c.Byte(c.R);
   pixels[idx+3]=options.Transparent?(byte)Math.Round(255.0*coverages[i]/samples):(byte)255;
  }
  if(options.Bloom>0.001){pixels=ApplyBloom(pixels,width,height,options.Bloom);}
  if(progress!=null)progress(100);
  return pixels;
 }
}
}
