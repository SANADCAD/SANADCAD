using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using CadSketch;
class SelectionVerify {
 static int count;
 static void Check(bool ok,string label){if(!ok)throw new Exception("FAIL: "+label);count++;Console.WriteLine("PASS: "+label);}
 static Workspace View(params Model[] models){Scene scene=new Scene();scene.Items.AddRange(models);Workspace w=new Workspace(scene){Width=900,Height=600,Studio=false};w.Measure(new Size(900,600));w.Arrange(new Rect(0,0,900,600));w.SetView("Top");w.Fit();w.Rebuild();w.UpdateLayout();scene.Changed=w.Refresh;return w;}
 static Model Rect(double x){return Model.Profile(new[]{new Point3D(x,0,0),new Point3D(x+100,0,0),new Point3D(x+100,100,0),new Point3D(x,100,0)},"Rectangle");}
 static Pick Edge(int obj,int a,int b){return new Pick{Object=obj,EdgeA=a,EdgeB=b};}
 static void Capture(FrameworkElement element,string path){element.UpdateLayout();RenderTargetBitmap bitmap=new RenderTargetBitmap((int)element.ActualWidth,(int)element.ActualHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(element);PngBitmapEncoder png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using(FileStream file=File.Create(path))png.Save(file);}
 [STAThread]static void Main(){
  Model rectangle=Rect(0),other=Rect(150);Workspace w=View(rectangle,other);
  Pick edge=w.HitSelection(w.Project(new Point3D(50,0,0)));
  Check(edge!=null&&edge.Object==0&&edge.Face==-1&&edge.EdgeA==0&&edge.EdgeB==1,"picking a rectangle border selects exactly one edge before its face");
  w.SelectPick(edge,ModifierKeys.None);Check(w.SelectionCount==1&&w.Selection[0].IsEdge&&w.Face==-1,"single edge selection does not select the whole face");
  Pick face=w.HitSelection(w.Project(new Point3D(50,50,0)));Check(face!=null&&face.Face==0&&face.EdgeA==-1,"picking a rectangle interior selects its face");
  w.SelectPick(face,ModifierKeys.None);w.SelectPick(new Pick{Object=1,Face=0},ModifierKeys.Control);Check(w.SelectionCount==2&&w.Selection.All(c=>c.Face==0),"Ctrl adds a second face on another object");
  w.SelectPick(face,ModifierKeys.Control);Check(w.SelectionCount==2,"Ctrl does not duplicate an existing selection");
  w.SelectPick(face,ModifierKeys.Shift);Check(w.SelectionCount==1&&w.Selected==1,"Shift removes an already selected face");
  w.SelectPick(face,ModifierKeys.Shift);Check(w.SelectionCount==2,"Shift adds an unselected face");
  w.SelectPick(face,ModifierKeys.Control|ModifierKeys.Shift);Check(w.SelectionCount==1,"Ctrl+Shift subtracts a face");
  w.SelectPick(null,ModifierKeys.Control);Check(w.SelectionCount==1,"modified empty click preserves selection");
  w.SelectPick(null,ModifierKeys.None);Check(w.SelectionCount==0&&w.Selected==-1,"empty click clears selection");
  w.SelectPick(Edge(0,0,1),ModifierKeys.None);w.SelectPick(Edge(0,1,0),ModifierKeys.Control);Check(w.SelectionCount==1,"edge direction does not create duplicate selections");
  w.SelectPick(Edge(0,1,2),ModifierKeys.Control);Check(w.SelectionCount==2&&w.Selection.All(c=>c.IsEdge),"multiple separate edges of one rectangle can be selected");
  w.Select(0,-1);Check(w.SelectionCount==1&&w.Selection[0].IsObject,"outliner selection still selects a complete object");
  w.SelectPick(face,ModifierKeys.Control);Check(w.SelectionCount==1&&w.Selection[0].Face==0,"component selection replaces a redundant whole-object selection");
  Point p=w.Project(new Point3D(0,0,0)),q=w.Project(new Point3D(100,100,0));Rect window=new Rect(p,q);window.Inflate(2,2);w.SelectWindow(window,false,ModifierKeys.None);Check(w.SelectionCount==5&&w.Selection.Count(c=>c.IsEdge)==4&&w.Selection.Count(c=>c.Face>=0)==1,"left-to-right window selects a fully enclosed face and four edges only");
  Rect tiny=new Rect(w.Project(new Point3D(50,50,0))-new Vector(2,2),new Size(4,4));w.SelectWindow(tiny,false,ModifierKeys.None);Check(w.SelectionCount==0,"enclosing window inside a face does not select the face");w.SelectWindow(tiny,true,ModifierKeys.None);Check(w.SelectionCount==1&&w.Selection[0].Face==0,"right-to-left crossing window selects a face covering the window");
  Point border=w.Project(new Point3D(50,0,0));w.SelectWindow(new Rect(border-new Vector(3,3),new Size(6,6)),true,ModifierKeys.None);Check(w.Selection.Count(c=>c.IsEdge)==1&&w.Selection.Count(c=>c.Face>=0)==1,"crossing window detects an intersecting edge and its face");
  other.Visible=false;w.SelectAll();Check(w.SelectionCount==1,"Select All excludes hidden objects");other.Visible=true;w.SelectAll();Check(w.SelectionCount==2&&w.Selection.All(c=>c.IsObject),"Select All includes every visible object");
  Check(Workspace.EdgeAxis(new Point3D(0,2,5),new Point3D(-10,2,5))=="X","negative X direction remains red");
  Check(Workspace.EdgeAxis(new Point3D(),new Point3D(0,5,0))=="Y","Y direction is green");Check(Workspace.EdgeAxis(new Point3D(),new Point3D(0,0,-5))=="Z","negative Z direction remains blue");
  Check(Workspace.EdgeAxis(new Point3D(),new Point3D(5,3,0))==""&&Workspace.EdgeAxis(new Point3D(),new Point3D())=="","diagonal and zero-length edges have no false axis colour");
  w.SetTool("Rectangle");w.Draft.Add(new Point3D());w.WorldCursor=new Point3D(10,20,0);Check(w.Preview().Count(e=>Workspace.EdgeAxis(e.A,e.B)=="X")==2&&w.Preview().Count(e=>Workspace.EdgeAxis(e.A,e.B)=="Y")==2,"rectangle preview has two red and two green edges");
  w.SetPlane("XZ");w.SetTool("Rectangle");w.Draft.Add(new Point3D());w.WorldCursor=new Point3D(10,0,20);Check(w.Preview().Count(e=>Workspace.EdgeAxis(e.A,e.B)=="X")==2&&w.Preview().Count(e=>Workspace.EdgeAxis(e.A,e.B)=="Z")==2,"vertical rectangle preview has two red and two blue edges");
  Brush fallback=Brushes.Purple;Check(((SolidColorBrush)Workspace.EdgeBrush(new Edge(new Point3D(),new Point3D(0,10,0)),fallback)).Color==Workspace.AxisColor("Y"),"preview brush uses the actual edge direction");
  Check(object.ReferenceEquals(Workspace.EdgeBrush(new Edge(new Point3D(),new Point3D(5,3,0)),fallback),fallback),"non-axis preview retains its inference colour");
  Workspace erased=View(Rect(0));erased.SelectPick(Edge(0,0,1),ModifierKeys.None);erased.Delete();Check(erased.Scene.Items.Count==1&&erased.Scene.Items[0].Faces.Count==0&&erased.Scene.Items[0].Edges().Count==3,"deleting a rectangle edge removes only that edge and opens its face");erased.Scene.Undo();Check(erased.Scene.Items[0].Faces.Count==1&&erased.Scene.Items[0].Edges().Count==4,"undo restores a deleted edge and its face");Check(erased.SelectionCount==0,"undo does not attach stale components to a replacement model");erased.Scene.Redo();Check(erased.Scene.Items[0].Edges().Count==3,"redo restores component deletion");
  Workspace faceDelete=View(Rect(0));faceDelete.Select(0,0);faceDelete.Delete();Check(faceDelete.Scene.Items[0].Faces.Count==0&&faceDelete.Scene.Items[0].Edges().Count==4,"deleting a face keeps all four boundary lines");
  Model wire=new Model{Name="Path"};wire.Vertices.AddRange(new[]{new Point3D(),new Point3D(10,0,0),new Point3D(20,0,0),new Point3D(30,0,0)});wire.Wires.Add(new[]{0,1,2,3});Workspace wireDelete=View(wire);wireDelete.SelectPick(Edge(0,1,2),ModifierKeys.None);wireDelete.Delete();Check(wire.Edges().Count==2&&wire.Wires.Count==2,"deleting one polyline segment retains both remaining segments");
  Workspace solid=View(ModelIO.Box("Box",0,0,0,100,100,100,Colors.Silver));solid.SelectPick(new Pick{Object=0,Face=1},ModifierKeys.None);solid.SelectPick(new Pick{Object=0,Face=2},ModifierKeys.Control);solid.Delete();Check(solid.Scene.Items[0].Faces.Count==4,"deleting two selected faces preserves the other four faces of a solid");solid.Scene.Undo();Check(solid.Scene.Items[0].IsClosed(),"undo restores a closed solid after multi-face deletion");
  solid.SetView("Top");solid.UpdateLayout();Pick visible=solid.HitSelection(solid.Project(new Point3D(50,0,100)));Check(visible!=null&&visible.EdgeA>=0&&solid.Scene.Items[0].Vertices[visible.EdgeA].Z==100,"overlapping top-view borders pick the visible edge instead of the hidden bottom edge");
  Workspace extrude=View(Rect(0));extrude.Select(0,0);extrude.ApplyExtrusion(100);Check(extrude.Selected==0&&extrude.Face==1&&extrude.Selection.Count==1,"Push/Pull preserves the active top face when it replaces a selected model");
  Workspace multiple=View(Rect(0),Rect(150));multiple.SelectAll();multiple.Delete();Check(multiple.Scene.Items.Count==0,"whole-object multi-selection deletes all selected objects");multiple.Scene.Undo();Check(multiple.Scene.Items.Count==2,"multi-object deletion undoes in one step");
  MainWindow editor=new MainWindow();editor.Document.Replace(new List<Model>{Rect(0),Rect(150)});Check(editor.ExecuteShortcut(Key.A,ModifierKeys.Control)&&editor.Workspace.SelectionCount==2,"Ctrl+A executes the registered Select All command");editor.Workspace.ClearSelection();Check(editor.Workspace.SelectionCount==0,"Deselect All clears the selection");
  // Render the real editor with one selected edge and two selected faces.
  editor.Document.Replace(new List<Model>{ModelIO.Box("Axis box",0,0,0,10,8,6,Colors.Beige),ModelIO.Box("Second box",15,0,0,8,8,5,Colors.LightGray)});editor.ExecuteCommand("Select");FrameworkElement root=(FrameworkElement)editor.Content;root.Measure(new Size(1280,800));root.Arrange(new Rect(0,0,1280,800));root.UpdateLayout();editor.Workspace.SetView("Iso");editor.Workspace.SetStyle(false);editor.Workspace.Fit();editor.Workspace.SelectPick(new Pick{Object=0,Face=1},ModifierKeys.None);editor.Workspace.SelectPick(new Pick{Object=1,Face=1},ModifierKeys.Control);editor.Workspace.SelectPick(Edge(0,0,1),ModifierKeys.Control);root.UpdateLayout();Capture(root,"validation-output/selection-interface.png");
  Console.WriteLine("SUCCESS: "+count+" selection and axis checks passed.");
 }
}
