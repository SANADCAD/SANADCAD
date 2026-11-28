using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using CadSketch;
class OutwardPullVerify {
 static int count;
 static void Check(bool value,string message){if(!value)throw new Exception("FAIL: "+message);count++;Console.WriteLine("PASS: "+message);}
 static void Near(double a,double b,string message){Check(Math.Abs(a-b)<1e-6,message+" ("+a.ToString("0.######")+")");}
 static Workspace View(){Scene scene=new Scene();scene.Items.Add(ModelIO.Box("Pull test",0,0,0,10,10,4,Colors.Silver));Workspace view=new Workspace(scene){Width=900,Height=600,Studio=false};view.Measure(new Size(900,600));view.Arrange(new Rect(0,0,900,600));view.SetView("Iso");view.Fit();scene.Changed=view.Refresh;return view;}
 static void Rectangle(Workspace view,string plane,Point3D at,string dimensions){view.SetTool("Rectangle");view.SetPlane(plane);view.WorldCursor=at;view.Numeric(dimensions);}
 static void Pull(Workspace view,Point3D at,double distance){view.SetTool("PushPull");view.Rebuild();view.UpdateLayout();Pick pick=view.HitSurface(view.Project(at));Check(pick!=null,"surface under the pointer is available");view.Select(pick.Object,pick.Face);view.ApplyExtrusion(distance);Model model=view.Scene.Items[view.Selected];Check(model.IsClosed(),"outward drag keeps the mesh closed");Check(MeshHealth.Inspect(model).Printable,"outward drag leaves consistent, nondegenerate faces");}
 [STAThread]static void Main(string[] args){try{
  Workspace top=View();Rectangle(top,"XY",new Point3D(0,0,4),"3,3");top.SetTool("PushPull");top.ApplyExtrusion(1);Pull(top,new Point3D(7,7,4),2);Near(MeshHealth.Volume(top.Scene.Items[0]),591,"the surrounding face can pass the raised corner height");Near(top.Scene.Items[0].Vertices.Max(p=>p.Z),6,"the outer face reaches the requested height");top.Scene.Undo();Near(MeshHealth.Volume(top.Scene.Items[0]),409,"one undo restores the previous height");top.Scene.Redo();Near(MeshHealth.Volume(top.Scene.Items[0]),591,"redo restores the outward extrusion");
  Workspace front=View();Rectangle(front,"XZ",new Point3D(0,0,1),"3,2");front.SetTool("PushPull");front.ApplyExtrusion(.5);Pull(front,new Point3D(7,0,2),2);Near(MeshHealth.Volume(front.Scene.Items[0]),471,"a divided vertical facade can extend past an existing protrusion");Near(front.Scene.Items[0].Vertices.Min(p=>p.Y),-2,"vertical outward movement follows the face normal");Pull(front,new Point3D(7,-2,2),.5);Near(MeshHealth.Volume(front.Scene.Items[0]),488,"the divided facade can be pulled outward again");
  Workspace flush=View();Rectangle(flush,"XY",new Point3D(0,0,4),"3,3");flush.SetTool("PushPull");flush.ApplyExtrusion(1);Pull(flush,new Point3D(7,7,4),1);Near(MeshHealth.Volume(flush.Scene.Items[0]),500,"a raised face can finish exactly flush with its neighbor");Near(flush.Scene.Items[0].RegionArea(flush.Face),91,"a flush cap preserves the edited region for reversing direction");
  Workspace flushFront=View();Rectangle(flushFront,"XZ",new Point3D(0,0,1),"3,2");flushFront.SetTool("PushPull");flushFront.ApplyExtrusion(.5);Pull(flushFront,new Point3D(7,0,2),.5);Near(MeshHealth.Volume(flushFront.Scene.Items[0]),420,"a vertical facade can finish flush with its protrusion");
  Workspace mixed=View();Rectangle(mixed,"XY",new Point3D(0,0,4),"3,3");mixed.SetTool("PushPull");mixed.ApplyExtrusion(.5);Rectangle(mixed,"XZ",new Point3D(0,0,.7),"1.5,2.5");mixed.SetTool("PushPull");mixed.ApplyExtrusion(.6);Pull(mixed,new Point3D(.7,-.6,1.8),1);Pull(mixed,new Point3D(7,0,2),2);Check(MeshHealth.Volume(mixed.Scene.Items[0])>400,"crossing vertical and horizontal edits retain a valid solid");
  Workspace baseBox=View();baseBox.Select(0,1);Model before=baseBox.Scene.Items[0].Copy();bool rejected=false;try{baseBox.ApplyExtrusion(-5);}catch{rejected=true;}Check(rejected,"a pull that destroys the entire solid is still rejected");Near(MeshHealth.Volume(baseBox.Scene.Items[0]),MeshHealth.Volume(before),"a rejected collapse leaves the document unchanged");
  if(args.Length>0){Workspace demo=View();Rectangle(demo,"XY",new Point3D(0,0,4),"3,3");demo.SetTool("PushPull");demo.ApplyExtrusion(1);Rectangle(demo,"XZ",new Point3D(0,0,1),"3,2");demo.SetTool("PushPull");demo.ApplyExtrusion(.5);ModelIO.Save(args[0],demo.Scene.Items);}
  Console.WriteLine("SUCCESS: "+count+" outward face-drag checks passed.");
 }catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}}
}
