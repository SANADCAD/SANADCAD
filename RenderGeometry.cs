using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
// Temporary material geometry for rendering.
internal static class RenderGeometry {
 internal static bool ReliefMaterial(string finish){
  return finish.StartsWith("Tile")||finish.StartsWith("Brick")||finish.StartsWith("Wood")||MaterialProfiles.Stone(finish)||MaterialProfiles.Water(finish)||finish=="Concrete"||finish=="Grass";
 }
 internal static double Amplitude(string finish,double repeat){
  if(MaterialProfiles.Water(finish))return repeat*.025;
  if(finish=="Stone · Rough Rock")return repeat*.035;
  if(MaterialProfiles.Stone(finish))return repeat*.012;
  if(finish=="Grass")return repeat*.025;
  if(finish.StartsWith("Brick"))return repeat*.016;
  if(finish.StartsWith("Tile"))return repeat*.009;
  if(finish.StartsWith("Wood"))return repeat*.005;
  return repeat*.004;
 }
 internal static double BoundaryDistance(Model model,int face,Point3D point){
  int[] loop=model.Faces[face];double best=double.PositiveInfinity;
  for(int i=0;i<loop.Length;i++){
   Point3D a=model.Vertices[loop[i]],b=model.Vertices[loop[(i+1)%loop.Length]];Vector3D edge=b-a;double length=edge.LengthSquared;
   double t=length<1e-24?0:Math.Max(0,Math.Min(1,Vector3D.DotProduct(point-a,edge)/length));
   best=Math.Min(best,(point-(a+edge*t)).Length);
  }return best;
 }
 static void AddIndex(List<int> triangles,int a,int b,int c){triangles.Add(a);triangles.Add(b);triangles.Add(c);}
 internal struct ClipVertex {public Point Uv;public Point3D Point;public ClipVertex(Point uv,Point3D point){Uv=uv;Point=point;}}
 static List<ClipVertex> Clip(List<ClipVertex> input,int axis,double border,bool keepGreater){
  List<ClipVertex> output=new List<ClipVertex>();if(input.Count==0)return output;
  ClipVertex previous=input[input.Count-1];double before=(axis==0?previous.Uv.X:previous.Uv.Y)-border;bool wasInside=keepGreater?before>=-1e-12:before<=1e-12;
  foreach(ClipVertex current in input){
   double after=(axis==0?current.Uv.X:current.Uv.Y)-border;bool inside=keepGreater?after>=-1e-12:after<=1e-12;
   if(inside!=wasInside){double denominator=before-after;if(Math.Abs(denominator)>1e-20){double t=before/denominator;output.Add(new ClipVertex(previous.Uv+(current.Uv-previous.Uv)*t,previous.Point+(current.Point-previous.Point)*t));}}
   if(inside)output.Add(current);previous=current;before=after;wasInside=inside;
  }return output;
 }
 static List<double> TileCuts(double min,double max,double period,double bevel){
  List<double> values=new List<double>{min,max};double first=Math.Floor(min/period)-1,last=Math.Ceiling(max/period)+1;int count=(int)Math.Max(0,Math.Min(110,last-first+1));
  for(int k=0;k<count;k++)foreach(double offset in new[]{-bevel,0.0,bevel}){double value=(first+k)*period+offset;if(value>min+1e-10&&value<max-1e-10)values.Add(value);}
  values.Sort();List<double> result=new List<double>();foreach(double value in values)if(result.Count==0||value-result[result.Count-1]>1e-9)result.Add(value);return result;
 }
 internal static bool AddTileRelief(Model model,int face,string finish,double strength,double epsilon,ref int remaining,Action checkCancellation,Action<ClipVertex,ClipVertex,ClipVertex,Vector3D> emit){
  if(!finish.StartsWith("Tile")||finish=="Tile · Hexagon"||ScannedMaterial.For(finish)!=null)return false;
  Vector3D normal=model.Normal(face);List<int[]> baseTriangles=model.Triangles(face);if(baseTriangles.Count==0)return false;
  List<Point> boundary=model.Faces[face].Select(index=>Surfaces.UV(model.Vertices[index],normal,model)).ToList();
  double minU=boundary.Min(p=>p.X),maxU=boundary.Max(p=>p.X),minV=boundary.Min(p=>p.Y),maxV=boundary.Max(p=>p.Y);
  bool stagger=finish=="Tile · Subway"||finish=="Tile · Zellige";double uPeriod=stagger?.125:.25,vPeriod=stagger?.125:.25;
  if((maxU-minU)/uPeriod>50||(maxV-minV)/vPeriod>50)return false;
  double uBevel=stagger?.00525:.0105,vBevel=stagger?.00525:.0105;
  List<double> us=TileCuts(minU,maxU,uPeriod,uBevel),vs=TileCuts(minV,maxV,vPeriod,vBevel);
  int estimate=(us.Count-1)*(vs.Count-1)*Math.Max(4,baseTriangles.Count*3);if(estimate>remaining||estimate>40000)return false;
  double repeat=Math.Max(1e-6,model.TextureSize),amplitude=Amplitude(finish,repeat)*strength,fadeWidth=Math.Max(repeat*.015,epsilon*8);
  int created=0;
  foreach(int[] original in baseTriangles){
   Point3D a=model.Vertices[original[0]],b=model.Vertices[original[1]],c=model.Vertices[original[2]];
   var triangle=new List<ClipVertex>{new ClipVertex(Surfaces.UV(a,normal,model),a),new ClipVertex(Surfaces.UV(b,normal,model),b),new ClipVertex(Surfaces.UV(c,normal,model),c)};
   double left=triangle.Min(p=>p.Uv.X),right=triangle.Max(p=>p.Uv.X),bottom=triangle.Min(p=>p.Uv.Y),top=triangle.Max(p=>p.Uv.Y);
   for(int x=0;x<us.Count-1;x++){if(us[x+1]<left||us[x]>right)continue;
    if(checkCancellation!=null)checkCancellation();
    for(int y=0;y<vs.Count-1;y++){if(vs[y+1]<bottom||vs[y]>top)continue;
     List<ClipVertex> polygon=Clip(triangle,0,us[x],true);polygon=Clip(polygon,0,us[x+1],false);polygon=Clip(polygon,1,vs[y],true);polygon=Clip(polygon,1,vs[y+1],false);
     if(polygon.Count<3)continue;
     for(int i=0;i<polygon.Count;i++){ClipVertex vertex=polygon[i];double fade=Math.Min(1,BoundaryDistance(model,face,vertex.Point)/fadeWidth);double height=Surfaces.Height(finish,vertex.Uv.X,vertex.Uv.Y);vertex.Point+=normal*((height-.5)*amplitude*fade);polygon[i]=vertex;}
     for(int i=1;i<polygon.Count-1;i++){
      Vector3D geometric=Vector3D.CrossProduct(polygon[i].Point-polygon[0].Point,polygon[i+1].Point-polygon[0].Point);if(geometric.LengthSquared<1e-24)continue;geometric.Normalize();
      if(Vector3D.DotProduct(geometric,normal)<0)geometric=-geometric;
      emit(polygon[0],polygon[i],polygon[i+1],geometric);created++;
     }
    }
   }
  }
  remaining=Math.Max(0,remaining-created);return created>0;
 }
 public static bool AddRelief(RenderWorld world,Model model,int face,ref int remaining){
  string finish=model.GetFaceFinish(face);if(!ReliefMaterial(finish)||remaining<32)return false;
  if(finish.StartsWith("Tile")){
   Vector3D mapping=model.Normal(face);
   if(AddTileRelief(model,face,finish,world.Settings.ReliefStrength,world.Epsilon,ref remaining,world.CheckBuildCancellation,
    (a,b,c,n)=>world.AddTriangle(new RenderTriangle(a.Point,b.Point,c.Point,n,model){FaceIndex=face,MappingNormal=mapping,IsDisplaced=true})))return true;
  }
  List<int[]> original=model.Triangles(face);if(original.Count==0)return false;
  double repeat=Math.Max(1e-6,model.TextureSize),longest=0;
  foreach(int[] tri in original)for(int i=0;i<3;i++)longest=Math.Max(longest,(model.Vertices[tri[i]]-model.Vertices[tri[(i+1)%3]]).Length);
  int steps=Math.Max(4,(int)Math.Min(48,Math.Ceiling(longest/repeat*18)));
  steps=Math.Min(steps,(int)Math.Floor(Math.Sqrt((double)remaining/original.Count)));
  if(steps<4)return false;
  Vector3D faceNormal=model.Normal(face);double amplitude=Amplitude(finish,repeat)*world.Settings.ReliefStrength,fadeWidth=Math.Max(repeat*.015,world.Epsilon*8);
  foreach(int[] tri in original){
   Point3D a=model.Vertices[tri[0]],b=model.Vertices[tri[1]],c=model.Vertices[tri[2]];
   List<Point3D> vertices=new List<Point3D>();List<Vector3D> normals=new List<Vector3D>();int[][] grid=new int[steps+1][];
   for(int i=0;i<=steps;i++){
    world.CheckBuildCancellation();
    grid[i]=new int[steps-i+1];
    for(int j=0;j<=steps-i;j++){
     Point3D basePoint=a+(b-a)*(i/(double)steps)+(c-a)*(j/(double)steps);
     Point uv=Surfaces.UV(basePoint,faceNormal,model);double h=Surfaces.Height(finish,uv.X,uv.Y);
     double fade=Math.Min(1,BoundaryDistance(model,face,basePoint)/fadeWidth);
     grid[i][j]=vertices.Count;vertices.Add(basePoint+faceNormal*((h-.5)*amplitude*fade));normals.Add(new Vector3D());
    }
   }
   List<int> indices=new List<int>(steps*steps*3);
   for(int i=0;i<steps;i++)for(int j=0;j<steps-i;j++){
    int p=grid[i][j],q=grid[i+1][j],r=grid[i][j+1];AddIndex(indices,p,q,r);
    if(i+j<steps-1)AddIndex(indices,q,grid[i+1][j+1],r);
   }
   for(int k=0;k<indices.Count;k+=3){int x=indices[k],y=indices[k+1],z=indices[k+2];Vector3D n=Vector3D.CrossProduct(vertices[y]-vertices[x],vertices[z]-vertices[x]);normals[x]+=n;normals[y]+=n;normals[z]+=n;}
   for(int k=0;k<normals.Count;k++){Vector3D n=normals[k];if(n.LengthSquared<1e-24)n=faceNormal;else n.Normalize();if(Vector3D.DotProduct(n,faceNormal)<0)n=-n;normals[k]=n;}
   for(int k=0;k<indices.Count;k+=3){
    int x=indices[k],y=indices[k+1],z=indices[k+2];Vector3D geometric=Vector3D.CrossProduct(vertices[y]-vertices[x],vertices[z]-vertices[x]);if(geometric.LengthSquared<1e-24)continue;geometric.Normalize();
    world.AddTriangle(new RenderTriangle(vertices[x],vertices[y],vertices[z],geometric,model){FaceIndex=face,MappingNormal=faceNormal,NA=normals[x],NB=normals[y],NC=normals[z],UseVertexNormals=true,IsDisplaced=true});
   }
  }
  remaining-=original.Count*steps*steps;return true;
 }

 static Model[] BladeMaterials(RenderWorld world,Color tint){
  Model[] palette=new Model[14];
  for(int i=0;i<palette.Length;i++){
   Color sample=GrassMaterial.Texel(tint,(i+.29)/palette.Length,(i*.419+.17)%1);
   double warm=(i%3==0)?1.10:(i%3==1)?0.94:1.02;
   Color col=Color.FromRgb(
    (byte)Math.Max(0,Math.Min(255,sample.R*warm+14)),
    (byte)Math.Max(0,Math.Min(255,sample.G*1.06+22)),
    (byte)Math.Max(0,Math.Min(255,sample.B*0.84+5)));
   palette[i]=new Model{Name="Render-only grass blade",Finish="Grass Blade",Color=col};world.AddRenderMaterial(palette[i]);
  }
  return palette;
 }
 static Vector3D SafeUnit(Vector3D v,Vector3D fallback){double l=v.Length;return l<1e-12?fallback:v/l;}
 static void SingleBladeRibbon(RenderWorld world,Model model,Point3D basePoint,Vector3D normal,Vector3D axis,Vector3D side,double angle,double height,double width,double bend,Vector3D wind){
  Vector3D dir=axis*Math.Cos(angle)+side*Math.Sin(angle);
  dir=SafeUnit(dir+wind*0.36,dir);
  Vector3D span=SafeUnit(Vector3D.CrossProduct(normal,dir),side);
  Point3D mid=basePoint+normal*(height*0.54)+dir*(height*bend*0.30);
  Point3D tip=basePoint+normal*height+dir*(height*bend*0.90);
  Point3D a=basePoint-span*(width*0.50),b=basePoint+span*(width*0.50);
  Point3D c=mid-span*(width*0.29),d=mid+span*(width*0.29);
  Vector3D nBaseA=SafeUnit(normal*0.42+dir*0.75-span*0.35,normal);
  Vector3D nBaseB=SafeUnit(normal*0.42+dir*0.75+span*0.35,normal);
  Vector3D nMidC=SafeUnit(normal*0.74+dir*0.52-span*0.22,normal);
  Vector3D nMidD=SafeUnit(normal*0.74+dir*0.52+span*0.22,normal);
  Vector3D nTip=SafeUnit(normal*0.97+dir*0.20,normal);
  AddBladeTriangle(world,model,a,b,d,normal,nBaseA,nBaseB,nMidD);
  AddBladeTriangle(world,model,a,d,c,normal,nBaseA,nMidD,nMidC);
  AddBladeTriangle(world,model,c,d,tip,normal,nMidC,nMidD,nTip);
 }
 static void Blade(RenderWorld world,Model[] palette,int baseIdx,Point3D basePoint,Vector3D normal,double height,double width,Random random){
  Vector3D axis=Vector3D.CrossProduct(normal,Math.Abs(normal.Z)<.9?new Vector3D(0,0,1):new Vector3D(0,1,0));axis.Normalize();Vector3D side=Vector3D.CrossProduct(normal,axis);
  double wave=Math.Sin(basePoint.X*1.8+basePoint.Y*1.3)*0.55+Math.Cos(basePoint.X*0.9-basePoint.Y*1.6)*0.35;
  Vector3D wind=axis*(0.42+0.25*wave)+side*(0.25*wave);
  double baseAngle=random.NextDouble()*Math.PI*2;
  for(int b=0;b<3;b++){
   double angle=baseAngle+b*2.05+(random.NextDouble()-0.5)*0.55;
   double bend=0.30+random.NextDouble()*0.62;
   double bh=height*(b==0?1.0:(0.72+random.NextDouble()*0.36));
   double bw=width*(b==0?1.0:0.86);
   Point3D root=b==0?basePoint:basePoint+(axis*Math.Cos(angle)+side*Math.Sin(angle))*(width*(0.45+0.25*b));
   SingleBladeRibbon(world,palette[(baseIdx+b)%palette.Length],root,normal,axis,side,angle,bh,bw,bend,wind);
  }
  world.CountGrassBlade();
 }
 static void AddBladeTriangle(RenderWorld world,Model model,Point3D a,Point3D b,Point3D c,Vector3D mappingNormal,Vector3D nA,Vector3D nB,Vector3D nC){Vector3D n=Vector3D.CrossProduct(b-a,c-a);if(n.LengthSquared<1e-24)return;n.Normalize();world.AddTriangle(new RenderTriangle(a,b,c,n,model){MappingNormal=mappingNormal,NA=nA,NB=nB,NC=nC,UseVertexNormals=true,IsGrassBlade=true});}
 public static void AddGrassFace(RenderWorld world,Model source,int face,ref int remaining,int seed){
  if(remaining<=0||source.GetFaceFinish(face)!="Grass")return;
  Vector3D normal=source.Normal(face);if(normal.Z<.25)return;
  List<int[]> faces=source.Triangles(face);List<double> cumulative=new List<double>();double area=0;
  foreach(int[] t in faces){area+=Vector3D.CrossProduct(source.Vertices[t[1]]-source.Vertices[t[0]],source.Vertices[t[2]]-source.Vertices[t[0]]).Length*.5;cumulative.Add(area);}
  if(area<=0)return;
  double repeat=Math.Max(1e-6,source.TextureSize);int count=Math.Min(remaining,Math.Min(9500,Math.Max(400,(int)Math.Min(9500,area/(repeat*repeat)*8500))));
  double height=Math.Min(repeat*.018,Math.Sqrt(area)*.048)*world.Settings.ReliefStrength;if(height<world.Epsilon*15)return;double width=height*.17;
  double amplitude=Amplitude("Grass",repeat)*world.Settings.ReliefStrength,fadeWidth=Math.Max(repeat*.015,world.Epsilon*8);
  Random random=new Random(seed);Model[] palette=BladeMaterials(world,source.GetFaceColor(face));
  for(int i=0;i<count;i++){
   if((i&127)==0)world.CheckBuildCancellation();
   double pick=random.NextDouble()*area;int index=cumulative.FindIndex(value=>value>=pick);if(index<0)index=faces.Count-1;int[] t=faces[index];
   double r=Math.Sqrt(random.NextDouble()),s=random.NextDouble();Point3D a=source.Vertices[t[0]],b=source.Vertices[t[1]],c=source.Vertices[t[2]];
   Point3D rawPoint=a+(b-a)*(r*(1-s))+(c-a)*(r*s);
   Point uv=Surfaces.UV(rawPoint,normal,source);
   double h=Surfaces.Height("Grass",uv.X,uv.Y);
   double fade=Math.Min(1,BoundaryDistance(source,face,rawPoint)/fadeWidth);
   double disp=Math.Max(0,(h-.5)*amplitude*fade*0.75);
   Point3D point=rawPoint+normal*(disp+world.Epsilon*3);
   double clump=0.76+0.42*Math.Sin(rawPoint.X/repeat*10.0)*Math.Cos(rawPoint.Y/repeat*10.0);
   int pIdx=(i+(int)(Math.Abs(rawPoint.X+rawPoint.Y)*7))%palette.Length;
   Blade(world,palette,pIdx,point,normal,height*clump*(.66+random.NextDouble()*.64),width,random);
  }remaining-=count;
 }
 public static void AddGroundGrass(RenderWorld world,ref int remaining){
  int count=Math.Min(remaining,8000);if(count<=0)return;Random random=new Random(17639);Model[] palette=BladeMaterials(world,Surfaces.DefaultColor("Grass"));
  double span=world.Size*2.6,height=Math.Max(world.Epsilon*15,world.Size*.0036)*world.Settings.ReliefStrength,width=height*.17;Vector3D normal=new Vector3D(0,0,1);
  for(int i=0;i<count;i++){
   if((i&127)==0)world.CheckBuildCancellation();
   Point3D point=new Point3D(world.Center.X+(random.NextDouble()-.5)*span,world.Center.Y+(random.NextDouble()-.5)*span,world.GroundZ+world.Epsilon*3);
   Blade(world,palette,i%palette.Length,point,normal,height*(.66+random.NextDouble()*.68),width,random);
  }remaining-=count;
 }
}
}
