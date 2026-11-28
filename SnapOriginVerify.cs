using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using CadSketch;
class SnapOriginVerify {
 static int count;
 static void Check(bool ok,string message){if(!ok)throw new Exception("FAIL: "+message);count++;Console.WriteLine("PASS: "+message);}
 static void Near(Point3D a,Point3D b,string message){Check((a-b).Length<1e-7,message);}
 static Workspace View(){Workspace w=new Workspace(new Scene()){Width=960,Height=600,Studio=false};w.Measure(new Size(960,600));w.Arrange(new Rect(0,0,960,600));w.Fit();w.SetTool("Rectangle");w.Scene.Changed=w.Refresh;return w;}
 static Model Rectangle(double z){return Model.Profile(new[]{new Point3D(0,0,z),new Point3D(100,0,z),new Point3D(100,80,z),new Point3D(0,80,z)},"Rectangle");}
 [STAThread]static void Main(){
  foreach(string view in new[]{"Top","Iso","Perspective"})foreach(string tool in new[]{"Line","Rectangle","Circle","Measure"}){Workspace w=View();w.SetView(view);w.SetTool(tool);Point screen=w.Project(new Point3D())+new Vector(10,8);Point3D point=w.ResolveTarget(screen);Check(w.ActiveSnap!=null&&w.ActiveSnap.Kind==SnapKind.Origin,view+" / "+tool+" acquires the empty-scene world origin");Near(point,new Point3D(),view+" / "+tool+" origin coordinate is exactly zero");}
  Workspace retention=View();Point origin=retention.Project(new Point3D());retention.ResolveTarget(origin+new Vector(16,0));Check(retention.ActiveSnap!=null,"origin is acquired within the wider 18-pixel aperture");retention.ResolveTarget(origin+new Vector(23,0));Check(retention.ActiveSnap!=null&&retention.ActiveSnap.Kind==SnapKind.Origin,"acquired origin remains stable at 23 pixels");retention.ResolveTarget(origin+new Vector(28,0));Check(retention.ActiveSnap==null,"origin is released after leaving the retention aperture");retention.SetSnapping(false);retention.ResolveTarget(origin);Check(retention.ActiveSnap==null,"global snapping switch also disables origin snapping");retention.SetSnapping(true);retention.SnapCenters=false;retention.SnapEndpoints=false;retention.ResolveTarget(origin);Check(retention.ActiveSnap!=null&&retention.ActiveSnap.Kind==SnapKind.Origin,"world origin does not depend on shape-center or endpoint settings");
  // Build a real measured shape, then snap to every stored corner, from outside
  // and inside its screen boundary, under every relevant drawing tool.
  Workspace created=View();created.SetTool("Rectangle");created.Numeric("100,80");Check(created.Scene.Items.Count==1,"measured rectangle is created before checking its corners");
  foreach(string view in new[]{"Top","Iso","Perspective"})foreach(string tool in new[]{"Line","Rectangle","Circle"}){created.SetView(view);created.Fit();Model model=created.Scene.Items[0];foreach(Point3D vertex in model.Vertices){created.SetTool(tool);Point screen=created.Project(vertex)+new Vector(9,-7);Point3D point=created.ResolveTarget(screen);Check(created.ActiveSnap!=null&&created.ActiveSnap.Kind==SnapKind.Endpoint,view+" / "+tool+" acquires corner "+vertex);Near(point,vertex,"stored corner coordinate is retained");Point3D clicked=created.ResolveDrawingClick(screen);Near(clicked,point,"click accepts the same corner shown by preview");}}
  Workspace raised=View();raised.Scene.Items.Add(Rectangle(50));raised.SetView("Perspective");raised.Fit();raised.Rebuild();Model elevated=raised.Scene.Items[0];foreach(Point3D vertex in elevated.Vertices){raised.SetTool("Rectangle");raised.PlaneOrigin=new Point3D();Point screen=raised.Project(vertex)+new Vector(8,-8);Point3D before=raised.ResolveTarget(screen);Check(raised.ActiveSnap!=null&&raised.ActiveSnap.Kind==SnapKind.Endpoint,"raised-face corner is available before any click");Point3D clicked=raised.ResolveDrawingClick(screen);Near(clicked,vertex,"raised corner click is exact");Near(clicked,before,"raised corner does not jump when the drawing plane changes");Check(Math.Abs(Vector3D.DotProduct(clicked-raised.PlaneOrigin,raised.Normal))<1e-7,"new drawing plane contains the acquired corner");}
  // Outside the rendered surface, a raw surface hit may be absent. The snapped
  // corner must still establish a vertical drawing plane.
  Workspace vertical=View();Model face=Model.Profile(new[]{new Point3D(0,0,0),new Point3D(100,0,0),new Point3D(100,0,80),new Point3D(0,0,80)},"Vertical");vertical.Scene.Items.Add(face);vertical.SetView("Iso");vertical.Fit();vertical.Rebuild();foreach(Point3D vertex in face.Vertices){vertical.SetPlane("XY");vertical.SetTool("Rectangle");Point screen=vertical.Project(vertex)+new Vector(-9,7);Point3D point=vertical.ResolveDrawingClick(screen);Near(point,vertex,"vertical corner can be picked from outside the face");Check(Math.Abs(Vector3D.DotProduct(vertical.Normal,face.Normal(0)))>.999,"vertical corner adopts the supporting face plane");}
  Workspace constrained=View();constrained.Scene.Items.Add(Rectangle(50));constrained.SetView("Iso");constrained.Fit();constrained.Rebuild();constrained.SetTool("Rectangle");constrained.SetAxis("Z");Point3D blocked=constrained.ResolveTarget(constrained.Project(new Point3D(100,80,50)));Check(constrained.ActiveSnap==null,"explicit XY plane lock rejects off-plane corners");
  Workspace refreshed=View();refreshed.Scene.Add(Rectangle(10));refreshed.SetView("Iso");refreshed.Fit();refreshed.ResolveTarget(refreshed.Project(new Point3D(100,80,10)));refreshed.Scene.Checkpoint();Matrix3D move=Matrix3D.Identity;move.Translate(new Vector3D(0,0,20));refreshed.Scene.Items[0].Transform(move);refreshed.Scene.Notify();Point3D after=refreshed.ResolveTarget(refreshed.Project(new Point3D(100,80,30)));Near(after,new Point3D(100,80,30),"moving an object refreshes the corner snap cache");Check(refreshed.ActiveSnap!=null&&refreshed.ActiveSnap.Kind==SnapKind.Endpoint,"moved corner remains an endpoint target");
  Console.WriteLine("SUCCESS: "+count+" origin and corner regression checks passed.");
 }
}
