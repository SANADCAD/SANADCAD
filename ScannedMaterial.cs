using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CadSketch {
// Directions are tangent-space +Y. All channels share the same repeating UVs.
internal sealed class ScannedMaterial {
 sealed class Map {
  internal readonly BitmapSource Image;
  internal readonly byte[] Pixels;
  internal readonly byte MinValue,MaxValue;
  readonly int width,height,stride;

  internal Map(string resource,PixelFormat format) {
   using(var stream=typeof(ScannedMaterial).Assembly.GetManifestResourceStream("CadSketch."+resource)) {
    if(stream==null)throw new InvalidDataException("Missing material map "+resource);
    var source=BitmapFrame.Create(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad);
    Image=new FormatConvertedBitmap(source,format,null,0);Image.Freeze();
   }
   width=Image.PixelWidth;height=Image.PixelHeight;stride=format.BitsPerPixel/8;
   Pixels=new byte[width*height*stride];Image.CopyPixels(Pixels,width*stride,0);
   byte min=255,max=0;
   if(stride==1){for(int i=0;i<Pixels.Length;i++){byte v=Pixels[i];if(v<min)min=v;if(v>max)max=v;}}
   MinValue=min;MaxValue=max;
  }

  internal double Sample(double u,double v,int channel) {
   double x=(u-Math.Floor(u))*width-.5, y=(1-(v-Math.Floor(v)))*height-.5;
   int ix=(int)Math.Floor(x),iy=(int)Math.Floor(y);
   double fx=x-ix,fy=y-iy;
   int left=(ix+width)%width,right=(left+1)%width,top=((iy+height)%height)*width,bottom=((iy+1+height)%height)*width;
   double a=Pixels[(top+left)*stride+channel],b=Pixels[(top+right)*stride+channel];
   double c=Pixels[(bottom+left)*stride+channel],d=Pixels[(bottom+right)*stride+channel];
   return (a+(b-a)*fx)*(1-fy)+(c+(d-c)*fx)*fy;
  }
 }

 static readonly ScannedMaterial oak=new ScannedMaterial("oak_wood_planks",Color.FromRgb(193,151,103));
 static readonly ScannedMaterial slate=new ScannedMaterial("slate_floor",Color.FromRgb(107,104,100),.32,.03);
 static readonly ScannedMaterial rock=new ScannedMaterial("rock_face_03",Color.FromRgb(147,137,119));
 static readonly ScannedMaterial marbleTile=new ScannedMaterial("marble_01",Color.FromRgb(212,201,185));
 static readonly ScannedMaterial concrete=new ScannedMaterial("concrete_floor_02",Color.FromRgb(158,158,152));
 static readonly ScannedMaterial terrazzo=new ScannedMaterial("terrazzo_tiles",Color.FromRgb(216,209,197));
 static readonly ScannedMaterial walnut=new ScannedMaterial("american_walnut_veneer",Color.FromRgb(98,62,38));
 static readonly ScannedMaterial parquet=new ScannedMaterial("herringbone_parquet",Color.FromRgb(166,116,68));
 readonly Lazy<Map> albedo,surface,height;
 internal readonly Color DefaultTint;

 ScannedMaterial(string id,Color tint,double roughnessScale=1,double roughnessBias=0) {
  DefaultTint=tint;
  albedo=new Lazy<Map>(()=>new Map(id+"-color.jpg",PixelFormats.Bgra32));
  surface=new Lazy<Map>(()=>{
   var map=new Map(id+"-surface.png",PixelFormats.Bgra32);
   if(roughnessScale!=1||roughnessBias!=0)for(int i=0;i<map.Pixels.Length;i+=4)
    map.Pixels[i]=(byte)Math.Round(Math.Max(.04,Math.Min(1,map.Pixels[i]/255.0*roughnessScale+roughnessBias))*255);
   return map;
  });
  height=new Lazy<Map>(()=>new Map(id+"-height.jpg",PixelFormats.Gray8));
 }
 internal static ScannedMaterial For(string finish) {
  switch(finish){
   case "Wood · Oak":return oak;
   case "Tile · Polished Slate":return slate;
   case "Stone · Rough Rock":return rock;
   case "Tile · Honed Marble":return marbleTile;
   case "Concrete":return concrete;
   case "Tile · Terrazzo":return terrazzo;
   case "Wood · Walnut":return walnut;
   case "Wood · Herringbone":return parquet;
   default:return null;
  }
 }
 internal BitmapSource Albedo {get{return albedo.Value.Image;}}
 internal byte[] SurfacePixels {get{return surface.Value.Pixels;}}
 internal int SurfaceWidth {get{return surface.Value.Image.PixelWidth;}}
 internal int SurfaceHeight {get{return surface.Value.Image.PixelHeight;}}
 static byte Tint(double source,byte selected,byte reference) {
  return (byte)Math.Min(255,Math.Round(source*selected/reference));
 }
 internal Color Texel(Color tint,double u,double v) {
  var map=albedo.Value;
  return Color.FromRgb(Tint(map.Sample(u,v,2),tint.R,DefaultTint.R),Tint(map.Sample(u,v,1),tint.G,DefaultTint.G),Tint(map.Sample(u,v,0),tint.B,DefaultTint.B));
 }
 internal double Height(double u,double v){
  var hMap=height.Value;
  double raw=hMap.Sample(u,v,0);
  int span=hMap.MaxValue-hMap.MinValue;
  if(span>0&&span<48)return Math.Max(0.0,Math.Min(1.0,(raw-hMap.MinValue)/span));
  return raw/255.0;
 }
 internal double Roughness(double u,double v){return Math.Max(.04,surface.Value.Sample(u,v,0)/255.0);}
}
}
