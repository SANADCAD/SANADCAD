using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using WpfShapes = System.Windows.Shapes;
using Microsoft.Win32;

namespace CadSketch {
public partial class MainWindow {
 void RegisterProCommands(){
  AddTool("Square","Square","Square with one side length",Key.R);Find("Square").Modifiers=Find("Square").DefaultModifiers=ModifierKeys.Shift;
  AddTool("RoundedRect","Rounded Rectangle","Rounded rectangle: width,depth,corner radius",Key.None);
  AddTool("Ellipse","Ellipse","Ellipse with two independent radii",Key.E);Find("Ellipse").Modifiers=Find("Ellipse").DefaultModifiers=ModifierKeys.Shift;
  AddTool("Polygon","Regular Polygon","Regular polygon: center, radius and side count",Key.G);
  AddTool("Arc","3-Point Arc","Arc from start, chord end and arc point, or a numeric bulge height",Key.A);
  AddTool("Bezier","Bézier Curve","Cubic Bezier curve with four control points",Key.C);Find("Bezier").Modifiers=Find("Bezier").DefaultModifiers=ModifierKeys.Shift;
  AddTool("Spline","Interpolated Spline","Curve through fit points; Enter or double-click to finish",Key.L);Find("Spline").Modifiers=Find("Spline").DefaultModifiers=ModifierKeys.Shift;
  foreach(string value in new[]{"Box","RoundedBox","Sphere","Cylinder","Cone","Torus","Helix","Arch","Frustum","Pyramid","Gear","IBeam","Dome","HollowTube","HexNut","Capsule","Spring","Wedge","Star","LBracket","CChannel","Truss"}){string kind=value;Add("create"+kind,kind=="RoundedBox"?"Rounded Box":(kind=="IBeam"?"I-Beam":(kind=="HollowTube"?"Hollow Pipe":(kind=="HexNut"?"Hex Nut":(kind=="LBracket"?"L-Angle":(kind=="CChannel"?"C-Channel":kind))))),kind,"Create a solid or path with exact dimensions",Key.None,0,()=>CreatePrimitive(kind));}
  Add("loftProfiles","Loft Between Profiles…","Loft","Smoothly loft a closed 3D solid between two profiles or taper a selected face",Key.None,0,CreateLoft,()=>Workspace.Selected>=0);
  Add("tube","Pipe / Sweep Along Path…","Tube","Create a closed tube around a path or curve",Key.None,0,CreateTube,()=>Workspace.Selected>=0);
  Add("revolve","Revolve / Lathe…","Revolve","Revolve a profile around an axis to make a closed solid",Key.None,0,CreateRevolve,()=>Workspace.Selected>=0);
  Add("filletProfile","Round Profile Corners…","Fillet","Round the corners of a convex profile before extrusion",Key.None,0,()=>RoundProfile(false),()=>Workspace.Selected>=0);
  Add("chamferProfile","Chamfer Profile Corners…","Chamfer","Chamfer a planar profile before extrusion",Key.None,0,()=>RoundProfile(true),()=>Workspace.Selected>=0);
  Add("smooth","Smooth Shading…","Smooth","Smooth surfaces while preserving sharp edges",Key.None,0,SmoothSelected,()=>Workspace.Selected>=0);
  Add("flat","Flat Shading","Mesh","Show each face with its own normal",Key.None,0,()=>{if(Workspace.Selected<0)return;Document.Checkpoint();Document.Items[Workspace.Selected].SmoothAngle=0;Document.Notify();},()=>Workspace.Selected>=0);
  Add("repeatMove","Repeat Last Move","Move","Repeat the last move; double-click a new anchor to repeat",Key.R,ModifierKeys.Control,Workspace.RepeatLastMove,()=>Workspace.CanRepeatMove);
  Add("linearArray","Linear Array…","Array","Create equally spaced copies or divide an interval",Key.None,0,LinearArrayDialog,()=>Workspace.Selected>=0);
  Add("radialArray","Radial Array…","Radial","Create rotated copies around an axis through the origin",Key.None,0,RadialArrayDialog,()=>Workspace.Selected>=0);
  Add("meshCheck","Inspect Print Mesh…","MeshCheck","Check mesh closure, face orientation and non-manifold edges",Key.None,0,InspectMesh,()=>Workspace.Selected>=0);
  Add("meshRepair","Weld / Orient Mesh","Repair","Weld duplicate vertices and unify face orientation",Key.None,0,()=>RepairMesh(false),()=>Workspace.Selected>=0);
  Add("capHoles","Cap Planar Boundaries","Cap","Cap planar boundary loops; this changes the geometry",Key.None,0,()=>RepairMesh(true),()=>Workspace.Selected>=0);
  Add("booleanUnion","Boolean Union (Merge 3D)","BooleanUnion","Merge two overlapping solid 3D meshes into a single solid",Key.None,0,Workspace.BooleanUnion);
  Add("booleanSubtract","Boolean Subtract (Cut 3D)","BooleanSubtract","Cut and subtract one solid volume from another",Key.None,0,Workspace.BooleanSubtract);
  Add("booleanIntersect","Boolean Intersect (3D)","BooleanIntersect","Retain only the common overlapping solid volume",Key.None,0,Workspace.BooleanIntersect);
  Add("shell","Shell / Hollow Body…","Shell","Hollow out the solid with a uniform wall thickness and optional open face",Key.None,0,ShellDialog,()=>Workspace.Selected>=0);
  Add("subdivide","Subdivide Mesh","Mesh","Subdivide faces into smaller quads for sculpting (Blender Subdivide)",Key.None,0,SubdivideSelected,()=>Workspace.Selected>=0&&Document.Items[Workspace.Selected].Faces.Count>0);
  Add("mirror","Mirror Object…","Flip","Mirror the selected object across X, Y, or Z axis (Blender Mirror)",Key.None,0,MirrorSelected,()=>Workspace.Selected>=0);
  Add("fillSelection","Fill Face from Edges","FacePlane","Create a planar face from selected edges or closed wire path (Blender F)",Key.None,0,FillSelectedEdges,()=>Workspace.Selected>=0||Workspace.SelectionCount>0);
  Add("extrudeEdges","Extrude Selected Edges…","PushPull","Extrude selected edges or curves into a 3D surface (Blender E)",Key.None,0,ExtrudeSelectedEdges,()=>Workspace.Selected>=0||Workspace.SelectionCount>0);
  Add("wireframeTubes","Convert Edges to Tubes…","Tube","Convert all selected edges or wireframe into 3D tubes",Key.None,0,WireframeTubesSelected,()=>Workspace.Selected>=0||Workspace.SelectionCount>0);
  Add("slicer","3D Print Slicer…","Slicer","Slice the solid into 3D printer layers, toolpaths and G-code",Key.None,0,()=>Workspace.SliceSelected(),()=>Workspace.Selected>=0);
  Add("printExport","Export for 3D Printing…","Print","Export STL or 3MF with units and mesh validation",Key.None,0,()=>new PrintWindow(this,Document.Items,Workspace.Selected).ShowDialog());
  Add("importMesh","Import 3D Mesh (.obj, .stl)…","Open","Import external Wavefront OBJ or STL 3D meshes into the scene",Key.None,0,ImportMeshFile);
  Add("zoomSelected","Zoom to Selected","Fit","Focus camera tightly on the selected object or face",Key.F,ModifierKeys.Shift,Workspace.ZoomSelected,()=>Workspace.Selected>=0||Workspace.SelectionCount>0);
  Add("isolate","Isolate Selected","Hide","Hide all other objects except the selected object(s)",Key.I,ModifierKeys.Control,Workspace.IsolateSelected,()=>Workspace.Selected>=0||Workspace.SelectionCount>0);
  Add("showAll","Show All Objects","Hide","Reveal all hidden objects in the scene",Key.None,0,Workspace.ShowAllObjects);
  Add("invertSelection","Invert Selection","Select","Select all unselected visible objects",Key.I,ModifierKeys.Control|ModifierKeys.Shift,Workspace.InvertSelection);
  Add("selectSameGroup","Select All in Group","Select","Select every object in the same Group",Key.None,0,Workspace.SelectSameGroup,()=>Workspace.Selected>=0);
  Add("dropToGround","Drop to Ground (Z = 0)","Move","Move selected object(s) flush onto Z = 0",Key.None,0,Workspace.DropToGround,()=>Workspace.Selected>=0||Workspace.SelectionCount>0);
  Add("centerOrigin","Center at Origin (0,0,0)","Move","Center selected object(s) at X=0, Y=0, Z=0",Key.None,0,Workspace.CenterAtOrigin,()=>Workspace.Selected>=0||Workspace.SelectionCount>0);
  Add("transformExact","Exact 3D Transform…","Scale","Move (dX,dY,dZ), Rotate (X,Y,Z), and Scale (sX,sY,sZ) numerically",Key.T,ModifierKeys.Control,TransformExactDialog,()=>Workspace.Selected>=0||Workspace.SelectionCount>0);
  Add("alignObjects","Align / Stack Objects…","Move","Align 2 or more selected objects along X, Y, or Z (Min, Center, Max, Stack)",Key.None,0,AlignObjectsDialog,()=>Workspace.SelectionCount>=2);
  Add("toggleLock","Lock / Unlock Object","Settings","Prevent or allow moving and deleting the selected object(s)",Key.None,0,Workspace.ToggleLockSelected,()=>Workspace.Selected>=0||Workspace.SelectionCount>0);
  Add("mirrorX","Mirror Across X","Flip","Mirror selected object(s) across the X axis",Key.None,0,()=>Workspace.MirrorAxis("X"),()=>Workspace.Selected>=0||Workspace.SelectionCount>0);
  Add("mirrorY","Mirror Across Y","Flip","Mirror selected object(s) across the Y axis",Key.None,0,()=>Workspace.MirrorAxis("Y"),()=>Workspace.Selected>=0||Workspace.SelectionCount>0);
  Add("mirrorZ","Mirror Across Z","Flip","Mirror selected object(s) across the Z axis",Key.None,0,()=>Workspace.MirrorAxis("Z"),()=>Workspace.Selected>=0||Workspace.SelectionCount>0);
  Add("createText3D","3D Text (Arabic / English)…","Text3D","Create 3D extruded or flat text in any Arabic or English font and size",Key.None,0,()=>Create3DTextDialog(null));
  Add("editText3D","Edit 3D Text / Font…","Text3D","Change text, font family, size, or extrusion depth of selected 3D Text",Key.None,0,()=>{if(Workspace.Selected>=0)Create3DTextDialog(Document.Items[Workspace.Selected]);},()=>Workspace.Selected>=0&&Document.Items[Workspace.Selected].BimMetadata.ContainsKey("Text3D:Text"));
  Add("weldTextLetters","Weld / Connect Letters & Faces","Text3D","Unify overlapping Arabic letters or coplanar faces into single continuous faces",Key.None,0,Workspace.WeldAndUnifySelected,()=>Workspace.Selected>=0);
  Add("addNote","Add 3D Note…","Note","Attach an Arabic or English note/annotation with custom font and size",Key.None,0,()=>AddOrEditNoteDialog(null));
  Add("manageNotes","Notes & Annotations…","Note","View, edit, hide/show, or delete 3D notes in the scene",Key.None,0,ManageNotesDialog);
  foreach(string v in new[]{"Back","Left","Bottom"}){string vv=v;Add(vv,vv,vv,"Switch camera to "+vv+" orthographic view",Key.None,0,()=>Workspace.SetExtendedView(vv));}
  Add("productDemo","Product / Curved Surfaces Example","Smooth","Example with curves, materials and studio lighting",Key.None,0,()=>LoadProDemo(false));
  Add("printDemo","Printable Vase Example","Revolve","Closed vessel with inner and outer walls",Key.None,0,()=>LoadProDemo(true));
  RegisterPillarCommands();
  RegisterMasterSuiteCommands();
 }
 void TransformExactDialog(){
  double[] vals=Parameters("Exact 3D Transform (Move / Rotate / Scale)",new[]{"Move dX ("+Document.Unit+")","Move dY ("+Document.Unit+")","Move dZ ("+Document.Unit+")","Rotate X (deg)","Rotate Y (deg)","Rotate Z (deg)","Scale X","Scale Y","Scale Z"},new[]{0.0,0.0,0.0,0.0,0.0,0.0,1.0,1.0,1.0},"Transforms are applied around the selection center. Negative scale mirrors geometry.");
  if(vals!=null)Workspace.TransformExact(vals[0],vals[1],vals[2],vals[3],vals[4],vals[5],vals[6],vals[7],vals[8]);
 }
 void AlignObjectsDialog(){
  Window d=new Window{Owner=this,Title="Align / Stack Selected Objects",Width=360,Height=240,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner};
  StackPanel sp=new StackPanel{Margin=new Thickness(18)};d.Content=sp;
  sp.Children.Add(new TextBlock{Text="Axis",Foreground=Muted,Margin=new Thickness(0,0,0,4)});
  ComboBox ax=new ComboBox{Margin=new Thickness(0,0,0,10)};foreach(string a in new[]{"X","Y","Z"})ax.Items.Add(a);ax.SelectedIndex=2;sp.Children.Add(ax);
  sp.Children.Add(new TextBlock{Text="Alignment Mode",Foreground=Muted,Margin=new Thickness(0,0,0,4)});
  ComboBox md=new ComboBox{Margin=new Thickness(0,0,0,14)};foreach(string m in new[]{"Min","Center","Max","Stack"})md.Items.Add(m);md.SelectedIndex=0;sp.Children.Add(md);
  Button apply=new Button{Content="Apply Alignment",IsDefault=true,HorizontalAlignment=HorizontalAlignment.Right,MinWidth=110};
  apply.Click+=(s,e)=>{Run(()=>Workspace.AlignSelected((string)ax.SelectedItem,(string)md.SelectedItem));d.DialogResult=true;};
  sp.Children.Add(apply);
  d.ShowDialog();
 }
 void ShellDialog(){
  if(Workspace.Selected<0)return;
  string val=AskValue("Shell / Hollow Body","Wall thickness ("+Document.Unit+")","2.0");
  if(val!=null){
   double t=Geometry.Parse(Workspace.NormalizeNumber(val));
   Workspace.ShellSelected(t);
  }
 }
 void AddProMenus(Menu menu,MenuItem draw,MenuItem toolsMenu){Items(draw,new[]{"|","Square","RoundedRect","Ellipse","Polygon","Arc","Bezier","Spline","createHelix"});Items(toolsMenu,new[]{"|","solidFillet3D","solidChamfer3D","insetFaceCmd","filletProfile","chamferProfile","sketchConstraints","|","toggleGizmo","setCustomPivot","|","smooth","flat","|","subdivide","mirror","fillSelection","extrudeEdges","wireframeTubes","|","repeatMove","linearArray","radialArray"});MenuItem solids=Menu(menu,"_Solids");Items(solids,new[]{"createBox","createRoundedBox","createSphere","createCylinder","createCone","createTorus","createDome","createCapsule","createHollowTube","createHexNut","createSpring","createWedge","createStar","createFrustum","createPyramid","createArch","createTruss","createGear","createIBeam","createLBracket","createCChannel","|","solidFillet3D","solidChamfer3D","booleanUnion","booleanSubtract","booleanIntersect","shell","|","loftProfiles","tube","revolve","|","productDemo","printDemo"});MenuItem manufacture=Menu(menu,"_Manufacture");Items(manufacture,new[]{"meshCheck","meshRepair","capHoles","|","slicer","laserNesting","printExport"});AddPillarMenus(menu);}
 void AddProParameters(ToolBarTray tray){
  ToolBar toolbar=Bar(tray,1,3);
  toolbar.Items.Add(new TextBlock{Text="Segments",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(5,0,5,0)});
  ComboBox segments=new ComboBox{Width=55};
  foreach(int count in new[]{16,24,32,48,64,96,128})segments.Items.Add(count);
  segments.SelectedItem=64;
  segments.SelectionChanged+=(s,e)=>{Workspace.CurveSegments=(int)segments.SelectedItem;Workspace.Focus();};
  toolbar.Items.Add(segments);
  toolbar.Items.Add(new TextBlock{Text="Sides",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,4,0)});
  ComboBox sides=new ComboBox{IsEditable=true,Width=56,ToolTip="Number of sides for Polygon (3–128). Choose or type any number."};
  foreach(int cnt in new[]{3,4,5,6,7,8,10,12,16,24,32})sides.Items.Add(cnt.ToString(CultureInfo.InvariantCulture));
  sides.Text="6";
  Action applySides=()=>{
   int value;
   if(int.TryParse(Workspace.NormalizeNumber(sides.Text),NumberStyles.Integer,CultureInfo.InvariantCulture,out value)&&value>=3&&value<=128){
    Workspace.PolygonSides=value;
    Workspace.Report("Polygon sides set to "+value+".");
   }
  };
  sides.SelectionChanged+=(s,e)=>{if(sides.SelectedItem!=null){sides.Text=sides.SelectedItem.ToString();applySides();Workspace.Focus();}};
  sides.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,new TextChangedEventHandler((s,e)=>applySides()));
  sides.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){applySides();Workspace.Focus();e.Handled=true;}};
  toolbar.Items.Add(sides);
  toolbar.Items.Add(new TextBlock{Text="Radius",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,4,0)});
  TextBox radius=new TextBox{Text="1",Width=48,Padding=new Thickness(3),ToolTip="Corner radius for Rounded Rectangle"};
  Action applyRadius=()=>{double val;if(double.TryParse(Workspace.NormalizeNumber(radius.Text),NumberStyles.Float,CultureInfo.InvariantCulture,out val)&&val>0)Workspace.CornerRadius=val;};
  radius.TextChanged+=(s,e)=>applyRadius();
  radius.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){applyRadius();Workspace.Focus();e.Handled=true;}};
  toolbar.Items.Add(radius);
 }
 double[] Parameters(string title,string[] labels,double[] values,string hint=null,string previewKind=null){
  Window dialog=new Window{Owner=this,Title=title,Width=460,Height=Math.Min(SystemParameters.WorkArea.Height,170+labels.Length*42+(hint==null?0:60)+(previewKind==null?0:185)),ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner};
  StackPanel root=new StackPanel{Margin=new Thickness(20)};dialog.Content=root;
  List<TextBox> fields=new List<TextBox>();
  for(int i=0;i<labels.Length;i++){
   DockPanel row=new DockPanel{Margin=new Thickness(0,4,0,4)};
   row.Children.Add(new TextBlock{Text=labels[i],Width=180,VerticalAlignment=VerticalAlignment.Center});
   TextBox input=new TextBox{Text=values[i].ToString("0.#####",CultureInfo.InvariantCulture)};
   fields.Add(input);row.Children.Add(input);root.Children.Add(row);
  }
  Canvas previewCanvas=null;
  if(previewKind!=null){
   previewCanvas=new Canvas{Height=165,ClipToBounds=true,Background=new SolidColorBrush(Color.FromRgb(24,31,40))};
   Border previewBox=new Border{CornerRadius=new CornerRadius(4),BorderBrush=new SolidColorBrush(Color.FromRgb(64,82,102)),BorderThickness=new Thickness(1),Margin=new Thickness(0,10,0,4),Child=previewCanvas};
   root.Children.Add(previewBox);
   Action redraw=()=>{
    try{
     double[] cur=new double[fields.Count];
     for(int i=0;i<fields.Count;i++)cur[i]=Geometry.Parse(Workspace.NormalizeNumber(fields[i].Text));
     DrawParametricPreview(previewCanvas,previewKind,cur);
    }catch{}
   };
   foreach(TextBox tb in fields)tb.TextChanged+=(s,e)=>redraw();
   dialog.Loaded+=(s,e)=>redraw();
  }
  if(hint!=null)root.Children.Add(new TextBlock{Text=hint,Foreground=Muted,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,6)});
  Button create=new Button{Content="Apply",IsDefault=true,HorizontalAlignment=HorizontalAlignment.Right,MinWidth=90,Margin=new Thickness(0,12,0,0)};
  root.Children.Add(create);
  double[] result=null;
  create.Click+=(s,e)=>{try{result=fields.Select(f=>Geometry.Parse(Workspace.NormalizeNumber(f.Text))).ToArray();dialog.DialogResult=true;}catch(Exception ex){MessageBox.Show(dialog,ex.Message,"Parameters");}};
  dialog.Loaded+=(s,e)=>{fields[0].Focus();fields[0].SelectAll();};
  return dialog.ShowDialog()==true?result:null;
 }
 static void DrawParametricPreview(Canvas c,string kind,double[] v){
  c.Children.Clear();
  double w=c.ActualWidth>20?c.ActualWidth:410,h=c.ActualHeight>20?c.ActualHeight:165;
  double cx=w*0.5,cy=h*0.5;
  Brush stroke=new SolidColorBrush(Color.FromRgb(118,215,165));
  Brush fill=new SolidColorBrush(Color.FromArgb(48,118,215,165));
  Brush dimBrush=new SolidColorBrush(Color.FromRgb(155,180,205));
  if(kind=="Gear"&&v.Length>=4){
   double pr=Math.Max(1e-4,v[0]),td=Math.Max(1e-5,v[1]);int teeth=Math.Max(6,Math.Min(72,(int)Math.Round(v[2])));
   double rIn=Math.Max(1e-4,pr-td*0.5),rOut=pr+td*0.5;
   double sc=(Math.Min(w,h)*0.39)/Math.Max(1e-4,rOut);
   WpfShapes.Polygon poly=new WpfShapes.Polygon{Stroke=stroke,StrokeThickness=1.5,Fill=fill};
   for(int i=0;i<teeth;i++){
    double a0=2*Math.PI*i/teeth,step=2*Math.PI/teeth;
    poly.Points.Add(new Point(cx+rIn*sc*Math.Cos(a0),cy-rIn*sc*Math.Sin(a0)));
    poly.Points.Add(new Point(cx+rOut*sc*Math.Cos(a0+step*0.18),cy-rOut*sc*Math.Sin(a0+step*0.18)));
    poly.Points.Add(new Point(cx+rOut*sc*Math.Cos(a0+step*0.45),cy-rOut*sc*Math.Sin(a0+step*0.45)));
    poly.Points.Add(new Point(cx+rIn*sc*Math.Cos(a0+step*0.63),cy-rIn*sc*Math.Sin(a0+step*0.63)));
   }
   c.Children.Add(poly);
   WpfShapes.Ellipse pitch=new WpfShapes.Ellipse{Width=pr*2*sc,Height=pr*2*sc,Stroke=dimBrush,StrokeThickness=1,StrokeDashArray=new DoubleCollection{3,3}};
   Canvas.SetLeft(pitch,cx-pr*sc);Canvas.SetTop(pitch,cy-pr*sc);c.Children.Add(pitch);
   WpfShapes.Ellipse bore=new WpfShapes.Ellipse{Width=10,Height=10,Stroke=stroke,StrokeThickness=1.2};
   Canvas.SetLeft(bore,cx-5);Canvas.SetTop(bore,cy-5);c.Children.Add(bore);
   AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"{0} Teeth · R={1:0.##} · H={2:0.##}",teeth,pr,v[3]),8,6,dimBrush);
  }else if(kind=="Arch"&&v.Length>=4){
   double span=Math.Max(1e-4,v[0]),ah=Math.Max(1e-4,v[1]),th=Math.Max(1e-4,Math.Min(span*0.45,v[3]));
   double sc=Math.Min((w*0.75)/span,(h*0.72)/ah);
   double rxOut=span*0.5*sc,rxIn=Math.Max(4,(span*0.5-th)*sc),ryOut=ah*sc,ryIn=Math.Max(4,(ah-th)*sc);
   double by=cy+ryOut*0.45;
   WpfShapes.Polygon poly=new WpfShapes.Polygon{Stroke=stroke,StrokeThickness=1.5,Fill=fill};
   for(int i=0;i<=24;i++){double t=Math.PI*i/24;poly.Points.Add(new Point(cx+rxOut*Math.Cos(t),by-ryOut*Math.Sin(t)));}
   for(int i=24;i>=0;i--){double t=Math.PI*i/24;poly.Points.Add(new Point(cx+rxIn*Math.Cos(t),by-ryIn*Math.Sin(t)));}
   c.Children.Add(poly);
   AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"Span={0:0.##} · H={1:0.##} · Thick={2:0.##}",span,ah,th),8,6,dimBrush);
  }else if(kind=="Frustum"&&v.Length>=3){
   double rb=Math.Max(1e-4,v[0]),rt=Math.Max(1e-4,v[1]),fh=Math.Max(1e-4,v[2]);
   double sc=Math.Min((w*0.6)/(Math.Max(rb,rt)*2),(h*0.72)/fh);
   double wb=rb*sc,wt=rt*sc,hh=fh*sc*0.5;
   WpfShapes.Polygon poly=new WpfShapes.Polygon{Stroke=stroke,StrokeThickness=1.5,Fill=fill};
   poly.Points.Add(new Point(cx-wb,cy+hh));poly.Points.Add(new Point(cx+wb,cy+hh));
   poly.Points.Add(new Point(cx+wt,cy-hh));poly.Points.Add(new Point(cx-wt,cy-hh));
   c.Children.Add(poly);
   AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"R1={0:0.##} -> R2={1:0.##} · H={2:0.##}",rb,rt,fh),8,6,dimBrush);
  }else if(kind=="Pyramid"&&v.Length>=3){
   int sides=Math.Max(3,Math.Min(24,(int)Math.Round(v[2])));
   double r=Math.Min(w,h)*0.34;
   WpfShapes.Polygon basePoly=new WpfShapes.Polygon{Stroke=stroke,StrokeThickness=1.4,Fill=fill};
   Point apex=new Point(cx,cy-h*0.35);
   for(int i=0;i<sides;i++){
    double t=2*Math.PI*i/sides;
    Point bp=new Point(cx+r*Math.Cos(t),cy+h*0.18+r*0.42*Math.Sin(t));
    basePoly.Points.Add(bp);
    c.Children.Add(new WpfShapes.Line{X1=bp.X,Y1=bp.Y,X2=apex.X,Y2=apex.Y,Stroke=stroke,StrokeThickness=1.2});
   }
   c.Children.Add(basePoly);
   AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"{0}-Sided Pyramid · R={1:0.##} · H={2:0.##}",sides,v[0],v[1]),8,6,dimBrush);
  }else if(kind=="IBeam"&&v.Length>=4){
   double bw=Math.Max(1e-4,v[0]),bh=Math.Max(1e-4,v[1]),wt=Math.Max(1e-4,Math.Min(bw*0.45,Math.Min(bh*0.45,v[2])));
   double sc=Math.Min((w*0.45)/bw,(h*0.72)/bh);
   double hw=bw*0.5*sc,hh=bh*0.5*sc,hwt=wt*0.5*sc,ft=wt*sc;
   WpfShapes.Polygon poly=new WpfShapes.Polygon{Stroke=stroke,StrokeThickness=1.5,Fill=fill};
   poly.Points.Add(new Point(cx-hw,cy-hh));poly.Points.Add(new Point(cx+hw,cy-hh));
   poly.Points.Add(new Point(cx+hw,cy-hh+ft));poly.Points.Add(new Point(cx+hwt,cy-hh+ft));
   poly.Points.Add(new Point(cx+hwt,cy+hh-ft));poly.Points.Add(new Point(cx+hw,cy+hh-ft));
   poly.Points.Add(new Point(cx+hw,cy+hh));poly.Points.Add(new Point(cx-hw,cy+hh));
   poly.Points.Add(new Point(cx-hw,cy+hh-ft));poly.Points.Add(new Point(cx-hwt,cy+hh-ft));
   poly.Points.Add(new Point(cx-hwt,cy-hh+ft));poly.Points.Add(new Point(cx-hw,cy-hh+ft));
   c.Children.Add(poly);
   AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"I-Beam {0:0.##}×{1:0.##} · L={2:0.##}",bw,bh,v[3]),8,6,dimBrush);
  }else if(kind=="Box"&&v.Length>=3){
   double bw=Math.Max(1e-4,v[0]),bd=Math.Max(1e-4,v[1]),bh=Math.Max(1e-4,v[2]);
   double sc=Math.Min((w*0.5)/(bw+bd*0.5),(h*0.58)/(bh+bd*0.35));
   double sw=bw*sc,sd=bd*sc*0.45,sh=bh*sc;
   double x0=cx-sw*0.5-sd*0.25,y0=cy+sh*0.45;
   WpfShapes.Polygon front=new WpfShapes.Polygon{Stroke=stroke,StrokeThickness=1.4,Fill=fill};
   front.Points.Add(new Point(x0,y0));front.Points.Add(new Point(x0+sw,y0));front.Points.Add(new Point(x0+sw,y0-sh));front.Points.Add(new Point(x0,y0-sh));
   WpfShapes.Polygon top=new WpfShapes.Polygon{Stroke=stroke,StrokeThickness=1.4,Fill=fill};
   top.Points.Add(new Point(x0,y0-sh));top.Points.Add(new Point(x0+sw,y0-sh));top.Points.Add(new Point(x0+sw+sd,y0-sh-sd*0.65));top.Points.Add(new Point(x0+sd,y0-sh-sd*0.65));
   WpfShapes.Polygon side=new WpfShapes.Polygon{Stroke=stroke,StrokeThickness=1.4,Fill=fill};
   side.Points.Add(new Point(x0+sw,y0));side.Points.Add(new Point(x0+sw+sd,y0-sd*0.65));side.Points.Add(new Point(x0+sw+sd,y0-sh-sd*0.65));side.Points.Add(new Point(x0+sw,y0-sh));
   c.Children.Add(front);c.Children.Add(top);c.Children.Add(side);
   AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"{0:0.##} × {1:0.##} × {2:0.##}",bw,bd,bh),8,6,dimBrush);
  }else if(kind=="RoundedBox"&&v.Length>=4){
   double bw=Math.Max(1e-4,v[0]),bd=Math.Max(1e-4,v[1]),bh=Math.Max(1e-4,v[2]),cr=Math.Max(0,v[3]);
   double sc=Math.Min((w*0.55)/bw,(h*0.68)/bh),rw=bw*sc,rh=bh*sc,rr=Math.Min(Math.Min(rw,rh)*0.45,cr*sc);
   WpfShapes.Rectangle r=new WpfShapes.Rectangle{Width=rw,Height=rh,RadiusX=rr,RadiusY=rr,Stroke=stroke,StrokeThickness=1.6,Fill=fill};
   Canvas.SetLeft(r,cx-rw*0.5);Canvas.SetTop(r,cy-rh*0.5);c.Children.Add(r);
   AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"{0:0.##} × {1:0.##} × {2:0.##} · R={3:0.##}",bw,bd,bh,cr),8,6,dimBrush);
  }else if(kind=="Sphere"&&v.Length>=1){
   double sr=Math.Min(w,h)*0.36;
   WpfShapes.Ellipse e=new WpfShapes.Ellipse{Width=sr*2,Height=sr*2,Stroke=stroke,StrokeThickness=1.6,Fill=fill};
   Canvas.SetLeft(e,cx-sr);Canvas.SetTop(e,cy-sr);c.Children.Add(e);
   WpfShapes.Ellipse eq=new WpfShapes.Ellipse{Width=sr*2,Height=sr*0.6,Stroke=dimBrush,StrokeThickness=1,StrokeDashArray=new DoubleCollection{3,3}};
   Canvas.SetLeft(eq,cx-sr);Canvas.SetTop(eq,cy-sr*0.3);c.Children.Add(eq);
   AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"Sphere R={0:0.##}",v[0]),8,6,dimBrush);
  }else if(kind=="Cylinder"&&v.Length>=2){
   double cr=Math.Max(1e-4,v[0]),ch=Math.Max(1e-4,v[1]);
   double sc=Math.Min((w*0.5)/(cr*2),(h*0.68)/ch),rx=cr*sc,hh=ch*sc*0.5,ry=Math.Max(4,rx*0.32);
   WpfShapes.Polygon body=new WpfShapes.Polygon{Stroke=stroke,StrokeThickness=1.5,Fill=fill};
   body.Points.Add(new Point(cx-rx,cy-hh));body.Points.Add(new Point(cx+rx,cy-hh));body.Points.Add(new Point(cx+rx,cy+hh));body.Points.Add(new Point(cx-rx,cy+hh));
   c.Children.Add(body);
   WpfShapes.Ellipse top=new WpfShapes.Ellipse{Width=rx*2,Height=ry*2,Stroke=stroke,StrokeThickness=1.5,Fill=fill};
   Canvas.SetLeft(top,cx-rx);Canvas.SetTop(top,cy-hh-ry);c.Children.Add(top);
   AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"Cylinder R={0:0.##} · H={1:0.##}",cr,ch),8,6,dimBrush);
  }else if(kind=="Cone"&&v.Length>=2){
   double cr=Math.Max(1e-4,v[0]),ch=Math.Max(1e-4,v[1]);
   double sc=Math.Min((w*0.5)/(cr*2),(h*0.68)/ch),rx=cr*sc,hh=ch*sc*0.5;
   WpfShapes.Polygon tri=new WpfShapes.Polygon{Stroke=stroke,StrokeThickness=1.5,Fill=fill};
   tri.Points.Add(new Point(cx,cy-hh));tri.Points.Add(new Point(cx+rx,cy+hh));tri.Points.Add(new Point(cx-rx,cy+hh));
   c.Children.Add(tri);
   AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"Cone R={0:0.##} · H={1:0.##}",cr,ch),8,6,dimBrush);
  }else if(kind=="Torus"&&v.Length>=2){
   double mr=Math.Max(1e-4,v[0]),tr=Math.Max(1e-5,Math.Min(mr*0.8,v[1]));
   double sc=(Math.Min(w,h)*0.36)/(mr+tr),rOut=(mr+tr)*sc,rIn=Math.Max(2,(mr-tr)*sc);
   WpfShapes.Ellipse e1=new WpfShapes.Ellipse{Width=rOut*2,Height=rOut*1.4,Stroke=stroke,StrokeThickness=1.6,Fill=fill};
   Canvas.SetLeft(e1,cx-rOut);Canvas.SetTop(e1,cy-rOut*0.7);c.Children.Add(e1);
   WpfShapes.Ellipse e2=new WpfShapes.Ellipse{Width=rIn*2,Height=rIn*1.4,Stroke=stroke,StrokeThickness=1.4,Fill=new SolidColorBrush(Color.FromRgb(24,31,40))};
   Canvas.SetLeft(e2,cx-rIn);Canvas.SetTop(e2,cy-rIn*0.7);c.Children.Add(e2);
   AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"Torus R={0:0.##} · Tube={1:0.##}",mr,v[1]),8,6,dimBrush);
  }else if(kind=="Helix"&&v.Length>=3){
   double turns=Math.Max(1,Math.Min(12,v[2]));
   WpfShapes.Polyline pl=new WpfShapes.Polyline{Stroke=stroke,StrokeThickness=1.8};
   int pts=(int)(turns*24);double rx=w*0.26,hy=h*0.72;
   for(int i=0;i<=pts;i++){double t=2*Math.PI*turns*i/pts;pl.Points.Add(new Point(cx+rx*Math.Cos(t),cy+hy*0.5-hy*i/pts));}
   c.Children.Add(pl);
   AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"Helix R={0:0.##} · Pitch={1:0.##} · Turns={2:0.#}",v[0],v[1],turns),8,6,dimBrush);
  }else if(kind=="Loft"&&v.Length>=2){
   double lh=Math.Max(1e-4,v[0]),ts=Math.Max(0.1,Math.Min(3.0,v[1]));
   double wb=w*0.28,wt=Math.Min(w*0.42,wb*ts),hh=h*0.32;
   WpfShapes.Polygon p=new WpfShapes.Polygon{Stroke=stroke,StrokeThickness=1.5,Fill=fill};
   p.Points.Add(new Point(cx-wb,cy+hh));p.Points.Add(new Point(cx+wb,cy+hh));p.Points.Add(new Point(cx+wt,cy-hh));p.Points.Add(new Point(cx-wt,cy-hh));
   c.Children.Add(p);
   AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"Loft H={0:0.##} · Scale={1:0.##}",lh,ts),8,6,dimBrush);
  }else if(kind=="Wall"&&v.Length>=3){
   double wl=Math.Max(1e-4,v[0]),wt=Math.Max(1e-4,v[1]),wh=Math.Max(1e-4,v[2]);
   double sc=Math.Min((w*0.72)/wl,(h*0.65)/wh),rw=wl*sc,rh=wh*sc;
   WpfShapes.Rectangle r=new WpfShapes.Rectangle{Width=rw,Height=rh,Stroke=stroke,StrokeThickness=1.6,Fill=fill};
   Canvas.SetLeft(r,cx-rw*0.5);Canvas.SetTop(r,cy-rh*0.5);c.Children.Add(r);
   AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"Wall L={0:0.##} · T={1:0.##} · H={2:0.##}",wl,wt,wh),8,6,dimBrush);
  }else if(kind=="Stair"&&v.Length>=4){
   int cnt=Math.Max(2,Math.Min(24,(int)Math.Round(v[3])));
   double sw=w*0.72/cnt,sh=h*0.65/cnt,x0=cx-w*0.36,y0=cy+h*0.32;
   WpfShapes.Polyline pl=new WpfShapes.Polyline{Stroke=stroke,StrokeThickness=1.8};
   pl.Points.Add(new Point(x0,y0));
   for(int i=0;i<cnt;i++){pl.Points.Add(new Point(x0+i*sw,y0-(i+1)*sh));pl.Points.Add(new Point(x0+(i+1)*sw,y0-(i+1)*sh));}
   c.Children.Add(pl);
   AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"{0} Steps · Rise={1:0.##} · Run={2:0.##}",cnt,v[1],v[2]),8,6,dimBrush);
  }else if(kind=="Roof"&&v.Length>=4){
   double rw=Math.Max(1e-4,v[0]),pitch=Math.Max(5,Math.Min(65,v[2]))*Math.PI/180.0;
   double bw=w*0.62,rh=Math.Min(h*0.36,bw*0.5*Math.Tan(pitch));
   WpfShapes.Polygon tri=new WpfShapes.Polygon{Stroke=stroke,StrokeThickness=1.6,Fill=fill};
   tri.Points.Add(new Point(cx-bw*0.5,cy+rh*0.5));tri.Points.Add(new Point(cx+bw*0.5,cy+rh*0.5));tri.Points.Add(new Point(cx,cy-rh*0.5));
   c.Children.Add(tri);
   AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"Roof {0:0.##}×{1:0.##} · {2:0.#}°",rw,v[1],v[2]),8,6,dimBrush);
  }else if((kind=="LinearArray"||kind=="RadialArray")&&v.Length>=2){
   int cnt=Math.Max(2,Math.Min(20,(int)Math.Round(kind=="LinearArray"?v[3]:v[1])));
   if(kind=="LinearArray"){
    double step=Math.Min(28,(w*0.7)/cnt),x0=cx-(cnt*step)*0.5;
    for(int i=0;i<cnt;i++){WpfShapes.Rectangle r=new WpfShapes.Rectangle{Width=12,Height=22,Stroke=stroke,StrokeThickness=1.2,Fill=fill};Canvas.SetLeft(r,x0+i*step);Canvas.SetTop(r,cy-11);c.Children.Add(r);}
   }else{
    double rad=Math.Min(w,h)*0.3;
    for(int i=0;i<cnt;i++){double t=2*Math.PI*i/cnt;WpfShapes.Rectangle r=new WpfShapes.Rectangle{Width=10,Height=10,Stroke=stroke,StrokeThickness=1.2,Fill=fill};Canvas.SetLeft(r,cx+rad*Math.Cos(t)-5);Canvas.SetTop(r,cy+rad*Math.Sin(t)-5);c.Children.Add(r);}
   }
   AddPreviewLabel(c,kind+" · "+cnt+" Copies",8,6,dimBrush);
  }else if(kind=="Dome"&&v.Length>=1){
   double dr=Math.Min(w,h)*0.36;
   WpfShapes.Polygon p=new WpfShapes.Polygon{Stroke=stroke,StrokeThickness=1.5,Fill=fill};
   for(int i=0;i<=24;i++){double t=Math.PI*i/24;p.Points.Add(new Point(cx+dr*Math.Cos(t),cy+dr*0.45-dr*0.9*Math.Sin(t)));}
   c.Children.Add(p);AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"Dome R={0:0.##}",v[0]),8,6,dimBrush);
  }else if(kind=="HollowTube"&&v.Length>=3){
   double rOut=Math.Max(1e-4,v[0]),rIn=Math.Max(1e-5,Math.Min(rOut*0.9,v[1]));
   double sc=(Math.Min(w,h)*0.35)/rOut;
   WpfShapes.Ellipse e1=new WpfShapes.Ellipse{Width=rOut*2*sc,Height=rOut*2*sc,Stroke=stroke,StrokeThickness=1.5,Fill=fill};Canvas.SetLeft(e1,cx-rOut*sc);Canvas.SetTop(e1,cy-rOut*sc);c.Children.Add(e1);
   WpfShapes.Ellipse e2=new WpfShapes.Ellipse{Width=rIn*2*sc,Height=rIn*2*sc,Stroke=stroke,StrokeThickness=1.4,Fill=new SolidColorBrush(Color.FromRgb(24,31,40))};Canvas.SetLeft(e2,cx-rIn*sc);Canvas.SetTop(e2,cy-rIn*sc);c.Children.Add(e2);
   AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"Pipe OD={0:0.##} · ID={1:0.##} · H={2:0.##}",rOut*2,rIn*2,v[2]),8,6,dimBrush);
  }else if(kind=="HexNut"&&v.Length>=3){
   double rOut=Math.Max(1e-4,v[0]),rIn=Math.Max(1e-5,Math.Min(rOut*0.8,v[1])),sc=(Math.Min(w,h)*0.36)/rOut;
   WpfShapes.Polygon hex=new WpfShapes.Polygon{Stroke=stroke,StrokeThickness=1.5,Fill=fill};
   for(int i=0;i<6;i++){double t=i*Math.PI/3;hex.Points.Add(new Point(cx+rOut*sc*Math.Cos(t),cy+rOut*sc*Math.Sin(t)));}
   c.Children.Add(hex);
   WpfShapes.Ellipse bore=new WpfShapes.Ellipse{Width=rIn*2*sc,Height=rIn*2*sc,Stroke=stroke,StrokeThickness=1.4,Fill=new SolidColorBrush(Color.FromRgb(24,31,40))};Canvas.SetLeft(bore,cx-rIn*sc);Canvas.SetTop(bore,cy-rIn*sc);c.Children.Add(bore);
   AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"Hex Nut R={0:0.##} · Bore={1:0.##} · H={2:0.##}",rOut,rIn,v[2]),8,6,dimBrush);
  }else if(kind=="Capsule"&&v.Length>=2){
   double cr=Math.Max(1e-4,v[0]),ch=Math.Max(0,v[1]),sc=Math.Min((w*0.5)/(cr*2),(h*0.72)/(ch+2*cr));
   double cw=cr*2*sc,totH=(ch+2*cr)*sc;
   WpfShapes.Rectangle r=new WpfShapes.Rectangle{Width=cw,Height=totH,RadiusX=cr*sc,RadiusY=cr*sc,Stroke=stroke,StrokeThickness=1.6,Fill=fill};Canvas.SetLeft(r,cx-cw*0.5);Canvas.SetTop(r,cy-totH*0.5);c.Children.Add(r);
   AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"Capsule R={0:0.##} · Body={1:0.##}",cr,ch),8,6,dimBrush);
  }else if(kind=="Spring"&&v.Length>=4){
   double turns=Math.Max(1,Math.Min(14,v[3]));
   WpfShapes.Polyline pl=new WpfShapes.Polyline{Stroke=stroke,StrokeThickness=3.0};
   int pts=(int)(turns*20);double rx=w*0.26,hy=h*0.72;
   for(int i=0;i<=pts;i++){double t=2*Math.PI*turns*i/pts;pl.Points.Add(new Point(cx+rx*Math.Cos(t),cy+hy*0.5-hy*i/pts));}
   c.Children.Add(pl);AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"Spring R={0:0.##} · Wire={1:0.##} · Turns={2:0.#}",v[0],v[1],turns),8,6,dimBrush);
  }else if(kind=="Wedge"&&v.Length>=3){
   double ww=Math.Max(1e-4,v[0]),wh=Math.Max(1e-4,v[2]),sc=Math.Min((w*0.65)/ww,(h*0.65)/wh);
   WpfShapes.Polygon p=new WpfShapes.Polygon{Stroke=stroke,StrokeThickness=1.5,Fill=fill};
   p.Points.Add(new Point(cx-ww*0.5*sc,cy+wh*0.5*sc));p.Points.Add(new Point(cx+ww*0.5*sc,cy+wh*0.5*sc));p.Points.Add(new Point(cx+ww*0.5*sc,cy-wh*0.5*sc));
   c.Children.Add(p);AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"Wedge {0:0.##}×{1:0.##} · H={2:0.##}",ww,v[1],wh),8,6,dimBrush);
  }else if(kind=="Star"&&v.Length>=4){
   double rOut=Math.Max(1e-4,v[0]),rIn=Math.Max(1e-5,Math.Min(rOut*0.9,v[1]));int pts=Math.Max(3,Math.Min(24,(int)Math.Round(v[2])));
   double sc=(Math.Min(w,h)*0.38)/rOut;WpfShapes.Polygon st=new WpfShapes.Polygon{Stroke=stroke,StrokeThickness=1.5,Fill=fill};
   for(int i=0;i<pts*2;i++){double r=(i%2==0?rOut:rIn)*sc,a=2*Math.PI*i/(pts*2);st.Points.Add(new Point(cx+r*Math.Cos(a),cy-r*Math.Sin(a)));}
   c.Children.Add(st);AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"{0}-Pt Star · R={1:0.##} · H={2:0.##}",pts,rOut,v[3]),8,6,dimBrush);
  }else if((kind=="LBracket"||kind=="CChannel")&&v.Length>=4){
   double sw=Math.Max(1e-4,v[0]),sh=Math.Max(1e-4,v[1]),st=Math.Max(1e-5,Math.Min(sw*0.4,Math.Min(sh*0.4,v[2])));
   double sc=Math.Min((w*0.5)/sw,(h*0.68)/sh),pw=sw*sc,ph=sh*sc,pt=st*sc;
   WpfShapes.Polygon p=new WpfShapes.Polygon{Stroke=stroke,StrokeThickness=1.5,Fill=fill};
   if(kind=="LBracket"){
    p.Points.Add(new Point(cx-pw*0.5,cy-ph*0.5));p.Points.Add(new Point(cx-pw*0.5+pt,cy-ph*0.5));p.Points.Add(new Point(cx-pw*0.5+pt,cy+ph*0.5-pt));
    p.Points.Add(new Point(cx+pw*0.5,cy+ph*0.5-pt));p.Points.Add(new Point(cx+pw*0.5,cy+ph*0.5));p.Points.Add(new Point(cx-pw*0.5,cy+ph*0.5));
   }else{
    p.Points.Add(new Point(cx+pw*0.5,cy-ph*0.5));p.Points.Add(new Point(cx-pw*0.5,cy-ph*0.5));p.Points.Add(new Point(cx-pw*0.5,cy+ph*0.5));p.Points.Add(new Point(cx+pw*0.5,cy+ph*0.5));
    p.Points.Add(new Point(cx+pw*0.5,cy+ph*0.5-pt));p.Points.Add(new Point(cx-pw*0.5+pt,cy+ph*0.5-pt));p.Points.Add(new Point(cx-pw*0.5+pt,cy-ph*0.5+pt));p.Points.Add(new Point(cx+pw*0.5,cy-ph*0.5+pt));
   }
   c.Children.Add(p);AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"{0} {1:0.##}×{2:0.##} · L={3:0.##}",kind,sw,sh,v[3]),8,6,dimBrush);
  }else if(kind=="Truss"&&v.Length>=3){
   double bw=w*0.65,bh=h*0.52;
   WpfShapes.Polygon p=new WpfShapes.Polygon{Stroke=stroke,StrokeThickness=1.5,Fill=fill};
   p.Points.Add(new Point(cx-bw*0.5,cy+bh*0.5));p.Points.Add(new Point(cx+bw*0.5,cy+bh*0.5));p.Points.Add(new Point(cx,cy-bh*0.5));
   c.Children.Add(p);AddPreviewLabel(c,string.Format(CultureInfo.InvariantCulture,"Truss Span={0:0.##} · H={1:0.##} · D={2:0.##}",v[0],v[1],v[2]),8,6,dimBrush);
  }else{
   double rx=Math.Min(w,h)*0.28;
   WpfShapes.Rectangle r=new WpfShapes.Rectangle{Width=rx*1.8,Height=rx*1.2,Stroke=stroke,StrokeThickness=1.5,Fill=fill};
   Canvas.SetLeft(r,cx-rx*0.9);Canvas.SetTop(r,cy-rx*0.6);c.Children.Add(r);
   AddPreviewLabel(c,kind+" Live Preview",8,6,dimBrush);
  }
 }
 static void AddPreviewLabel(Canvas c,string text,double x,double y,Brush b){
  TextBlock tb=new TextBlock{Text=text,Foreground=b,FontSize=11};
  Canvas.SetLeft(tb,x);Canvas.SetTop(tb,y);c.Children.Add(tb);
 }
 void CreatePrimitive(string kind){Point3D anchor=Workspace.WorldCursor;double size=Math.Max(.01,Workspace.WidthWorld*.02);double[] n;Model model=null;int segments=Math.Min(96,Workspace.CurveSegments);switch(kind){
  case "Box":n=Parameters("Box",new[]{"Width","Depth","Height"},new[]{size*2,size*2,size*2},null,"Box");if(n!=null){model=ModelIO.Box("Box",anchor.X,anchor.Y,anchor.Z,n[0],n[1],n[2],Surfaces.DefaultColor(activeFinish));model.Parametric=new ParametricSpec{Kind="Box",Origin=anchor};model.Parametric.Set("Width",n[0]);model.Parametric.Set("Depth",n[1]);model.Parametric.Set("Height",n[2]);}break;
  case "RoundedBox":n=Parameters("Rounded Box",new[]{"Width","Depth","Height","Corner radius"},new[]{size*2,size*2,size*2,size*.2},null,"RoundedBox");if(n!=null){model=Shapes.RoundedBox(anchor+new Vector3D(0,0,n[2]/2),n[0],n[1],n[2],n[3],Math.Max(8,segments/4));model.Parametric=new ParametricSpec{Kind="RoundedBox",Origin=anchor};model.Parametric.Set("Width",n[0]);model.Parametric.Set("Depth",n[1]);model.Parametric.Set("Height",n[2]);model.Parametric.Set("CornerRadius",n[3]);}break;
  case "Sphere":n=Parameters("Sphere",new[]{"Radius"},new[]{size},null,"Sphere");if(n!=null){model=Shapes.Sphere(anchor+new Vector3D(0,0,n[0]),n[0],segments);model.Parametric=new ParametricSpec{Kind="Sphere",Origin=anchor};model.Parametric.Set("Radius",n[0]);model.Parametric.Set("Segments",segments);}break;
  case "Cylinder":case "Cone":n=Parameters(kind,new[]{"Radius","Height"},new[]{size,size*2},null,kind);if(n!=null){model=kind=="Cylinder"?Shapes.Cylinder(anchor,n[0],n[1],segments):Shapes.Cone(anchor,n[0],n[1],segments);model.Parametric=new ParametricSpec{Kind=kind,Origin=anchor};model.Parametric.Set("Radius",n[0]);model.Parametric.Set("Height",n[1]);model.Parametric.Set("Segments",segments);}break;
  case "Torus":n=Parameters("Torus",new[]{"Major radius","Tube radius"},new[]{size,size*.25},null,"Torus");if(n!=null){model=Shapes.Torus(anchor+new Vector3D(0,0,n[1]),n[0],n[1],segments);model.Parametric=new ParametricSpec{Kind="Torus",Origin=anchor};model.Parametric.Set("MajorRadius",n[0]);model.Parametric.Set("TubeRadius",n[1]);model.Parametric.Set("Segments",segments);}break;
  case "Helix":n=Parameters("Helix",new[]{"Radius","Pitch per turn","Turns"},new[]{size,size*.5,3.0},null,"Helix");if(n!=null)model=Shapes.Helix(anchor,n[0],n[1],n[2],segments);break;
  case "Arch":n=Parameters("Architectural Arch",new[]{"Span","Height","Depth","Thickness"},new[]{size*3,size*2.2,size*0.8,size*0.35},null,"Arch");if(n!=null)model=SolidCraftModeling.CreateArch(anchor,n[0],n[1],n[2],n[3],Math.Max(12,segments/2));break;
  case "Frustum":n=Parameters("Tapered Column / Frustum",new[]{"Bottom radius","Top radius","Height"},new[]{size,size*0.65,size*2.5},null,"Frustum");if(n!=null)model=SolidCraftModeling.CreateFrustum(anchor,n[0],n[1],n[2],segments);break;
  case "Pyramid":n=Parameters("Pyramid",new[]{"Base radius","Height","Sides"},new[]{size*1.4,size*2.0,4},null,"Pyramid");if(n!=null)model=SolidCraftModeling.CreatePyramid(anchor,n[0],n[1],(int)Math.Round(n[2]));break;
  case "Gear":n=Parameters("Spur Gear",new[]{"Pitch radius","Tooth depth","Teeth","Thickness"},new[]{size*1.4,size*0.25,16,size*0.4},null,"Gear");if(n!=null)model=SolidCraftModeling.CreateGear(anchor,n[0],n[1],(int)Math.Round(n[2]),n[3]);break;
  case "IBeam":n=Parameters("Structural I-Beam",new[]{"Width","Height","Web/Flange","Length"},new[]{size,size*1.6,size*0.18,size*5.0},null,"IBeam");if(n!=null)model=SolidCraftModeling.CreateIBeam(anchor+new Vector3D(0,0,n[1]*0.5),n[0],n[1],n[2],n[2],n[3]);break;
  case "Dome":n=Parameters("Architectural Dome",new[]{"Radius"},new[]{size*1.5},null,"Dome");if(n!=null)model=SolidCraftModeling.CreateDome(anchor,n[0],segments);break;
  case "HollowTube":n=Parameters("Hollow Pipe / Tube",new[]{"Outer radius","Inner radius","Height"},new[]{size*1.2,size*0.8,size*3.0},null,"HollowTube");if(n!=null)model=SolidCraftModeling.CreateHollowTube(anchor,n[0],n[1],n[2],segments);break;
  case "HexNut":n=Parameters("Hex Nut",new[]{"Outer radius","Bore radius","Height"},new[]{size*1.2,size*0.55,size*0.8},null,"HexNut");if(n!=null)model=SolidCraftModeling.CreateHexNut(anchor,n[0],n[1],n[2]);break;
  case "Capsule":n=Parameters("Capsule",new[]{"Radius","Cylinder height"},new[]{size,size*2.0},null,"Capsule");if(n!=null)model=SolidCraftModeling.CreateCapsule(anchor,n[0],n[1],segments);break;
  case "Spring":n=Parameters("Helical Spring",new[]{"Coil radius","Wire radius","Pitch","Turns"},new[]{size*1.2,size*0.2,size*0.65,5.0},null,"Spring");if(n!=null)model=SolidCraftModeling.CreateSpring(anchor,n[0],n[1],n[2],n[3],Math.Min(24,segments));break;
  case "Wedge":n=Parameters("Wedge / Ramp",new[]{"Width","Depth","Height"},new[]{size*2.5,size*1.5,size*1.4},null,"Wedge");if(n!=null)model=SolidCraftModeling.CreateWedge(anchor,n[0],n[1],n[2]);break;
  case "Star":n=Parameters("Star Prism",new[]{"Outer radius","Inner radius","Points","Height"},new[]{size*1.6,size*0.7,5,size*0.8},null,"Star");if(n!=null)model=SolidCraftModeling.CreateStarPrism(anchor,n[0],n[1],(int)Math.Round(n[2]),n[3]);break;
  case "LBracket":n=Parameters("Structural L-Angle",new[]{"Width","Height","Thickness","Length"},new[]{size*1.2,size*1.2,size*0.2,size*4.0},null,"LBracket");if(n!=null)model=SolidCraftModeling.CreateLBracket(anchor,n[0],n[1],n[2],n[3]);break;
  case "CChannel":n=Parameters("Structural C-Channel",new[]{"Width","Height","Thickness","Length"},new[]{size*0.9,size*1.6,size*0.18,size*4.0},null,"CChannel");if(n!=null)model=SolidCraftModeling.CreateCChannel(anchor+new Vector3D(0,0,n[1]*0.5),n[0],n[1],n[2],n[3]);break;
  case "Truss":n=Parameters("Roof Truss / Prism",new[]{"Span","Height","Depth"},new[]{size*4.0,size*1.5,size*0.4},null,"Truss");if(n!=null)model=SolidCraftModeling.CreateTruss(anchor,n[0],n[1],n[2]);break;
 }if(model!=null){model.Finish=activeFinish;model.Color=Surfaces.DefaultColor(activeFinish);Workspace.BeginInteractivePlacement(model,anchor);}}
 void CreateLoft(){
  var objs=Workspace.Selection.Where(c=>c.Model!=null&&c.Model.Faces.Count>0).Select(c=>c.Model).Distinct().ToList();
  Model lofted=null;
  if(objs.Count>=2){
   var p0=objs[0].Faces[0].Select(i=>objs[0].Vertices[i]).ToList();
   var p1=objs[1].Faces[0].Select(i=>objs[1].Vertices[i]).ToList();
   lofted=SolidCraftModeling.LoftProfiles(new IList<Point3D>[]{p0,p1},6);
  }else if(Workspace.Selected>=0&&Workspace.Selected<Document.Items.Count){
   Model src=Document.Items[Workspace.Selected];
   int fi=Workspace.Face>=0&&Workspace.Face<src.Faces.Count?Workspace.Face:0;
   if(src.Faces.Count==0)throw new Exception("Select a face or two profiles to Loft.");
   double size=Math.Max(.01,Workspace.WidthWorld*.02);
   double[] n=Parameters("Loft Selected Face",new[]{"Height","Top scale","Smooth steps"},new[]{size*2,0.65,6},null,"Loft");
   if(n==null)return;
   var p0=src.Faces[fi].Select(i=>src.Vertices[i]).ToList();
   Vector3D fn=src.Normal(fi);
   Point3D c0=new Point3D();foreach(var p in p0){c0.X+=p.X;c0.Y+=p.Y;c0.Z+=p.Z;}c0=new Point3D(c0.X/p0.Count,c0.Y/p0.Count,c0.Z/p0.Count);
   var p1=p0.Select(p=>c0+fn*n[0]+(p-c0)*n[1]).ToList();
   lofted=SolidCraftModeling.LoftProfiles(new IList<Point3D>[]{p0,p1},Math.Max(1,(int)Math.Round(n[2])));
   lofted.Finish=src.GetFaceFinish(fi);lofted.Color=src.GetFaceColor(fi);
  }
  if(lofted!=null){Document.Graph.CreateComponent(lofted,lofted.Name);Document.Add(lofted);Workspace.Select(Document.Items.Count-1,0);Workspace.Fit();}
 }
 List<List<Point3D>> SelectedChains(){
  var edgeSel=Workspace.Selection.Where(c=>c.IsEdge&&c.Model!=null&&c.A>=0&&c.B>=0&&c.A<c.Model.Vertices.Count&&c.B<c.Model.Vertices.Count).ToList();
  if(edgeSel.Count>0){
   List<Edge> edges=edgeSel.Select(c=>new Edge(c.Model.Vertices[c.A],c.Model.Vertices[c.B])).ToList();
   return BlenderTools.ChainEdges(edges);
  }
  if(Workspace.Selected<0||Workspace.Selected>=Document.Items.Count)throw new Exception("Select an edge, curve, or path first.");
  Model source=Document.Items[Workspace.Selected];
  if(source.Wires.Count==1&&source.Faces.Count==0)return new List<List<Point3D>>{source.Wires[0].Select(i=>source.Vertices[i]).ToList()};
  if(source.Wires.Count>0){
   List<Edge> wireEdges=new List<Edge>();
   foreach(int[] w in source.Wires)for(int i=1;i<w.Length;i++)wireEdges.Add(new Edge(source.Vertices[w[i-1]],source.Vertices[w[i]]));
   if(wireEdges.Count>0)return BlenderTools.ChainEdges(wireEdges);
  }
  if(Workspace.Face>=0&&Workspace.Face<source.Faces.Count){
   int[] f=source.Faces[Workspace.Face];
   return new List<List<Point3D>>{f.Concat(new[]{f[0]}).Select(i=>source.Vertices[i]).ToList()};
  }
  if(source.Faces.Count==1)return new List<List<Point3D>>{source.Faces[0].Concat(new[]{source.Faces[0][0]}).Select(i=>source.Vertices[i]).ToList()};
  throw new Exception("Select one or more edges, a curve/line path, or a single face.");
 }
 IList<Point3D> SelectedPath(){
  List<List<Point3D>> chains=SelectedChains();
  if(chains.Count==0)throw new Exception("Select a path or edges first.");
  return chains.OrderByDescending(c=>c.Count).First();
 }
 void CreateTube(){
  List<List<Point3D>> chains=SelectedChains();
  double defaultR=Workspace.Selected>=0&&Workspace.Selected<Document.Items.Count?Math.Max(.05,Geometry.Bounds(new[]{Document.Items[Workspace.Selected]}).SizeX*.04):0.25;
  double[] values=Parameters("Pipe / Sweep Along Path",new[]{"Tube radius"},new[]{defaultR},"Converts selected edges, lines, or curves into a closed 3D tube.");
  if(values==null)return;
  int segs=Math.Min(48,Workspace.CurveSegments);
  Model combined=null;
  foreach(List<Point3D> ch in chains){
   if(ch.Count<2)continue;
   Model t=Shapes.Tube(ch,values[0],segs);
   if(combined==null)combined=t;
   else{
    int off=combined.Vertices.Count;
    combined.Vertices.AddRange(t.Vertices);
    foreach(int[] f in t.Faces)combined.Faces.Add(f.Select(vi=>vi+off).ToArray());
   }
  }
  if(combined==null)throw new Exception("Select a valid path or edges with at least two points.");
  combined.Finish=activeFinish;combined.Color=Surfaces.DefaultColor(activeFinish);
  Document.Add(combined);Workspace.Select(Document.Items.Count-1,0);Workspace.Fit();
 }
 void SubdivideSelected(){
  if(Workspace.Selected<0||Workspace.Selected>=Document.Items.Count)return;
  Model res=BlenderTools.Subdivide(Document.Items[Workspace.Selected]);
  Document.Checkpoint();Document.Items[Workspace.Selected]=res;Document.Notify();
  Workspace.Select(Workspace.Selected,-1);
  Workspace.Report("Subdivided mesh: "+res.Faces.Count+" faces.");
 }
 void MirrorSelected(){
  if(Workspace.Selected<0||Workspace.Selected>=Document.Items.Count)return;
  string ax=Workspace.AxisConstraint.Length>0?Workspace.AxisConstraint:"X";
  Model src=Document.Items[Workspace.Selected];
  Model res=BlenderTools.Mirror(src,ax,false);
  if(Workspace.CopyMode){
   Rect3D b=src.Bounds();
   Matrix3D tr=Matrix3D.Identity;
   if(ax=="X")tr.Translate(new Vector3D(b.SizeX*1.05,0,0));
   else if(ax=="Y")tr.Translate(new Vector3D(0,b.SizeY*1.05,0));
   else tr.Translate(new Vector3D(0,0,b.SizeZ*1.05));
   res.Transform(tr);
   Document.Add(res);
   Workspace.Select(Document.Items.Count-1,-1);
   Workspace.Report("Created mirrored copy next to object along "+ax+" axis.");
  }else{
   res.Name=src.Name;
   Document.Checkpoint();
   Document.Items[Workspace.Selected]=res;
   Document.Notify();
   Workspace.Select(Workspace.Selected,-1);
   Workspace.Report("Flipped object along "+ax+" axis.");
  }
 }
 void FillSelectedEdges(){
  List<List<Point3D>> chains=SelectedChains();
  List<Point3D> loop=chains.OrderByDescending(c=>c.Count).FirstOrDefault();
  if(loop==null||loop.Count<3)throw new Exception("Select at least 3 connected edges or a closed path to fill a face.");
  if((loop[0]-loop[loop.Count-1]).Length<1e-4)loop.RemoveAt(loop.Count-1);
  if(loop.Count<3)throw new Exception("Need at least 3 distinct vertices to form a face.");
  Model face=Model.Profile(loop,"Filled Face");
  Document.Add(face);
  Workspace.Select(Document.Items.Count-1,0);
  Workspace.Report("Filled face from selected edges.");
 }
 void ExtrudeSelectedEdges(){
  List<List<Point3D>> chains=SelectedChains();
  string ax=Workspace.AxisConstraint.Length>0?Workspace.AxisConstraint:"Z";
  double[] n=Parameters("Extrude Edges",new[]{"Extrude distance along "+ax},new[]{2.0});
  if(n==null)return;
  Vector3D delta=InferenceMath.Axis(ax)*n[0];
  Model combined=null;
  foreach(List<Point3D> ch in chains){
   if(ch.Count<2)continue;
   Model wall=BlenderTools.ExtrudePath(ch,delta);
   if(combined==null)combined=wall;
   else{
    int off=combined.Vertices.Count;
    combined.Vertices.AddRange(wall.Vertices);
    foreach(int[] f in wall.Faces)combined.Faces.Add(f.Select(vi=>vi+off).ToArray());
   }
  }
  if(combined==null)throw new Exception("Select edges or a path to extrude.");
  combined.Finish=activeFinish;combined.Color=Surfaces.DefaultColor(activeFinish);
  Document.Add(combined);Workspace.Select(Document.Items.Count-1,0);
 }
 void WireframeTubesSelected(){
  List<Edge> edges=new List<Edge>();
  var edgeSel=Workspace.Selection.Where(c=>c.IsEdge&&c.Model!=null&&c.A>=0&&c.B>=0&&c.A<c.Model.Vertices.Count&&c.B<c.Model.Vertices.Count).ToList();
  if(edgeSel.Count>0)edges.AddRange(edgeSel.Select(c=>new Edge(c.Model.Vertices[c.A],c.Model.Vertices[c.B])));
  else if(Workspace.Selected>=0&&Workspace.Selected<Document.Items.Count)edges.AddRange(Workspace.CachedEdges(Document.Items[Workspace.Selected]));
  if(edges.Count==0)throw new Exception("Select an object or edges first.");
  double[] n=Parameters("Convert Edges to Tubes",new[]{"Tube radius"},new[]{0.15});
  if(n==null)return;
  Model m=BlenderTools.WireframeToTubes(edges,n[0],Math.Min(16,Workspace.CurveSegments));
  m.Finish=activeFinish;m.Color=Surfaces.DefaultColor(activeFinish);
  Document.Add(m);Workspace.Select(Document.Items.Count-1,0);
 }
 void CreateRevolve(){IList<Point3D> path=SelectedPath();string axis=Workspace.AxisConstraint.Length>0?Workspace.AxisConstraint:"Z";if(MessageBox.Show(this,"Revolve 360° around "+axis+" through the origin.\nUse X/Y/Z locks to choose another axis before running this command.\nThe profile must be planar and lie on one side of the axis.","Revolve / Lathe",MessageBoxButton.OKCancel)!=MessageBoxResult.OK)return;Model model=Shapes.Revolve(path,new Point3D(),InferenceMath.Axis(axis),Math.Min(96,Workspace.CurveSegments));Document.Add(model);Workspace.Select(Document.Items.Count-1,0);Workspace.Fit();}
 void RoundProfile(bool chamfer){if(Workspace.Selected<0)return;Model source=Document.Items[Workspace.Selected];if(source.Faces.Count!=1)throw new Exception("Round/chamfer is applied to a single planar profile before extrusion. Use Rounded Box for a solid with all edges rounded.");double[] n=Parameters(chamfer?"Chamfer Profile":"Round Profile Corners",new[]{chamfer?"Setback distance":"Corner radius"},new[]{Workspace.CornerRadius});if(n==null)return;Model rounded=Shapes.RoundProfile(source,0,n[0],Workspace.CurveSegments,chamfer);rounded.Name=source.Name;Document.Checkpoint();Document.Items[Workspace.Selected]=rounded;Document.Notify();Workspace.Face=0;}
 void SmoothSelected(){if(Workspace.Selected<0)return;double[] n=Parameters("Smooth Shading",new[]{"Crease angle · degrees","Texture tile size"},new[]{45.0,Document.Items[Workspace.Selected].TextureSize},"Smoothing changes surface normals, not mesh dimensions. Edges above the crease angle stay sharp.");if(n==null)return;if(n[0]<0||n[0]>180||n[1]<=0)throw new Exception("Use a crease angle from 0 to 180 and a positive texture size.");Document.Checkpoint();Model model=Document.Items[Workspace.Selected];model.SmoothAngle=n[0];model.TextureSize=n[1];Document.Notify();}
 void LinearArrayDialog(){double[] n=Parameters("Linear Array",new[]{"Offset X","Offset Y","Offset Z","Copies"},new[]{1.0,0,0,5},null,"LinearArray");if(n!=null)Workspace.LinearArray(new Vector3D(n[0],n[1],n[2]),(int)n[3],false);}
 void RadialArrayDialog(){string axis=Workspace.AxisConstraint.Length>0?Workspace.AxisConstraint:"Z";double[] n=Parameters("Radial Array",new[]{"Angle per copy · degrees","Copies"},new[]{30.0,11},"Rotation axis: "+axis+" through world origin. Choose X/Y/Z in the toolbar before running this command.","RadialArray");if(n!=null)Workspace.RadialArray(new Point3D(),axis,n[0],(int)n[1]);}
 void InspectMesh(){if(Workspace.Selected>=0)MessageBox.Show(this,MeshHealth.Inspect(Document.Items[Workspace.Selected]).ToString(),"Mesh Inspector");}
 void RepairMesh(bool cap){if(Workspace.Selected<0)return;Model source=Document.Items[Workspace.Selected],result=cap?MeshHealth.CapPlanarHoles(source):MeshHealth.Repair(source);Document.Checkpoint();Document.Items[Workspace.Selected]=result;Document.Notify();MeshReport report=MeshHealth.Inspect(result);Workspace.Report("Mesh updated · "+report.BoundaryEdges+" boundary edges · "+report.NonManifoldEdges+" non-manifold edges");}
 void LoadProDemo(bool printable){if(!Discard())return;Document.Replace(ProExamples.LoadTemplate(printable));Document.Unit=ModelIO.LastLoadedUnit;filePath=null;Workspace.SetStyle(true);Workspace.Yaw=-55;Workspace.Pitch=24;Workspace.SetView("Perspective");Workspace.Fit();UpdateTitle();}
}
public static class ProExamples {
 public static List<Model> LoadTemplate(bool printable){
  string name=printable?"printable-vase.cadsketch":"product-studio.cadsketch";
  string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"pro-examples",name);
  if(File.Exists(path))return ModelIO.Decode(File.ReadAllText(path));
  ModelIO.LastLoadedUnit="mm";
  return printable?Printable():Product();
 }
 public static List<Model> Product(){List<Model> models=new List<Model>();Model body=Shapes.RoundedBox(new Point3D(0,0,2),8,5,4,.55,14);body.Name="Rounded enclosure";body.Finish="Metal · Brushed Steel";body.Color=Color.FromRgb(165,177,187);models.Add(body);Model dial=Shapes.Cylinder(new Point3D(0,-.4,4),1.15,.45,64);dial.Name="Control dial";dial.Finish="Plastic · Matte";dial.Color=Color.FromRgb(35,70,77);models.Add(dial);Model ring=Shapes.Torus(new Point3D(0,-.4,4.48),.73,.09,64);ring.Name="Gold accent ring";ring.Finish="Gold";ring.Color=Color.FromRgb(205,151,83);models.Add(ring);Model sphere=Shapes.Sphere(new Point3D(-5.8,0,1.65),1.65,48);sphere.Name="Glass sphere";sphere.Finish="Glass · Clear";sphere.Color=Color.FromRgb(153,202,218);models.Add(sphere);Model ceramic=Shapes.Torus(new Point3D(6,0,1.5),1.4,.45,64);Matrix3D rotate=Matrix3D.Identity;rotate.RotateAt(new Quaternion(new Vector3D(1,0,0),68),new Point3D(6,0,1.5));ceramic.Transform(rotate);Matrix3D settle=Matrix3D.Identity;settle.Translate(new Vector3D(0,0,-ceramic.Bounds().Z));ceramic.Transform(settle);ceramic.Name="Ceramic torus";ceramic.Color=Color.FromRgb(186,97,67);ceramic.Finish="Ceramic · Glossy";models.Add(ceramic);return models;}
 public static List<Model> Printable(){double[,] section={{0,0},{1.2,0},{1.5,.3},{1.5,2},{1.8,2.5},{1.8,3},{1.5,3},{1.5,2.7},{1.2,2.2},{1.2,.3},{0,.3},{0,0}};List<Point3D> profile=new List<Point3D>();for(int i=0;i<section.GetLength(0);i++)profile.Add(new Point3D(section[i,0],0,section[i,1]));Model vase=Shapes.Revolve(profile,new Point3D(),new Vector3D(0,0,1),64);vase.Name="Printable hollow vase";vase.Color=Color.FromRgb(75,137,145);vase.Finish="Ceramic · Glossy";return new List<Model>{vase};}
}
public class PrintWindow:Window {
 List<Model> all;int selected;CheckBox selection=new CheckBox{Content="Selection only"};TextBox report=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};UnitPicker units;
 public PrintWindow(Window owner,List<Model> models,int index){Owner=owner;all=models;selected=index;Title="3D Printing — Mesh Check, Units & Export";Width=590;Height=Math.Min(700,SystemParameters.WorkArea.Height);WindowStartupLocation=WindowStartupLocation.CenterOwner;DockPanel root=new DockPanel{Margin=new Thickness(20)};Content=root;StackPanel top=new StackPanel();DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);top.Children.Add(new TextBlock{Text="3D PRINT EXPORT",FontSize=21,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,10)});selection.IsEnabled=selected>=0;selection.IsChecked=selected>=0;top.Children.Add(selection);units=new UnitPicker(models);top.Children.Add(units);StackPanel bottom=new StackPanel();DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);bottom.Children.Add(new TextBlock{Text="STL has no unit tag: use the same unit in your slicer. 3MF stores its unit.\nClosed shells are checked individually; overlapping solids are not automatically united.",Foreground=Brushes.SlateGray,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,10,0,10)});WrapPanel buttons=new WrapPanel();bottom.Children.Add(buttons);foreach(string format in new[]{"STL","3MF"}){string kind=format;Button save=new Button{Content="Export "+format,Padding=new Thickness(17,8,17,8),Margin=new Thickness(0,0,10,0)};save.Click+=(s,e)=>Export(kind);buttons.Children.Add(save);}root.Children.Add(report);selection.Click+=(s,e)=>Refresh();Refresh();}
 IEnumerable<Model> Source(){return selection.IsChecked==true&&selected>=0?new[]{all[selected]}:all.Where(m=>m.Visible);}
 void Refresh(){List<Model> surfaces=Source().Where(m=>m.Faces.Count>0).ToList();report.Text=string.Join("\n\n",surfaces.Select(m=>MeshHealth.Inspect(m).ToString()));if(surfaces.Count==0)report.Text="No mesh surfaces. Extrude a profile or sweep a curve first.";}
 void Export(string kind){try{ExportOptions options=units.Options;List<Model> source=Source().ToList();PrintExport.Prepare(source);SaveFileDialog dialog=new SaveFileDialog{Filter=kind+" mesh|*."+kind.ToLowerInvariant(),DefaultExt="."+kind.ToLowerInvariant(),FileName="model."+kind.ToLowerInvariant()};if(dialog.ShowDialog(this)!=true)return;if(kind=="STL")PrintExport.Stl(dialog.FileName,source,options);else PrintExport.ThreeMf(dialog.FileName,source,options);MessageBox.Show(this,"Exported in "+options.Unit.Name+".\n"+dialog.FileName,"3D Printing");}catch(Exception ex){MessageBox.Show(this,ex.Message,"Mesh export");}}
}
public class ExportWindow:Window {
 List<Model> models;ComboBox kind=new ComboBox();TextBox height=new TextBox{Text="0"};UnitPicker units;
 public ExportWindow(Window owner,List<Model> items){Owner=owner;models=items;Title="CAD Lines — Export Units & Scale";Width=560;Height=510;WindowStartupLocation=WindowStartupLocation.CenterOwner;ResizeMode=ResizeMode.NoResize;StackPanel root=new StackPanel{Margin=new Thickness(22)};Content=root;root.Children.Add(new TextBlock{Text="Export CAD Lines",FontSize=23,Margin=new Thickness(0,0,0,15)});foreach(string value in new[]{"3D edges","Top / XY","Front / XZ","Right / YZ","Horizontal section"})kind.Items.Add(value);kind.SelectedIndex=0;kind.Padding=new Thickness(6);root.Children.Add(kind);StackPanel row=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,12,0,5)};row.Children.Add(new TextBlock{Text="Section Z · drawing units",VerticalAlignment=VerticalAlignment.Center});height.Width=100;height.Margin=new Thickness(12,0,0,0);row.Children.Add(height);root.Children.Add(row);units=new UnitPicker(items);root.Children.Add(units);root.Children.Add(new TextBlock{Text="Model dimensions remain generic. Unit and scale are applied only to this export.\nProjections include hidden edges. Sections contain intersection contours.",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.SlateGray,Margin=new Thickness(0,5,0,14)});WrapPanel buttons=new WrapPanel();root.Children.Add(buttons);Button one=new Button{Content="Save DXF",Padding=new Thickness(18,8,18,8),Margin=new Thickness(0,0,10,0)};one.Click+=(s,e)=>Export(false);buttons.Children.Add(one);Button all=new Button{Content="3D + Projections + Section",Padding=new Thickness(12,8,12,8)};all.Click+=(s,e)=>Export(true);buttons.Children.Add(all);}
 void Export(bool all){try{ExportOptions options=units.Options;string projection=new[]{"3D","Top","Front","Right","Section"}[kind.SelectedIndex];double z=Geometry.Parse(Workspace.NormalizeNumber(height.Text));SaveFileDialog dialog=new SaveFileDialog{Filter="CAD DXF|*.dxf",DefaultExt=".dxf",FileName="model"};if(dialog.ShowDialog(this)!=true)return;if(all){string stem=Path.Combine(Path.GetDirectoryName(dialog.FileName),Path.GetFileNameWithoutExtension(dialog.FileName));foreach(string view in new[]{"3D","Top","Front","Right","Section"})File.WriteAllText(stem+"-"+view.ToLowerInvariant()+".dxf",UnitExport.Dxf(models,view,z,options));}else File.WriteAllText(dialog.FileName,UnitExport.Dxf(models,projection,z,options));DialogResult=true;}catch(Exception ex){MessageBox.Show(this,ex.Message,"CAD export");}}
}
}
