using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace CadSketch {
public struct Ray3 {
 public Point3D Origin;public Vector3D Direction;
 public Ray3(Point3D origin,Vector3D direction){Origin=origin;direction.Normalize();Direction=direction;}
}
public class CameraFrame {
 public Point3D Target;public double Yaw,Pitch,Width=10000,FieldOfView=45;public bool Perspective=true,TwoPointPerspective=false;
 public Vector3D Radial {get{double y=Yaw*Math.PI/180,p=(Perspective&&TwoPointPerspective?0.0:Pitch)*Math.PI/180;return new Vector3D(Math.Cos(y)*Math.Cos(p),Math.Sin(y)*Math.Cos(p),Math.Sin(p));}}
 public Vector3D Right {get{double y=Yaw*Math.PI/180;return new Vector3D(-Math.Sin(y),Math.Cos(y),0);}}
 public Vector3D Up {get{return (Perspective&&TwoPointPerspective)?new Vector3D(0,0,1):Vector3D.CrossProduct(Right,-Radial);}}
 public double VerticalShift {get{return (Perspective&&TwoPointPerspective)?Math.Tan(Math.Max(-65,Math.Min(65,Pitch))*Math.PI/180):0.0;}}
 public double Distance {get{return Perspective?Width/(2*Math.Tan(FieldOfView*Math.PI/360)):Width*5;}}
 public Point3D Position {get{if(Perspective&&TwoPointPerspective){double y=Yaw*Math.PI/180,p=Pitch*Math.PI/180;Vector3D realRad=new Vector3D(Math.Cos(y)*Math.Cos(p),Math.Sin(y)*Math.Cos(p),Math.Sin(p));return Target+realRad*Distance;}return Target+Radial*Distance;}}
 public Point Project(Point3D point,double width,double height){Vector3D d=point-Target;if(Perspective&&TwoPointPerspective){Point3D eye=Position;Vector3D rel=point-eye;Vector3D fwd=-Radial;double depth=Vector3D.DotProduct(rel,fwd);if(depth<=.0001)return new Point(-100000,-100000);double focalPx=(width/Width)*Distance;double sx=width/2+(Vector3D.DotProduct(rel,Right)/depth)*focalPx;double sy=height/2-(Vector3D.DotProduct(rel,Up)/depth+VerticalShift)*focalPx;return new Point(sx,sy);}double s2=width/Width;if(Perspective){double depth=Distance-Vector3D.DotProduct(d,Radial);if(depth<=.0001)return new Point(-100000,-100000);s2*=Distance/depth;}return new Point(width/2+Vector3D.DotProduct(d,Right)*s2,height/2-Vector3D.DotProduct(d,Up)*s2);}
 public Ray3 Ray(double x,double y,double width,double height){if(Perspective&&TwoPointPerspective){double focalPx=(width/Width)*Distance;double uNorm=(x-width/2)/focalPx;double vNorm=(height/2-y)/focalPx-VerticalShift;return new Ray3(Position,-Radial+Right*uNorm+Up*vNorm);}Vector3D offset=Right*((x-width/2)*Width/width)+Up*((height/2-y)*Width/width);return Perspective?new Ray3(Position,-Radial*Distance+offset):new Ray3(Position+offset,-Radial);}
 public ProjectionCamera Camera(){double near=Math.Max(.01,Distance*.01),far=Distance*20;return Perspective?(ProjectionCamera)new PerspectiveCamera(Position,TwoPointPerspective?(Target-Position):-Radial,Up,FieldOfView){NearPlaneDistance=near,FarPlaneDistance=far}:new OrthographicCamera(Position,-Radial,Up,Width){NearPlaneDistance=near,FarPlaneDistance=far};}
}
public static class Surfaces {
 public static string CanonicalFinish(string name){return name=="Metal · Gold"?"Gold":name;}
 public static readonly string[] Names={
  "Paint",
  "Tile","Tile · Hexagon","Tile · Checker","Tile · Subway",
  "Tile · Porcelain Calacatta","Tile · Honed Marble","Tile · Warm Travertine","Tile · Terrazzo","Tile · Slate","Tile · Polished Slate","Tile · Zellige",
  "Wood","Wood · Walnut","Wood · Herringbone","Wood · Oak","Wood · Ash","Wood · Teak",
  "Marble","Marble · Nero Gold","Marble · Emerald",
  "Brick","Brick · White","Concrete","Stone · Limestone","Stone · Polished Granite","Stone · Basalt","Stone · Rough Rock","Asphalt","Grass",
  "Metal","Gold","Copper","Metal · Chrome","Metal · Rose Gold","Metal · Brushed Steel","Metal · Black Steel","Metal · Aluminium","Metal · Brass",
  "Ceramic · Glossy","Plastic · Matte","Plastic · Glossy","Glass","Glass · Clear","Glass · Smoked","Glass · Frosted","Water","Water · Pool","Water · Deep","Emissive","Emissive · Warm LED","Emissive · Cool LED"
 };
 static readonly Dictionary<string,byte[]> customPixels=new Dictionary<string,byte[]>();
 static readonly Dictionary<string,int> customW=new Dictionary<string,int>();
 static readonly Dictionary<string,int> customH=new Dictionary<string,int>();
 static readonly Dictionary<string,BitmapSource> customBitmaps=new Dictionary<string,BitmapSource>();
 public static string RegisterCustomTexture(string filePath){
  byte[] bytes=File.ReadAllBytes(filePath);
  string hash;using(var sha=System.Security.Cryptography.SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
  string key="Tex:"+hash;RegisterCustomTextureData(key,bytes);return key;
 }
 public static void RegisterCustomTextureData(string key,byte[] bytes){
  if(string.IsNullOrEmpty(key)||!key.StartsWith("Tex:")||bytes==null||bytes.Length==0)throw new Exception("Invalid custom texture.");
  BitmapImage bi=new BitmapImage();
  using(MemoryStream input=new MemoryStream(bytes,false)){bi.BeginInit();bi.StreamSource=input;bi.CacheOption=BitmapCacheOption.OnLoad;bi.EndInit();}
  FormatConvertedBitmap fcb=new FormatConvertedBitmap(bi,PixelFormats.Bgra32,null,0);
  fcb.Freeze();
  int w=fcb.PixelWidth,h=fcb.PixelHeight;
  if(w<=0||h<=0||(long)w*h>67108864)throw new Exception("Custom texture dimensions are too large.");
  byte[] px=new byte[checked(w*h*4)];
  fcb.CopyPixels(px,w*4,0);
  customBitmaps[key]=fcb;customPixels[key]=px;customW[key]=w;customH[key]=h;
  textures.Clear();
 }
 public static byte[] CustomTextureData(string key){
  BitmapSource bitmap;if(!customBitmaps.TryGetValue(key,out bitmap))throw new Exception("Missing custom texture: "+key);
  PngBitmapEncoder png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
  using(MemoryStream stream=new MemoryStream()){png.Save(stream);return stream.ToArray();}
 }
 public static double TileSize(string finish){return finish.StartsWith("Brick")?1200:finish.StartsWith("Wood")?800:finish.StartsWith("Tile")?600:finish.StartsWith("Marble")?1500:1000;}
 public static Point UV(Point3D p,Vector3D normal,string finish){Point q=Geometry.Flat(p,normal);double size=TileSize(finish);return new Point(q.X/size,q.Y/size);}
 public static Point UV(Point3D p,Vector3D normal,Model model){return UvMappingEngine.ProjectPoint(p,normal,model,-1);}
 public static Point UV(Point3D p,Vector3D normal,Model model,int face){return UvMappingEngine.ProjectPoint(p,normal,model,face);}
 static double Frac(double n){return n-Math.Floor(n);}
 static double Noise(int x,int y){unchecked{uint h=(uint)(x*374761393+y*668265263);h=(h^(h>>13))*1274126177;return (h&65535)/65535.0;}}
 static double SmoothNoise(double x,double y){int ix=(int)Math.Floor(x),iy=(int)Math.Floor(y);double fx=x-ix,fy=y-iy;fx=fx*fx*(3-2*fx);fy=fy*fy*(3-2*fy);double a=Noise(ix,iy),b=Noise(ix+1,iy),c=Noise(ix,iy+1),d=Noise(ix+1,iy+1);return a+(b-a)*fx+(c-a)*fy+(a-b-c+d)*fx*fy;}
 static double Fbm(double x,double y){double v=0,a=0.5;for(int i=0;i<4;i++){v+=a*SmoothNoise(x,y);x*=2.04;y*=2.03;a*=0.5;}return v;}
 static void HexGrid(double u,double v,out double edgeDist,out int cellId){
  double scale=6.0;
  double px=u*scale,py=v*scale;
  double s3=1.73205080757;
  // Regular pointy-top hex grid with radius = 1/s3 = 0.57735, inradius = 0.5
  double q=s3/3.0*px*2.0 - 1.0/3.0*py*2.0; // wait: let's use simple offset grid!
  double hx=px,hy=py/(s3*0.5);
  int row=(int)Math.Floor(hy);
  int col=(int)Math.Floor(hx-((row&1)!=0?0.5:0.0));
  double best=99;int br=row,bc=col;double bdx=0,bdy=0;
  for(int dr=-1;dr<=1;dr++)for(int dc=-1;dc<=1;dc++){
   int rr=row+dr,cc=col+dc;
   double cx=cc+((rr&1)!=0?0.5:0.0)+0.5;
   double cy=(rr+0.5)*(s3*0.5);
   double dx=px-cx,dy=py-cy;
   double d=dx*dx+dy*dy;
   if(d<best){best=d;br=rr;bc=cc;bdx=Math.Abs(dx);bdy=Math.Abs(dy);}
  }
  double hexDist=Math.Max(bdx,bdx*0.5+bdy*0.8660254);
  edgeDist=0.5-hexDist;
  cellId=unchecked(bc*73856093^br*19349663);
 }
 public static double Height(string finish,double u,double v){
  var scanned=ScannedMaterial.For(finish);if(scanned!=null)return scanned.Height(u,v);
  if(finish=="Grass")return GrassMaterial.Height(u,v);
  if(finish.StartsWith("Tile"))return TileMaterials.Height(finish,u,v);
  if(NaturalMaterials.Supports(finish))return NaturalMaterials.Height(finish,u,v);
  if(ExtraMaterialTextures.Supports(finish))return ExtraMaterialTextures.Height(finish,u,v);
  u=Frac(u);v=Frac(v);
  if(finish=="Wood · Herringbone"){
   double gx=Frac(u*4),gy=Frac(v*4);bool odd=(((int)(u*4)+(int)(v*4))&1)!=0;
   double lx=odd?gy:gx,ly=odd?gx:gy;double sub=Frac(lx*2);
   return (sub<0.025||sub>0.975||ly<0.02||ly>0.98)?0.18:0.85+0.15*Math.Sin(ly*20);
  }
  if(finish.StartsWith("Wood")){double plank=Frac(u*6);double seam=plank<0.015||plank>0.985?0.2:1.0;return seam*(0.85+0.15*Math.Sin((v*18+Fbm(u*4,v*6)*0.15)*Math.PI*2));}
  if(finish=="Concrete")return 0.5+0.25*Fbm(u*10,v*10)+0.1*Noise((int)(u*256),(int)(v*256));
  if(finish.StartsWith("Brick")){int row=(int)(v*10);double x=Frac(u*4+(row%2)*0.5),y=Frac(v*10);if(x<0.035||y<0.07)return 0.15;double bevel=Math.Min(Math.Min(x-0.035,1-x),Math.Min(y-0.07,1-y));return 0.7+0.2*Math.Min(1,bevel*14)+0.1*Fbm(u*18,v*18);}
  if(finish=="Tile · Hexagon"){double ed;int cid;HexGrid(u,v,out ed,out cid);return ed<0.045?0.12:0.95;}
  if(finish=="Tile · Subway"){int row=(int)(v*8);double x=Frac(u*4+(row%2)*0.5),y=Frac(v*8);return (x<0.025||y<0.045)?0.15:0.96;}
  if(finish.StartsWith("Tile")){double tx=Frac(u*4),ty=Frac(v*4);return (tx<0.025||ty<0.025)?0.15:0.96+0.04*Fbm(u*6,v*6);}
  if(finish.StartsWith("Marble"))return 0.9+0.1*Fbm(u*8,v*8);
  if(finish=="Asphalt")return 0.35+0.65*Noise((int)(u*256),(int)(v*256));
  if(finish=="Grass")return 0.3+0.5*Fbm(u*28,v*28)+0.2*Noise((int)(u*128),(int)(v*128));
  if(finish=="Water")return 0.5+0.35*Math.Sin((u*10+Fbm(u*5,v*5)*0.9)*Math.PI*2)*Math.Cos((v*10+Fbm(v*5,u*5)*0.9)*Math.PI*2);
  if(finish=="Metal"||finish=="Gold"||finish=="Copper")return 0.5+0.25*SmoothNoise(u*4,v*180);
  return 0.5;
 }
 public static Color Texel(string finish,Color color,double u,double v){
  var scanned=ScannedMaterial.For(finish);if(scanned!=null)return scanned.Texel(color,u,v);
  if(finish=="Grass")return GrassMaterial.Texel(color,u,v);
  if(finish.StartsWith("Tile"))return TileMaterials.Texel(finish,color,u,v);
  if(NaturalMaterials.Supports(finish))return NaturalMaterials.Texel(finish,color,u,v);
  if(ExtraMaterialTextures.Supports(finish))return ExtraMaterialTextures.Texel(finish,color,u,v);
  u=Frac(u);v=Frac(v);
  byte[] cpx;if(finish.StartsWith("Tex:")&&customPixels.TryGetValue(finish,out cpx)){
   int w=customW[finish],h=customH[finish];
   int px=Math.Max(0,Math.Min(w-1,(int)(u*w))),py=Math.Max(0,Math.Min(h-1,(int)((1-v)*h)));
   int idx=(py*w+px)*4;
   return Color.FromRgb(cpx[idx+2],cpx[idx+1],cpx[idx]);
  }
  double f=1;bool mortar=false;double tintR=1,tintG=1,tintB=1;
  if(finish=="Wood · Herringbone"){
   int ix=(int)(u*4),iy=(int)(v*4);double gx=Frac(u*4),gy=Frac(v*4);bool odd=((ix+iy)&1)!=0;
   double lx=odd?gy:gx,ly=odd?gx:gy;
   int subIdx=(int)(lx*2);double sub=Frac(lx*2);
   double seam=(sub<0.025||sub>0.975||ly<0.02||ly>0.98)?0.58:1.0;
   double grain=Math.Sin((sub*10+Fbm(lx*4,ly*3)*0.2)*Math.PI);
   double tone=0.86+0.24*Noise(ix*3+subIdx,iy*5+(odd?1:0));
   f=seam*tone*(0.85+0.12*grain);
  }else if(finish.StartsWith("Wood")){
   int plankIdx=(int)(u*6);double px=Frac(u*6);
   double seam=(px<0.014||px>0.986)?0.62:1.0;
   double warp=Fbm(u*3.5+plankIdx*2.1,v*2.0)*0.18;
   double grain=Math.Sin((px*14+warp*5.0+Math.Sin(v*5)*0.3)*Math.PI);
   double fine=SmoothNoise(u*60,v*8)*0.08;
   double plankTone=0.90+0.18*Noise(plankIdx,13);
   f=seam*plankTone*(0.84+0.10*grain+fine);
   tintR=1.03;tintG=0.98;tintB=0.92;
  }else if(finish=="Concrete"){
   double macro=Fbm(u*5,v*5),micro=Fbm(u*24,v*24),pit=Noise((int)(u*256),(int)(v*256));
   f=0.82+0.18*macro+0.08*micro+(pit<0.04?-0.08:0.03*pit);
  }else if(finish.StartsWith("Brick")){
   int row=(int)(v*10);int col=(int)(u*4+(row%2)*0.5);
   double x=Frac(u*4+(row%2)*0.5),y=Frac(v*10);
   mortar=x<0.032||y<0.068;
   double varTone=0.78+0.34*Noise(col,row);
   double grain=0.90+0.16*Fbm(u*24,v*24);
   f=varTone*grain;
   if(finish=="Brick"){tintR=1.04;tintG=0.95+0.07*Noise(col+11,row);tintB=0.91;}
  }else if(finish=="Marble · Nero Gold"){
   double n1=Fbm(u*4,v*4)*1.8+Fbm(u*14,v*14)*0.4;
   double vein1=Math.Pow(Math.Max(0,1-Math.Abs(Math.Sin((u*2.2+v*1.5+n1)*Math.PI))*2.5),2.2);
   double vein2=Math.Pow(Math.Max(0,1-Math.Abs(Math.Sin((u*4.1-v*2.9+n1*1.3)*Math.PI))*3.0),2.5);
   double vMix=Math.Min(1,vein1*0.85+vein2*0.6);
   byte br=(byte)(24+(232-24)*vMix),bg=(byte)(26+(196-26)*vMix),bb=(byte)(30+(110-30)*vMix);
   return Color.FromRgb(br,bg,bb);
  }else if(finish.StartsWith("Marble")){
   double n1=Fbm(u*3.5,v*3.5)*1.6+Fbm(u*12,v*12)*0.35;
   double vein1=Math.Pow(Math.Abs(Math.Sin((u*1.8+v*1.4+n1)*Math.PI)),0.14);
   double vein2=Math.Pow(Math.Abs(Math.Sin((u*3.6-v*2.5+n1*1.2)*Math.PI)),0.10);
   double baseShade=0.95+0.05*Fbm(u*6,v*6);
   f=baseShade*(0.68+0.20*vein1+0.12*vein2);
   if(vein1<0.35){tintR=0.90;tintG=0.88;tintB=0.85;}
  }else if(finish=="Tile · Hexagon"){
   double ed;int cid;HexGrid(u,v,out ed,out cid);
   mortar=ed<0.032;
   double tone=0.84+0.22*Noise(cid&255,(cid>>8)&255);
   double bev=ed<0.06?0.92:1.0;
   f=tone*bev;
  }else if(finish=="Tile · Checker"){
   int txI=(int)(u*4),tyI=(int)(v*4);double tx=Frac(u*4),ty=Frac(v*4);
   mortar=tx<0.022||ty<0.022;
   bool dark=((txI+tyI)&1)!=0;
   f=(dark?0.26:0.96)*(0.95+0.05*Fbm(u*12,v*12));
  }else if(finish=="Tile · Subway"){
   int row=(int)(v*8);int col=(int)(u*4+(row%2)*0.5);
   double x=Frac(u*4+(row%2)*0.5),y=Frac(v*8);
   mortar=x<0.025||y<0.045;
   double bev=(x<0.045||y<0.08||x>0.975||y>0.955)?0.92:1.0;
   f=bev*(0.90+0.12*Noise(col,row));
  }else if(finish.StartsWith("Tile")){
   int txI=(int)(u*4),tyI=(int)(v*4);double tx=Frac(u*4),ty=Frac(v*4);
   mortar=tx<0.025||ty<0.025;
   double bevel=(tx<0.045||ty<0.045||tx>0.975||ty>0.975)?0.92:1.0;
   f=bevel*(0.92+0.09*Noise(txI,tyI)+0.03*Fbm(u*10,v*10));
  }else if(finish=="Asphalt"){
   double agg=Noise((int)(u*256),(int)(v*256));
   f=0.74+0.32*agg+0.10*Fbm(u*14,v*14);
  }else if(finish=="Grass"){
   double macro=Fbm(u*8,v*8),blade=Noise((int)(u*192),(int)(v*192));
   f=0.72+0.32*macro+0.16*blade;
   tintR=0.90+0.14*macro;tintG=1.05;tintB=0.80;
  }else if(finish=="Water"){
   double w=Math.Sin((u*10+Fbm(u*5,v*5)*0.9)*Math.PI*2)*Math.Cos((v*10+Fbm(v*5,u*5)*0.9)*Math.PI*2);
   f=0.88+0.14*w;
  }else if(finish=="Metal"||finish=="Gold"||finish=="Copper"){
   double brush=SmoothNoise(u*3,v*160);
   f=0.92+0.10*brush;
  }
  if(mortar)return finish.StartsWith("Tile")?Color.FromRgb(126,130,136):Color.FromRgb(192,186,174);
  return Color.FromRgb((byte)Math.Max(0,Math.Min(255,color.R*f*tintR)),(byte)Math.Max(0,Math.Min(255,color.G*f*tintG)),(byte)Math.Max(0,Math.Min(255,color.B*f*tintB)));
 }
 public static bool Textured(string finish){return finish.StartsWith("Wood")||finish=="Concrete"||finish.StartsWith("Brick")||finish.StartsWith("Marble")||finish.StartsWith("Tile")||finish=="Asphalt"||finish=="Grass"||ExtraMaterialTextures.Supports(finish)||finish.StartsWith("Tex:");}
 public static Color DefaultColor(string finish){Color preset=MaterialProfiles.Default(finish);if(preset.A!=0)return preset;switch(finish){
  case "Concrete":return Color.FromRgb(158,158,152);
  case "Wood":return Color.FromRgb(176,118,65);
  case "Wood · Walnut":return Color.FromRgb(98,62,38);
  case "Wood · Herringbone":return Color.FromRgb(166,116,68);
  case "Brick":return Color.FromRgb(169,91,65);
  case "Brick · White":return Color.FromRgb(220,218,212);
  case "Metal":return Color.FromRgb(165,176,186);
  case "Gold":return Color.FromRgb(245,204,95);
  case "Copper":return Color.FromRgb(205,126,64);
  case "Glass":return Color.FromRgb(164,207,215);
  case "Marble":return Color.FromRgb(224,220,214);
  case "Marble · Nero Gold":return Color.FromRgb(28,30,34);
  case "Marble · Emerald":return Color.FromRgb(38,92,68);
  case "Tile":return Color.FromRgb(210,216,222);
  case "Tile · Hexagon":return Color.FromRgb(195,208,216);
  case "Tile · Checker":return Color.FromRgb(228,228,224);
  case "Tile · Subway":return Color.FromRgb(224,228,232);
  case "Tile · Porcelain Calacatta":return Color.FromRgb(230,228,223);
  case "Tile · Warm Travertine":return Color.FromRgb(203,190,170);
  case "Tile · Terrazzo":return Color.FromRgb(216,209,197);
  case "Tile · Slate":return Color.FromRgb(99,104,108);
  case "Tile · Zellige":return Color.FromRgb(155,181,169);
  case "Asphalt":return Color.FromRgb(62,66,72);
  case "Grass":return Color.FromRgb(82,138,62);
  case "Water":return Color.FromRgb(64,148,184);
  case "Emissive":return Color.FromRgb(255,240,200);
  default:return Color.FromRgb(220,218,205);
 }}
 public static bool IsMortarOrSeam(string finish,double u,double v){
  if(ScannedMaterial.For(finish)!=null)return false;
  if(finish.StartsWith("Tile"))return TileMaterials.Seam(finish,u,v);
  if(NaturalMaterials.Supports(finish))return NaturalMaterials.Seam(finish,u,v);
  u=Frac(u);v=Frac(v);
  if(finish=="Tile · Hexagon"){double ed;int cid;HexGrid(u,v,out ed,out cid);return ed<0.036;}
  if(finish=="Tile · Subway"){int row=(int)(v*8);double x=Frac(u*4+(row%2)*0.5),y=Frac(v*8);return x<0.028||y<0.048;}
  if(finish.StartsWith("Tile")){double tx=Frac(u*4),ty=Frac(v*4);return tx<0.028||ty<0.028;}
  if(finish.StartsWith("Brick")){int row=(int)(v*10);double x=Frac(u*4+(row%2)*0.5),y=Frac(v*10);return x<0.035||y<0.072;}
  if(finish=="Wood · Herringbone"){double gx=Frac(u*4),gy=Frac(v*4);bool odd=(((int)(u*4)+(int)(v*4))&1)!=0;double lx=odd?gy:gx,ly=odd?gx:gy;double sub=Frac(lx*2);return sub<0.025||sub>0.975||ly<0.02||ly>0.98;}
  if(finish.StartsWith("Wood")){double px=Frac(u*6);return px<0.016||px>0.984;}
  return false;
 }
 static Dictionary<string,BitmapSource> textures=new Dictionary<string,BitmapSource>();
 public static BitmapSource Texture(string finish,Color color){return Texture(finish,color,ScannedMaterial.For(finish)==null?512:1024);}
 internal static BitmapSource Texture(string finish,Color color,int size){
  BitmapSource custom;if(finish.StartsWith("Tex:")&&customBitmaps.TryGetValue(finish,out custom))return custom;
  var scanned=ScannedMaterial.For(finish);
  if(scanned!=null && color==scanned.DefaultTint && size==1024)return scanned.Albedo;
  string key=finish+color.ToString()+"|"+size;BitmapSource found;if(textures.TryGetValue(key,out found))return found;
  byte[] bytes=new byte[size*size*4];
  double inv=1.0/size;
  bool doRelief=scanned==null&&!finish.StartsWith("Marble")&&!finish.StartsWith("Tile")&&!MaterialProfiles.Water(finish)&&finish!="Grass";
  System.Threading.Tasks.Parallel.For(0,size,delegate(int y){
   double v=1-(y+.5)*inv;
   for(int x=0;x<size;x++){
    double u=(x+.5)*inv;
    Color c=Texel(finish,color,u,v);
    if(doRelief){
     double h0=Height(finish,u,v);
     double ao=0.90+0.10*h0;
     c=Color.FromRgb((byte)Math.Max(0,Math.Min(255,c.R*ao)),(byte)Math.Max(0,Math.Min(255,c.G*ao)),(byte)Math.Max(0,Math.Min(255,c.B*ao)));
    }
    int i=(y*size+x)*4;bytes[i]=c.B;bytes[i+1]=c.G;bytes[i+2]=c.R;bytes[i+3]=255;
   }
  });
  found=BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,bytes,size*4);found.Freeze();textures[key]=found;return found;
 }
 public static Material Material(Model model,bool selected,bool wire){return MaterialForFinish(model.Finish,model.Color,selected,wire);}
 public static Material Material(Model model,int face,bool selected,bool wire){return MaterialForFinish(model.GetFaceFinish(face),model.GetFaceColor(face),selected,wire);}
 public static Material MaterialForFinish(string finish,Color color,bool selected,bool wire){if(wire)return new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(1,color.R,color.G,color.B)));Brush brush;if(Textured(finish)){brush=new ImageBrush(Texture(finish,color)){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,1,1)};}else brush=new SolidColorBrush(color);MaterialGroup mat=new MaterialGroup();if(MaterialProfiles.Transparent(finish)){brush.Opacity=MaterialProfiles.Water(finish)?0.62:finish=="Glass · Frosted"?0.55:0.3;mat.Children.Add(new DiffuseMaterial(brush));mat.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb(140,255,255,255)),110));}else if(MaterialProfiles.Emissive(finish)){mat.Children.Add(new DiffuseMaterial(brush));mat.Children.Add(new EmissiveMaterial(new SolidColorBrush(color)));}else{bool isMet=MaterialProfiles.Metal(finish);bool glossy=finish.StartsWith("Marble")||finish.StartsWith("Tile")||finish=="Paint"||finish=="Plastic · Glossy"||finish=="Ceramic · Glossy"||finish=="Stone · Polished Granite";bool satin=finish.StartsWith("Wood")||finish=="Plastic · Matte";mat.Children.Add(new DiffuseMaterial(brush));Color specCol=isMet?Color.FromRgb((byte)Math.Min(255,color.R+55),(byte)Math.Min(255,color.G+55),(byte)Math.Min(255,color.B+55)):glossy?Color.FromRgb(150,150,150):satin?Color.FromRgb(60,60,60):Color.FromRgb(30,30,30);double specPow=finish=="Metal · Chrome"?160:isMet?115:glossy?85:satin?38:20;mat.Children.Add(new SpecularMaterial(new SolidColorBrush(specCol),specPow));}if(selected)mat.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromRgb(24,62,86))));return mat;}
 public static void SaveTexture(string path,Model model){PngBitmapEncoder png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(Texture(model.Finish,model.Color)));using(FileStream stream=File.Create(path))png.Save(stream);}
 public static Model3D Ground(IList<Model> models){
  Rect3D bounds=Geometry.Bounds(models);Point3D center=Geometry.Center(bounds);
  double z=bounds.IsEmpty?-.5:Math.Min(0,bounds.Z)-Math.Max(.000001,Math.Max(bounds.SizeX,bounds.SizeY)*.0001);
  double size=bounds.IsEmpty?100:Math.Max(.01,Math.Max(bounds.SizeX,bounds.SizeY)*8);
  double minX=center.X-size/2,minY=center.Y-size/2;
  int totalFaces=0;
  for(int mi=0;mi<models.Count;mi++){Model m=models[mi];if(m!=null&&m.Visible)totalFaces+=m.Faces.Count;}
  SolidColorBrush groundFill=new SolidColorBrush(Color.FromRgb(225,221,208));groundFill.Freeze();
  SolidColorBrush shadowFill=new SolidColorBrush(Color.FromArgb(65,46,53,65));shadowFill.Freeze();
  DrawingGroup drawing=new DrawingGroup();
  using(DrawingContext dc=drawing.Open()){
   dc.DrawRectangle(groundFill,null,new Rect(minX,minY,size,size));
   StreamGeometry shadows=new StreamGeometry{FillRule=FillRule.Nonzero};
   Vector3D sun=new Vector3D(-.6,-.8,1.4);
   double invSunZ=1.0/sun.Z;
   using(StreamGeometryContext ctx=shadows.Open()){
    if(totalFaces<=1200){
     for(int mi=0;mi<models.Count;mi++){
      Model m=models[mi];if(m==null||!m.Visible)continue;
      for(int fi=0;fi<m.Faces.Count;fi++){
       if(MaterialProfiles.Transparent(m.GetFaceFinish(fi)))continue;
       List<int[]> tris=m.Triangles(fi);
       for(int ti=0;ti<tris.Count;ti++){
        int[] triangle=tris[ti];
        Point3D q0=m.Vertices[triangle[0]],q1=m.Vertices[triangle[1]],q2=m.Vertices[triangle[2]];
        double t0=(q0.Z-z)*invSunZ,t1=(q1.Z-z)*invSunZ,t2=(q2.Z-z)*invSunZ;
        Point p0=new Point(q0.X-sun.X*t0,q0.Y-sun.Y*t0);
        Point p1=new Point(q1.X-sun.X*t1,q1.Y-sun.Y*t1);
        Point p2=new Point(q2.X-sun.X*t2,q2.Y-sun.Y*t2);
        double area=(p1.X-p0.X)*(p2.Y-p0.Y)-(p1.Y-p0.Y)*(p2.X-p0.X);
        if(Math.Abs(area)<.001)continue;
        if(area<0){Point temp=p1;p1=p2;p2=temp;}
        ctx.BeginFigure(p0,true,true);ctx.LineTo(p1,true,false);ctx.LineTo(p2,true,false);
       }
      }
     }
    }else{
     // Large-scene fast path: project per-model 3D AABB shadow hulls (max 3 sun-facing quads per model instead of 30,000+ ear-clipped triangles!)
     int step=models.Count>1200?(models.Count/1200+1):1;
     for(int mi=0;mi<models.Count;mi+=step){
      Model m=models[mi];if(m==null||!m.Visible||m.Faces.Count==0||MaterialProfiles.Transparent(m.Finish))continue;
      Rect3D mb=m.Bounds();if(mb.IsEmpty)continue;
      double x0=mb.X,x1=mb.X+mb.SizeX,y0=mb.Y,y1=mb.Y+mb.SizeY,z0=mb.Z,z1=mb.Z+mb.SizeZ;
      double tz0=(z0-z)*invSunZ,tz1=(z1-z)*invSunZ;
      double sx0=-sun.X*tz0,sy0=-sun.Y*tz0,sx1=-sun.X*tz1,sy1=-sun.Y*tz1;
      // Top cap shadow quad + two sun-side wall shadow quads (sun=(-0.6,-0.8,1.4) -> +X and +Y cast shadow)
      if(mb.SizeX*mb.SizeY>1e-4){
       ctx.BeginFigure(new Point(x0+sx1,y0+sy1),true,true);
       ctx.LineTo(new Point(x1+sx1,y0+sy1),true,false);
       ctx.LineTo(new Point(x1+sx1,y1+sy1),true,false);
       ctx.LineTo(new Point(x0+sx1,y1+sy1),true,false);
      }
      if(mb.SizeZ>1e-4&&mb.SizeY>1e-4){
       ctx.BeginFigure(new Point(x1+sx0,y0+sy0),true,true);
       ctx.LineTo(new Point(x1+sx0,y1+sy0),true,false);
       ctx.LineTo(new Point(x1+sx1,y1+sy1),true,false);
       ctx.LineTo(new Point(x1+sx1,y0+sy1),true,false);
      }
      if(mb.SizeZ>1e-4&&mb.SizeX>1e-4){
       ctx.BeginFigure(new Point(x0+sx0,y1+sy0),true,true);
       ctx.LineTo(new Point(x1+sx0,y1+sy0),true,false);
       ctx.LineTo(new Point(x1+sx1,y1+sy1),true,false);
       ctx.LineTo(new Point(x0+sx1,y1+sy1),true,false);
      }
     }
    }
   }
   shadows.Freeze();
   dc.DrawGeometry(shadowFill,null,shadows);
  }
  drawing.Freeze();
  MeshGeometry3D mesh=new MeshGeometry3D{
   Positions=new Point3DCollection(new[]{new Point3D(minX,minY,z),new Point3D(minX+size,minY,z),new Point3D(minX+size,minY+size,z),new Point3D(minX,minY+size,z)}),
   TextureCoordinates=new PointCollection(new[]{new Point(0,0),new Point(1,0),new Point(1,1),new Point(0,1)}),
   TriangleIndices=new Int32Collection(new[]{0,1,2,0,2,3})
  };
  mesh.Freeze();
  DrawingBrush dBrush=new DrawingBrush(drawing){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(minX,minY,size,size),Stretch=Stretch.Fill};
  dBrush.Freeze();
  Material mat=new DiffuseMaterial(dBrush);mat.Freeze();
  GeometryModel3D gm=new GeometryModel3D(mesh,mat){BackMaterial=mat};gm.Freeze();
  return gm;
 }
}
}
