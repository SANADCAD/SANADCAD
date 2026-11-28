using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
// Component identities reference the actual model, so undo/replacement cannot
// silently attach an old selection to a different object at the same index.
public class ComponentSelection {
 public Model Model; public int Face=-1,A=-1,B=-1;
 public bool IsEdge {get{return A>=0&&B>=0;}}
 public bool IsObject {get{return Face<0&&!IsEdge;}}
 public bool Same(ComponentSelection other){return Model==other.Model&&Face==other.Face&&A==other.A&&B==other.B;}
}
public partial class Workspace {
 readonly List<ComponentSelection> selection=new List<ComponentSelection>();
 public IList<ComponentSelection> Selection {get{return selection.AsReadOnly();}}
 public int SelectionCount {get{return selection.Count;}}
 bool selecting;Point selectionStart,selectionEnd;ModifierKeys selectionModifiers;
 public static readonly Color SelectedColor=Color.FromRgb(0,118,200);
 public static string EdgeAxis(Point3D a,Point3D b){Vector3D d=b-a;double length=d.Length;if(length<1e-10)return "";double t=length*1e-6;if(Math.Abs(d.Y)<=t&&Math.Abs(d.Z)<=t)return "X";if(Math.Abs(d.X)<=t&&Math.Abs(d.Z)<=t)return "Y";if(Math.Abs(d.X)<=t&&Math.Abs(d.Y)<=t)return "Z";return "";}
 public static Color AxisColor(string axis){return axis=="X"?Color.FromRgb(205,58,58):axis=="Y"?Color.FromRgb(38,145,75):axis=="Z"?Color.FromRgb(52,104,220):Color.FromRgb(47,61,70);}
 static readonly Brush brushX=FreezeBrush(Color.FromRgb(205,58,58)),brushY=FreezeBrush(Color.FromRgb(38,145,75)),brushZ=FreezeBrush(Color.FromRgb(52,104,220));
 static readonly Pen penX=FreezePen(brushX),penY=FreezePen(brushY),penZ=FreezePen(brushZ);
 static Brush FreezeBrush(Color c){SolidColorBrush b=new SolidColorBrush(c);b.Freeze();return b;}
 static Pen FreezePen(Brush b){Pen p=new Pen(b,1);p.Freeze();return p;}
 public static Brush EdgeBrush(Edge edge,Brush fallback){string axis=EdgeAxis(edge.A,edge.B);return axis=="X"?brushX:axis=="Y"?brushY:axis=="Z"?brushZ:fallback;}
 public static Pen EdgePen(Edge edge,Pen fallback){string axis=EdgeAxis(edge.A,edge.B);return axis=="X"?penX:axis=="Y"?penY:axis=="Z"?penZ:fallback;}
 ComponentSelection Component(Pick pick){if(pick==null||pick.Object<0||pick.Object>=Scene.Items.Count)return null;return new ComponentSelection{Model=Scene.Items[pick.Object],Face=pick.Face<0?-1:Scene.Items[pick.Object].RegionFace(pick.Face),A=Math.Min(pick.EdgeA,pick.EdgeB),B=Math.Max(pick.EdgeA,pick.EdgeB)};}
 bool Valid(ComponentSelection c){return Scene.Items.Contains(c.Model)&&(c.Face<0||c.Face<c.Model.Faces.Count)&&(!c.IsEdge||c.A>=0&&c.B>=0&&c.A<c.Model.Vertices.Count&&c.B<c.Model.Vertices.Count);}
 void SyncPrimary(){ComponentSelection c=selection.LastOrDefault();Selected=c==null?-1:Scene.Items.IndexOf(c.Model);Face=(Selected>=0&&c!=null&&c.Face>=0&&c.Face<c.Model.Faces.Count)?c.Face:-1;}
 readonly HashSet<Model> selObjCache=new HashSet<Model>();
 readonly Dictionary<Model,HashSet<int>> selFaceCache=new Dictionary<Model,HashSet<int>>();
 readonly Dictionary<Model,HashSet<string>> selEdgeCache=new Dictionary<Model,HashSet<string>>();
 static string EdgePtKey(Point3D a,Point3D b){
  string ka=a.X.ToString("R")+","+a.Y.ToString("R")+","+a.Z.ToString("R");
  string kb=b.X.ToString("R")+","+b.Y.ToString("R")+","+b.Z.ToString("R");
  return string.CompareOrdinal(ka,kb)<=0?ka+"|"+kb:kb+"|"+ka;
 }
 void RebuildSelectionCache(){
  selObjCache.Clear();selFaceCache.Clear();selEdgeCache.Clear();
  foreach(ComponentSelection c in selection){
   if(c.Model==null||!Scene.Items.Contains(c.Model))continue;
   if(c.IsObject){selObjCache.Add(c.Model);continue;}
   if(c.Face>=0&&c.Face<c.Model.Faces.Count){
    HashSet<int> fs;if(!selFaceCache.TryGetValue(c.Model,out fs)){fs=new HashSet<int>();selFaceCache[c.Model]=fs;}
    HashSet<string> es;if(!selEdgeCache.TryGetValue(c.Model,out es)){es=new HashSet<string>();selEdgeCache[c.Model]=es;}
    foreach(int rf in c.Model.RegionFaces(c.Face)){
     if(rf<0||rf>=c.Model.Faces.Count)continue;
     fs.Add(rf);
     int[] fv=c.Model.Faces[rf];
     for(int j=0;j<fv.Length;j++)es.Add(EdgePtKey(c.Model.Vertices[fv[j]],c.Model.Vertices[fv[(j+1)%fv.Length]]));
    }
   }else if(c.IsEdge&&c.A>=0&&c.B>=0&&c.A<c.Model.Vertices.Count&&c.B<c.Model.Vertices.Count){
    HashSet<string> es;if(!selEdgeCache.TryGetValue(c.Model,out es)){es=new HashSet<string>();selEdgeCache[c.Model]=es;}
    es.Add(EdgePtKey(c.Model.Vertices[c.A],c.Model.Vertices[c.B]));
   }
  }
 }
 void SelectionUpdated(){
  RebuildSelectionCache();
  SyncPrimary();
  if(ActualWidth>=1&&(world!=null||GpuLive)){
   if(!GpuLive){
    UpdateFaceFeedback();
    UpdateSelectedEdgesVisual();
   }else{
    overlay.InvalidateVisual();
   }
  }else{
   Rebuild();
  }
  if(!suppressSelectionChanged&&SelectionChanged!=null)SelectionChanged();
  Report(SelectionSummary);
 }
 public string SelectionSummary {get{return selection.Count==0?"Select: Click a face to select it. Ctrl+Shift+Right-Click (or Double-Click) selects entire object.":selection.Count+" selected: "+selection.Count(c=>c.IsEdge)+" edges, "+selection.Count(c=>c.Face>=0)+" faces, "+selection.Count(c=>c.IsObject)+" objects";}}
 public void SelectPick(Pick pick,ModifierKeys modifiers){ApplyPicks(pick==null?new List<Pick>():new List<Pick>{pick},modifiers);}
 void ApplyPicks(IEnumerable<Pick> picks,ModifierKeys modifiers){bool ctrl=(modifiers&ModifierKeys.Control)!=0,shift=(modifiers&ModifierKeys.Shift)!=0;if(!ctrl&&!shift)selection.Clear();HashSet<string> applied=new HashSet<string>();foreach(Pick pick in picks){ComponentSelection c=Component(pick);if(c==null||!applied.Add(pick.Object+":"+c.Face+":"+c.A+":"+c.B))continue;ComponentSelection old=selection.FirstOrDefault(s=>s.Same(c));if(ctrl&&shift){if(old!=null)selection.Remove(old);}else if(shift&&old!=null)selection.Remove(old);else if(old==null){selection.RemoveAll(s=>s.Model==c.Model&&(c.IsObject||s.IsObject));selection.Add(c);}}SelectionUpdated();}
 public void ClearSelection(){selection.Clear();SelectionUpdated();}
 public void SelectAll(){selection.Clear();foreach(Model m in Scene.Items.Where(m=>m.Visible))selection.Add(new ComponentSelection{Model=m});SelectionUpdated();}
 bool ObjectSelected(Model model){return selObjCache.Contains(model);}
 bool FaceSelected(Model model,int face){if(selObjCache.Contains(model))return true;HashSet<int> fs;return selFaceCache.TryGetValue(model,out fs)&&fs.Contains(face);}
 bool EdgeSelected(Model model,Edge edge){if(selObjCache.Contains(model))return true;HashSet<string> es;return selEdgeCache.TryGetValue(model,out es)&&es.Contains(EdgePtKey(edge.A,edge.B));}
 static bool EdgeBelongsToFace(Model model,int faceIndex,Edge edge){if(faceIndex<0||faceIndex>=model.Faces.Count)return false;int[] fv=model.Faces[faceIndex];for(int i=0;i<fv.Length;i++){Point3D p1=model.Vertices[fv[i]],p2=model.Vertices[fv[(i+1)%fv.Length]];if(((p1-edge.A).LengthSquared<1e-8&&(p2-edge.B).LengthSquared<1e-8)||((p1-edge.B).LengthSquared<1e-8&&(p2-edge.A).LengthSquared<1e-8))return true;}return false;}
 bool ModelSelected(Model model){return selection.Any(c=>c.Model==model);}
 struct SelectGridEdge { public int Obj; public Edge Edge; }
 class SelectEdgeScreenGrid {
  public CameraFrame Frame; public int BuildVersion; public bool Wire; public double W,H;
  public const double Cell=32.0;
  public readonly Dictionary<long,List<SelectGridEdge>> Cells=new Dictionary<long,List<SelectGridEdge>>();
 }
 SelectEdgeScreenGrid selectEdgeGrid;
 internal void InvalidateSelectEdgeGrid(){selectEdgeGrid=null;}
 SelectEdgeScreenGrid GetOrBuildSelectEdgeGrid(){
  CameraFrame f=Frame; double w=Math.Max(1,ActualWidth),h=Math.Max(1,ActualHeight);
  if(selectEdgeGrid!=null&&object.ReferenceEquals(selectEdgeGrid.Frame,f)&&selectEdgeGrid.BuildVersion==GeometryBuildCount&&selectEdgeGrid.Wire==Wireframe&&selectEdgeGrid.W==w&&selectEdgeGrid.H==h)return selectEdgeGrid;
  SelectEdgeScreenGrid g=new SelectEdgeScreenGrid{Frame=f,BuildVersion=GeometryBuildCount,Wire=Wireframe,W=w,H=h};
  for(int i=0;i<Scene.Items.Count;i++){
   Model m=Scene.Items[i];if(m==null||!m.Visible)continue;
   List<Edge> edges=CachedEdges(m);
   for(int ei=0;ei<edges.Count;ei++){
    Edge e=edges[ei];
    Point a=Project(e.A),b=Project(e.B);
    if(a.X<=-99999||b.X<=-99999||double.IsNaN(a.X)||double.IsNaN(b.X))continue;
    double minX=Math.Max(-SelectEdgeScreenGrid.Cell,Math.Min(a.X,b.X)),maxX=Math.Min(w+SelectEdgeScreenGrid.Cell,Math.Max(a.X,b.X));
    double minY=Math.Max(-SelectEdgeScreenGrid.Cell,Math.Min(a.Y,b.Y)),maxY=Math.Min(h+SelectEdgeScreenGrid.Cell,Math.Max(a.Y,b.Y));
    if(maxX<minX||maxY<minY)continue;
    int x0=(int)Math.Floor(minX/SelectEdgeScreenGrid.Cell),x1=(int)Math.Floor(maxX/SelectEdgeScreenGrid.Cell);
    int y0=(int)Math.Floor(minY/SelectEdgeScreenGrid.Cell),y1=(int)Math.Floor(maxY/SelectEdgeScreenGrid.Cell);
    SelectGridEdge item=new SelectGridEdge{Obj=i,Edge=e};
    if((x1-x0+1)*(y1-y0+1)>64){
     int steps=Math.Max(2,Math.Min(48,(int)Math.Ceiling((b-a).Length/SelectEdgeScreenGrid.Cell)+1));
     HashSet<long> seen=new HashSet<long>();
     for(int s=0;s<=steps;s++){
      double t=s/(double)steps;
      long k=(((long)(int)Math.Floor((a.X+(b.X-a.X)*t)/SelectEdgeScreenGrid.Cell))<<32)|(uint)(int)Math.Floor((a.Y+(b.Y-a.Y)*t)/SelectEdgeScreenGrid.Cell);
      if(!seen.Add(k))continue;
      List<SelectGridEdge> list;if(!g.Cells.TryGetValue(k,out list)){list=new List<SelectGridEdge>();g.Cells[k]=list;}
      list.Add(item);
     }
    }else{
     for(int cy=y0;cy<=y1;cy++)for(int cx=x0;cx<=x1;cx++){
      long k=((long)cx<<32)|(uint)cy;
      List<SelectGridEdge> list;if(!g.Cells.TryGetValue(k,out list)){list=new List<SelectGridEdge>();g.Cells[k]=list;}
      list.Add(item);
     }
    }
   }
  }
  selectEdgeGrid=g;
  return g;
 }
 public Pick HitSelection(Point p){
  Pick surface=HitSurface(p),best=null;double bestPixels=7,bestDepth=double.MaxValue;
  Ray3 ray=MouseRay(p);
  Action<int,Edge> testEdge=(i,edge)=>{
   if(!Wireframe&&edge.Underlay&&surface!=null)return;
   Point a=Project(edge.A),b=Project(edge.B);Vector d=b-a;if(d.LengthSquared<1e-8)return;
   double t=Math.Max(0,Math.Min(1,Vector.Multiply(p-a,d)/d.LengthSquared));Point nearest=a+d*t;double pixels=(p-nearest).Length;if(pixels>bestPixels+.001)return;
   Vector3D axis=edge.B-edge.A;Point3D q=InferenceMath.OnAxis(MouseRay(nearest),edge.A,axis,0);double fraction=Vector3D.DotProduct(q-edge.A,axis)/axis.LengthSquared;q=edge.A+axis*Math.Max(0,Math.Min(1,fraction));
   double depth=Vector3D.DotProduct(q-ray.Origin,ray.Direction);if(depth<=0)return;
   if(!Wireframe){Pick cover=HitSurface(nearest);Ray3 local=MouseRay(nearest);if(cover!=null&&Vector3D.DotProduct(q-cover.Point,local.Direction)>Math.Max(1e-6,WidthWorld/Math.Max(1,ActualWidth)*2))return;}
   if(pixels<bestPixels-.001||depth<bestDepth){Model model=Scene.Items[i];int ia=model.Vertices.IndexOf(edge.A),ib=model.Vertices.IndexOf(edge.B);best=new Pick{Object=i,Face=-1,EdgeA=Math.Min(ia,ib),EdgeB=Math.Max(ia,ib),Point=q};bestPixels=pixels;bestDepth=depth;}
  };
  if(Scene.Items.Count>12&&ActualWidth>=1){
   SelectEdgeScreenGrid g=GetOrBuildSelectEdgeGrid();
   int scx=(int)Math.Floor(p.X/SelectEdgeScreenGrid.Cell),scy=(int)Math.Floor(p.Y/SelectEdgeScreenGrid.Cell);
   HashSet<Edge> visited=new HashSet<Edge>();
   for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){
    List<SelectGridEdge> list;
    if(g.Cells.TryGetValue(((long)(scx+dx)<<32)|(uint)(scy+dy),out list)){
     for(int li=0;li<list.Count;li++){
      SelectGridEdge item=list[li];
      if(visited.Add(item.Edge))testEdge(item.Obj,item.Edge);
     }
    }
   }
  }else{
   for(int i=0;i<Scene.Items.Count;i++){
    Model model=Scene.Items[i];if(model==null||!model.Visible)continue;
    foreach(Edge edge in CachedEdges(model))testEdge(i,edge);
   }
  }
  return (surface!=null&&(best==null||bestPixels>5.5))?surface:(best??surface);
 }
 void BeginSelection(Point screen,ModifierKeys modifiers){selecting=true;selectionStart=selectionEnd=screen;selectionModifiers=modifiers;CaptureMouse();}
 void EndSelection(Point screen){if(!selecting)return;selecting=false;selectionEnd=screen;ReleaseMouseCapture();if((screen-selectionStart).Length<4){Pick pick=HitSelection(screen);SelectPick(pick,selectionModifiers);}else SelectWindow(new Rect(selectionStart,screen),screen.X<selectionStart.X,selectionModifiers);overlay.InvalidateVisual();}
 public void SelectWindow(Rect rectangle,bool crossing,ModifierKeys modifiers){
  List<Pick> picks=new List<Pick>();
  for(int k=0;k<Scene.Items.Count;k++){Model model=Scene.Items[k];if(!model.Visible)continue;
   Dictionary<Point3D,int> vIdx=new Dictionary<Point3D,int>(model.Vertices.Count);
   for(int vi=0;vi<model.Vertices.Count;vi++)if(!vIdx.ContainsKey(model.Vertices[vi]))vIdx[model.Vertices[vi]]=vi;
   foreach(Edge edge in CachedEdges(model)){if(!Wireframe&&edge.Underlay)continue;Point a=Project(edge.A),b=Project(edge.B);if(crossing?Intersects(rectangle,a,b):rectangle.Contains(a)&&rectangle.Contains(b)){int ia,ib;if(vIdx.TryGetValue(edge.A,out ia)&&vIdx.TryGetValue(edge.B,out ib))picks.Add(new Pick{Object=k,EdgeA=Math.Min(ia,ib),EdgeB=Math.Max(ia,ib)});}}
   for(int f=0;f<model.Faces.Count;f++){if(model.Faces[f].Length==0)continue;Point[] points=model.Faces[f].Select(v=>Project(model.Vertices[v])).ToArray();bool inside=points.All(rectangle.Contains);if(crossing&&!inside){inside=points.Any(rectangle.Contains);for(int i=0;i<points.Length&&!inside;i++)inside=Intersects(rectangle,points[i],points[(i+1)%points.Length]);if(!inside){StreamGeometry polygon=new StreamGeometry();using(StreamGeometryContext ctx=polygon.Open()){ctx.BeginFigure(points[0],true,true);ctx.PolyLineTo(points.Skip(1).ToArray(),true,false);}inside=polygon.FillContains(rectangle.TopLeft);}}if(inside)picks.Add(new Pick{Object=k,Face=f});}
  }ApplyPicks(picks,modifiers);
 }
 static bool Intersects(Rect rect,Point a,Point b){double lo=0,hi=1;Vector d=b-a;double[] p={-d.X,d.X,-d.Y,d.Y},q={a.X-rect.Left,rect.Right-a.X,a.Y-rect.Top,rect.Bottom-a.Y};for(int i=0;i<4;i++){if(Math.Abs(p[i])<1e-12){if(q[i]<0)return false;}else{double t=q[i]/p[i];if(p[i]<0)lo=Math.Max(lo,t);else hi=Math.Min(hi,t);if(lo>hi)return false;}}return true;}
 void DrawSelectionBox(DrawingContext dc){if(!selecting||(selectionEnd-selectionStart).Length<4)return;Color color=selectionEnd.X<selectionStart.X?Color.FromRgb(38,145,75):SelectedColor;Pen pen=new Pen(new SolidColorBrush(color),1){DashStyle=selectionEnd.X<selectionStart.X?DashStyles.Dash:DashStyles.Solid};dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(24,color.R,color.G,color.B)),pen,new Rect(selectionStart,selectionEnd));}
 public void DeleteSelection(){
  if(selection.Count==0)return;
  EnsureUnlocked(selection.Where(c=>c.Model!=null).Select(c=>c.Model).Distinct());
  Scene.Checkpoint();
  bool anyDissolved=false;
  List<ComponentSelection> edgePicks=selection.Any(c=>c.Face>=0)?new List<ComponentSelection>():selection.Where(c=>c.IsEdge).Take(16).ToList();
  foreach(ComponentSelection comp in edgePicks){
   if(!Scene.Items.Contains(comp.Model))continue;
   if(comp.A<0||comp.A>=comp.Model.Vertices.Count||comp.B<0||comp.B>=comp.Model.Vertices.Count)continue;
   Point3D pa=comp.Model.Vertices[comp.A],pb=comp.Model.Vertices[comp.B];
   Vector3D lineDir=pb-pa;double lineLen=lineDir.Length;
   if(lineLen<1e-6)continue;
   lineDir/=lineLen;
   for(int i=0;i<Scene.Items.Count;i++){
    Model other=Scene.Items[i];if(other==comp.Model||!other.Visible)continue;
    if(!Model.BoundsTouch(comp.Model,other,2e-2))continue;
    Model.ConformTouching(comp.Model,other);
    Point3D sharedA=pa,sharedB=pb;
    bool foundShared=false;
    for(int f=0;f<other.Faces.Count&&!foundShared;f++){
     int[] fv=other.Faces[f];
     for(int j=0;j<fv.Length;j++){
      Point3D q1=other.Vertices[fv[j]],q2=other.Vertices[fv[(j+1)%fv.Length]];
      Vector3D qDir=q2-q1;double qLen=qDir.Length;
      if(qLen<1e-5)continue;
      qDir/=qLen;
      if(Math.Abs(Vector3D.DotProduct(lineDir,qDir))<0.998)continue;
      if( Vector3D.CrossProduct(q1-pa,lineDir).Length>1e-2||Vector3D.CrossProduct(q2-pa,lineDir).Length>1e-2)continue;
      double tq1=Vector3D.DotProduct(q1-pa,lineDir),tq2=Vector3D.DotProduct(q2-pa,lineDir);
      double qMin=Math.Min(tq1,tq2),qMax=Math.Max(tq1,tq2);
      // Check overlap with (pa, pb) OR any collinear edge of comp.Model along the same line
      for(int cf=0;cf<comp.Model.Faces.Count&&!foundShared;cf++){
       int[] cfv=comp.Model.Faces[cf];
       for(int cj=0;cj<cfv.Length;cj++){
        Point3D p1=comp.Model.Vertices[cfv[cj]],p2=comp.Model.Vertices[cfv[(cj+1)%cfv.Length]];
        if(Vector3D.CrossProduct(p1-pa,lineDir).Length>1e-2||Vector3D.CrossProduct(p2-pa,lineDir).Length>1e-2)continue;
        double tp1=Vector3D.DotProduct(p1-pa,lineDir),tp2=Vector3D.DotProduct(p2-pa,lineDir);
        double pMin=Math.Min(tp1,tp2),pMax=Math.Max(tp1,tp2);
        double ovMin=Math.Max(pMin,qMin),ovMax=Math.Min(pMax,qMax);
        if(ovMax-ovMin>1e-3){
         sharedA=pa+lineDir*ovMin;sharedB=pa+lineDir*ovMax;foundShared=true;break;
        }
       }
      }
     }
    }
    if(foundShared){
     Model primary=comp.Model.Faces.Count>=other.Faces.Count?comp.Model:other;
     Model secondary=primary==comp.Model?other:comp.Model;
     if(primary.IsPlanarSurface&&secondary.IsPlanarSurface&&primary.Faces.Count>0&&secondary.Faces.Count>0){
      Vector3D n0=primary.Normal(0);
      for(int f=0;f<secondary.Faces.Count;f++)if(Vector3D.DotProduct(secondary.Normal(f),n0)<0)Array.Reverse(secondary.Faces[f]);
     }
     Model unified=Model.MergeTouchingModels(primary,secondary);
     int ua=-1,ub=-1;
     for(int v=0;v<unified.Vertices.Count;v++){
      if((unified.Vertices[v]-sharedA).Length<1e-2)ua=v;
      if((unified.Vertices[v]-sharedB).Length<1e-2)ub=v;
     }
     if(ua>=0&&ub>=0)Model.DissolveEdge(unified,ua,ub);
     if(unified.IsPlanarSurface&&unified.Faces.Count>1){
      Model u2d=Model.Union2DProfiles(primary,secondary);
      if(u2d!=null&&u2d.Faces.Count==1){
       u2d.Name=primary.Name;u2d.Color=primary.Color;u2d.Finish=primary.Finish;
       unified=u2d;
      }
     }
     int keepIndex=Scene.Items.IndexOf(primary);
     if(keepIndex>=0){
      Scene.Items[keepIndex]=unified;
      Scene.Items.Remove(secondary);
      selection.RemoveAll(c=>c.Model==primary||c.Model==secondary);
      anyDissolved=true;
      break;
     }
    }
   }
  }
  foreach(var group in selection.GroupBy(c=>c.Model).ToList()){
   Model model=group.Key;if(!Scene.Items.Contains(model))continue;
   if(group.Any(c=>c.IsObject)){Scene.Items.Remove(model);continue;}
   HashSet<int> removedFaces=new HashSet<int>(group.Where(c=>c.Face>=0&&c.Face<model.Faces.Count).SelectMany(c=>model.RegionFaces(c.Face)).Where(rf=>rf>=0&&rf<model.Faces.Count));
   List<ComponentSelection> removedEdges=group.Where(c=>c.IsEdge).ToList();
   List<ComponentSelection> nonDissolvedEdges=new List<ComponentSelection>();
   bool modelDissolved=false;
   if(removedFaces.Count==0){
    foreach(ComponentSelection edge in removedEdges){
     if(Model.DissolveEdge(model,edge.A,edge.B)){
      modelDissolved=true;anyDissolved=true;
     }else{
      nonDissolvedEdges.Add(edge);
     }
    }
   }else{
    nonDissolvedEdges.AddRange(removedEdges);
   }
   if(modelDissolved||anyDissolved)nonDissolvedEdges.Clear();
   HashSet<string> deletedEdgeSet=new HashSet<string>();
   foreach(ComponentSelection de in nonDissolvedEdges)deletedEdgeSet.Add(Math.Min(de.A,de.B)+":"+Math.Max(de.A,de.B));
   Func<int,int,bool> deleted=(a,b)=>deletedEdgeSet.Contains(Math.Min(a,b)+":"+Math.Max(a,b));
   for(int f=0;f<model.Faces.Count;f++){int[] vertices=model.Faces[f];for(int j=0;j<vertices.Length;j++)if(deleted(vertices[j],vertices[(j+1)%vertices.Length]))removedFaces.Add(f);}
   // Removing a face keeps its boundary. Removing an edge opens incident faces
   // and keeps their other borders, rather than deleting the entire model.
   List<int[]> retainedWires=new List<int[]>();foreach(int[] wire in model.Wires)for(int i=1;i<wire.Length;i++)if(!deleted(wire[i-1],wire[i]))retainedWires.Add(new[]{wire[i-1],wire[i]});
   Dictionary<string,List<int>> removedEdgeOwners=new Dictionary<string,List<int>>();
   foreach(int f in removedFaces){
    if(f<0||f>=model.Faces.Count)continue;
    int[] face=model.Faces[f];
    for(int j=0;j<face.Length;j++){
     string key=Math.Min(face[j],face[(j+1)%face.Length])+":"+Math.Max(face[j],face[(j+1)%face.Length]);
     if(!removedEdgeOwners.ContainsKey(key))removedEdgeOwners[key]=new List<int>();
     removedEdgeOwners[key].Add(f);
    }
   }
   foreach(int f in removedFaces){
    if(f<0||f>=model.Faces.Count)continue;
    int[] face=model.Faces[f];
    for(int j=0;j<face.Length;j++){
     int a=face[j],b=face[(j+1)%face.Length];
     if(deleted(a,b))continue;
     string key=Math.Min(a,b)+":"+Math.Max(a,b);
     List<int> owners=removedEdgeOwners[key];
     bool internalCoplanar=owners.Count==2&&Math.Abs(Vector3D.DotProduct(model.Normal(owners[0]),model.Normal(owners[1])))>0.995;
     if(!internalCoplanar)retainedWires.Add(new[]{a,b});
    }
   }
   model.Faces=model.Faces.Where((f,i)=>!removedFaces.Contains(i)).ToList();model.Wires=retainedWires;
   // Explicit divider wires must survive: they distinguish coplanar regions.
   HashSet<string> seen=new HashSet<string>();model.Wires=model.Wires.Where(w=>seen.Add(Math.Min(w[0],w[1])+":"+Math.Max(w[0],w[1]))).ToList();model.InvalidateRegions();
   HashSet<int> used=new HashSet<int>(model.Faces.Concat(model.Wires).SelectMany(x=>x));List<int> verticesUsed=used.OrderBy(i=>i).ToList();Dictionary<int,int> map=new Dictionary<int,int>();for(int i=0;i<verticesUsed.Count;i++)map[verticesUsed[i]]=i;model.Vertices=verticesUsed.Select(i=>model.Vertices[i]).ToList();model.Faces=model.Faces.Select(f=>f.Select(i=>map[i]).ToArray()).ToList();model.Wires=model.Wires.Select(w=>w.Select(i=>map[i]).ToArray()).ToList();if(used.Count==0)Scene.Items.Remove(model);
  }selection.Clear();Selected=Face=-1;Scene.Notify();SelectionUpdated();
 }
}
}
