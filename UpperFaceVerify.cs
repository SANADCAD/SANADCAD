using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using CadSketch;
class UpperFaceVerify {
 static int count;
 static void Check(bool value,string message){if(!value)throw new Exception("FAIL: "+message);count++;Console.WriteLine("PASS: "+message);}
 static void Near(double a,double b,string message){Check(Math.Abs(a-b)<1e-6,message);}
 static Model Box(){return ModelIO.Box("Upper face",0,0,0,10,10,4,Colors.Silver);}
 static Workspace View(){Scene scene=new Scene();scene.Items.Add(Box());Workspace view=new Workspace(scene){Width=900,Height=600,Studio=false};view.Measure(new Size(900,600));view.Arrange(new Rect(0,0,900,600));view.SetView("Iso");view.Fit();scene.Changed=view.Refresh;return view;}
 static Model Rectangle(Point3D p,double width,double height){return Model.Profile(new[]{p,p+new Vector3D(width,0,0),p+new Vector3D(width,height,0),p+new Vector3D(0,height,0)},"Top rectangle");}
 static void Pull(Workspace view,Point3D at,double distance){view.SetTool("PushPull");view.Rebuild();view.UpdateLayout();Pick pick=view.HitSurface(view.Project(at));Check(pick!=null,"the requested upper region is pickable");view.Select(pick.Object,pick.Face);view.ApplyExtrusion(distance);Check(view.Scene.Items[view.Selected].IsClosed(),"raising the region preserves a closed solid");}
 static void Draw(Workspace view,string plane,Point3D at,string dimensions){view.SetTool("Rectangle");view.SetPlane(plane);view.WorldCursor=at;view.Numeric(dimensions);}
 [STAThread]static void Main(string[] args){try{
  Model orphan=Box();orphan.Vertices.Add(new Point3D(5,0,4));FaceCutResult cut=FaceSubdivision.InsertLoop(orphan,Rectangle(new Point3D(0,0,4),3,3));Check(cut!=null&&cut.Changed,"a rectangle can be drawn after earlier vertices were retired");Check(cut.Model.IsClosed(),"an unused former edge vertex cannot open the neighboring faces");Near(MeshHealth.Volume(cut.Model),400,"subdivision preserves the original solid volume");Check(orphan.IsClosed()&&orphan.Vertices.Count==9,"subdivision leaves its source unchanged");
  Workspace edited=View();Draw(edited,"XZ",new Point3D(0,0,1),"3,3");edited.SetTool("PushPull");edited.ApplyExtrusion(1);Pull(edited,new Point3D(7,0,2),2);Check(edited.Scene.Items[0].IsClosed(),"the stepped facade is closed before drawing on top");Draw(edited,"XY",new Point3D(0,-1,4),"2,2");Check(edited.Scene.Items[0].IsClosed(),"drawing on top of an extended facade preserves all shared borders");double volume=MeshHealth.Volume(edited.Scene.Items[0]);edited.SetTool("PushPull");edited.ApplyExtrusion(1);Check(MeshHealth.Inspect(edited.Scene.Items[0]).Printable,"the newly drawn upper region can be raised as a printable solid");Near(MeshHealth.Volume(edited.Scene.Items[0]),volume+4,"the raised top region adds exactly its area times height");edited.Scene.Undo();Check(edited.Scene.Items[0].IsClosed(),"undoing the raised region restores a closed subdivided top");edited.Scene.Redo();Check(edited.Scene.Items[0].IsClosed(),"redoing the raise restores a closed solid");
  Model mismatched=Box();mismatched.Vertices.Add(new Point3D(5,0,4));mismatched.Faces[2]=new[]{0,1,5,8,4};Check(!mismatched.IsClosed(),"the older shared-edge mismatch reproduces an open mesh");Workspace recover=View();recover.Scene.Items[0]=mismatched;recover.Scene.Notify();recover.SetTool("PushPull");recover.Select(0,1);recover.ApplyExtrusion(1);Check(MeshHealth.Inspect(recover.Scene.Items[0]).Printable,"a legacy edge mismatch repairs automatically before raising the top");Near(MeshHealth.Volume(recover.Scene.Items[0]),500,"legacy repair adds no volume beyond the requested raise");Check(!mismatched.IsClosed(),"automatic repair does not mutate the original model instance");
  Model missing=Box();missing.Faces.RemoveAt(2);Workspace hole=View();hole.Scene.Items[0]=missing;hole.Scene.Notify();hole.SetTool("PushPull");hole.Select(0,1);bool refused=false;try{hole.ApplyExtrusion(1);}catch{refused=true;}Check(refused,"a genuinely missing face remains an explicit modeling error");Check(hole.Scene.Items[0].Faces.Count==5,"border repair never invents a missing face");
  if(args.Length>0){Workspace demo=View();Draw(demo,"XZ",new Point3D(0,0,1),"3,3");demo.SetTool("PushPull");demo.ApplyExtrusion(1);Pull(demo,new Point3D(7,0,2),2);Draw(demo,"XY",new Point3D(0,-1,4),"3,4");ModelIO.Save(args[0],demo.Scene.Items);}
  Console.WriteLine("SUCCESS: "+count+" upper-face topology checks passed.");
 }catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}}
}
