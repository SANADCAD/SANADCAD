// Offline bake for the embedded lighting probes. Inputs are unclipped latitude-longitude Radiance HDR files.
// Compile with the .NET Framework csc, PresentationCore.dll and WindowsBase.dll. Arguments: input.hdr output.ibl.gz keyRadiusDegrees
using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media.Media3D;
using System.Windows.Media;
using System.Windows.Media.Imaging;

class BakeEnvironment {
 const double Tau=2*Math.PI;
 const int Width=512,Levels=6,DiffuseWidth=32;

 struct Light {
  public Vector3D Fill,Key;
  public static Light operator +(Light a,Light b){return new Light{Fill=a.Fill+b.Fill,Key=a.Key+b.Key};}
  public static Light operator *(Light a,double w){return new Light{Fill=a.Fill*w,Key=a.Key*w};}
 }
 class Image {
  public readonly int W,H;
  public readonly Light[] Pixels;
  public Image(int width,int height){W=width;H=height;Pixels=new Light[W*H];}
  public Light Fetch(double u,double v){
   double x=u*W-.5,y=Math.Max(0,Math.Min(H-1,v*H-.5));
   int floorX=(int)Math.Floor(x),x0=(floorX+W)%W,x1=(x0+1)%W,y0=(int)y,y1=Math.Min(H-1,y0+1);
   double fx=x-floorX,fy=y-y0;
   return (Pixels[y0*W+x0]*(1-fx)+Pixels[y0*W+x1]*fx)*(1-fy)+(Pixels[y1*W+x0]*(1-fx)+Pixels[y1*W+x1]*fx)*fy;
  }
 }
 static string Line(BinaryReader reader) {
  var s=new StringBuilder();char c;
  while((c=(char)reader.ReadByte())!='\n')if(c!='\r')s.Append(c);
  return s.ToString();
 }
 static Image ReadHdr(string path){
  using(var r=new BinaryReader(File.OpenRead(path))){
   if(!Line(r).StartsWith("#?"))throw new InvalidDataException("Radiance header");
   while(Line(r).Length!=0){}
   var fields=Line(r).Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
   if(fields.Length!=4||fields[0]!="-Y"||fields[2]!="+X")throw new InvalidDataException("Radiance orientation");
   var img=new Image(int.Parse(fields[3]),int.Parse(fields[1]));
   var scan=new byte[img.W*4];
   for(int y=0;y<img.H;y++){
    if(r.ReadByte()!=2||r.ReadByte()!=2||((r.ReadByte()<<8)|r.ReadByte())!=img.W)throw new InvalidDataException("RGBE scanline");
    for(int c=0;c<4;c++){
     for(int x=0;x<img.W;){
      int run=r.ReadByte(),length=run>128?run-128:run;
      if(length==0||x+length>img.W)throw new InvalidDataException("RGBE run");
      int value=run>128?r.ReadByte():0;
      for(int i=0;i<length;i++)scan[c*img.W+x++]=run>128?(byte)value:r.ReadByte();
     }
    }
    for(int x=0;x<img.W;x++){
     int exponent=scan[3*img.W+x];
     double scale=exponent==0?0:Math.Pow(2,exponent-136);
     img.Pixels[y*img.W+x].Fill=new Vector3D(scan[x],scan[img.W+x],scan[2*img.W+x])*scale;
    }
   }
   return img;
  }
 }
 static Vector3D Direction(double u,double v){
  double az=(u-.5)*Tau,el=v*Math.PI;
  return new Vector3D(Math.Cos(az)*Math.Sin(el),Math.Sin(az)*Math.Sin(el),Math.Cos(el));
 }
 static double Luma(Vector3D c){return .2126*c.X+.7152*c.Y+.0722*c.Z;}
 static double Dot(Vector3D a,Vector3D b){return Vector3D.DotProduct(a,b);}
 static double PixelAngle(int y,Image img){return Tau/img.W*(Math.Cos(Math.PI*y/img.H)-Math.Cos(Math.PI*(y+1)/img.H));}
 static double Clamp(double n){return Math.Max(0,Math.Min(1,n));}

 // Isolate the principal photographed light. The remaining hemisphere supplies diffuse fill.
 // The separated key can now cast shadows without dimming the rest of the room.
 static void SplitKey(Image src,double radius,out Vector3D direction,out Vector3D flux,out double spread){
  var coarse=src;
  while(coarse.W>128)coarse=Downsample(coarse);
  double limit=Math.Cos(radius),best=-1,mean=0,white=0;
  direction=new Vector3D(0,0,1);flux=new Vector3D();
  Vector3D[] dirs=new Vector3D[coarse.Pixels.Length];double[] weights=new double[dirs.Length];
  for(int y=0;y<coarse.H;y++)for(int x=0;x<coarse.W;x++){
   int i=y*coarse.W+x;dirs[i]=Direction((x+.5)/coarse.W,(y+.5)/coarse.H);
   weights[i]=Luma(coarse.Pixels[i].Fill)*PixelAngle(y,coarse);
   mean+=weights[i]/(4*Math.PI);white+=weights[i]*Math.Max(0,dirs[i].Z)/Math.PI;
  }
  for(int i=0;i<dirs.Length;i++){
   if(dirs[i].Z<.08)continue;
   double score=0;
   for(int j=0;j<dirs.Length;j++){double t=Dot(dirs[i],dirs[j]);if(t>limit)score+=weights[j]*(t-limit);}
   if(score>best){best=score;direction=dirs[i];}
  }
  double angularMoment=0,total=0;
  Vector3D centroid=new Vector3D();
  for(int y=0;y<src.H;y++)for(int x=0;x<src.W;x++){
   int i=y*src.W+x;Vector3D dir=Direction((x+.5)/src.W,(y+.5)/src.H);
   double cosine=Dot(dir,direction),lum=Luma(src.Pixels[i].Fill);
   double taper=Clamp((cosine-limit)/(Math.Cos(radius*.8)-limit));
   double fraction=taper*taper*(3-2*taper)*Math.Max(0,1-mean/Math.Max(lum,1e-12));
   Vector3D rgb=src.Pixels[i].Fill/white,key=rgb*fraction;
   src.Pixels[i]=new Light{Key=key,Fill=rgb-key};
   double area=PixelAngle(y,src),w=Luma(key)*area;
   flux+=key*area;centroid+=dir*w;total+=w;
  }
  if(total<=0)throw new InvalidDataException("Missing key light");
  centroid.Normalize();direction=centroid;
  for(int y=0;y<src.H;y++)for(int x=0;x<src.W;x++){
   var dir=Direction((x+.5)/src.W,(y+.5)/src.H);
   angularMoment+=(1-Dot(dir,direction))*Luma(src.Pixels[y*src.W+x].Key)*PixelAngle(y,src);
  }
  spread=Math.Sqrt(Math.Max(0,4*angularMoment/total));
 }
 static Image Downsample(Image src){
  var dst=new Image(src.W/2,src.H/2);
  for(int y=0;y<dst.H;y++){
   double a=PixelAngle(y*2,src),b=PixelAngle(y*2+1,src);
   for(int x=0;x<dst.W;x++){
    int j=y*2*src.W+x*2;
    dst.Pixels[y*dst.W+x]=((src.Pixels[j]+src.Pixels[j+1])*a+(src.Pixels[j+src.W]+src.Pixels[j+src.W+1])*b)*(.5/(a+b));
   }
  }
  return dst;
 }
 static double RadicalInverse(uint i){
  i=(i<<16)|(i>>16);
  i=((i&0x55555555)<<1)|((i&0xaaaaaaaa)>>1);
  i=((i&0x33333333)<<2)|((i&0xcccccccc)>>2);
  i=((i&0x0f0f0f0f)<<4)|((i&0xf0f0f0f0)>>4);
  i=((i&0x00ff00ff)<<8)|((i&0xff00ff00)>>8);
  return i*2.3283064365386963e-10;
 }
 static Light[] Convolve(Image[] source,int w,int h,double rough,bool diffuse){
  var result=new Light[w*h];
  int count=diffuse?512:192;
  double a2=Math.Pow(rough,4);
  var offsets=new Vector3D[count];var pdf=new double[count];
  for(uint i=0;i<count;i++){
   double xi=RadicalInverse(i),phi=Tau*(i+.5)/count;
   double nh=Math.Sqrt((1-xi)/(1+(a2-1)*xi));
   double nl=diffuse?Math.Sqrt(1-xi):2*nh*nh-1;
   double lateral=Math.Sqrt(Math.Max(0,1-nl*nl));
   offsets[i]=new Vector3D(lateral*Math.Cos(phi),lateral*Math.Sin(phi),nl);
   double d=nh*nh*(a2-1)+1;
   pdf[i]=diffuse?nl/Math.PI:a2/(4*Math.PI*d*d);
  }
  Parallel.For(0,h,y=>{
   for(int x=0;x<w;x++){
    Vector3D n=Direction((x+.5)/w,(y+.5)/h),t=Vector3D.CrossProduct(Math.Abs(n.Z)<.999?new Vector3D(0,0,1):new Vector3D(1,0,0),n);
    t.Normalize();Vector3D b=Vector3D.CrossProduct(n,t);
    Light sum=new Light();double weights=0;
    for(int i=0;i<count;i++){
     var o=offsets[i];if(o.Z<=0)continue;
     var d=t*o.X+b*o.Y+n*o.Z;
     double u=.5+Math.Atan2(d.Y,d.X)/Tau,v=Math.Acos(Math.Max(-1,Math.Min(1,d.Z)))/Math.PI;
     double pixelArea=Tau*Math.PI*Math.Max(.001,Math.Sin(v*Math.PI))/(source[0].W*source[0].H);
     double lod=.5*Math.Log(1.0/(count*pdf[i]*pixelArea),2);
     lod=Math.Max(0,Math.Min(source.Length-1,lod));
     int l=(int)lod;double f=lod-l,wgt=diffuse?1:o.Z;
     Light s=source[l].Fetch(u,v);
     if(f>.001)s=s*(1-f)+source[l+1].Fetch(u,v)*f;
     sum+=s*wgt;weights+=wgt;
    }
    result[y*w+x]=sum*(1/weights);
   }
  });
  return result;
 }
 // DXGI R9G9B9E5 shared exponent, filtered in linear light by the GPU.
 static uint Pack(Vector3D rgb){
  double max=Math.Max(rgb.X,Math.Max(rgb.Y,rgb.Z));
  if(max<Math.Pow(2,-25))return 0;
  int exp=Math.Max(0,Math.Min(31,(int)Math.Floor(Math.Log(max,2))+16));
  double scale=Math.Pow(2,24-exp);
  if(max*scale>=511.5&&exp<31){exp++;scale*=.5;}
  uint r=(uint)Math.Min(511,Math.Round(rgb.X*scale)),g=(uint)Math.Min(511,Math.Round(rgb.Y*scale)),b=(uint)Math.Min(511,Math.Round(rgb.Z*scale));
  return r|(g<<9)|(b<<18)|((uint)exp<<27);
 }
 static void Main(string[] args){
  Image src=ReadHdr(args[0]);Vector3D dir,flux;double radius;
  SplitKey(src,double.Parse(args[2],CultureInfo.InvariantCulture)*Math.PI/180,out dir,out flux,out radius);
  if(args.Length>3&&args[3]=="background") {
   var bytes=new byte[src.W*src.H*3];
   for(int i=0;i<src.Pixels.Length;i++) {
    Vector3D rgb=src.Pixels[i].Fill+src.Pixels[i].Key;
    bytes[i*3]=(byte)Math.Round(255*Clamp(Math.Log(1+rgb.Z*8,2)/8));
    bytes[i*3+1]=(byte)Math.Round(255*Clamp(Math.Log(1+rgb.Y*8,2)/8));
    bytes[i*3+2]=(byte)Math.Round(255*Clamp(Math.Log(1+rgb.X*8,2)/8));
   }
   var bitmap=BitmapSource.Create(src.W,src.H,96,96,PixelFormats.Bgr24,null,bytes,src.W*3);
   var encoder=new JpegBitmapEncoder{QualityLevel=93};encoder.Frames.Add(BitmapFrame.Create(bitmap));
   using(var output=File.Create(args[1]))encoder.Save(output);
   Console.WriteLine("Photographic background "+src.W+" x "+src.H);return;
  }
  var chain=new System.Collections.Generic.List<Image>{src};
  while(chain[chain.Count-1].H>1)chain.Add(Downsample(chain[chain.Count-1]));
  var levels=new Light[Levels][];var source=chain.ToArray();
  levels[0]=Array.Find(source,i=>i.W==Width).Pixels;
  for(int i=1;i<Levels;i++)levels[i]=Convolve(source,Width>>i,(Width/2)>>i,i/(Levels-1.0),false);
  var irradiance=Convolve(source,DiffuseWidth,DiffuseWidth/2,1,true);
  using(var stream=new GZipStream(File.Create(args[1]),CompressionMode.Compress))
  using(var w=new BinaryWriter(stream)){
   w.Write(0x314c4249);w.Write(Width);w.Write(Levels);w.Write(DiffuseWidth);
   foreach(double v in new[]{dir.X,dir.Y,dir.Z,flux.X,flux.Y,flux.Z,radius})w.Write((float)v);
   for(int band=0;band<2;band++)foreach(var level in levels)foreach(var p in level)w.Write(Pack(band==0?p.Fill:p.Key));
   foreach(var p in irradiance)w.Write(Pack(p.Fill));
  }
  Console.WriteLine("Key direction {0}, incident RGB {1}, radius {2:F2} degrees",dir,flux,radius*180/Math.PI);
 }
}
