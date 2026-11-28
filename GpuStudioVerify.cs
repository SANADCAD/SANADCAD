using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using CadSketch;

class GpuStudioVerify {
 static void CheckPathTracer() {
  using(var tracer=new GpuPathTracer()) {
   Check(tracer.IsAvailable,"photographic path tracer initializes on "+tracer.AdapterName);
   var plane=Model.Profile(new[]{new Point3D(-3,-3,0),new Point3D(3,-3,0),new Point3D(3,3,0),new Point3D(-3,3,0)},"Oak panel");
   plane.Finish="Wood · Oak";plane.Color=Surfaces.DefaultColor(plane.Finish);plane.TextureSize=4;
   var settings=new RenderSettings{Ground=false,Lighting="Studio"};
   var camera=new CameraFrame{Target=new Point3D(),Yaw=-90,Pitch=65,Width=6,FieldOfView=50};
   tracer.UploadScene(new[]{plane},settings);
   var texture=Pixels(tracer.Render(camera,200,150,1,1,1,settings,CancellationToken.None,null));
   int textureColors=Enumerable.Range(0,200*150).Select(p=>(texture[p*4+2]<<16)|(texture[p*4+1]<<8)|texture[p*4]).Distinct().Count();
   Check(textureColors>500,"path tracing samples the repeating photographic colour map ("+textureColors+" colours)");
   var sphere=Shapes.Sphere(new Point3D(0,0,1),1,16);sphere.SmoothAngle=60;
   sphere.Finish="Glass · Clear";sphere.Color=Surfaces.DefaultColor(sphere.Finish);
   camera=new CameraFrame{Target=new Point3D(0,0,1),Yaw=-90,Pitch=8,Width=4,FieldOfView=50};
   tracer.UploadScene(new[]{sphere},settings);
   var normals=Pixels(tracer.Render(camera,200,150,1,1,2,settings,CancellationToken.None,null));
   int smoothColors=Enumerable.Range(0,200*150).Select(p=>(normals[p*4+2]<<16)|(normals[p*4+1]<<8)|normals[p*4]).Distinct().Count();
   Check(smoothColors>1000,"path tracing preserves interpolated normals on curved geometry ("+smoothColors+" normal directions)");
   var backdrop=ModelIO.Box("Backdrop",-2,1.7,-.5,4,.1,3,Colors.Red);
   settings.SunIntensity=0;settings.AmbientIntensity=1;
   tracer.UploadScene(new[]{sphere,backdrop},settings);
   var red=Pixels(tracer.Render(camera,160,120,16,8,0,settings,CancellationToken.None,null));
   backdrop.Color=Colors.Blue;tracer.UploadScene(new[]{sphere,backdrop},settings);
   var blue=Pixels(tracer.Render(camera,160,120,16,8,0,settings,CancellationToken.None,null));
   int transmitted=0;
   for(int y=50;y<70;y++)for(int x=70;x<90;x++) {
    int p=(y*160+x)*4;if(red[p+2]>blue[p+2]+15&&blue[p]>red[p]+15)transmitted++;
   }
   Check(transmitted>200,"clear glass transmits the actual scene behind it ("+transmitted+" pixels)");
   var stop=new CancellationTokenSource();bool cancelled=false;
   try{tracer.Render(camera,160,120,32,4,0,settings,stop.Token,p=>stop.Cancel());}catch(OperationCanceledException){cancelled=true;}
   var resumed=tracer.Render(camera,80,60,1,1,1,settings,CancellationToken.None,null);
   Check(cancelled&&resumed.PixelWidth==80,"cancelling path tracing releases GPU bindings and allows another render");
  }
 }
 static void Check(bool pass,string message) {
  if(!pass)throw new Exception(message);
  Console.WriteLine("PASS: "+message);
 }
 static int Counter(GpuRenderViewport view,string name) {
  object engine=typeof(GpuRenderViewport).GetField("engine",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(view);
  return (int)engine.GetType().GetProperty(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(engine,null);
 }
 static byte[] Pixels(BitmapSource image) {
  byte[] pixels=new byte[image.PixelWidth*image.PixelHeight*4];
  image.CopyPixels(pixels,image.PixelWidth*4,0);
  return pixels;
 }
 static void Save(BitmapSource image,string path) {
  var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
  using(var f=File.Create(path))png.Save(f);
 }
 static GpuRenderViewport View(IList<Model> models) {
  var view=new GpuRenderViewport(models);
  Check(view.IsGpuAvailable,"Direct3D initialization on "+view.EngineName);
  view.Measure(new Size(256,144));view.Arrange(new Rect(0,0,256,144));
  return view;
 }
 static void CheckReflections(GpuRenderViewport view) {
  var mirror=Model.Profile(new[]{new Point3D(-12,-12,0),new Point3D(12,-12,0),new Point3D(12,12,0),new Point3D(-12,12,0)},"Mirror");
  mirror.Finish="Metal · Chrome";mirror.Color=Colors.White;mirror.TextureSize=12;
  var panel=Model.Profile(new[]{new Point3D(-2,1,1),new Point3D(2,1,1),new Point3D(2,1,3),new Point3D(-2,1,3)},"Panel");
  var cam=new CameraFrame{Target=new Point3D(0,0,.4),Yaw=-90,Pitch=20,Width=12};
  var opts=new RenderSettings{Ground=false,Lighting="Studio",Relief3D=false};
  const int w=320,h=240;
  Point spot=cam.Project(new Point3D(0,1,-2),w,h);
  Func<Color,int,byte[]> frame=(color,bounces)=>{
   panel.Color=color;opts.IndirectBounces=bounces;
   view.UpdateModels(new[]{mirror,panel},opts);
   view.ApplyCameraAndEnvironment(cam,opts);
   return Pixels(view.CaptureGpuFrame(w,h));
  };
  byte[] red=frame(Colors.Red,1),blue=frame(Colors.Blue,1),redOff=frame(Colors.Red,0),blueOff=frame(Colors.Blue,0);
  int colored=0,other=0;
  for(int y=(int)spot.Y-12;y<=(int)spot.Y+12;y++)for(int x=(int)spot.X-13;x<=(int)spot.X+13;x++){
   int p=(y*w+x)*4;
   if(red[p+2]>blue[p+2]+4 && blue[p]>red[p]+4)colored++;
   if(redOff[p+2]!=blueOff[p+2] || redOff[p]!=blueOff[p])other++;
  }
  Check(colored>50 && other==0,"the mirror picks up the actual colour of the panel at its reflected position ("+colored+" pixels)");
 }

 static void CheckWater(GpuRenderViewport view) {
  Func<double,Model> plane=z=>Model.Profile(new[]{new Point3D(-4,-4,z),new Point3D(4,-4,z),new Point3D(4,4,z),new Point3D(-4,4,z)},"Pool");
  var water=plane(0);water.Finish="Water · Pool";water.Color=Surfaces.DefaultColor(water.Finish);water.TextureSize=3;
  var cam=new CameraFrame{Target=new Point3D(),Yaw=-90,Pitch=78,Width=5};
  var opt=new RenderSettings{Ground=false,Relief3D=false,Lighting="Studio",Denoise=false,Bloom=0};
  Func<double,double> ratio=depth=>{
   var bottom=plane(-depth);bottom.Color=Color.FromRgb(230,200,155);
   view.UpdateModels(new[]{water,bottom},opt);view.ApplyCameraAndEnvironment(cam,opt);
   byte[] px=Pixels(view.CaptureGpuFrame(128,96));double r=0,g=0;
   for(int y=28;y<68;y++)for(int x=44;x<84;x++){int p=(y*128+x)*4;r+=px[p+2];g+=px[p+1];}
   return r/g;
  };
  double shallow=ratio(.12),deep=ratio(2.5);
  Check(deep<shallow*.94,string.Format("water changes transmission with floor depth (red/green {0:F2} to {1:F2})",shallow,deep));
 }

 static T Field<T>(object target,string name) {
  return (T)target.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(target);
 }
 static void CheckWorkspace() {
  var scene=new Scene();
  scene.Items.Add(ModelIO.Box("Pick target",-2,-2,0,4,4,2,Colors.Gray));
  var workspace=new Workspace(scene){Width=540,Height=320};
  workspace.Measure(new Size(540,320));workspace.Arrange(new Rect(0,0,540,320));
  workspace.Fit();workspace.SetGpuLive(true);
  var live=Field<GpuRenderViewport>(workspace,"liveGpuView");
  try {
   if(!live.IsHardwareGpu)return;
   var center=new Point(270,160);
   Check(workspace.GpuLive && workspace.HitSurface(center)!=null,"a face remains pickable in the GPU modeling view");
   int uploads=Counter(live,"GeometryUploads");
   workspace.ZoomAt(center,.86);
   Check(Counter(live,"GeometryUploads")==uploads && live.StepProgressive(),"zooming in the editor refines the existing GPU scene");
  } finally {workspace.SetGpuLive(false);live.Dispose();}
 }
 static void CheckStudioWindow(List<Model> models,CameraFrame camera) {
  var window=new OutputWindow(null,models,camera);
  var view=Field<GpuRenderViewport>(window,"gpuView");
  try{
   var content=(FrameworkElement)window.Content;
   content.Measure(new Size(1100,700));content.Arrange(new Rect(0,0,1100,700));
   window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
   Field<ComboBox>(window,"resolution").SelectedItem=960;
   var submit=Field<Button>(window,"renderRayBtn");
   var frame=new DispatcherFrame();
   var context=new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher);
   var previous=SynchronizationContext.Current;SynchronizationContext.SetSynchronizationContext(context);
   var deadline=DateTime.UtcNow.AddSeconds(40);
   var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(25)};
   timer.Tick+=(s,e)=>{if(!Field<bool>(window,"busy")||DateTime.UtcNow>=deadline)frame.Continue=false;};
   try {
    submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));timer.Start();Dispatcher.PushFrame(frame);
   }finally{timer.Stop();SynchronizationContext.SetSynchronizationContext(previous);}
   var final=Field<BitmapSource>(window,"bitmap");
   Check(final!=null && final.PixelWidth==960 && Field<Image>(window,"raytraceOverlay").Visibility==Visibility.Visible,
    "the render studio button displays the completed 960px image");
   frame=new DispatcherFrame();deadline=DateTime.UtcNow.AddSeconds(40);
   SynchronizationContext.SetSynchronizationContext(context);
   try{
    Field<Button>(window,"renderPathBtn").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    timer.Start();Dispatcher.PushFrame(frame);
   }finally{timer.Stop();SynchronizationContext.SetSynchronizationContext(previous);}
   Check(Field<BitmapSource>(window,"bitmap").PixelWidth==960&&Field<TextBlock>(window,"status").Text.StartsWith("Path Traced Render complete"),
    "the path traced render button completes through the studio window");
  } finally {window.Close();view.Dispose();}
 }

 [STAThread] static int Main(string[] args) {
  try {
   string root=args[0], output=Path.Combine(root,"validation-output");
   string productFile=File.ReadAllText(Path.Combine(root,"pro-examples","product-studio.cadsketch"));
   var product=ModelIO.Decode(productFile);
   var study=ModelIO.Decode(File.ReadAllText(Path.Combine(root,"examples","material-studio.cadsketch")));
   Check(product.Count==5 && product.Single(m=>m.Name=="Gold accent ring").Finish=="Gold","the supplied product file opens with all five materials");
   var legacy=ModelIO.Decode(productFile.Replace(";Gold;",";Metal · Gold;"));
   Check(legacy.Single(m=>m.Name=="Gold accent ring").Finish=="Gold","the older gold material name opens in the same scene");
   Check(study.Count==6 && study.Any(m=>m.Finish=="Wood · Oak") && study.Any(m=>m.Finish=="Glass · Smoked"),"the vase material study opens");
   foreach(string finish in new[]{"Wood · Oak","Tile · Polished Slate","Stone · Rough Rock"}){
    var color=Surfaces.DefaultColor(finish);
    var photo=Surfaces.Texture(finish,color);
    double[] heights=Enumerable.Range(0,80).Select(i=>Surfaces.Height(finish,i*.137,i*.051)).ToArray();
    Check(photo.PixelWidth==1024 && heights.Max()-heights.Min()>.06,string.Format("{0} loads its color and displacement maps ({1}px, height {2:F3}..{3:F3})",finish,photo.PixelWidth,heights.Min(),heights.Max()));
   }
   string original=ModelIO.Encode(product);
   var camera=new CameraFrame{Target=new Point3D(0,0,2),Yaw=-58,Pitch=24,Width=23};
   var settings=new RenderSettings {Lighting="Studio",GroundStyle="Studio",SunIntensity=.90,AmbientIntensity=.80};
   using(var view=View(product)) {
    view.ApplyCameraAndEnvironment(camera,settings);
    int uploads=Counter(view,"GeometryUploads");
    camera.Yaw+=2;view.ApplyCameraAndEnvironment(camera,settings,true);
    Check(view.StepProgressive(),"navigation refines again at rest");
    settings.EmissiveStrength=2;view.ApplyCameraAndEnvironment(camera,settings);
    view.CaptureGpuFrame(220,128);
    int transfers=Counter(view,"FrameReadbacks");
    var frame=view.CaptureGpuUltraFrame(320,180,8,settings,CancellationToken.None,null);
    Check(Counter(view,"GeometryUploads")==uploads,"camera, lamp strength and output resolution reuse the uploaded scene");
    Check(Counter(view,"FrameReadbacks")==transfers+1,"eight samples, denoise and bloom need one image readback");
    Check(Pixels(frame).Where((p,i)=>i%4==2).Distinct().Count()>70,"the completed GPU render contains a shaded image");
    var stop=new CancellationTokenSource();bool cancelled=false;
    try {view.CaptureGpuUltraFrame(320,180,16,settings,stop.Token,p=>stop.Cancel());}
    catch(OperationCanceledException){cancelled=true;}
    Check(cancelled && view.StepProgressive(),"cancelling a render restores a usable live preview");
    settings.Relief3D=false;view.ApplyCameraAndEnvironment(camera,settings);
    Check(Counter(view,"GeometryUploads")==uploads+1,"changing relief rebuilds the uploaded mesh");
    var glass=product.Single(m=>m.Name=="Glass sphere");
    var glassCamera=new CameraFrame{Target=CadSketch.Geometry.Center(glass.Bounds()),Yaw=-55,Pitch=20,Width=5};
    var alpha=new RenderSettings{Transparent=true,Ground=false,Lighting="Studio"};
    view.UpdateModels(new[]{glass},alpha);view.ApplyCameraAndEnvironment(glassCamera,alpha);
    byte[] pixels=Pixels(view.CaptureGpuUltraFrame(160,100,6,alpha,CancellationToken.None,null));
    int clear=0,translucent=0;
    for(int p=0;p<pixels.Length;p+=4){
     if(pixels[p+3]==0 && pixels[p]+pixels[p+1]+pixels[p+2]==0)clear++;
     if(pixels[p+3]>15 && pixels[p+3]<190 && pixels[p]+pixels[p+1]+pixels[p+2]>40)translucent++;
    }
    Check(clear>1000 && translucent>100,"glass exports with partial coverage and a clean transparent background");
    CheckReflections(view);
    CheckWater(view);
    Check(ModelIO.Encode(product)==original,"rendering leaves the supplied CAD model intact");
    if(args.Length>1 && args[1]=="-Images") {
     Directory.CreateDirectory(output);
     settings.Relief3D=true;settings.EmissiveStrength=1;camera.Yaw=-63;camera.Width=20;
     view.UpdateModels(product,settings);view.ApplyCameraAndEnvironment(camera,settings);
     Save(view.CaptureGpuUltraFrame(1280,720,48,settings,CancellationToken.None,null),Path.Combine(output,"product-studio-gpu.png"));
     camera=new CameraFrame{Target=new Point3D(0,0,1.65),Yaw=-73,Pitch=21,Width=16.5};
     view.UpdateModels(study,settings);view.ApplyCameraAndEnvironment(camera,settings);
     Save(view.CaptureGpuUltraFrame(1280,720,48,settings,CancellationToken.None,null),Path.Combine(output,"material-studio-gpu.png"));
    }
   }
   CheckStudioWindow(product,camera);
   CheckWorkspace();
   CheckPathTracer();
   return 0;
  } catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
 }
}
