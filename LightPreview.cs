using System;
using System.IO;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using CadSketch;

class LightPreview {
 [STAThread] static void Main(string[] args){
  Model wall=Model.Profile(new[]{new Point3D(-4,-3,0),new Point3D(4,-3,0),new Point3D(4,-3,5),new Point3D(-4,-3,5)},"Wall");wall.Color=Colors.LightGray;
  Model floor=Model.Profile(new[]{new Point3D(-4,-3,0),new Point3D(4,-3,0),new Point3D(4,4,0),new Point3D(-4,4,0)},"Floor");floor.Finish="Tile · Warm Travertine";floor.Color=Surfaces.DefaultColor(floor.Finish);floor.TextureSize=6;
  Model lamp=Model.Profile(new[]{new Point3D(-1,-2.2,3.3),new Point3D(1,-2.2,3.3),new Point3D(1,-2.2,3.8),new Point3D(-1,-2.2,3.8)},"Warm strip light");lamp.Finish="Emissive · Warm LED";lamp.Color=Surfaces.DefaultColor(lamp.Finish);
  var camera=new CameraFrame{Target=new Point3D(0,0,1.3),Yaw=65,Pitch=22,Width=10};
  int w=320,h=200;var options=new RenderSettings{Lighting="Night",Ground=false,Denoise=true,IndirectBounces=0,Bloom=0,Exposure=.8,EmissiveStrength=2};
  byte[] pixels=Renderer.Render(new[]{wall,floor,lamp},camera,w,h,32,CancellationToken.None,null,options);
  var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4)));using(FileStream stream=File.Create(args[0]))encoder.Save(stream);
 }
}
