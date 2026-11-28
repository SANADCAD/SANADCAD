using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CadSketch {
// A built-in photographic-style lawn map shared by the preview, CPU render and OBJ export.
public static class GrassMaterial {
 sealed class Pixels {public int Width,Height;public byte[] Data;}
 static readonly Lazy<Pixels> image=new Lazy<Pixels>(Load,true);
 static Pixels Load(){
  using(Stream stream=typeof(GrassMaterial).Assembly.GetManifestResourceStream("CadSketch.GrassLawn")){
   if(stream==null)throw new InvalidOperationException("Built-in grass texture is missing.");
   BitmapFrame frame=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
   FormatConvertedBitmap bitmap=new FormatConvertedBitmap(frame,PixelFormats.Bgra32,null,0);bitmap.Freeze();
   Pixels p=new Pixels{Width=bitmap.PixelWidth,Height=bitmap.PixelHeight};p.Data=new byte[p.Width*p.Height*4];bitmap.CopyPixels(p.Data,p.Width*4,0);return p;
  }
 }
 static double Frac(double x){return x-Math.Floor(x);}
 static double Smooth(double t){return t*t*(3-2*t);}
 static double EdgeWeight(double x){const double width=.08;double d=Math.Min(x,1-x);return d>=width?0:.5*(1-Smooth(d/width));}
 static double Channel(Pixels p,double u,double v,int c){
  double x=Math.Max(0,Math.Min(1,u))*(p.Width-1),y=(1-Math.Max(0,Math.Min(1,v)))*(p.Height-1);
  int x0=(int)x,y0=(int)y,x1=Math.Min(x0+1,p.Width-1),y1=Math.Min(y0+1,p.Height-1);double fx=x-x0,fy=y-y0;
  double a=p.Data[(y0*p.Width+x0)*4+c],b=p.Data[(y0*p.Width+x1)*4+c],d=p.Data[(y1*p.Width+x0)*4+c],e=p.Data[(y1*p.Width+x1)*4+c];
  return (a+(b-a)*fx)*(1-fy)+(d+(e-d)*fx)*fy;
 }
 static double Seamless(Pixels p,double u,double v,int c,double wu,double wv){
  double a=Channel(p,u,v,c),b=wu>0?Channel(p,1-u,v,c):a;
  if(wv<=0)return a*(1-wu)+b*wu;
  double d=Channel(p,u,1-v,c),e=wu>0?Channel(p,1-u,1-v,c):d;
  return (a*(1-wu)+b*wu)*(1-wv)+(d*(1-wu)+e*wu)*wv;
 }
 static byte Clip(double x){return (byte)Math.Max(0,Math.Min(255,Math.Round(x)));}
 public static Color Texel(Color tint,double u,double v){
  Pixels p=image.Value;u=Frac(u);v=Frac(v);double wu=EdgeWeight(u),wv=EdgeWeight(v);
  double r=Seamless(p,u,v,2,wu,wv),g=Seamless(p,u,v,1,wu,wv),b=Seamless(p,u,v,0,wu,wv);
  return Color.FromRgb(Clip(r*tint.R/82.0),Clip(g*tint.G/138.0),Clip(b*tint.B/62.0));
 }
 public static double Height(double u,double v){Color c=Texel(Color.FromRgb(82,138,62),u,v);return .5+(c.R*.2126+c.G*.7152+c.B*.0722)/255*.22;}
}
}
