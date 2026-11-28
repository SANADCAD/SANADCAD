using System;
using System.IO;
using System.IO.Compression;
using System.Windows.Media.Media3D;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CadSketch {
// Pre-integrated linear radiance and irradiance, shared by the CPU and Direct3D renderers.
internal sealed class LightProbe {
 static readonly Lazy<LightProbe> studio=new Lazy<LightProbe>(()=>new LightProbe("studio-small-09"));
 static readonly Lazy<LightProbe> daylight=new Lazy<LightProbe>(()=>new LightProbe("kloofendal-daylight"));
 internal readonly uint[][] Fill,Key,Diffuse;
 internal readonly int Width,DiffuseWidth;
 internal readonly Vector3D KeyDirection;
 internal readonly Rgb KeyFlux;
 internal readonly double KeyRadius;
 internal readonly bool IsOutdoor;
 internal readonly Lazy<uint[]> Background;
 internal const int BackgroundWidth=4096;
 static readonly double[] exponents=BuildExponents();

 static double[] BuildExponents(){
  var scales=new double[32];for(int i=0;i<scales.Length;i++)scales[i]=Math.Pow(2,i-24);
  return scales;
 }
 LightProbe(string name){
  IsOutdoor=name=="kloofendal-daylight";
  Background=new Lazy<uint[]>(()=>{
   using(var stream=typeof(LightProbe).Assembly.GetManifestResourceStream("CadSketch.kloofendal-background.jpg")) {
    var frame=BitmapFrame.Create(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad);
    var bitmap=new FormatConvertedBitmap(frame,PixelFormats.Bgra32,null,0);
    if(bitmap.PixelWidth!=BackgroundWidth||bitmap.PixelHeight!=BackgroundWidth/2)throw new InvalidDataException("Photographic background");
    var pixels=new uint[BackgroundWidth*(BackgroundWidth/2)];var bytes=new byte[pixels.Length*4];
    bitmap.CopyPixels(bytes,BackgroundWidth*4,0);
    Buffer.BlockCopy(bytes,0,pixels,0,bytes.Length);return pixels;
   }
  });
  using(var resource=typeof(LightProbe).Assembly.GetManifestResourceStream("CadSketch."+name+".ibl.gz"))
  using(var gz=new GZipStream(resource,CompressionMode.Decompress))
  using(var r=new BinaryReader(gz)){
   if(r.ReadInt32()!=0x314c4249)throw new InvalidDataException("Lighting probe "+name);
   Width=r.ReadInt32();int levels=r.ReadInt32();DiffuseWidth=r.ReadInt32();
   if(Width!=512||levels!=6||DiffuseWidth!=32)throw new InvalidDataException("Lighting probe dimensions");
   KeyDirection=new Vector3D(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
   KeyFlux=new Rgb(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());KeyRadius=r.ReadSingle();
   Fill=ReadLevels(r,Width,levels);Key=ReadLevels(r,Width,levels);Diffuse=ReadLevels(r,DiffuseWidth,1);
  }
 }
 static uint[][] ReadLevels(BinaryReader reader,int width,int levels){
  var data=new uint[levels][];
  for(int m=0;m<levels;m++,width/=2){
   var pixels=new uint[width*(width/2)];
   var raw=reader.ReadBytes(pixels.Length*4);
   if(raw.Length!=pixels.Length*4)throw new EndOfStreamException("Incomplete lighting probe");
   Buffer.BlockCopy(raw,0,pixels,0,raw.Length);data[m]=pixels;
  }
  return data;
 }
 internal static LightProbe For(string lighting){return lighting=="Daylight"?daylight.Value:lighting=="Studio"?studio.Value:null;}
 internal static Rgb Decode(uint pixel){
  double scale=exponents[pixel>>27];
  return new Rgb((pixel&511)*scale,((pixel>>9)&511)*scale,((pixel>>18)&511)*scale);
 }
 internal static Rgb Sample(uint[] pixels,int w,double u,double v){
  double x=u*w-.5,y=Math.Max(0,Math.Min(w/2-1,v*(w/2)-.5));
  int ix=(int)Math.Floor(x),left=ix&(w-1),right=(ix+1)&(w-1),top=(int)y*w,bot=Math.Min((int)y+1,w/2-1)*w;
  double fx=x-ix,fy=y-(int)y;
  return (Decode(pixels[top+left])*(1-fx)+Decode(pixels[top+right])*fx)*(1-fy)
       +(Decode(pixels[bot+left])*(1-fx)+Decode(pixels[bot+right])*fx)*fy;
 }
}

internal sealed class ProbeFrame {
 internal readonly LightProbe Probe;
 internal readonly Vector3D X,Y,Z;
 readonly double azimuth,elevation;
 ProbeFrame(LightProbe probe,double az,double el){
  Probe=probe;azimuth=az;elevation=el;
  az*=Math.PI/180;el*=Math.PI/180;
  Vector3D f=new Vector3D(Math.Cos(az)*Math.Cos(el),Math.Sin(az)*Math.Cos(el),Math.Sin(el));
  Vector3D r=new Vector3D(-Math.Sin(az),Math.Cos(az),0),up=Vector3D.CrossProduct(f,r);
  Vector3D key=probe.KeyDirection,right=new Vector3D(-key.Y,key.X,0);right.Normalize();
  Vector3D vertical=Vector3D.CrossProduct(key,right);
  X=r*right.X+up*vertical.X+f*key.X;Y=r*right.Y+up*vertical.Y+f*key.Y;Z=r*right.Z+up*vertical.Z+f*key.Z;
 }
 internal static ProbeFrame For(RenderSettings s){
  var probe=LightProbe.For(s.Lighting);if(probe==null)return null;
  var cached=s.CachedProbe;
  if(cached==null||cached.Probe!=probe||cached.azimuth!=s.SunAzimuth||cached.elevation!=s.SunElevation)
   s.CachedProbe=cached=new ProbeFrame(probe,s.SunAzimuth,s.SunElevation);
  return cached;
 }
 void Uv(Vector3D d,out double u,out double v){
  u=.5+Math.Atan2(Vector3D.DotProduct(d,Y),Vector3D.DotProduct(d,X))/(2*Math.PI);
  v=Math.Acos(Math.Max(-1,Math.Min(1,Vector3D.DotProduct(d,Z))))/Math.PI;
 }
 internal Rgb Radiance(Vector3D dir,RenderSettings settings){
  double u,v;Uv(dir,out u,out v);
  return LightProbe.Sample(Probe.Fill[0],Probe.Width,u,v)*settings.AmbientIntensity
        +LightProbe.Sample(Probe.Key[0],Probe.Width,u,v)*settings.SunIntensity;
 }
 internal Rgb Irradiance(Vector3D normal){
  double u,v;Uv(normal,out u,out v);return LightProbe.Sample(Probe.Diffuse[0],Probe.DiffuseWidth,u,v);
 }
}
}
