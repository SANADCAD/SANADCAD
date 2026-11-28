using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
public static class InferenceMath {
 public static Vector3D Axis(string name){return name=="X"?new Vector3D(1,0,0):name=="Y"?new Vector3D(0,1,0):new Vector3D(0,0,1);}
 public static bool Plane(Ray3 ray,Point3D origin,Vector3D normal,out Point3D point){point=origin;double den=Vector3D.DotProduct(ray.Direction,normal);if(Math.Abs(den)<1e-9)return false;double t=Vector3D.DotProduct(origin-ray.Origin,normal)/den;if(t<=0)return false;point=ray.Origin+ray.Direction*t;return true;}
 public static Point3D OnAxis(Ray3 ray,Point3D origin,Vector3D axis,double step){axis.Normalize();Vector3D w=ray.Origin-origin;double b=Vector3D.DotProduct(ray.Direction,axis),den=1-b*b;if(den<1e-8)return origin;double s=(Vector3D.DotProduct(axis,w)-b*Vector3D.DotProduct(ray.Direction,w))/den;if(step>0)s=Math.Round(s/step)*step;return origin+axis*s;}
 public static double SegmentDistance(Point3D point,Point3D a,Point3D b){Vector3D d=b-a;double t=d.LengthSquared<1e-12?0:Math.Max(0,Math.Min(1,Vector3D.DotProduct(point-a,d)/d.LengthSquared));return (point-a-d*t).Length;}
 public static bool Coplanar(IList<Point3D> points,Vector3D normal){if(points.Count<3)return true;return points.All(p=>Math.Abs(Vector3D.DotProduct(p-points[0],normal))<.0001);}
}

public partial class Workspace {
 public string AxisConstraint="",InferredAxis="";
 public Action InteractionChanged;
 public Action<int,int,bool> PaintRequested;
 public bool CopyMode;
 public bool GridSnap;
 public bool IsOperating {get{return operation||Draft.Count>0;}}
 public string MeasurementLabel {get{switch(Tool){case "Rectangle":return "Dimensions";case "Circle":return "Radius";case "PushPull":case "Offset":return "Distance";case "Rotate":return "Angle";case "Scale":return "Scale";case "Move":return "Distance";case "VertexEdit":return "Offset";default:return "Length";}}}
 public string MeasurementValue="";
 public int HoveredObject=-1,HoveredFace=-1;
 public int HoveredVertexObj=-1,HoveredVertexIdx=-1;
 Point3D vertexStartPos;
 Vector3D vertexDelta;
 Vector3D? shiftDirection;
 Vector3D lastDirection=new Vector3D(1,0,0);
 Point3D pivot;
 double transformValue=1,startRadius;
 Point3D transformStart;
 Point mousePosition;
 List<Point3D> offsetPreview;
 int mergeAnchor = -1, mergeAnchorFace = -1;
 bool mouseInside;
 bool zoomGesture;
 public Vector3D? LockedDirection {get{return AxisConstraint.Length>0?(Vector3D?)InferenceMath.Axis(AxisConstraint):shiftDirection;}}
 public Brush InferenceBrush {get{return InferredAxis=="X"?Brushes.IndianRed:InferredAxis=="Y"?Brushes.SeaGreen:InferredAxis=="Z"?Brushes.RoyalBlue:shiftDirection.HasValue?Brushes.MediumPurple:new SolidColorBrush(Color.FromRgb(0,130,172));}}

 public void CycleScaleMode(){
  CurrentScaleMode=(ScaleMode)(((int)CurrentScaleMode+1)%6);
  ActiveScaleAxis="";
  ActiveScaleVertex=-1;
  if(CurrentScaleMode>=ScaleMode.FaceConnectedUniform&&Selected>=0&&Face<0&&Scene.Items[Selected].Faces.Count>0)Face=0;
  overlay.InvalidateVisual();
  Report(ScaleModeTitle+" — Click Scale [S] again for next mode.");
 }
 public void SetTool(string tool){
  if(Tool=="Scale"&&tool=="Scale"){
   operation=false;
   CycleScaleMode();
   return;
  }
  ForgetCreation();Cancel();Tool=tool;CopyMode=false;UpdateCursor();Focus();overlay.InvalidateVisual();Report(ToolHint());
 }
 public void Cancel(){if(committingLineStep)return;if(Tool=="Line"&&Draft.Count>=2){CommitDraftWires();}if(pastePlacing){foreach(Model pm in pastePlacedModels)Scene.Items.Remove(pm);pastePlacedModels.Clear();pastePlacing=false;Tool=pasteSavedTool;ClearSelection();Scene.Notify();}ClearPullVisual();mergeAnchor=-1;mergeAnchorFace=-1;lineChainStart=null;ActiveScaleAxis="";ActiveScaleVertex=-1;ActiveEditObj=-1;ActiveEditVertex=-1;HoveredVertexObj=-1;HoveredVertexIdx=-1;vertexDelta=new Vector3D();operationPointerDown=false;selecting=false;if(IsMouseCaptured)ReleaseMouseCapture();InputText="";Draft.Clear();ActiveSnap=null;operation=false;extrudeDistance=0;offsetPreview=null;shiftDirection=null;AxisConstraint="";InferredAxis="";MeasurementValue="";HoveredObject=HoveredFace=-1;UpdateCursor();overlay.InvalidateVisual();if(InteractionChanged!=null)InteractionChanged();}
 void UpdateCursor(){string toolName=orbit?"Orbit":pan?"Pan":Tool;if(Tool=="PushPull"){if(CopyMode)toolName="PushPull+";else if(operation&&extrudeDistance>1e-4)toolName="PushPullUp";else if(operation&&extrudeDistance<-1e-4)toolName="PushPullDown";}base.Cursor=ToolCursors.Get(toolName);ForceCursor=true;}
 public void SetAxis(string axis){
  if(Tool=="PushPull"){Report("Push/Pull follows the geometric normal of the selected face.");return;}
  AxisConstraint=AxisConstraint==axis?"":axis;shiftDirection=null;
  if(Tool=="Scale")ActiveScaleAxis=AxisConstraint;
  if(IsPlanarTool&&AxisConstraint.Length>0){Point3D origin=Draft.Count>0?Draft[0]:PlaneOrigin;string plane=axis=="Z"?"XY":axis=="X"?"YZ":"XZ";SetPlaneBasis(plane,origin);}
  if(operation&&Tool=="Rotate")BeginRotation(mousePosition);
  overlay.InvalidateVisual();Report(AxisConstraint.Length==0?"Axis constraint released.":(Tool=="Scale"?ScaleModeTitle:"Axis "+AxisConstraint+" locked"));
 }
 public void ReleaseAxis(){AxisConstraint="";ActiveScaleAxis="";shiftDirection=null;InferredAxis="";overlay.InvalidateVisual();Report("Free inference");}
 public void HoldInference(bool held){
  if(Tool=="PushPull"&&operation){
   slopePullMode=held||(Keyboard.Modifiers&ModifierKeys.Shift)!=0;
   UpdatePullVisual(extrudeDistance);
   overlay.InvalidateVisual();
   Report("Push/Pull"+(slopePullMode?" [Shift · Preserve Slope]":"")+" · "+extrudeDistance.ToString("0.###",CultureInfo.InvariantCulture)+" u");
   if(InteractionChanged!=null)InteractionChanged();
   return;
  }
  if(held&&!shiftDirection.HasValue&&(Draft.Count>0||operation)){Vector3D d=lastDirection;if(d.Length<1e-8)d=U;d.Normalize();shiftDirection=d;}else if(!held)shiftDirection=null;overlay.InvalidateVisual();if(InteractionChanged!=null)InteractionChanged();
 }
 public void ToggleCopy(){if(Tool!="Move"&&Tool!="Rotate"&&Tool!="PushPull")return;CopyMode=!CopyMode;UpdateCursor();Report(CopyMode?(Tool=="PushPull"?"Push/Pull [+] New step mode.":"Move + Copy - choose a destination to create a copy."):(Tool+" - standard mode."));}
 void SetPlaneBasis(string name,Point3D origin){Plane=name;PlaneOrigin=origin;if(name=="XY"){U=new Vector3D(1,0,0);V=new Vector3D(0,1,0);}else if(name=="XZ"){U=new Vector3D(1,0,0);V=new Vector3D(0,0,1);}else{U=new Vector3D(0,1,0);V=new Vector3D(0,0,1);}Rebuild();}
 public void SetLevel(double z){if(!Geometry.Finite(z))throw new Exception("Invalid plane elevation.");Cancel();SetPlaneBasis("XY",new Point3D(0,0,z));Report("XY plane at Z = "+z.ToString("0.###",CultureInfo.InvariantCulture)+" u");}
 string ToolHint(){switch(Tool){
 case "Select":return "Click an edge or face. Ctrl adds; Shift toggles; Ctrl+Shift removes. Drag a window to select.";
 case "Freehand":return "Click and drag to sketch continuous lines. Release near the start to create a closed face.";
 case "Merge":return "Click two shapes to merge them, or select multiple shapes and click Merge.";
 case "Line":return "Choose the start and end points. Close a planar loop to create a face.";
 case "Rectangle":return "Choose opposite corners, or type width,depth.";
 case "Square":return "Choose opposite corners, or type a side length.";
 case "RoundedRect":return "Choose two corners, or type width,depth,corner radius.";
 case "Ellipse":return "Choose the center, then type radiusX,radiusY.";
 case "Polygon":return "Choose a center and radius, or type radius,sides.";
 case "Arc":return "Choose the start, chord end and arc point, or type a bulge height.";
 case "Bezier":return "Bezier: start > first control > second control > end.";
 case "Spline":return "Click fit points; press Enter or double-click to finish.";
 case "Circle":return "Choose the center and radius, or type a radius.";
 case "PushPull":return "Hover a face, drag and release to apply. Or click, move, then click; type a signed distance for precision.";
 case "Move":return "Choose an anchor and destination. Drag and release to apply. Ctrl toggles Copy.";
 case "Rotate":return "Choose an object and reference direction. Drag and release, or type an angle.";
 case "Scale":return ScaleModeTitle+" · Drag a corner (Uniform) or X/Y/Z axis handle, or click Scale [S] again to change mode.";
 case "VertexEdit":return "Hover any vertex point and drag to lift or sculpt it in 3D (auto-triangulates to keep solids closed).";
 case "Offset":return "Choose a convex face, then drag inward and release, or type an offset distance.";
 case "Erase":return "Click an object to erase it. Ctrl+Z undoes the change.";
 case "Measure":return "Choose two points to measure their 3D distance.";
 case "Pan":return "Drag to pan. Use the wheel to zoom at the pointer.";
 case "Zoom":return "Drag vertically to zoom, or use the wheel.";
 default:return "Drag to orbit. Shift + middle mouse pans.";
 }}
 public void Report(string text){if(Status!=null)Status(text);if(InteractionChanged!=null)InteractionChanged();}
 public void RemoveLastPoint(){if(Draft.Count>0){Draft.RemoveAt(Draft.Count-1);overlay.InvalidateVisual();Report(ToolHint());}}

 Ray3 MouseRay(Point screen){return Frame.Ray(screen.X,screen.Y,Math.Max(1,ActualWidth),Math.Max(1,ActualHeight));}
 Point3D Anchor {get{return Tool=="Move"&&operation?moveStart:Draft.Count>0?Draft[Draft.Count-1]:PlaneOrigin;}}
 public Point3D ResolveTarget(Point screen){
  Point3D anchor=Anchor,point;Ray3 ray=MouseRay(screen);bool linear=Tool=="Line"||Tool=="Move"||Tool=="Measure"||Tool=="Spline"||Tool=="Bezier";
  bool hasAnchor=Draft.Count>0||(Tool=="Move"&&operation);Vector3D? locked=linear&&hasAnchor?LockedDirection:null;
  SnapResult previous=ActiveSnap;Inference="";InferredAxis="";ActiveSnap=null;
  if(locked.HasValue){point=InferenceMath.OnAxis(ray,anchor,locked.Value,Snap&&GridSnap?GridSize:0);InferredAxis=AxisConstraint;Inference=AxisConstraint.Length>0?AxisConstraint+" axis · locked":"Direction locked";}
  else{
   bool startingFace=Draft.Count==0&&AxisConstraint.Length==0;Pick hit=linear||startingFace?Hit(screen):null;
   if(hit!=null&&hit.Face>=0)point=hit.Point;
   else if(!InferenceMath.Plane(ray,anchor,Normal,out point))InferenceMath.Plane(ray,anchor,Radial,out point);
   if(Snap&&GridSnap){double x=Vector3D.DotProduct(point-anchor,U),y=Vector3D.DotProduct(point-anchor,V);if(!linear||hit==null){point=anchor+U*(Math.Round(x/GridSize)*GridSize)+V*(Math.Round(y/GridSize)*GridSize);Inference="On grid";}}
  }
  ActiveSnap=UsesSnapping?FindSnap(screen,anchor,linear,hasAnchor,locked,previous):null;bool found=ActiveSnap!=null;
  if(found){point=ActiveSnap.Point;if(ActiveSnap.AlignmentAxis!=null&&ActiveSnap.AlignmentAxis.Length>0)InferredAxis=ActiveSnap.AlignmentAxis;Inference=ActiveSnap.AlignmentRef.HasValue?((ActiveSnap.AlignmentAxis!=null&&ActiveSnap.AlignmentAxis.Length>0?"On "+ActiveSnap.AlignmentAxis+" axis · ":"")+"Aligned with point"):SnapLabel(ActiveSnap.Kind);}
  if(!found&&linear&&hasAnchor&&!locked.HasValue){double min=AxisLock?double.MaxValue:16;string chosen="";Point3D axisPoint=point;foreach(string name in new[]{"X","Y","Z"}){Vector3D axis=InferenceMath.Axis(name);if((Project(anchor+axis*1000)-Project(anchor)).Length<8)continue;Point3D candidate=InferenceMath.OnAxis(ray,anchor,axis,Snap&&GridSnap?GridSize:0);double dist=(Project(candidate)-screen).Length;if((candidate-anchor).Length>1e-6&&dist<min){min=dist;chosen=name;axisPoint=candidate;}}if(chosen.Length>0){point=axisPoint;InferredAxis=chosen;Inference="On "+chosen+" axis";}}
  if(hasAnchor){lastDirection=point-anchor;if(lastDirection.Length<1e-8)lastDirection=U;}
  return point;
 }
 bool Eligible(Point3D point,Point3D anchor,bool linear,Vector3D? locked){if(locked.HasValue)return Vector3D.CrossProduct(point-anchor,locked.Value).Length<.0001;if(Tool=="PushPull"||Tool=="Move"||Tool=="Measure")return true;if(!linear){if(Draft.Count==0&&AxisConstraint.Length==0)return true;return Math.Abs(Vector3D.DotProduct(point-PlaneOrigin,Normal))<.0001;}return true;}

 void Down(object sender,MouseButtonEventArgs e){
  Focus();Point screen=e.GetPosition(this);mousePosition=screen;
  if(e.ChangedButton==MouseButton.Right){
   if(Draft.Count==0&&!operation){
    bool objectModifier=((Keyboard.Modifiers&(ModifierKeys.Control|ModifierKeys.Shift))==(ModifierKeys.Control|ModifierKeys.Shift))||((Keyboard.Modifiers&(ModifierKeys.Control|ModifierKeys.Alt))==(ModifierKeys.Control|ModifierKeys.Alt))||(Keyboard.Modifiers&ModifierKeys.Alt)!=0||e.ClickCount>=2;
    if(objectModifier){
     Pick hit=HitSurface(screen)??Hit(screen)??HitSelection(screen);
     if(hit!=null&&hit.Object>=0&&hit.Object<Scene.Items.Count){
      Select(hit.Object,-1);
      Report("Selected Object: "+Scene.Items[hit.Object].Name+" (All "+Scene.Items[hit.Object].Faces.Count+" faces)");
     }
    }else{
     Pick pick=HitSelection(screen);
     if(pick!=null&&pick.Object>=0&&pick.Object<Scene.Items.Count){
      if(pick.Face>=0){
       Select(pick.Object,pick.Face);
       Report("Selected Face "+pick.Face+" on "+Scene.Items[pick.Object].Name);
      }else{
       SelectPick(pick,ModifierKeys.None);
      }
     }else{
      ClearSelection();
      Report("Selection cleared.");
     }
    }
    if(ContextMenuRequested!=null)ContextMenuRequested();
   }
   return;
  }
  if(e.ChangedButton==MouseButton.Middle||(e.ChangedButton==MouseButton.Left&&(Tool=="Orbit"||Tool=="Pan"||Tool=="Zoom"))){bool middle=e.ChangedButton==MouseButton.Middle;pan=(!middle&&Tool=="Pan")||(Keyboard.Modifiers&ModifierKeys.Shift)!=0;orbit=!pan;zoomGesture=!middle&&Tool=="Zoom";operationScreen=screen;last=screen;CaptureMouse();UpdateCursor();e.Handled=true;return;}
  if(e.ChangedButton!=MouseButton.Left)return;
  if(TryClickQuadViewport(screen)){e.Handled=true;return;}
  string gizAxis;
  if(!operation&&Draft.Count==0&&TryHitTransformGizmo(screen,out gizAxis)){
   AxisConstraint=gizAxis;
   if(Tool=="Select")Tool="Move";
  }
  try{
   if(Tool=="Paint"){Pick painted=HitSurface(screen)??Hit(screen);if(painted!=null&&PaintRequested!=null){bool wholeObj=(Keyboard.Modifiers&(ModifierKeys.Control|ModifierKeys.Shift))!=0||e.ClickCount>=2||painted.Face<0;PaintRequested(painted.Object,painted.Face,wholeObj);}return;}
   if(Tool=="Freehand"){Point3D fp=ResolveDrawingClick(screen);Draft.Clear();Draft.Add(fp);PlaneOrigin=fp;WorldCursor=fp;freehandLeftStart=false;operation=true;CaptureMouse();overlay.InvalidateVisual();Report("Freehand: drag to sketch freely. Release near start point to close and fill shape.");return;}
   if(Tool=="Merge"){Pick hit=Hit(screen);if(hit!=null&&hit.Object>=0){if(mergeAnchor<0){mergeAnchor=hit.Object;mergeAnchorFace=hit.Face;ClearSelection();Select(mergeAnchor,mergeAnchorFace);Report("First click (Primary): Selected "+Scene.Items[mergeAnchor].Name+(mergeAnchorFace>=0?" (face "+mergeAnchorFace+")":"")+". Click second face/shape to merge.");}else if(mergeAnchor!=hit.Object||(mergeAnchorFace>=0&&hit.Face!=mergeAnchorFace)){int first=mergeAnchor,firstF=mergeAnchorFace;mergeAnchor=-1;mergeAnchorFace=-1;MergeTwoFacesOrObjects(first,firstF,hit.Object,hit.Face);}}return;}
   if(Tool=="Select"){
    bool objectModifier=((Keyboard.Modifiers&(ModifierKeys.Control|ModifierKeys.Shift))==(ModifierKeys.Control|ModifierKeys.Shift))||((Keyboard.Modifiers&(ModifierKeys.Control|ModifierKeys.Alt))==(ModifierKeys.Control|ModifierKeys.Alt))||e.ClickCount>=2;
    if(objectModifier){
     Pick hit=HitSurface(screen)??Hit(screen)??HitSelection(screen);
     if(hit!=null&&hit.Object>=0&&hit.Object<Scene.Items.Count){
      Select(hit.Object,-1);
      Report("Selected Object: "+Scene.Items[hit.Object].Name+" (All "+Scene.Items[hit.Object].Faces.Count+" faces)");
      return;
     }
    }
    BeginSelection(screen,Keyboard.Modifiers);
    return;
   }
   if(Tool=="Erase"){Pick hit=HitSelection(screen);if(hit!=null){SelectPick(hit,ModifierKeys.None);Delete();}return;}
   if(Tool=="PushPull"){if(e.ClickCount>1)ToggleCopy();if(!operation){Pick hit=HitSurface(screen);if(hit==null||hit.Face<0){Report("Hover a face, then drag to add depth.");return;}BeginPushPull(hit,screen);}else{UpdatePull(screen);ApplyExtrusion(extrudeDistance,slopePullMode||(Keyboard.Modifiers&ModifierKeys.Shift)!=0);}return;}
   if(Tool=="Move"){if(pastePlacing&&operation){Vector3D delta=ResolveTarget(screen)-moveStart;List<Model> placed=new List<Model>(pastePlacedModels);pastePlacing=false;pastePlacedModels.Clear();operation=false;Tool=pasteSavedTool;if(delta.Length>1e-9){Matrix3D tr=Matrix3D.Identity;tr.Translate(delta);foreach(Model pm in placed){pm.Transform(tr);foreach(Model other in Scene.Items){if(other!=pm&&other.Visible&&Model.BoundsTouch(pm,other))Model.ConformTouching(pm,other);}}Scene.Notify();}UpdateCursor();overlay.InvalidateVisual();Report("Placed pasted item(s).");return;}if(RepeatMoveClick(screen,e.ClickCount))return;if(!operation){Pick hit=Hit(screen);if(hit!=null&&Selected<0&&SelectionCount==0)Select(hit.Object,hit.Face);if(Selected<0){Report("Select an object first.");return;}BeginMoveAt(ResolveTarget(screen),screen);BeginOperationPointer(screen);Report(ToolHint());}else ApplyMove(ResolveTarget(screen)-moveStart);return;}
   if(Tool=="Rotate"){if(!operation){Pick hit=Hit(screen);if(hit!=null&&Selected<0&&SelectionCount==0)Select(hit.Object,hit.Face);if(Selected<0){Report("Select an object first.");return;}Model rm=Scene.Items[Selected];HashSet<int> rSub=SubMoveVertices(rm);pivot=CustomPivot.HasValue?CustomPivot.Value:(rSub!=null?SubBoundsCenter(rm,rSub):Geometry.Center(rm.Bounds()));operation=true;BeginRotation(screen);BeginOperationPointer(screen);Report(ToolHint());}else ApplyRotation(transformValue);return;}
   if(Tool=="Scale"){
    Rect modeBanner=new Rect(Math.Max(10,ActualWidth/2-235),12,470,28);
    if(!operation&&modeBanner.Contains(screen)){CycleScaleMode();return;}
    if(!operation){
     string hitAxis="";int hitVertex=-1;
     bool hitHandle=TryHitScaleHandle(screen,out hitAxis,out hitVertex);
     if(!hitHandle&&Selected<0&&SelectionCount==0){
      Pick hit=HitSurface(screen)??Hit(screen);
      if(hit!=null){
       Select(hit.Object,hit.Face);
      }
     }
     if(Selected<0||Selected>=Scene.Items.Count){Report("Select an object or face first.");return;}
     Model sm=Scene.Items[Selected];
     ActiveScaleVertex=(hitHandle&&hitVertex>=0&&Face>=0&&Face<sm.Faces.Count)?hitVertex:-1;
     HashSet<int> sSub=SubMoveVertices(sm);
     if((CurrentScaleMode>=ScaleMode.FaceConnectedUniform||ActiveScaleVertex>=0)&&Face>=0&&Face<sm.Faces.Count){
      pivot=SnapMath.FaceCenter(sm,Face);
     }else if(sSub!=null){
      pivot=SubBoundsCenter(sm,sSub);
     }else{
      pivot=Geometry.Center(sm.Bounds());
     }
     if(hitHandle){
      ActiveScaleAxis=hitVertex>=0?AxisConstraint:hitAxis;
     }else if(AxisConstraint.Length>0){
      ActiveScaleAxis=AxisConstraint;
     }else if(CurrentScaleMode==ScaleMode.WholeByAxis||CurrentScaleMode==ScaleMode.FaceConnectedAxis||CurrentScaleMode==ScaleMode.FaceDetachedAxis){
      ActiveScaleAxis=ResolveEffectiveScaleAxis(sm,Face);
     }else{
      ActiveScaleAxis="";
     }
     operation=true;
     startRadius=Math.Max(25,(screen-Project(pivot)).Length);
     transformValue=1;
     BeginOperationPointer(screen);
     overlay.InvalidateVisual();
     Report(ActiveScaleVertex>=0?"Vertex Scale · Drag to stretch/scale only this face vertex, or type a factor.":ScaleModeTitle+" · Drag to scale, or type a factor.");
    }else{
     ScaleObject(transformValue);
    }
    return;
   }
   if(Tool=="Offset"){if(!operation){Pick hit=Hit(screen);if(hit==null||hit.Face<0){Report("Choose a face.");return;}Select(hit.Object,hit.Face);operation=true;transformValue=0;BeginOperationPointer(screen);Report("Drag inside the face and release, or type an offset distance.");}else ApplyOffset(transformValue);return;}
   if(Tool=="VertexEdit"){
    if(!operation){
     int vObj,vIdx;
     if(!TryFindHoverVertex(screen,out vObj,out vIdx,18.0)){Report("Hover near a vertex point to grab and lift it.");return;}
     ActiveEditObj=vObj;ActiveEditVertex=vIdx;
     vertexStartPos=Scene.Items[vObj].Vertices[vIdx];
     vertexDelta=new Vector3D();
     pivot=vertexStartPos;
     Select(vObj,-1);
     operation=true;
     BeginOperationPointer(screen);
     overlay.InvalidateVisual();
     Report("Vertex Move · Drag to lift/move point in 3D (X/Y/Z locks axis), or type dx,dy,dz.");
    }else{
     ApplyVertexMove(vertexDelta);
    }
    return;
   }
   Point3D point=ResolveDrawingClick(screen);WorldCursor=point;if(ShapeClick(point,e.ClickCount)){e.Handled=true;return;}
   if(Tool=="Line"){AcceptLinePoint(point);return;}
   if(Draft.Count==0)Draft.Add(point);
   else if(Tool=="Rectangle")Rectangle(point);
   else if(Tool=="Circle")Add(ModelIO.Circle(Draft[0],U,V,(point-Draft[0]).Length));
   else if(Tool=="Measure"){double distance=(point-Draft[0]).Length;MeasurementValue=distance.ToString("0.###",CultureInfo.InvariantCulture);Report("Distance = "+MeasurementValue+" u");Draft.Clear();return;}
   else if(Tool=="Line"&&(point-Draft[Draft.Count-1]).Length>1e-6){Draft.Add(point);PlaneOrigin=point;}
   overlay.InvalidateVisual();Report(ToolHint());
  }catch(Exception ex){Report(ex.Message);}
  finally{e.Handled=true;}
 }

 bool freehandLeftStart=false;
 static List<Point3D> SimplifyFreehandPath(IList<Point3D> pts,double eps){
  if(pts==null||pts.Count<3)return pts==null?new List<Point3D>():new List<Point3D>(pts);
  double maxD=0;int idx=0;
  Point3D a=pts[0],b=pts[pts.Count-1];
  for(int i=1;i<pts.Count-1;i++){
   double d=InferenceMath.SegmentDistance(pts[i],a,b);
   if(d>maxD){maxD=d;idx=i;}
  }
  if(maxD>eps){
   var left=SimplifyFreehandPath(pts.Take(idx+1).ToList(),eps);
   var right=SimplifyFreehandPath(pts.Skip(idx).ToList(),eps);
   left.RemoveAt(left.Count-1);
   left.AddRange(right);
   return left;
  }
  return new List<Point3D>{a,b};
 }
 Point3D? TryFindFreehandCloseTarget(Point screen,out bool isSingleStrokeStart){
  isSingleStrokeStart=false;
  if(Draft.Count==0)return null;
  Point startSc=Project(Draft[0]);
  double startDist=(screen-startSc).Length;
  if(Draft.Count>=3&&freehandLeftStart&&startDist<=20.0){
   isSingleStrokeStart=true;
   return Draft[0];
  }
  if(freehandLeftStart||Draft.Count>=2){
   Point3D? bestPt=null;double bestD=22.0;
   foreach(Point3D ct in GetConnectedCloseTargets(Draft[Draft.Count-1])){
    if((ct-Draft[0]).Length<=1e-4)continue;
    double d=(screen-Project(ct)).Length;
    if(d<=bestD){bestD=d;bestPt=ct;}
   }
   foreach(Model m in Scene.Items.Where(item=>item.Visible)){
    foreach(int[] w in m.Wires)foreach(int vi in w){
     Point3D wp=m.Vertices[vi];
     if((wp-Draft[0]).Length<=1e-4)continue;
     double d=(screen-Project(wp)).Length;
     if(d<=bestD){bestD=d;bestPt=wp;}
    }
   }
   if(bestPt.HasValue)return bestPt.Value;
  }
  return null;
 }
 void UpEvent(object sender,MouseButtonEventArgs e){if(e.ChangedButton==MouseButton.Left){if(operation&&Tool=="Freehand"){operation=false;ReleaseMouseCapture();try{if(Draft.Count>=2){Point endSc=e.GetPosition(this);bool isSingleStart;Point3D? closeTarget=TryFindFreehandCloseTarget(endSc,out isSingleStart);Point3D endPt;if(closeTarget.HasValue)endPt=closeTarget.Value;else if(!InferenceMath.Plane(MouseRay(endSc),Draft[0],Normal,out endPt))endPt=Draft[Draft.Count-1];if((endPt-Draft[Draft.Count-1]).Length>1e-5&&(!isSingleStart||(endPt-Draft[0]).Length>1e-5))Draft.Add(endPt);double eps=Math.Max(0.005,WidthWorld*0.0015);if(Draft.Count>=3&&isSingleStart){while(Draft.Count>3&&(Draft[Draft.Count-1]-Draft[0]).Length<=1e-4)Draft.RemoveAt(Draft.Count-1);List<Point3D> simplified=SimplifyFreehandPath(Draft,eps);if(simplified.Count>=3){Draft.Clear();Draft.AddRange(simplified);}FinishPath(true);}else if(Draft.Count>=3&&!closeTarget.HasValue&&freehandLeftStart&&TrimFreehandSelfLoop()){List<Point3D> simplified=SimplifyFreehandPath(Draft,eps);if(simplified.Count>=3){Draft.Clear();Draft.AddRange(simplified);}FinishPath(true);}else{List<Point3D> simplified=SimplifyFreehandPath(Draft,eps);if(closeTarget.HasValue&&!isSingleStart&&(simplified[simplified.Count-1]-closeTarget.Value).Length>1e-6)simplified.Add(closeTarget.Value);CommitPolylineAsLines(simplified,"Freehand");}}}catch(Exception ex){Report(ex.Message);}Draft.Clear();ActiveSnap=null;overlay.InvalidateVisual();UpdateCursor();return;}if(selecting)EndSelection(e.GetPosition(this));else FinishOperationPointer(e.GetPosition(this));}if(e.ChangedButton==MouseButton.Middle||e.ChangedButton==MouseButton.Left&&(Tool=="Orbit"||Tool=="Pan"||Tool=="Zoom")){orbit=pan=zoomGesture=false;ReleaseMouseCapture();StartGpuIdleRefine();}UpdateCursor();}
 bool TrimFreehandSelfLoop(){
  if(Draft.Count<4)return false;
  Point3D origin=Draft[0];
  for(int j=Draft.Count-2;j>=2;j--){
   Point c=new Point(Vector3D.DotProduct(Draft[j]-origin,U),Vector3D.DotProduct(Draft[j]-origin,V));
   Point d=new Point(Vector3D.DotProduct(Draft[j+1]-origin,U),Vector3D.DotProduct(Draft[j+1]-origin,V));
   Vector v=d-c;if(v.LengthSquared<1e-12)continue;
   for(int i=0;i<=j-2;i++){
    Point a=new Point(Vector3D.DotProduct(Draft[i]-origin,U),Vector3D.DotProduct(Draft[i]-origin,V));
    Point b=new Point(Vector3D.DotProduct(Draft[i+1]-origin,U),Vector3D.DotProduct(Draft[i+1]-origin,V));
    Vector u=b-a;if(u.LengthSquared<1e-12)continue;
    double den=u.X*v.Y-u.Y*v.X;
    if(Math.Abs(den)<1e-10)continue;
    Vector w=c-a;
    double t=(w.X*v.Y-w.Y*v.X)/den;
    double s=(w.X*u.Y-w.Y*u.X)/den;
    if(t>=0&&t<=1&&s>=0&&s<=1&&(j-(i+1))>=2){
     Point ix2=a+u*t;
     Point3D ix3=origin+U*ix2.X+V*ix2.Y;
     List<Point3D> loop=new List<Point3D>{ix3};
     for(int k=i+1;k<=j;k++)loop.Add(Draft[k]);
     if(loop.Count>=3){Draft.Clear();Draft.AddRange(loop);return true;}
    }
   }
  }
  return false;
 }
 void Move(object sender,MouseEventArgs e){
  Point screen=e.GetPosition(this);mousePosition=screen;mouseInside=IsMouseOver;
  if(!operation&&!orbit&&!pan){string ga;TryHitTransformGizmo(screen,out ga);if(ga!=hoveredGizmoAxis){hoveredGizmoAxis=ga;overlay.InvalidateVisual();}}
  if(operation&&Tool=="Freehand"){
   Point3D p;
   if(Draft.Count==0||!InferenceMath.Plane(MouseRay(screen),Draft[0],Normal,out p))return;
   Point startSc=Project(Draft[0]);
   double screenDist=(screen-startSc).Length;
   if(screenDist>16.0)freehandLeftStart=true;
   bool snap=false;ActiveSnap=null;Inference="";
   bool isSingleStart;
   Point3D? closeTarget=TryFindFreehandCloseTarget(screen,out isSingleStart);
   if(closeTarget.HasValue){
    p=closeTarget.Value;snap=true;
    double cDist=(screen-Project(p)).Length;
    ActiveSnap=new SnapResult{Kind=SnapKind.Close,Point=p,Pixels=cDist};
    WorldCursor=p;Inference="Close shape";
    Report("Freehand · Snapping to start point (Release to close and fill shape)");
   }
   if(!snap){
    Point lastSc=Project(Draft[Draft.Count-1]);
    if((screen-lastSc).Length>=6.0&&(p-Draft[Draft.Count-1]).Length>1e-5){
     Draft.Add(p);
     MeasurementValue=Draft.Count+" pts";
     Report("Freehand sketching · "+Draft.Count+" points");
    }
    WorldCursor=p;
   }
   overlay.InvalidateVisual();
   return;
  }
  if(selecting){selectionEnd=screen;overlay.InvalidateVisual();return;}
  if(orbit&&zoomGesture){ZoomAt(operationScreen,Math.Exp((screen.Y-last.Y)*.012));last=screen;return;}
  if(orbit){Vector d=screen-last;Yaw-=d.X*.45;Pitch=Math.Max(-89.9,Math.Min(89.9,Pitch+d.Y*.35));last=screen;Camera(true);return;}
  if(pan){Vector d=screen-last;Target-=Right*(d.X/PixelsPerUnit)-Up*(d.Y/PixelsPerUnit);last=screen;Camera(true);return;}
  if(operation&&Tool=="PushPull"){UpdatePull(screen);return;}
  if(operation&&Tool=="Rotate"){Point3D p;if(InferenceMath.Plane(MouseRay(screen),pivot,RotationAxis,out p)){Vector3D a=transformStart-pivot,b=p-pivot;if(a.Length>1e-8&&b.Length>1e-8)transformValue=Math.Atan2(Vector3D.DotProduct(RotationAxis,Vector3D.CrossProduct(a,b)),Vector3D.DotProduct(a,b))*180/Math.PI;if((Keyboard.Modifiers&ModifierKeys.Shift)!=0)transformValue=Math.Round(transformValue/15)*15;}MeasurementValue=transformValue.ToString("0.##",CultureInfo.InvariantCulture);overlay.InvalidateVisual();Report("Rotate · "+MeasurementValue+"°");return;}
  if(operation&&Tool=="Scale"){transformValue=Math.Max(.01,Math.Min(1000,(screen-Project(pivot)).Length/startRadius));MeasurementValue=transformValue.ToString("0.###",CultureInfo.InvariantCulture);overlay.InvalidateVisual();Report(ScaleModeTitle+" · "+MeasurementValue+"×");return;}
  if(operation&&Tool=="Offset"){
   Point3D p;Model m=Scene.Items[Selected];int[] f=m.RegionOuterLoop(Face);Vector3D fn=m.Normal(Face);
   if(InferenceMath.Plane(MouseRay(screen),m.Vertices[f[0]],fn,out p)){
    double distance=double.MaxValue;
    for(int i=0;i<f.Length;i++)distance=Math.Min(distance,InferenceMath.SegmentDistance(p,m.Vertices[f[i]],m.Vertices[f[(i+1)%f.Length]]));
    if(GridSnap)distance=Math.Round(distance/GridSize)*GridSize;
    // Detect if cursor is inside (+ inward) or outside (- outward) of the face
    Point3D o=m.Vertices[f[0]];Vector3D fu=m.Vertices[f[1]]-o;if(fu.Length>1e-9){fu.Normalize();Vector3D fv=Vector3D.CrossProduct(fn,fu);
     Point p2=new Point(Vector3D.DotProduct(p-o,fu),Vector3D.DotProduct(p-o,fv));
     bool inside=false;
     for(int i=0,j=f.Length-1;i<f.Length;j=i++){
      Point pi=new Point(Vector3D.DotProduct(m.Vertices[f[i]]-o,fu),Vector3D.DotProduct(m.Vertices[f[i]]-o,fv));
      Point pj=new Point(Vector3D.DotProduct(m.Vertices[f[j]]-o,fu),Vector3D.DotProduct(m.Vertices[f[j]]-o,fv));
      if(((pi.Y>p2.Y)!=(pj.Y>p2.Y))&&(p2.X<(pj.X-pi.X)*(p2.Y-pi.Y)/(pj.Y-pi.Y+1e-12)+pi.X))inside=!inside;
     }
     if(!inside)distance=-distance;
    }
    transformValue=distance;
    try{offsetPreview=m.OffsetPolygon(Face,distance);}catch{offsetPreview=null;}
    MeasurementValue=distance.ToString("0.###",CultureInfo.InvariantCulture);
   }
   overlay.InvalidateVisual();
   Report("Offset "+(transformValue<0?"(Outward)":"(Inward)")+" · "+MeasurementValue+" u");
   return;
  }
  if(operation&&Tool=="VertexEdit"&&ActiveEditObj>=0){
   vertexDelta=ComputeVertexDragDelta(screen);
   WorldCursor=vertexStartPos+vertexDelta;
   MeasurementValue=vertexDelta.Length.ToString("0.###",CultureInfo.InvariantCulture);
   overlay.InvalidateVisual();
   Report((InferredAxis.Length>0?"On "+InferredAxis+" axis · ":"")+"Vertex Move · "+MeasurementValue+" u (dZ="+vertexDelta.Z.ToString("0.##",CultureInfo.InvariantCulture)+") · release to apply");
   return;
  }
  if(!operation&&Tool=="VertexEdit"){
   TryFindHoverVertex(screen,out HoveredVertexObj,out HoveredVertexIdx);
   if(HoveredVertexObj>=0&&HoveredVertexIdx>=0)WorldCursor=Scene.Items[HoveredVertexObj].Vertices[HoveredVertexIdx];
   overlay.InvalidateVisual();
   return;
  }
  if(!operation&&Draft.Count==0&&(Tool=="PushPull"||Tool=="Select"||Tool=="Erase"||Tool=="Move"||Tool=="Offset"||Tool=="Scale"||Tool=="Rotate"||Tool=="Paint")){PreviewHover(screen);if(UsesSnapping){WorldCursor=ResolveTarget(screen);overlay.InvalidateVisual();}return;}
  WorldCursor=ResolveTarget(screen);
  if(Draft.Count>0||operation){double length=(WorldCursor-Anchor).Length;MeasurementValue=Tool=="Rectangle"&&Draft.Count>0?Math.Abs(Vector3D.DotProduct(WorldCursor-Draft[0],U)).ToString("0.###",CultureInfo.InvariantCulture)+", "+Math.Abs(Vector3D.DotProduct(WorldCursor-Draft[0],V)).ToString("0.###",CultureInfo.InvariantCulture):length.ToString("0.###",CultureInfo.InvariantCulture);Report(Inference.Length>0?Inference:ToolHint());}
  else if(Tool=="PushPull"||Tool=="Erase"){Pick hit=Hit(screen);int obj=hit==null?-1:hit.Object,face=hit==null?-1:hit.Face;if(obj!=HoveredObject||face!=HoveredFace){HoveredObject=obj;HoveredFace=face;UpdateFaceFeedback();}UpdateCursor();}
  else if(UsesSnapping)Report(ActiveSnap!=null?Inference:ToolHint());else if(InteractionChanged!=null)InteractionChanged();
  overlay.InvalidateVisual();
 }
 Vector3D RotationAxis {get{return InferenceMath.Axis(AxisConstraint.Length>0?AxisConstraint:"Z");}}
 void BeginRotation(Point screen){pivot=Geometry.Center(Scene.Items[Selected].Bounds());if(!InferenceMath.Plane(MouseRay(screen),pivot,RotationAxis,out transformStart)||(transformStart-pivot).Length<1e-5)transformStart=pivot+(AxisConstraint=="X"?new Vector3D(0,1,0):new Vector3D(1,0,0))*1000;transformValue=0;}
 void ApplyRotation(double value){string axis=AxisConstraint.Length>0?AxisConstraint:"Z";RotateObject(value,axis);operation=false;Report("Rotation applied · "+value.ToString("0.###")+"°");}
 public void ApplyOffset(double distance){if(Selected<0||Face<0)throw new Exception("Select a face first.");Model copy=Scene.Items[Selected].Copy();copy.InsetFace(Face,distance);int selected=Selected,face=Face;Scene.Checkpoint();Scene.Items[selected]=copy;Scene.Notify();Select(selected,face);operation=false;Report("Offset applied · "+distance.ToString("0.###")+" u");}
 public Matrix3D PreviewTransform {get{Matrix3D matrix=Matrix3D.Identity;if(operation&&Selected>=0){if(Tool=="Rotate")matrix.RotateAt(new Quaternion(RotationAxis,transformValue),pivot);else if(Tool=="Scale")matrix.ScaleAt(new Vector3D(transformValue,transformValue,transformValue),pivot);}return matrix;}}
 public List<Edge> TransformPreview(){
  List<Edge> result=new List<Edge>();
  if(operation&&Selected>=0&&Tool=="Rotate"){
   Matrix3D matrix=PreviewTransform;
   Model rm=Scene.Items[Selected];
   HashSet<int> subV=SubMoveVertices(rm);
   if(subV!=null){
    foreach(int[] f in rm.Faces)for(int j=0;j<f.Length;j++){int a=f[j],b=f[(j+1)%f.Length];if(subV.Contains(a)&&subV.Contains(b))result.Add(new Edge(matrix.Transform(rm.Vertices[a]),matrix.Transform(rm.Vertices[b])));}
   }else{
    foreach(Edge edge in CachedEdges(rm))result.Add(new Edge(matrix.Transform(edge.A),matrix.Transform(edge.B)));
   }
  }else if(operation&&Selected>=0&&Tool=="Scale"){
   bool isDet;
   Model scaled=BuildScaledPreviewModel(transformValue,out isDet);
   if(scaled!=null){
    Model sm=Scene.Items[Selected];
    HashSet<int> subV=isDet?null:SubMoveVertices(sm);
    if(subV!=null){
     foreach(int[] f in scaled.Faces)for(int j=0;j<f.Length;j++){int a=f[j],b=f[(j+1)%f.Length];if(subV.Contains(a)&&subV.Contains(b))result.Add(new Edge(scaled.Vertices[a],scaled.Vertices[b]));}
    }else result.AddRange(scaled.Edges());
   }
  }else if(operation&&ActiveEditObj>=0&&Tool=="VertexEdit"){
   Model moved=BuildVertexMovedPreviewModel(ActiveEditObj,ActiveEditVertex,vertexDelta);
   if(moved!=null)result.AddRange(moved.Edges());
  }
  if(operation&&Tool=="Offset"&&offsetPreview!=null)for(int i=0;i<offsetPreview.Count;i++)result.Add(new Edge(offsetPreview[i],offsetPreview[(i+1)%offsetPreview.Count]));
  return result;
 }
 bool TryFindHoverVertex(Point screen,out int objIdx,out int vertIdx,double maxPx=14.0){
  objIdx=-1;vertIdx=-1;
  double best=maxPx;
  List<int> cands=null;
  if(Scene.Items.Count>20){
   cands=new List<int>();
   if(Selected>=0&&Selected<Scene.Items.Count)cands.Add(Selected);
   GetOrBuildSceneBvh().QueryRay(MouseRay(screen),double.MaxValue,cands);
  }
  int count=cands!=null?cands.Count:Scene.Items.Count;
  for(int ci=0;ci<count;ci++){
   int i=cands!=null?cands[ci]:ci;
   Model m=Scene.Items[i];
   if(m==null||!m.Visible)continue;
   double bias=(i==Selected)?0.75:1.0;
   for(int v=0;v<m.Vertices.Count;v++){
    Point sp=Project(m.Vertices[v]);
    double d=(sp-screen).Length*bias;
    if(d<best){best=d;objIdx=i;vertIdx=v;}
   }
  }
  return objIdx>=0;
 }
 Vector3D ComputeVertexDragDelta(Point screen){
  Ray3 ray=MouseRay(screen);
  InferredAxis="";
  ActiveSnap=null;
  if(LockedDirection.HasValue){
   Point3D p=InferenceMath.OnAxis(ray,vertexStartPos,LockedDirection.Value,Snap&&GridSnap?GridSize:0);
   InferredAxis=AxisConstraint;
   return p-vertexStartPos;
  }
  ActiveSnap=UsesSnapping?FindSnap(screen,vertexStartPos,true,true,null,null):null;
  if(ActiveSnap!=null){
   if(ActiveSnap.AlignmentAxis!=null&&ActiveSnap.AlignmentAxis.Length>0)InferredAxis=ActiveSnap.AlignmentAxis;
   return ActiveSnap.Point-vertexStartPos;
  }
  double minAx=AxisLock?double.MaxValue:14.0;
  string chosen="";Point3D axisPt=vertexStartPos;
  foreach(string name in new[]{"X","Y","Z"}){
   Vector3D ax=InferenceMath.Axis(name);
   if((Project(vertexStartPos+ax*1000)-Project(vertexStartPos)).Length<8)continue;
   Point3D cand=InferenceMath.OnAxis(ray,vertexStartPos,ax,Snap&&GridSnap?GridSize:0);
   double d=(Project(cand)-screen).Length;
   if((cand-vertexStartPos).Length>1e-6&&d<minAx){minAx=d;chosen=name;axisPt=cand;}
  }
  if(chosen.Length>0){InferredAxis=chosen;return axisPt-vertexStartPos;}
  Point3D planePt;
  Vector3D camPlane=Radial;
  if(camPlane.Length<1e-6)camPlane=Normal;
  if(InferenceMath.Plane(ray,vertexStartPos,camPlane,out planePt))return planePt-vertexStartPos;
  return new Vector3D();
 }
 bool TryHitScaleHandle(Point screen,out string axisChosen,out int vertexChosen){
  axisChosen="";vertexChosen=-1;
  if(Selected<0||Selected>=Scene.Items.Count)return false;
  Model sm=Scene.Items[Selected];
  bool faceScope=CurrentScaleMode>=ScaleMode.FaceConnectedUniform&&Face>=0&&Face<sm.Faces.Count;
  Point3D center=faceScope?SnapMath.FaceCenter(sm,Face):Geometry.Center(sm.Bounds());
  Vector3D frontOffset=faceScope?sm.Normal(Face)*(WidthWorld*0.004):new Vector3D();
  center+=frontOffset;
  double best=14.0;bool found=false;
  // Check X, Y, Z axis handles around center and face/bounds midpoints
  foreach(string axName in new[]{"X","Y","Z"}){
   Vector3D ax=InferenceMath.Axis(axName);
   Point3D tip=center+ax*(WidthWorld*0.075);
   double dTip=(Project(tip)-screen).Length;
   if(dTip<best){best=dTip;axisChosen=axName;vertexChosen=-1;found=true;}
   if(!faceScope){
    Rect3D b=sm.Bounds();
    double half=axName=="X"?b.SizeX/2:axName=="Y"?b.SizeY/2:b.SizeZ/2;
    foreach(int sgn in new[]{-1,1}){
     Point3D faceMid=center+ax*(half*sgn);
     double dMid=(Project(faceMid)-screen).Length;
     if(dMid<best){best=dMid;axisChosen=axName;vertexChosen=-1;found=true;}
    }
   }
  }
  if(faceScope){
   int[] reg=sm.RegionFaces(Face);
   foreach(int rf in reg){
    foreach(int vi in sm.Faces[rf]){
     Point3D cp=sm.Vertices[vi]+frontOffset;
     double dc=(Project(cp)-screen).Length;
     if(dc<best){best=dc;axisChosen="";vertexChosen=vi;found=true;}
    }
   }
  }else{
   Rect3D bounds=sm.Bounds();
   for(int i=0;i<8;i++){
    Point3D cp=new Point3D(bounds.X+((i&1)!=0?bounds.SizeX:0),bounds.Y+((i&2)!=0?bounds.SizeY:0),bounds.Z+((i&4)!=0?bounds.SizeZ:0));
    double dc=(Project(cp)-screen).Length;
    if(dc<best){best=dc;axisChosen="";vertexChosen=-1;found=true;}
   }
  }
  return found;
 }

 public bool Numeric(string input){if(AdvancedNumeric(input))return true;string normalized=NormalizeNumber(input);double[] numbers=normalized.Split(',').Select(Geometry.Parse).ToArray();
  if(Tool=="PushPull"&&Selected>=0&&Face>=0&&numbers.Length==1){ApplyExtrusion(numbers[0],slopePullMode||(Keyboard.Modifiers&ModifierKeys.Shift)!=0);return true;}
  if(Tool=="Rotate"&&Selected>=0&&numbers.Length==1){ApplyRotation(numbers[0]);return true;}
  if(Tool=="Scale"&&Selected>=0&&numbers.Length==1){ScaleObject(numbers[0]);return true;}
  if(Tool=="Offset"&&Selected>=0&&Face>=0&&numbers.Length==1){ApplyOffset(numbers[0]);return true;}
  if(Tool=="VertexEdit"&&operation&&ActiveEditObj>=0){if(numbers.Length==3){ApplyVertexMove(new Vector3D(numbers[0],numbers[1],numbers[2]));return true;}if(numbers.Length==1){Vector3D d=LockedDirection??(vertexDelta.Length>1e-6?vertexDelta:new Vector3D(0,0,1));d.Normalize();ApplyVertexMove(d*numbers[0]);return true;}}
  if(Tool=="Move"&&Selected>=0){if(numbers.Length==3){ApplyMove(new Vector3D(numbers[0],numbers[1],numbers[2]));return true;}if(numbers.Length==1&&operation){Vector3D d=LockedDirection??(WorldCursor-moveStart);if(d.Length<1e-6)d=lastDirection.Length>1e-6?lastDirection:U;d.Normalize();ApplyMove(d*numbers[0]);return true;}}
  if(Draft.Count==0)return false;Point3D a=Draft[Draft.Count-1];
  if(Tool=="Rectangle"&&numbers.Length==2){Rectangle(Draft[0]+U*numbers[0]+V*numbers[1]);return true;}
  if(Tool=="Circle"&&numbers.Length==1){Add(ModelIO.Circle(Draft[0],U,V,numbers[0]));return true;}
  if(Tool=="Line"){Point3D next;if(numbers.Length==3)next=new Point3D(numbers[0],numbers[1],numbers[2]);else if(numbers.Length==2)next=a+U*numbers[0]+V*numbers[1];else if(numbers.Length==1&&Math.Abs(numbers[0])>1e-8){Vector3D d=LockedDirection??(WorldCursor-a);if(d.Length<1e-6)d=lastDirection.Length>1e-6?lastDirection:U;d.Normalize();if(LockedDirection.HasValue&&Vector3D.DotProduct(WorldCursor-a,d)<0&&numbers[0]>0)d=-d;next=a+d*numbers[0];}else return false;return AcceptLinePoint(next);}
  return false;
 }
 public static string NormalizeNumber(string input){char[] chars=input.Trim().ToCharArray();for(int i=0;i<chars.Length;i++){if(chars[i]>='٠'&&chars[i]<='٩')chars[i]=(char)('0'+chars[i]-'٠');else if(chars[i]>='۰'&&chars[i]<='۹')chars[i]=(char)('0'+chars[i]-'۰');else if(chars[i]=='،')chars[i]=',';else if(chars[i]=='٫')chars[i]='.';}return new string(chars);}
 public void DrawInteraction(DrawingContext dc){
  DrawSelectionBox(dc);
  if(Tool=="Scale"){
   string bannerText=ScaleModeTitle+"   (Click here or press S again for more options)";
   FormattedText bt=new FormattedText(bannerText,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI Semibold"),12,Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip);
   double bw=bt.Width+28,bh=28,bx=Math.Max(10,(ActualWidth-bw)/2),by=12;
   Brush badgeBg=CurrentScaleMode>=ScaleMode.FaceDetachedUniform?new SolidColorBrush(Color.FromRgb(180,82,25)):CurrentScaleMode>=ScaleMode.FaceConnectedUniform?new SolidColorBrush(Color.FromRgb(0,120,145)):new SolidColorBrush(Color.FromRgb(42,68,92));
   dc.DrawRoundedRectangle(badgeBg,new Pen(Brushes.White,1.2),new Rect(bx,by,bw,bh),6,6);
   dc.DrawText(bt,new Point(bx+14,by+5));
  }
  if(InputText.Length>0){string label=MeasurementLabel+"  "+InputText;FormattedText text=new FormattedText(label,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),12,Brushes.DarkSlateGray,VisualTreeHelper.GetDpi(this).PixelsPerDip);Point position=new Point(Math.Max(8,Math.Min(ActualWidth-text.Width-24,mousePosition.X+20)),Math.Max(35,Math.Min(ActualHeight-36,mousePosition.Y+24)));dc.DrawRoundedRectangle(Brushes.White,new Pen(InferenceBrush,1),new Rect(position.X-7,position.Y-5,text.Width+14,text.Height+10),3,3);dc.DrawText(text,position);}
  if((Draft.Count>0||operation)&&LockedDirection.HasValue&&(Tool=="Line"||Tool=="Move")){Vector3D d=LockedDirection.Value*WidthWorld*.35;Pen guide=new Pen(InferenceBrush,1){DashStyle=DashStyles.Dash};dc.DrawLine(guide,Project(Anchor-d),Project(Anchor+d));}
  if(Tool=="VertexEdit"){
   int showObj=operation&&ActiveEditObj>=0?ActiveEditObj:(HoveredVertexObj>=0?HoveredVertexObj:Selected);
   if(showObj>=0&&showObj<Scene.Items.Count){
    Model vm=Scene.Items[showObj];
    for(int v=0;v<vm.Vertices.Count;v++){
     Point sp=Project(vm.Vertices[v]);
     dc.DrawEllipse(Brushes.White,new Pen(Brushes.SteelBlue,1),sp,3,3);
    }
   }
   if(!operation&&HoveredVertexObj>=0&&HoveredVertexObj<Scene.Items.Count&&HoveredVertexIdx>=0&&HoveredVertexIdx<Scene.Items[HoveredVertexObj].Vertices.Count){
    Point hp=Project(Scene.Items[HoveredVertexObj].Vertices[HoveredVertexIdx]);
    dc.DrawEllipse(Brushes.Gold,new Pen(Brushes.DarkSlateGray,1.5),hp,6,6);
   }
   if(operation&&ActiveEditObj>=0){
    Point sp0=Project(vertexStartPos),sp1=Project(vertexStartPos+vertexDelta);
    dc.DrawLine(new Pen(InferenceBrush,1.5){DashStyle=DashStyles.Dash},sp0,sp1);
    dc.DrawEllipse(Brushes.OrangeRed,new Pen(Brushes.White,1.5),sp1,6.5,6.5);
   }
  }
  if(Selected>=0&&Selected<Scene.Items.Count&&(Tool=="Move"||Tool=="Rotate"||Tool=="Scale")){
   Model sm=Scene.Items[Selected];
   Rect3D bounds=sm.Bounds();
   Point3D center=Geometry.Center(bounds);
   if(Tool=="Scale"){
    bool faceScope=CurrentScaleMode>=ScaleMode.FaceConnectedUniform&&Face>=0&&Face<sm.Faces.Count;
    if(faceScope){
     Vector3D fn=sm.Normal(Face);
     Vector3D frontOffset=fn*(WidthWorld*0.004);
     Point3D fCenter=SnapMath.FaceCenter(sm,Face)+frontOffset;
     bool detachedMode=CurrentScaleMode>=ScaleMode.FaceDetachedUniform;
     Pen framePen=new Pen(detachedMode?Brushes.DarkOrange:Brushes.Teal,1.8){DashStyle=DashStyles.Dash};
     foreach(Edge fe in RegionBoundary(sm,Face)){
      dc.DrawLine(framePen,Project(fe.A+frontOffset),Project(fe.B+frontOffset));
     }
     HashSet<int> fVerts=new HashSet<int>();
     foreach(int rf in sm.RegionFaces(Face))foreach(int vi in sm.Faces[rf])if(fVerts.Add(vi)){
      Point cp=Project(sm.Vertices[vi]+frontOffset);
      bool isActive=vi==ActiveScaleVertex;
      dc.DrawRectangle(isActive?Brushes.OrangeRed:Brushes.Gold,new Pen(isActive?Brushes.White:Brushes.DarkOliveGreen,1.2),new Rect(cp.X-(isActive?5:4),cp.Y-(isActive?5:4),isActive?10:8,isActive?10:8));
     }
     foreach(string name in new[]{"X","Y","Z"}){
      Brush color=name=="X"?Brushes.IndianRed:name=="Y"?Brushes.SeaGreen:Brushes.RoyalBlue;
      Point a=Project(fCenter),b=Project(fCenter+InferenceMath.Axis(name)*WidthWorld*.075);
      dc.DrawLine(new Pen(color,2.4),a,b);
      dc.DrawEllipse(color,new Pen(Brushes.White,1),b,5,5);
     }
    }else{
     Point3D[] corners=new Point3D[8];
     for(int i=0;i<8;i++)corners[i]=new Point3D(bounds.X+((i&1)!=0?bounds.SizeX:0),bounds.Y+((i&2)!=0?bounds.SizeY:0),bounds.Z+((i&4)!=0?bounds.SizeZ:0));
     Pen pen=new Pen(new SolidColorBrush(Color.FromRgb(147,153,155)),1){DashStyle=DashStyles.Dash};
     for(int i=0;i<8;i++){
      foreach(int bit in new[]{1,2,4})if((i&bit)==0)dc.DrawLine(pen,Project(corners[i]),Project(corners[i|bit]));
      Point p=Project(corners[i]);
      dc.DrawRectangle(Brushes.Gold,new Pen(Brushes.DarkOliveGreen,1),new Rect(p.X-3.5,p.Y-3.5,7,7));
     }
     foreach(string name in new[]{"X","Y","Z"}){
      Brush color=name=="X"?Brushes.IndianRed:name=="Y"?Brushes.SeaGreen:Brushes.RoyalBlue;
      Vector3D ax=InferenceMath.Axis(name);
      Point a=Project(center),b=Project(center+ax*WidthWorld*.075);
      dc.DrawLine(new Pen(color,2.3),a,b);
      dc.DrawEllipse(color,new Pen(Brushes.White,1),b,5,5);
      double half=name=="X"?bounds.SizeX/2:name=="Y"?bounds.SizeY/2:bounds.SizeZ/2;
      foreach(int sgn in new[]{-1,1}){
       Point fm=Project(center+ax*(half*sgn));
       dc.DrawEllipse(color,new Pen(Brushes.White,1),fm,4.5,4.5);
      }
     }
    }
   }else{
    foreach(string name in new[]{"X","Y","Z"}){
     Brush color=name=="X"?Brushes.IndianRed:name=="Y"?Brushes.SeaGreen:Brushes.RoyalBlue;
     Point a=Project(center),b=Project(center+InferenceMath.Axis(name)*WidthWorld*.075);
     dc.DrawLine(new Pen(color,2.3),a,b);
     dc.DrawEllipse(color,null,b,4,4);
    }
   }
  }
 }
}
}
