using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using CadSketch;

class DepthVerify {
 static int failures;
 static void Check(bool ok,string message){Console.WriteLine((ok?"PASS: ":"FAIL: ")+message);if(!ok)failures++;}
 static Model Plane(string finish){
  Model m=Model.Profile(new[]{new Point3D(0,0,0),new Point3D(10,0,0),new Point3D(10,10,0),new Point3D(0,10,0)},"Surface");
  m.Finish=finish;m.Color=Surfaces.DefaultColor(finish);m.TextureSize=3;return m;
 }
 static void Save(byte[] pixels,int w,int h,string path){var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4)));using(var stream=File.Create(path))png.Save(stream);}
 [STAThread] static int Main(string[] args){
  Model tile=Plane("Tile · Warm Travertine");string original=ModelIO.Encode(new[]{tile});
  var enabled=new RenderSettings{Ground=false,Relief3D=true};var disabled=new RenderSettings{Ground=false,Relief3D=false};
  var displaced=new RenderWorld(new[]{tile},enabled);var flat=new RenderWorld(new[]{tile},disabled);
  Check(displaced.ReliefTriangleCount>2&&flat.ReliefTriangleCount==0,"render builds temporary relief triangles only when enabled");
  var elevations=new System.Collections.Generic.List<double>();
  for(int y=1;y<10;y++)for(int x=1;x<10;x++){
   var ray=new Ray3(new Point3D(x+.173,y+.217,2),new Vector3D(0,0,-1));RenderHit raised=displaced.Cast(ray,5,false),baseHit=flat.Cast(ray,5,false);
   if(raised!=null&&baseHit!=null&&raised.IsDisplaced)elevations.Add(raised.Point.Z-baseHit.Point.Z);
  }
  RenderHit grout=displaced.Cast(new Ray3(new Point3D(.75,.37,2),new Vector3D(0,0,-1)),5,false),tileTop=displaced.Cast(new Ray3(new Point3D(1.05,.37,2),new Vector3D(0,0,-1)),5,false);
  Check(elevations.Count>50&&grout!=null&&tileTop!=null&&tileTop.Point.Z-grout.Point.Z>0.005,"tile grout and tile surface have different actual ray intersection heights");
  var deeperSettings=new RenderSettings{Ground=false,Relief3D=true,ReliefStrength=2};var deeper=new RenderWorld(new[]{tile},deeperSettings);
  RenderHit deepGrout=deeper.Cast(new Ray3(new Point3D(.75,.37,2),new Vector3D(0,0,-1)),5,false),deepTop=deeper.Cast(new Ray3(new Point3D(1.05,.37,2),new Vector3D(0,0,-1)),5,false);
  Check(tileTop!=null&&grout!=null&&deepTop!=null&&deepGrout!=null&&(deepTop.Point.Z-deepGrout.Point.Z)>(tileTop.Point.Z-grout.Point.Z)*1.7,"the depth control increases actual geometric relief");
  Check(ModelIO.Encode(new[]{tile})==original,"building render relief does not change saved CAD geometry");
  Check(!displaced.MatchesGeometry(disabled)&&!displaced.MatchesGeometry(deeperSettings)&&flat.MatchesGeometry(disabled),"cached world detects when relief settings or depth change");
  var cancelled=new CancellationTokenSource();cancelled.Cancel();bool stopped=false;try{new RenderWorld(new[]{tile},enabled,cancelled.Token);}catch(OperationCanceledException){stopped=true;}Check(stopped,"building 3D material geometry honors cancellation");
  bool mismatch=false;try{Renderer.RenderWorldFrame(flat,new CameraFrame{Target=new Point3D(5,5,0),Yaw=-60,Pitch=35,Width=12},8,8,1,CancellationToken.None,null,enabled);}catch(ArgumentException){mismatch=true;}Check(mismatch,"rendering cannot silently reuse a world built for different geometry settings");
  foreach(string finish in new[]{"Stone · Rough Rock","Brick","Wood · Oak","Water · Pool","Concrete"}){
   Model surface=Plane(finish);var world=new RenderWorld(new[]{surface},enabled);Check(world.ReliefTriangleCount>2,finish+" receives render-only 3D relief");
  }
  Model grass=Plane("Grass");string grassOriginal=ModelIO.Encode(new[]{grass});var lawn=new RenderWorld(new[]{grass},enabled);
  Check(lawn.GrassBladeCount>100&&lawn.ReliefTriangleCount>0,"grass surfaces generate real render-only blade geometry");
  bool bladeHit=false,bladeCastsShadow=false;for(int i=1;i<100&&!bladeHit;i++){
   Point3D origin=new Point3D(-1,i*.1,.025);Vector3D direction=new Vector3D(1,0,0);var hit=lawn.Cast(new Ray3(origin,direction),12,false);if(hit!=null&&hit.IsGrassBlade){bladeHit=true;bladeCastsShadow=lawn.Visibility(origin,direction,12)==0;}
  }
  Check(bladeHit,"sideways rays intersect 3D grass blades above the surface");
  Check(bladeCastsShadow,"3D grass blades participate in shadow visibility");
  Check(ModelIO.Encode(new[]{grass})==grassOriginal,"grass blades do not change the editable source model");
  var flatLawn=new RenderWorld(new[]{grass},disabled);Check(flatLawn.GrassBladeCount==0,"turning off 3D relief also removes render-only grass blades");
  var ground=new RenderWorld(new Model[0],new RenderSettings{Ground=true,GroundStyle="Grass",Relief3D=true});
  Check(ground.GrassBladeCount>0,"the Grass Lawn ground setting also creates 3D blades");
  if(args.Length>0){
   Directory.CreateDirectory(args[0]);int w=320,h=200;var camera=new CameraFrame{Target=new Point3D(5,5,.05),Yaw=-60,Pitch=7,Width=3};
   var off=new RenderSettings{Ground=false,Relief3D=false,Lighting="Daylight",Denoise=true,Bloom=0,IndirectBounces=0};
   var on=new RenderSettings{Ground=false,Relief3D=true,ReliefStrength=1.7,Lighting="Daylight",Denoise=true,Bloom=0,IndirectBounces=0};
   Save(Renderer.Render(new[]{grass},camera,w,h,8,CancellationToken.None,null,off),w,h,Path.Combine(args[0],"grass-flat-render.png"));
   Save(Renderer.Render(new[]{grass},camera,w,h,8,CancellationToken.None,null,on),w,h,Path.Combine(args[0],"grass-3d-render.png"));
   Save(Renderer.Render(new[]{tile},camera,w,h,8,CancellationToken.None,null,on),w,h,Path.Combine(args[0],"tile-3d-render.png"));
  }
  return failures==0?0:1;
 }
}
