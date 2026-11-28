using System;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using CadSketch;

class MaterialRenderVerify {
 static int failures;
 static void Check(bool ok,string message){Console.WriteLine((ok?"PASS: ":"FAIL: ")+message);if(!ok)failures++;}
 static int CountPointLights(Model3D node){if(node is PointLight)return 1;Model3DGroup group=node as Model3DGroup;return group==null?0:group.Children.Cast<Model3D>().Sum(child=>CountPointLights(child));}
 static System.Windows.Controls.Button FindButton(System.Windows.DependencyObject node,string label){
  var button=node as System.Windows.Controls.Button;if(button!=null&&object.Equals(button.Content,label))return button;
  foreach(object child in System.Windows.LogicalTreeHelper.GetChildren(node)){var obj=child as System.Windows.DependencyObject;if(obj==null)continue;var found=FindButton(obj,label);if(found!=null)return found;}return null;
 }
 static byte[] Png(Color color){var bitmap=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{color.B,color.G,color.R,255},4);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var stream=new MemoryStream()){encoder.Save(stream);return stream.ToArray();}}
 static int Diff(Color a,Color b){return Math.Max(Math.Abs(a.R-b.R),Math.Max(Math.Abs(a.G-b.G),Math.Abs(a.B-b.B)));}
 [STAThread] static int Main(){
  foreach(string finish in Surfaces.Names.Where(n=>n.StartsWith("Tile")||NaturalMaterials.Supports(n)||ExtraMaterialTextures.Supports(n)||n=="Grass")){
   Color baseColor=Surfaces.DefaultColor(finish);int delta=0;double heightDelta=0;
   for(int i=0;i<251;i++){
    double t=(i+.37)/251.0,e=1e-7;
    delta=Math.Max(delta,Math.Max(Diff(Surfaces.Texel(finish,baseColor,e,t),Surfaces.Texel(finish,baseColor,1-e,t)),Diff(Surfaces.Texel(finish,baseColor,t,e),Surfaces.Texel(finish,baseColor,t,1-e))));
    heightDelta=Math.Max(heightDelta,Math.Max(Math.Abs(Surfaces.Height(finish,e,t)-Surfaces.Height(finish,1-e,t)),Math.Abs(Surfaces.Height(finish,t,e)-Surfaces.Height(finish,t,1-e))));
   }
   Check(delta<=3&&heightDelta<.04,finish+" repeats seamlessly at both borders (color "+delta+", height "+heightDelta.ToString("0.000")+")");
  }
  Check(Enumerable.Range(0,100).Select(i=>GrassMaterial.Texel(Surfaces.DefaultColor("Grass"),i*.013,i*.021)).Distinct().Count()>50,"embedded grass image supplies varied photographic texture samples");
  var grassCamera=new CameraFrame{Target=new Point3D(0,0,0),Yaw=0,Pitch=85,Width=4};
  byte[] grassRender=Renderer.Render(new Model[0],grassCamera,32,24,1,System.Threading.CancellationToken.None,null,new RenderSettings{GroundStyle="Grass",Ground=true,Denoise=false,IndirectBounces=0,Bloom=0});
  long grassGreen=0,grassRed=0;for(int i=0;i<grassRender.Length;i+=4){grassGreen+=grassRender[i+1];grassRed+=grassRender[i+2];}
  Check(grassGreen>grassRed&&Enumerable.Range(0,32*24).Select(i=>grassRender[i*4]+256*grassRender[i*4+1]+65536*grassRender[i*4+2]).Distinct().Count()>50,"CPU grass ground renders the embedded textured lawn");
  Model box=ModelIO.Box("Materials",0,0,0,10,10,10,Colors.Gray);box.FaceFinishes[1]="Glass";box.FaceColors[1]=Colors.CornflowerBlue;box.FaceColors[2]=Colors.Red;
  foreach(string finish in Surfaces.Names.Where(n=>n.StartsWith("Tile"))){
   Model sample=box.Copy();sample.Finish=finish;sample.Color=Surfaces.DefaultColor(finish);
   Check(ModelIO.Decode(ModelIO.Encode(new[]{sample}))[0].Finish==finish,finish+" is saved and reopened");
  }
  foreach(string finish in Surfaces.Names.Where(n=>n.Contains(" · "))){
   Model sample=box.Copy();sample.Finish=finish;sample.Color=Surfaces.DefaultColor(finish);
   Check(ModelIO.Decode(ModelIO.Encode(new[]{sample}))[0].Finish==finish,finish+" preset persists in the project");
  }
  Model renderedTile=box.Copy();renderedTile.Finish="Tile · Terrazzo";renderedTile.Color=Surfaces.DefaultColor(renderedTile.Finish);renderedTile.ClearFaceMaterials();renderedTile.TextureSize=8;
  var frame=new CameraFrame{Target=new Point3D(5,5,5),Yaw=-55,Pitch=35,Width=18};
  byte[] tileRender=Renderer.Render(new[]{renderedTile},frame,48,36,1,System.Threading.CancellationToken.None,null,new RenderSettings{Denoise=false,IndirectBounces=0,Bloom=0});
  Check(tileRender.Length==48*36*4&&Enumerable.Range(0,48*36).Select(i=>tileRender[i*4]+256*tileRender[i*4+1]+65536*tileRender[i*4+2]).Distinct().Count()>50,"the CPU renderer produces a varied image using the new tile material");
  string saved=ModelIO.Encode(new[]{box});Model restored=ModelIO.Decode(saved)[0];
  Check(restored.GetFaceFinish(1)=="Glass"&&restored.GetFaceColor(1)==Colors.CornflowerBlue&&restored.GetFaceColor(2)==Colors.Red,"face finishes and independent colors survive save and load");
  Check(ModelIO.Encode(new[]{restored})==saved,"material records round trip deterministically");
  Check(ModelIO.Decode(ModelIO.EncodeV4(new[]{box}))[0].IsClosed(),"version 4 models still open");
  string temp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);
  try{
   string a=Path.Combine(temp,"a"),b=Path.Combine(temp,"b");Directory.CreateDirectory(a);Directory.CreateDirectory(b);string fileA=Path.Combine(a,"same.png"),fileB=Path.Combine(b,"same.png");
   File.WriteAllBytes(fileA,Png(Colors.Red));File.WriteAllBytes(fileB,Png(Colors.Blue));string keyA=Surfaces.RegisterCustomTexture(fileA),keyB=Surfaces.RegisterCustomTexture(fileB);
   Check(keyA!=keyB,"different images with the same filename have distinct material IDs");
   box.Finish=keyA;box.FaceFinishes[1]=keyB;saved=ModelIO.Encode(new[]{box});
   Surfaces.RegisterCustomTextureData(keyA,Png(Colors.Green));Surfaces.RegisterCustomTextureData(keyB,Png(Colors.Green));
   restored=ModelIO.Decode(saved)[0];Color red=Surfaces.Texel(restored.Finish,Colors.White,0,0),blue=Surfaces.Texel(restored.GetFaceFinish(1),Colors.White,0,0);
   Check(red.R>200&&red.B<30&&blue.B>200&&blue.R<30,"embedded object and face images restore their pixels independently");
   string obj=Path.Combine(temp,"scene.obj");MeshExport.Obj(obj,new[]{restored});
   string[] objLines=File.ReadAllLines(obj),mtlLines=File.ReadAllLines(Path.Combine(temp,"scene.mtl"));
   string active=null;var faceMaterials=new System.Collections.Generic.List<string>();
   foreach(string line in objLines){if(line.StartsWith("usemtl "))active=line.Substring(7);else if(line.StartsWith("f "))faceMaterials.Add(active);}
   Check(faceMaterials.Count==restored.Faces.Count&&faceMaterials[0]!=faceMaterials[1]&&faceMaterials[0]!=faceMaterials[2],"OBJ assigns each face its actual finish and color");
   Check(faceMaterials.All(name=>mtlLines.Contains("newmtl "+name)),"OBJ face assignments refer to defined MTL materials");
   string[] maps=mtlLines.Where(line=>line.StartsWith("map_Kd ")).Select(line=>line.Substring(7)).ToArray();
   Check(maps.Length>=2&&maps.All(map=>File.Exists(Path.Combine(temp,map.Replace('/',Path.DirectorySeparatorChar)))),"OBJ material images are written beside the export");
   Model waterExport=box.Copy();waterExport.Finish="Water · Pool";waterExport.ClearFaceMaterials();
   Model lampExport=box.Copy();lampExport.Finish="Emissive · Warm LED";lampExport.Color=Surfaces.DefaultColor(lampExport.Finish);lampExport.ClearFaceMaterials();
   string extraObj=Path.Combine(temp,"extra.obj");MeshExport.Obj(extraObj,new[]{waterExport,lampExport});string extraMtl=File.ReadAllText(Path.Combine(temp,"extra.mtl"));
   Check(extraMtl.Contains("Ni 1.333")&&extraMtl.Contains("Ke "),"OBJ export identifies water refraction and emissive materials");
   bool rejected=false;try{ModelIO.Decode(saved.Replace("FM;1;","FM;999;"));}catch{rejected=true;}Check(rejected,"invalid face material references are rejected");
  }finally{Directory.Delete(temp,true);}
  Model plane=Model.Profile(new[]{new Point3D(0,0,0),new Point3D(10,0,0),new Point3D(10,10,0),new Point3D(0,10,0)},"Pane");plane.Finish="Paint";plane.FaceFinishes[0]="Glass";
  var world=new RenderWorld(new[]{plane});double light=world.Visibility(new Point3D(5,5,5),new Vector3D(0,0,-1),10);
  Check(light>0&&light<1,"a glass face on an opaque object transmits shadow rays");
  plane.Finish="Glass";plane.FaceFinishes[0]="Paint";world=new RenderWorld(new[]{plane});
  Check(world.Visibility(new Point3D(5,5,5),new Vector3D(0,0,-1),10)==0,"an opaque face on a glass object blocks shadow rays");
  plane.Finish="Paint";plane.FaceFinishes[0]="Glass · Smoked";world=new RenderWorld(new[]{plane});
  Check(world.Visibility(new Point3D(5,5,5),new Vector3D(0,0,-1),10)>0,"smoked glass transmits shadow rays");
  plane.FaceFinishes[0]="Water · Pool";world=new RenderWorld(new[]{plane});
  Check(world.Visibility(new Point3D(5,5,5),new Vector3D(0,0,-1),10)>0,"pool water transmits shadow rays");
  Model lamp=Model.Profile(new[]{new Point3D(-1,-1,3),new Point3D(1,-1,3),new Point3D(1,1,3),new Point3D(-1,1,3)},"Lamp");
  lamp.Finish="Paint";lamp.FaceFinishes[0]="Emissive · Warm LED";lamp.FaceColors[0]=Surfaces.DefaultColor(lamp.FaceFinishes[0]);
  var opts=new RenderSettings{Ground=false,EmissiveStrength=1};world=new RenderWorld(new[]{lamp},opts);
  var point=new Point3D(0,0,0);var normal=new Vector3D(0,0,1);var white=new Rgb(.8,.8,.8);
  Rgb lit=world.EmissiveDirect(point,normal,normal,white,false,.5,new Random(42));
  Check(world.EmissiveTriangleCount==2&&lit.R>0&&lit.G>0&&lit.B>0,"an emissive face illuminates nearby surfaces");
  Model blocker=Model.Profile(new[]{new Point3D(-2,-2,1.5),new Point3D(2,-2,1.5),new Point3D(2,2,1.5),new Point3D(-2,2,1.5)},"Blocker");
  world=new RenderWorld(new[]{lamp,blocker},opts);Rgb blocked=world.EmissiveDirect(point,normal,normal,white,false,.5,new Random(42));
  Check(blocked.R==0&&blocked.G==0&&blocked.B==0,"opaque geometry blocks light from emissive surfaces");
  opts.EmissiveStrength=0;world=new RenderWorld(new[]{lamp},opts);Rgb disabled=world.EmissiveDirect(point,normal,normal,white,false,.5,new Random(42));
  Check(disabled.R==0&&disabled.G==0&&disabled.B==0,"emissive intensity can turn the light off");
  Model receiver=Model.Profile(new[]{new Point3D(-5,-5,0),new Point3D(5,-5,0),new Point3D(5,5,0),new Point3D(-5,5,0)},"Receiver");receiver.Color=Colors.Gray;
  var lightCamera=new CameraFrame{Target=new Point3D(0,0,0),Yaw=0,Pitch=89,Width=1};
  var lightSettings=new RenderSettings{Lighting="Night",Ground=false,Denoise=false,IndirectBounces=0,Bloom=0,EmissiveStrength=0};
  byte[] off=Renderer.Render(new[]{receiver,lamp},lightCamera,24,24,8,System.Threading.CancellationToken.None,null,lightSettings);
  lightSettings.EmissiveStrength=2;
  byte[] on=Renderer.Render(new[]{receiver,lamp},lightCamera,24,24,8,System.Threading.CancellationToken.None,null,lightSettings);
  long offLight=0,onLight=0;for(int i=0;i<off.Length;i+=4){offLight+=off[i]+off[i+1]+off[i+2];onLight+=on[i]+on[i+1]+on[i+2];}
  Check(onLight>offLight*1.03,"CPU raytrace brightens a surface when an out-of-frame emitter is enabled");
  var viewport=new GpuRenderViewport(new[]{receiver,lamp});viewport.Measure(new System.Windows.Size(128,96));viewport.Arrange(new System.Windows.Rect(0,0,128,96));viewport.UpdateLayout();
  lightSettings.EmissiveStrength=0;viewport.ApplyCameraAndEnvironment(lightCamera,lightSettings);BitmapSource previewOff=viewport.CaptureGpuFrame(128,96);byte[] pOff=new byte[128*96*4];previewOff.CopyPixels(pOff,128*4,0);
  Check(viewport.PreviewEmitterCount==0,"preview light turns off at zero intensity");
  lightSettings.EmissiveStrength=2;viewport.ApplyCameraAndEnvironment(lightCamera,lightSettings);BitmapSource previewOn=viewport.CaptureGpuFrame(128,96);byte[] pOn=new byte[128*96*4];previewOn.CopyPixels(pOn,128*4,0);
  Check(viewport.PreviewEmitterCount==1,"an emissive surface creates a preview light");
  long previewDark=0,previewLit=0;for(int i=0;i<pOff.Length;i+=4){previewDark+=pOff[i]+pOff[i+1]+pOff[i+2];previewLit+=pOn[i]+pOn[i+1]+pOn[i+2];}
  Check(previewLit>previewDark,"interactive preview visibly brightens the receiving surface");
  var scene=new Scene();scene.Items.Add(receiver);scene.Items.Add(lamp);var workspace=new Workspace(scene){Width=400,Height=300};workspace.Measure(new System.Windows.Size(400,300));workspace.Arrange(new System.Windows.Rect(0,0,400,300));workspace.Rebuild();
  int viewportLights=workspace.View.Children.OfType<ModelVisual3D>().Sum(v=>CountPointLights(v.Content));
  Check(viewportLights==1,"the modeling workspace contains an active light for an emissive face");
  int previousCount=scene.Items.Count;workspace.AddAreaLight("Emissive · Cool LED");
  Check(scene.Items.Count==previousCount+1&&workspace.Selected==previousCount&&scene.Items.Last().Finish=="Emissive · Cool LED","one-click area light is created and selected for positioning");
  Check(ModelIO.Decode(ModelIO.Encode(scene.Items)).Last().Finish=="Emissive · Cool LED","the created light survives save and reload");
  scene.Undo();Check(scene.Items.Count==previousCount,"adding a light is undoable");scene.Redo();Check(scene.Items.Count==previousCount+1,"adding a light is redoable");
  var editor=new MainWindow();var warmButton=FindButton(editor,"+ Warm light");
  Check(warmButton!=null,"the warm-light button exists in the actual editor");
  if(warmButton!=null){warmButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));Check(editor.Document.Items.Count==1&&editor.Document.Items[0].Finish=="Emissive · Warm LED"&&editor.Workspace.Tool=="Move","clicking the editor button creates a warm light and activates Move");}
  lamp.Visible=false;world=new RenderWorld(new[]{lamp});Check(world.EmissiveTriangleCount==0,"hidden objects do not emit light");
  return failures==0?0:1;
 }
}
