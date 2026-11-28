using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Media3D;

namespace CadSketch {
public partial class Workspace {
 public int CurveSegments=64,PolygonSides=6;public double CornerRadius=1;
 public string InputText="";
 public void PreviewInput(string text){InputText=text??"";if(operation&&Tool=="PushPull"){double value;UpdatePullVisual(double.TryParse(NormalizeNumber(InputText),NumberStyles.Float,CultureInfo.InvariantCulture,out value)?value:extrudeDistance);}overlay.InvalidateVisual();}
 void EnsureMeasuredVisible(Model model){if(ActualWidth<1||ActualHeight<1)return;Rect bounds=Rect.Empty;bool behind=false;foreach(Point3D point in model.Vertices){Point p=Project(point);if(p.X<=-99999)behind=true;bounds.Union(p);}if(behind||bounds.Left < -ActualWidth||bounds.Right>ActualWidth*2||bounds.Top < -ActualHeight||bounds.Bottom>ActualHeight*2||Scene.Items.Count==1&&Math.Max(bounds.Width,bounds.Height)<14)Fit();}
 List<Edge> NumericPreview(){List<Edge> edges=new List<Edge>();if(InputText.Length==0)return edges;try{double[] n=NormalizeNumber(InputText).Split(',').Select(Geometry.Parse).ToArray();if(new[]{"Rectangle","Square","Circle","Polygon","Ellipse","RoundedRect"}.Contains(Tool)){bool revise=Draft.Count==0&&lastCreation!=null&&lastCreation.Tool==Tool&&Scene.Items.Contains(lastCreation.Model);Point3D start=revise?lastCreation.Origin:Draft.Count>0?Draft[0]:WorldCursor;Model shape=ProfileShape(Tool,start,revise?lastCreation.U:U,revise?lastCreation.V:V,n);edges.AddRange(shape.Edges());}else if(Tool=="Line"&&n.Length==1){Point3D a=Draft.Count>0?Draft.Last():WorldCursor;Vector3D d=LockedDirection??(WorldCursor-a);if(d.Length<1e-6)d=U;d.Normalize();edges.Add(new Edge(a,a+d*n[0]));}else if(Tool=="PushPull"&&Selected>=0&&Face>=0&&n.Length==1){edges.AddRange(PullEdges(n[0]));}}catch{}return edges;}
 class Creation {public string Tool;public Model Model,SourceBefore;public int SourceIndex;public Point3D Origin;public Vector3D U,V;}
 Creation lastCreation;
 Vector3D lastMove;bool hasLastMove;
 Model arraySource,arrayOriginal;List<Model> arrayCopies=new List<Model>();Vector3D arrayDelta;Point3D arrayPivot;Vector3D arrayAxis;double arrayAngle;bool radialArray;
 public bool CanRepeatMove {get{return hasLastMove&&Selected>=0;}}
 bool IsPlanarTool {get{return new[]{"Rectangle","Square","Circle","Polygon","Ellipse","RoundedRect","Arc"}.Contains(Tool);}}
 void ForgetCreation(){lastCreation=null;}
 Model ProfileShape(string tool,Point3D start,Vector3D u,Vector3D v,double[] n){switch(tool){
  case "Rectangle":case "Square":double width=n[0],height=tool=="Square"?n[0]:n[1];if(Math.Abs(width)<1e-8||Math.Abs(height)<1e-8)throw new Exception("Dimensions must be non-zero.");List<Point3D> points=new List<Point3D>{start,start+u*width,start+u*width+v*height,start+v*height};if(width*height<0)points.Reverse();return Model.Profile(points,tool);
  case "RoundedRect":return Shapes.RoundedRectangle(start,u,v,n[0],n[1],n.Length>=3?n[2]:Math.Min(CornerRadius,Math.Min(Math.Abs(n[0]),Math.Abs(n[1]))*.2),CurveSegments);
  case "Circle":{Model circle=Shapes.Polygon(start,u,v,n[0],CurveSegments);circle.SmoothAngle=35;return circle;}
  case "Polygon":return Shapes.Polygon(start,u,v,n[0],n.Length>=2?(int)n[1]:PolygonSides);
  case "Ellipse":{Model ellipse=Shapes.Ellipse(start,u,v,n[0],n[1],CurveSegments);ellipse.SmoothAngle=35;return ellipse;}
  default:throw new Exception("Unsupported profile tool.");
 }}
 void CommitProfile(string tool,Point3D origin,Vector3D u,Vector3D v,double[] numbers,bool revise){
  Model model=ProfileShape(tool,origin,u,v,numbers);model.Name=tool=="Circle"?"Circle":model.Name;Creation created;
  if(revise&&lastCreation!=null&&Scene.Items.Contains(lastCreation.Model)){
   int index=Scene.Items.IndexOf(lastCreation.Model);Model old=lastCreation.Model;
   if(lastCreation.SourceBefore!=null){
    Model source=lastCreation.SourceBefore;FaceCutResult cut=FaceSubdivision.InsertLoop(source,model);
    if(cut==null||!cut.Changed)throw new Exception("Keep the revised profile inside its original surface and use a new boundary.");
    Point3D center=SnapMath.FaceCenter(model,0);int face=Enumerable.Range(0,cut.Model.Faces.Count).Where(f=>PointOnFace(cut.Model,f,center)&&Math.Abs(Vector3D.DotProduct(cut.Model.Normal(f),model.Normal(0)))>.999999).OrderBy(cut.Model.RegionArea).DefaultIfEmpty(cut.Face).First();
    Scene.Checkpoint();Scene.Items[index]=cut.Model;Scene.Notify();Select(index,face);
    created=new Creation{Tool=tool,Model=cut.Model,SourceBefore=source,SourceIndex=index,Origin=origin,U=u,V=v};
   }else{model.Name=old.Name;model.Color=old.Color;model.Finish=old.Finish;Scene.Checkpoint();Scene.Items[index]=model;Scene.Notify();Select(index,0);created=new Creation{Tool=tool,Model=model,Origin=origin,U=u,V=v};}
  }else{Add(model);created=new Creation{Tool=tool,Model=imprintAfter??model,SourceBefore=imprintBefore,SourceIndex=imprintIndex,Origin=origin,U=u,V=v};}
  lastCreation=created;EnsureMeasuredVisible(created.Model);MeasurementValue=string.Join(", ",numbers.Select(x=>x.ToString("0.#####",CultureInfo.InvariantCulture)));Report("Dimensions applied. Enter another value to revise, or click to start another shape.");
 }
 bool ShapeClick(Point3D point,int clicks){
  if(Tool=="Spline"){lastCreation=null;if(Draft.Count>=3&&(point-Draft[0]).Length<1e-4){Draft.Add(Draft[0]);FinishAdvancedCurve();return true;}if(Draft.Count==0||(point-Draft.Last()).Length>1e-6)Draft.Add(point);if(clicks>=2&&Draft.Count>=2)FinishAdvancedCurve();else{overlay.InvalidateVisual();Report("Spline: click fit points. Press Enter or double-click to finish.");}return true;}
  if(Tool=="Arc"||Tool=="Bezier"){lastCreation=null;int needed=Tool=="Arc"?3:4;if(Draft.Count==0||(point-Draft.Last()).Length>1e-6)Draft.Add(point);if(Draft.Count==needed){if(Tool=="Arc"){Model shape=Shapes.Arc(Draft[0],Draft[1],Draft[2],Normal,CurveSegments);CommitPolylineAsLines(shape.Vertices,"Arc");}else{Model shape=Shapes.Bezier(Draft,CurveSegments);CommitPolylineAsLines(shape.Vertices,"Bézier Curve");}}else{overlay.InvalidateVisual();Report(Tool=="Arc"?(Draft.Count==1?"Arc: choose the chord end, then a point on the arc.":"Arc: choose a point on the arc, or type the bulge height."):"Bézier: start → control 1 → control 2 → end");}return true;}
  if(!new[]{"Rectangle","Square","Circle","Polygon","Ellipse","RoundedRect"}.Contains(Tool))return false;
  if(Draft.Count==0){lastCreation=null;Draft.Add(point);overlay.InvalidateVisual();Report("Choose the next point, or type dimensions and press Enter.");return true;}
  Point3D origin=Draft[0];Vector3D delta=point-origin;double x=Vector3D.DotProduct(delta,U),y=Vector3D.DotProduct(delta,V);double[] values;
  if(Tool=="Circle"||Tool=="Polygon")values=new[]{delta.Length};else if(Tool=="Square"){double side=Math.Max(Math.Abs(x),Math.Abs(y));values=new[]{side};if(x<0||y<0){Vector3D su=x<0?-U:U,sv=y<0?-V:V;CommitProfile(Tool,origin,su,sv,values,false);return true;}}else values=new[]{x,y};
  if(Tool=="Ellipse")values=new[]{Math.Abs(x),Math.Abs(y)};CommitProfile(Tool,origin,U,V,values,false);return true;
 }
 public bool FinishAdvancedCurve(){if(Tool=="Spline"&&Draft.Count>=2){Model shape=Shapes.Spline(Draft,CurveSegments);CommitPolylineAsLines(shape.Vertices,"Interpolated Spline");return true;}return false;}
 bool AdvancedNumeric(string input){string normalized=NormalizeNumber(input).Trim();if(Tool=="Polygon"&&normalized.ToLowerInvariant().EndsWith("s")){int ns;if(int.TryParse(normalized.Substring(0,normalized.Length-1),NumberStyles.Integer,CultureInfo.InvariantCulture,out ns)&&ns>=3&&ns<=128){PolygonSides=ns;overlay.InvalidateVisual();Report("Polygon sides set to "+ns+".");return true;}}if(TryArray(normalized))return true;double[] n;string raw=normalized.TrimStart('@','#');try{n=raw.Split(',').Select(Geometry.Parse).ToArray();}catch{return false;}
  if((Tool=="Line"||Tool=="Spline"||Tool=="Bezier")&&(normalized.StartsWith("@")||normalized.StartsWith("#"))&&n.Length==3){Point3D point=normalized.StartsWith("@")?(Draft.Count>0?Draft.Last():WorldCursor)+new Vector3D(n[0],n[1],n[2]):new Point3D(n[0],n[1],n[2]);if(Draft.Count==0)Draft.Add(WorldCursor);if(Tool=="Line")return AcceptLinePoint(point);Draft.Add(point);WorldCursor=point;lastCreation=null;overlay.InvalidateVisual();return true;}
  if(Tool=="Arc"&&Draft.Count==2&&n.Length==1){Model shape=Shapes.BulgeArc(Draft[0],Draft[1],n[0],Normal,CurveSegments);CommitPolylineAsLines(shape.Vertices,"Arc");return true;}
  if((Tool=="Spline"||Tool=="Bezier")&&n.Length==3){Draft.Add(new Point3D(n[0],n[1],n[2]));if(Tool=="Bezier"&&Draft.Count==4){Model shape=Shapes.Bezier(Draft,CurveSegments);CommitPolylineAsLines(shape.Vertices,"Bézier Curve");}else overlay.InvalidateVisual();return true;}
  bool valid=(Tool=="Rectangle"||Tool=="Ellipse")&&n.Length==2||Tool=="RoundedRect"&&(n.Length==2||n.Length==3)||(Tool=="Square"||Tool=="Circle")&&n.Length==1||Tool=="Polygon"&&(n.Length==1||n.Length==2);
  if(!valid){if(Tool=="Line"&&Draft.Count==0&&n.Length==1){Draft.Add(WorldCursor);WorldCursor+=U;}return false;}bool revise=Draft.Count==0&&lastCreation!=null&&lastCreation.Tool==Tool&&Scene.Items.Contains(lastCreation.Model);Point3D start=revise?lastCreation.Origin:Draft.Count>0?Draft[0]:WorldCursor;Vector3D u=revise?lastCreation.U:U,v=revise?lastCreation.V:V;CommitProfile(Tool,start,u,v,n,revise);return true;
 }
 List<Edge> AdvancedPreview(){List<Edge> edges=new List<Edge>();if(Draft.Count==0)return edges;try{Model shape=null;
  if(Tool=="Arc"){if(Draft.Count==1)edges.Add(new Edge(Draft[0],WorldCursor));else shape=Shapes.Arc(Draft[0],Draft[1],WorldCursor,Normal,CurveSegments);}
  else if(Tool=="Bezier"){List<Point3D> control=Draft.ToList();control.Add(WorldCursor);if(control.Count==2)edges.Add(new Edge(control[0],control[1]));else{if(control.Count==3)control.Insert(2,control[1]+(control[2]-control[1])*.5);shape=Shapes.Bezier(control,CurveSegments);for(int i=1;i<control.Count;i++)edges.Add(new Edge(control[i-1],control[i]));}}
  else if(Tool=="Spline"){var fit=Draft.Concat(new[]{WorldCursor}).ToList();if((fit.Last()-fit[fit.Count-2]).Length>1e-8)shape=Shapes.Spline(fit,CurveSegments);}
  else if(Tool=="Square"||Tool=="RoundedRect"||Tool=="Ellipse"||Tool=="Polygon"){Vector3D d=WorldCursor-Draft[0];double x=Vector3D.DotProduct(d,U),y=Vector3D.DotProduct(d,V);double[] n=Tool=="Polygon"?new[]{d.Length}:Tool=="Square"?new[]{Math.Max(Math.Abs(x),Math.Abs(y))}:Tool=="Ellipse"?new[]{Math.Abs(x),Math.Abs(y)}:new[]{x,y};shape=ProfileShape(Tool,Draft[0],U,V,n);}
  if(shape!=null)edges.AddRange(shape.Edges());
 }catch{}return edges;}
 bool HasAdvancedPreview {get{return new[]{"Square","RoundedRect","Ellipse","Polygon","Arc","Bezier","Spline"}.Contains(Tool);}}

 HashSet<int> ConnectedIslandVertices(Model m,int startFace){
  if(m==null||startFace<0||startFace>=m.Faces.Count)return null;
  Dictionary<int,List<int>> v2f=new Dictionary<int,List<int>>();
  for(int f=0;f<m.Faces.Count;f++){
   foreach(int vi in m.Faces[f]){
    List<int> list;if(!v2f.TryGetValue(vi,out list)){list=new List<int>();v2f[vi]=list;}
    list.Add(f);
   }
  }
  HashSet<int> visitedFaces=new HashSet<int>();
  Queue<int> q=new Queue<int>();
  visitedFaces.Add(startFace);q.Enqueue(startFace);
  while(q.Count>0){
   int cur=q.Dequeue();
   foreach(int vi in m.Faces[cur]){
    List<int> adj;
    if(v2f.TryGetValue(vi,out adj)){
     foreach(int nf in adj)if(visitedFaces.Add(nf))q.Enqueue(nf);
    }
   }
  }
  if(visitedFaces.Count>=m.Faces.Count)return null; // whole object is one connected island
  HashSet<int> verts=new HashSet<int>();
  foreach(int f in visitedFaces)foreach(int vi in m.Faces[f])verts.Add(vi);
  return verts;
 }
 public HashSet<int> SubMoveVertices(Model source){
  if(source==null)return null;
  var subPicks=selection.Where(c=>c.Model==source&&(c.Face>=0||c.IsEdge)).ToList();
  bool wholePicked=selection.Any(c=>c.Model==source&&c.IsObject);
  if(!wholePicked&&subPicks.Count>0){
   HashSet<int> verts=new HashSet<int>();
   foreach(var c in subPicks){
    if(c.Face>=0&&c.Face<source.Faces.Count){
     foreach(int rf in source.RegionFaces(c.Face))foreach(int vi in source.Faces[rf])verts.Add(vi);
    }else if(c.IsEdge){
     if(c.A>=0&&c.A<source.Vertices.Count)verts.Add(c.A);
     if(c.B>=0&&c.B<source.Vertices.Count)verts.Add(c.B);
    }
   }
   if(verts.Count>0&&verts.Count<source.Vertices.Count)return verts;
  }
  if(!wholePicked&&Face>=0&&Face<source.Faces.Count){
   // If the object has multiple disconnected islands (e.g. 3D Text letters), move that connected island;
   // otherwise move just the selected face region!
   HashSet<int> island=ConnectedIslandVertices(source,Face);
   if(island!=null&&island.Count>0&&island.Count<source.Vertices.Count)return island;
   HashSet<int> fverts=new HashSet<int>();
   foreach(int rf in source.RegionFaces(Face))foreach(int vi in source.Faces[rf])fverts.Add(vi);
   if(fverts.Count>0&&fverts.Count<source.Vertices.Count)return fverts;
  }
  return null;
 }
 public void MoveObject(Vector3D delta){if(Selected<0)return;if(delta.Length<1e-9)throw new Exception("Move distance must be non-zero.");int sourceIndex=Selected;Model source=Scene.Items[sourceIndex],snapshot=source.Copy();EnsureUnlocked(new[]{source});bool copy=CopyMode;HashSet<int> subVerts=SubMoveVertices(source);Scene.Checkpoint();Matrix3D transform=Matrix3D.Identity;transform.Translate(delta);Model created=null;if(subVerts!=null&&!copy){for(int vi=0;vi<source.Vertices.Count;vi++)if(subVerts.Contains(vi))source.Vertices[vi]=source.Vertices[vi]+delta;source.InvalidateRegions();Scene.Notify();operation=false;lastMove=delta;hasLastMove=true;arraySource=null;arrayCopies.Clear();Report("Moved selected part only ("+subVerts.Count+" vertices).");return;}if(copy){created=snapshot.Copy();created.Name=source.Name+" copy";created.Transform(transform);Scene.Items.Add(created);foreach(Model other in Scene.Items)if(other!=created&&other.Visible&&Model.BoundsTouch(created,other))Model.ConformTouching(created,other);Select(Scene.Items.Count-1,-1);}else{source.Transform(transform);foreach(Model other in Scene.Items)if(other!=source&&other.Visible&&Model.BoundsTouch(source,other))Model.ConformTouching(source,other);}Scene.Notify();operation=false;lastMove=delta;hasLastMove=true;if(copy){arraySource=snapshot;arrayOriginal=source;arrayCopies=new List<Model>{created};arrayDelta=delta;radialArray=false;}else{arraySource=null;arrayCopies.Clear();}Report(copy?"Copy created. Type x5 / *5 for an array, or /5 to divide the interval.":"Move applied. Double-click a new move anchor to repeat this displacement.");}
 public void RepeatLastMove(){if(!CanRepeatMove)throw new Exception("Complete a move first, then select an object to repeat it.");MoveObject(lastMove);}
 public void BeginMoveAt(Point3D anchor,Point screen){moveStart=anchor;operationScreen=screen;operation=true;WorldCursor=anchor;}
 public bool RepeatMoveClick(Point screen,int clickCount){if(Tool!="Move"||clickCount!=2||!operation||!hasLastMove||(screen-operationScreen).Length>=4)return false;operation=false;RepeatLastMove();return true;}
 bool TryArray(string input){string value=input.ToLowerInvariant().Replace(" ","");bool divide=value.StartsWith("/");string countText=value.StartsWith("x")||value.StartsWith("*")||divide?value.Substring(1):value.EndsWith("x")||value.EndsWith("*")?value.Substring(0,value.Length-1):null;int count;if(countText==null||!int.TryParse(countText,NumberStyles.Integer,CultureInfo.InvariantCulture,out count))return false;if(arraySource==null||arrayOriginal==null||!Scene.Items.Contains(arrayOriginal)||arrayCopies.Any(m=>!Scene.Items.Contains(m)))throw new Exception("Create a Move+Copy or Rotate+Copy first, then enter xN or /N.");if(count<1||count>500||arraySource.Faces.Count*count>200000)throw new Exception("Use 1–500 copies and at most 200,000 resulting faces.");Model source=arraySource.Copy();List<Model> copies=new List<Model>();for(int i=1;i<=count;i++){double factor=divide?i/(double)count:i;Model copy=source.Copy();copy.Name=source.Name+" copy "+i;Matrix3D transform=Matrix3D.Identity;if(radialArray)transform.RotateAt(new Quaternion(arrayAxis,arrayAngle*factor),arrayPivot);else transform.Translate(arrayDelta*factor);copy.Transform(transform);copies.Add(copy);}Scene.Checkpoint();foreach(Model old in arrayCopies)Scene.Items.Remove(old);Scene.Items.AddRange(copies);Select(Scene.Items.Count-1,-1);Scene.Notify();arrayCopies=copies;Report((radialArray?"Radial":"Linear")+" array · "+count+" copies"+(divide?" within the first interval":" at equal spacing"));return true;}
 public void LinearArray(Vector3D delta,int copies,bool divide){if(Selected<0)throw new Exception("Select an object first.");bool previous=CopyMode;CopyMode=true;MoveObject(delta);CopyMode=previous;TryArray((divide?"/":"x")+copies.ToString(CultureInfo.InvariantCulture));}
 public void RotateObject(double degrees,string axis){if(Selected<0)return;Model original=Scene.Items[Selected];Point3D center=Geometry.Center(original.Bounds());Vector3D direction=InferenceMath.Axis(axis);if(!CopyMode){Rotate(degrees,axis);operation=false;return;}Model source=original.Copy(),copy=source.Copy();copy.Name+=" copy";Matrix3D matrix=Matrix3D.Identity;matrix.RotateAt(new Quaternion(direction,degrees),center);copy.Transform(matrix);Scene.Checkpoint();Scene.Items.Add(copy);Select(Scene.Items.Count-1,-1);Scene.Notify();arraySource=source;arrayOriginal=original;arrayCopies=new List<Model>{copy};arrayPivot=center;arrayAxis=direction;arrayAngle=degrees;radialArray=true;operation=false;Report("Rotated copy created. Type xN or /N for a radial array.");}
 public void RadialArray(Point3D center,string axis,double angle,int copies){if(Selected<0)throw new Exception("Select an object first.");Model original=Scene.Items[Selected];arrayOriginal=original;arraySource=original.Copy();arrayCopies=new List<Model>();arrayPivot=center;arrayAxis=InferenceMath.Axis(axis);arrayAngle=angle;radialArray=true;TryArray("x"+copies.ToString(CultureInfo.InvariantCulture));}
}
}
