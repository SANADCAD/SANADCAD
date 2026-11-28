using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using CadSketch;
class PrecisionVerify {
 static int count;
 static void Check(bool value,string message){if(!value)throw new Exception("FAIL: "+message);count++;Console.WriteLine("PASS: "+message);}
 static void Near(double a,double b,double tolerance,string message){Check(Math.Abs(a-b)<tolerance,message+" ("+a.ToString("0.######")+")");}
 static Workspace View(Model m,string view){Scene s=new Scene();s.Items.Add(m);Workspace w=new Workspace(s){Width=900,Height=600,Studio=false};w.Measure(new Size(900,600));w.Arrange(new Rect(0,0,900,600));w.SetView(view);w.Fit();s.Changed=w.Refresh;return w;}
 static Model Square(double size){return Model.Profile(new[]{new Point3D(),new Point3D(size,0,0),new Point3D(size,size,0),new Point3D(0,size,0)},"Profile");}
 static void Finish(Workspace w,Point p){typeof(Workspace).GetMethod("FinishOperationPointer",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(w,new object[]{p});}
 static void Invoke(Workspace w,string method,Point p){typeof(Workspace).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(w,new object[]{p});}
 [STAThread] static void Main(){try{
  foreach(double size in new[]{.01,10.0,10000.0})foreach(string view in new[]{"Perspective","Iso","Front","Top","Right"}){
   Workspace w=View(Square(size),view);w.SetTool("PushPull");Point3D anchor=new Point3D(size*.4,size*.4,0);Point start=w.Project(anchor);w.BeginPushPull(new Pick{Object=0,Face=0,Point=anchor},start);
   bool alongView=Math.Abs(Vector3D.DotProduct(w.Frame.Radial,new Vector3D(0,0,1)))>.99;
   Point end=alongView?start-new Vector(0,60):w.Project(anchor+new Vector3D(0,0,size*.25));double wanted=alongView?60/w.PixelsPerUnit:size*.25;
   Near(w.PushPullDistance(end),wanted,Math.Max(1e-7,wanted*1e-6),"Push/Pull tracks the pointer at scale "+size+" in "+view);
   int builds=w.GeometryBuildCount;Finish(w,end);Check(w.Scene.Items[0].IsClosed(),"release commits a closed extrusion in "+view);Near(w.Scene.Items[0].Bounds().SizeZ,wanted,Math.Max(1e-7,wanted*1e-6),"release applies the previewed distance");Check(!w.IsOperating&&!w.IsDraggingOperation,"release ends the operation");
   w.Scene.Undo();Near(w.Scene.Items[0].Bounds().SizeZ,0,1e-8,"one undo restores the flat profile");
  }
  Workspace zoom=View(ModelIO.Box("Box",0,0,0,10,8,5,Colors.LightGray),"Perspective");Point3D surface=new Point3D(4,3,5);Point pixel=zoom.Project(surface);int before=zoom.GeometryBuildCount;zoom.ZoomAt(pixel,.6);Near((zoom.Project(surface)-pixel).Length,0,1e-6,"perspective zoom preserves the exact surface under the pointer");Check(zoom.GeometryBuildCount==before,"zoom does not rebuild model geometry");
  zoom.SetView("Top");surface=new Point3D(2,3,5);pixel=zoom.Project(surface);before=zoom.GeometryBuildCount;zoom.ZoomAt(pixel,1.7);Near((zoom.Project(surface)-pixel).Length,0,1e-6,"orthographic zoom preserves the cursor anchor");Check(zoom.GeometryBuildCount==before,"orthographic zoom also retains geometry");
  zoom.SetTool("PushPull");zoom.PreviewHover(zoom.Project(new Point3D(3,3,5)));Check(zoom.HoveredObject==0&&zoom.HoveredFace>=0,"hover immediately identifies a face");zoom.PreviewHover(new Point(-20,-20));Check(zoom.HoveredObject<0,"leaving the model clears face feedback");Check(zoom.GeometryBuildCount==before,"hover never rebuilds the scene");
  zoom.PreviewHover(zoom.Project(new Point3D(4,3,5)));Pick pick=zoom.HitSurface(zoom.Project(new Point3D(4,3,5)));zoom.BeginPushPull(pick,zoom.Project(pick.Point));Finish(zoom,zoom.Project(pick.Point));Check(zoom.IsOperating&&!zoom.IsDraggingOperation,"a short click retains click-move-click mode");zoom.Cancel();Check(!zoom.IsOperating,"Escape cancellation ends the click preview");Near(zoom.Scene.Items[0].Bounds().SizeZ,5,1e-8,"cancel leaves the document unchanged");
  foreach(string shape in new[]{"Rectangle","Square","Circle","Ellipse","RoundedRect","Polygon"}){
   Workspace nested=View(Square(20),"Top");nested.SetTool(shape);nested.WorldCursor=new Point3D(5,5,0);Check(nested.Numeric(shape=="Rectangle"||shape=="Ellipse"?"3,2":shape=="RoundedRect"?"3,2,0.3":shape=="Polygon"?"2,6":"2"),shape+" numeric profile accepted");Check(nested.Scene.Items.Count==1&&nested.Scene.Items[0].RegionCount==2,shape+" inside a face creates independent surface regions");Near(nested.Scene.Items[0].Faces.Select((f,i)=>nested.Scene.Items[0].FaceArea(i)).Sum(),400,1e-5,"nested "+shape+" preserves total area");nested.SetTool("PushPull");nested.Numeric("3");Check(nested.Scene.Items.Count==2&&nested.Scene.Items.Last().IsClosed(),"nested "+shape+" region extrudes independently as a closed solid");nested.Scene.Undo();Check(nested.Scene.Items.Count==1&&nested.Scene.Items[0].RegionCount==2,"nested extrusion undoes in one step");nested.Scene.Undo();Check(nested.Scene.Items[0].RegionCount==1,"drawing the nested profile undoes in one step");
  }
  Workspace box=View(ModelIO.Box("Pocket",0,0,0,20,20,5,Colors.LightGray),"Top");box.SetTool("Rectangle");box.WorldCursor=new Point3D(5,5,5);box.Numeric("4,3");Check(box.Scene.Items.Count==1&&box.Scene.Items[0].IsClosed(),"drawing on a solid preserves mesh closure");box.SetTool("PushPull");box.Numeric("-2");Check(box.Scene.Items[0].IsClosed(),"a nested rectangle makes a closed recessed pocket");Check(box.Scene.Items[0].Vertices.Any(v=>Math.Abs(v.Z-3)<1e-6),"pocket uses the exact numeric depth");
  Workspace revision=View(Square(20),"Top");revision.SetTool("Rectangle");revision.WorldCursor=new Point3D(5,5,0);revision.Numeric("3,2");revision.Numeric("4,3");Check(revision.Scene.Items.Count==1&&revision.Scene.Items[0].RegionCount==2,"retyping dimensions revises the nested region without stacking boundaries");Near(revision.Scene.Items[0].RegionArea(revision.Face),12,1e-6,"revised nested dimensions are exact");revision.Scene.Undo();Near(revision.Scene.Items[0].Faces.Select((f,i)=>revision.Scene.Items[0].RegionArea(i)).Min(),6,1e-6,"one undo restores the previous nested dimensions");
  Workspace cancel=View(Square(10),"Iso");cancel.SetTool("PushPull");Point3D ca=new Point3D(5,5,0);cancel.BeginPushPull(new Pick{Object=0,Face=0,Point=ca},cancel.Project(ca));Invoke(cancel,"UpdatePull",cancel.Project(ca+new Vector3D(0,0,2)));Check(cancel.View.Children.Count==2&&((ModelVisual3D)cancel.View.Children[1]).Content!=null,"dragging shows a shaded 3D extrusion preview");cancel.Cancel();Check(((ModelVisual3D)cancel.View.Children[1]).Content==null,"cancel removes the shaded preview");Near(cancel.Scene.Items[0].Bounds().SizeZ,0,1e-8,"preview never mutates the document");
  Workspace negative=View(Square(10),"Iso");negative.SetTool("PushPull");negative.BeginPushPull(new Pick{Object=0,Face=0,Point=ca},negative.Project(ca));Finish(negative,negative.Project(ca-new Vector3D(0,0,2)));Near(negative.Scene.Items[0].Bounds().Z,-2,1e-6,"negative drag commits in the correct normal direction");Check(negative.Scene.Items[0].IsClosed(),"negative drag preserves mesh closure");
  Workspace standalone=View(Square(20),"Top");standalone.SetTool("Rectangle");standalone.WorldCursor=new Point3D(25,25,0);standalone.Numeric("4,3");Check(standalone.Scene.Items.Count==2,"a shape outside the surface remains separate");
  Workspace moves=View(Square(5),"Top");moves.SetTool("Move");moves.Select(0,0);Point3D from=new Point3D(1,1,0),to=new Point3D(3,2,0);moves.BeginMoveAt(from,moves.Project(from));Invoke(moves,"BeginOperationPointer",moves.Project(from));Finish(moves,moves.Project(to));Near(moves.Scene.Items[0].Bounds().X,2,1e-6,"Move applies on release");Near(moves.Scene.Items[0].Bounds().Y,1,1e-6,"Move release respects both planar axes");
  Workspace lineView=View(Square(10),"Top");lineView.SetTool("Select");lineView.UpdateLayout();var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(900,600,96,96,PixelFormats.Pbgra32);bitmap.Render(lineView);var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));using(var output=File.Create("validation-output/precision-line-qa.png"))encoder.Save(output);
  Check(Math.Abs(zoom.LineWidth-1)<1e-9,"default CAD edges are one screen pixel wide");
  MainWindow editor=new MainWindow();Check(editor.Title.Contains("Precision 2")||editor.Title=="CadSketch Pro","new build has a distinct identity");Check(editor.Commands.All(c=>!c.Description.Any(ch=>ch>=0x600&&ch<=0x6ff)),"all command descriptions are English");editor.Close();
  Stopwatch timer=Stopwatch.StartNew();for(int i=0;i<200;i++)zoom.PreviewHover(zoom.Project(new Point3D(2+(i%4),3,5)));timer.Stop();Console.WriteLine("TIMING: 200 cached hover updates: "+timer.ElapsedMilliseconds+" ms");
  Console.WriteLine("SUCCESS: "+count+" precision interaction checks passed.");
 }catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}}
}
