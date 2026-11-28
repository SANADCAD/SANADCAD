using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CadSketch {
public class ToolIcon : FrameworkElement {
 public string Kind;public double IconSize=24;
 public ToolIcon(string kind,double size){Kind=kind;Width=Height=IconSize=size;IsHitTestVisible=false;}
 protected override void OnRender(DrawingContext dc){base.OnRender(dc);dc.PushTransform(new ScaleTransform(ActualWidth/24,ActualHeight/24));Paint(dc,Kind);dc.Pop();}
 static Brush B(byte r,byte g,byte b){return new SolidColorBrush(Color.FromRgb(r,g,b));}
 static Pen P(Brush brush,double size){return new Pen(brush,size){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};}
 static void Path(DrawingContext dc,string data,Brush fill,Pen pen){dc.DrawGeometry(fill,pen,System.Windows.Media.Geometry.Parse(data));}
 public static void Paint(DrawingContext dc,string kind){Brush ink=B(58,70,81),blue=B(47,130,180),red=B(204,76,65),yellow=B(233,184,71),green=B(65,143,101),light=B(231,238,241);Pen line=P(ink,1.45);
 switch(kind){
 case "Select":Path(dc,"M5,2 L5,19 9,15 12,22 15,20 12,14 18,14 Z",Brushes.White,line);break;
 case "Freehand":Path(dc,"M3,21 L7,21 21,7 17,3 3,17 Z",light,line);Path(dc,"M14,6 L18,10",null,line);Path(dc,"M3,21 L4,17 7,20 Z",ink,null);Path(dc,"M2,22 Q9,16 13,20 T23,15",null,P(blue,1.8));break;
 case "Merge":case "BooleanUnion":Path(dc,"M3,5 L14,5 14,14 3,14 Z",light,line);Path(dc,"M10,10 L21,10 21,21 10,21 Z",B(175,210,230),line);Path(dc,"M10,10 L14,10 14,14 10,14 Z",B(100,165,210),line);break;
 case "BooleanSubtract":Path(dc,"M2,4 L15,4 15,16 2,16 Z",B(175,210,230),line);Path(dc,"M9,9 L22,9 22,22 9,22 Z",Brushes.White,P(red,1.5));dc.DrawLine(P(red,2.2),new Point(12,15.5),new Point(19,15.5));break;
 case "BooleanIntersect":Path(dc,"M2,4 L14,4 14,15 2,15 Z",light,P(ink,1));Path(dc,"M9,9 L21,9 21,20 9,20 Z",light,P(ink,1));Path(dc,"M9,9 L14,9 14,15 9,15 Z",B(70,150,210),line);break;
 case "Line":dc.DrawLine(P(red,2),new Point(4,20),new Point(20,4));dc.DrawRectangle(Brushes.White,line,new Rect(2,18,4,4));dc.DrawRectangle(Brushes.White,line,new Rect(18,2,4,4));break;
 case "Rectangle":Path(dc,"M3,7 L19,4 22,17 6,20 Z",B(223,234,238),line);dc.DrawEllipse(red,null,new Point(3,7),2,2);dc.DrawEllipse(red,null,new Point(22,17),2,2);break;
 case "Square":dc.DrawRectangle(B(223,234,238),line,new Rect(4,4,16,16));dc.DrawLine(P(red,1.5),new Point(2,12),new Point(6,12));dc.DrawLine(P(red,1.5),new Point(12,18),new Point(12,22));break;
 case "RoundedRect":dc.DrawRoundedRectangle(B(223,234,238),line,new Rect(2,5,20,15),5,5);dc.DrawEllipse(blue,null,new Point(7,10),1.5,1.5);break;
 case "Ellipse":dc.DrawEllipse(B(223,234,238),line,new Point(12,12),10,6);dc.DrawLine(P(red,1.2),new Point(2,12),new Point(22,12));break;
 case "Polygon":Path(dc,"M7,3 L17,3 23,12 17,21 7,21 1,12 Z",B(223,234,238),line);dc.DrawLine(P(red,1.4),new Point(12,12),new Point(23,12));break;
 case "Arc":Path(dc,"M3,20 A10,12 0 0 1 21,20",null,P(blue,2));dc.DrawEllipse(red,null,new Point(3,20),2,2);dc.DrawEllipse(red,null,new Point(21,20),2,2);dc.DrawLine(P(ink,1),new Point(3,20),new Point(21,20));break;
 case "Bezier":case "Spline":Path(dc,"M2,19 C4,-2 20,26 22,4",null,P(blue,2));dc.DrawLine(P(red,1),new Point(2,19),new Point(5,3));dc.DrawLine(P(red,1),new Point(22,4),new Point(19,20));dc.DrawRectangle(Brushes.White,line,new Rect(3,1,4,4));dc.DrawRectangle(Brushes.White,line,new Rect(17,18,4,4));break;
 case "Box":case "RoundedBox":Paint(dc,"Mesh");if(kind=="RoundedBox")dc.DrawEllipse(blue,null,new Point(18,6),4,4);break;
 case "Sphere":dc.DrawEllipse(B(155,194,215),line,new Point(12,12),10,10);dc.DrawEllipse(null,P(blue,1),new Point(12,12),4,10);dc.DrawEllipse(null,P(blue,1),new Point(12,12),10,4);break;
 case "Cylinder":Path(dc,"M4,6 L4,19 Q12,25 20,19 L20,6 Z",B(185,211,226),line);dc.DrawEllipse(light,line,new Point(12,6),8,4);break;
 case "Cone":Path(dc,"M3,19 L12,2 21,19 Q12,25 3,19 Z",B(185,211,226),line);dc.DrawEllipse(null,line,new Point(12,19),9,3);break;
 case "Torus":dc.DrawEllipse(B(185,211,226),P(blue,1.7),new Point(12,12),10,7);dc.DrawEllipse(Brushes.White,line,new Point(12,11),5,3);break;
 case "Tube":Path(dc,"M3,20 C14,20 6,5 21,5",null,P(ink,9));Path(dc,"M3,20 C14,20 6,5 21,5",null,P(blue,6));break;
 case "Revolve":Path(dc,"M7,2 L10,2 Q6,8 10,12 Q15,17 10,22 L6,22",null,P(blue,2));Path(dc,"M13,5 C25,4 25,20 13,19 M16,15 L12,19 17,22",null,P(red,1.7));dc.DrawLine(P(ink,1),new Point(11,1),new Point(11,23));break;
 case "Helix":Path(dc,"M5,22 C25,22 25,13 5,13 C-8,13 -8,4 17,4 M5,18 C25,18 25,9 5,9 C-8,9 -8,0 17,0",null,P(blue,1.6));break;
 case "Arch":Path(dc,"M3,21 L3,11 A9,9 0 0 1 21,11 L21,21 L17,21 L17,11 A5,5 0 0 0 7,11 L7,21 Z",B(185,211,226),line);break;
 case "Frustum":Path(dc,"M6,4 L18,4 21,20 3,20 Z",B(185,211,226),line);dc.DrawEllipse(light,line,new Point(12,4),6,2.2);break;
 case "Pyramid":Path(dc,"M3,19 L12,2 21,19 12,22 Z",B(185,211,226),line);dc.DrawLine(line,new Point(12,2),new Point(12,22));break;
 case "Gear":dc.DrawEllipse(B(185,211,226),P(ink,2),new Point(12,12),6,6);dc.DrawEllipse(Brushes.White,line,new Point(12,12),2.5,2.5);for(int i=0;i<8;i++){double t=i*Math.PI/4;dc.DrawLine(P(blue,2.2),new Point(12+6*Math.Cos(t),12+6*Math.Sin(t)),new Point(12+9.5*Math.Cos(t),12+9.5*Math.Sin(t)));}break;
 case "IBeam":Path(dc,"M4,4 L20,4 L20,7 L14,7 L14,17 L20,17 L20,20 L4,20 L4,17 L10,17 L10,7 L4,7 Z",B(185,211,226),line);break;
 case "Loft":Path(dc,"M4,19 L20,19 L16,5 L8,5 Z",B(185,211,226),line);dc.DrawEllipse(light,P(blue,1.4),new Point(12,5),4,2);dc.DrawRectangle(light,line,new Rect(4,17,16,4));break;
 case "Dome":Path(dc,"M3,18 A9,12 0 0 1 21,18 Z",B(185,211,226),line);dc.DrawEllipse(light,line,new Point(12,18),9,3);break;
 case "HollowTube":dc.DrawEllipse(B(185,211,226),line,new Point(12,6),8,3.5);dc.DrawEllipse(Brushes.White,P(blue,1.4),new Point(12,6),4,1.8);Path(dc,"M4,6 L4,18 Q12,23 20,18 L20,6",null,line);break;
 case "HexNut":Path(dc,"M7,3 L17,3 22,12 17,21 7,21 2,12 Z",B(185,211,226),line);dc.DrawEllipse(Brushes.White,line,new Point(12,12),4,4);break;
 case "Capsule":dc.DrawRoundedRectangle(B(185,211,226),line,new Rect(6,2,12,20),6,6);break;
 case "Spring":Path(dc,"M4,19 C20,19 20,14 4,14 C20,14 20,9 4,9 C20,9 20,4 18,4",null,P(blue,2.2));break;
 case "Wedge":Path(dc,"M3,19 L21,19 L21,6 Z",B(185,211,226),line);break;
 case "Star":Path(dc,"M12,2 L14.8,8.5 L22,9.2 L16.5,14 L18.2,21 L12,17.2 L5.8,21 L7.5,14 L2,9.2 L9.2,8.5 Z",B(233,184,71),line);break;
 case "LBracket":Path(dc,"M5,3 L10,3 L10,15 L20,15 L20,20 L5,20 Z",B(185,211,226),line);break;
 case "CChannel":Path(dc,"M19,4 L5,4 L5,20 L19,20 L19,16 L9,16 L9,8 L19,8 Z",B(185,211,226),line);break;
 case "Truss":Path(dc,"M2,18 L22,18 L12,5 Z",B(185,211,226),line);dc.DrawLine(line,new Point(7,12),new Point(12,18));dc.DrawLine(line,new Point(17,12),new Point(12,18));break;
 case "Fillet":Path(dc,"M3,21 L3,8 Q3,3 8,3 L21,3",null,P(blue,2.5));Path(dc,"M3,9 L3,3 9,3",null,P(red,1));break;
 case "Chamfer":Path(dc,"M3,21 L3,9 9,3 21,3",null,P(blue,2.5));Path(dc,"M3,9 L3,3 9,3",null,P(red,1));break;
 case "Shell":Path(dc,"M3,4 L21,4 21,20 3,20 Z",null,P(ink,2.5));Path(dc,"M6,7 L18,7 18,17 6,17 Z",B(200,225,240),P(blue,1.5));break;
 case "Slicer":for(int i=0;i<4;i++)dc.DrawLine(P(i==3?red:blue,2),new Point(3,6+i*4),new Point(21,6+i*4));dc.DrawRectangle(yellow,line,new Rect(10,2,4,4));break;
 case "Smooth":Paint(dc,"Sphere");Path(dc,"M3,20 L8,23 22,9",null,P(green,2));break;
 case "Array":for(int i=0;i<3;i++)dc.DrawRectangle(i==0?light:B(164,204,227),line,new Rect(1+i*8,7,6,10));break;
 case "Radial":dc.DrawEllipse(null,P(blue,1),new Point(12,12),8,8);for(int i=0;i<6;i++){double t=i*Math.PI/3;dc.DrawRectangle(light,line,new Rect(10+8*Math.Cos(t),10+8*Math.Sin(t),4,4));}break;
 case "Print":dc.DrawRectangle(light,line,new Rect(3,8,18,12));dc.DrawRectangle(Brushes.White,line,new Rect(7,2,10,8));dc.DrawRectangle(Brushes.White,line,new Rect(7,16,10,7));dc.DrawEllipse(green,null,new Point(18,12),1,1);break;
 case "MeshCheck":Paint(dc,"Mesh");Path(dc,"M9,16 L13,21 23,10",null,P(green,2.3));break;
 case "Repair":Paint(dc,"Settings");dc.DrawLine(P(blue,3),new Point(4,21),new Point(20,5));break;
 case "Cap":Paint(dc,"Mesh");Path(dc,"M3,7 L12,2 21,7 12,12 Z",green,line);break;
 case "Circle":dc.DrawEllipse(B(223,234,238),line,new Point(12,12),9,7);dc.DrawLine(P(red,1.4),new Point(12,12),new Point(20,8));dc.DrawEllipse(red,null,new Point(12,12),1.8,1.8);break;
 case "PushPull":Path(dc,"M3,15 L12,10 21,15 12,21 Z",light,line);Path(dc,"M3,9 L12,4 21,9 12,14 Z",B(185,213,226),line);dc.DrawLine(P(blue,2.3),new Point(12,15),new Point(12,1));Path(dc,"M8,5 L12,1 16,5",null,P(blue,2));break;
 case "PushPullUp":Path(dc,"M3,15 L12,10 21,15 12,21 Z",light,line);Path(dc,"M3,9 L12,4 21,9 12,14 Z",B(160,230,180),line);dc.DrawLine(P(green,2.8),new Point(12,16),new Point(12,1));Path(dc,"M7,6 L12,1 17,6",null,P(green,2.5));break;
 case "PushPullDown":Path(dc,"M3,9 L12,4 21,9 12,14 Z",light,line);Path(dc,"M3,15 L12,10 21,15 12,21 Z",B(240,170,160),line);dc.DrawLine(P(red,2.8),new Point(12,6),new Point(12,21));Path(dc,"M7,16 L12,21 17,16",null,P(red,2.5));break;
 case "PushPull+":Path(dc,"M3,15 L12,10 21,15 12,21 Z",light,line);Path(dc,"M3,9 L12,4 21,9 12,14 Z",B(185,213,226),line);dc.DrawLine(P(blue,2.3),new Point(12,15),new Point(12,1));Path(dc,"M8,5 L12,1 16,5",null,P(blue,2));dc.DrawLine(P(red,2.5),new Point(18,6),new Point(24,6));dc.DrawLine(P(red,2.5),new Point(21,3),new Point(21,9));break;
 case "Move":dc.DrawLine(P(red,1.8),new Point(2,12),new Point(22,12));dc.DrawLine(P(green,1.8),new Point(12,2),new Point(12,22));Path(dc,"M5,9 L2,12 5,15 M19,9 L22,12 19,15 M9,5 L12,2 15,5 M9,19 L12,22 15,19",null,line);break;
 case "Rotate":Path(dc,"M18,6 A8,8 0 1 0 20,15",null,P(blue,2));Path(dc,"M15,5 L20,5 20,10",null,P(blue,2));dc.DrawLine(P(red,1),new Point(8,12),new Point(16,12));dc.DrawLine(P(red,1),new Point(12,8),new Point(12,16));break;
 case "Scale":dc.DrawRectangle(light,line,new Rect(5,5,14,14));foreach(Point point in new[]{new Point(3,3),new Point(17,3),new Point(3,17),new Point(17,17)})dc.DrawRectangle(yellow,line,new Rect(point.X,point.Y,4,4));dc.DrawLine(P(blue,1.5),new Point(9,15),new Point(16,8));break;
 case "VertexEdit":dc.DrawLine(line,new Point(3,19),new Point(12,11));dc.DrawLine(line,new Point(21,19),new Point(12,11));dc.DrawLine(P(blue,2.2),new Point(12,11),new Point(12,2));Path(dc,"M8,6 L12,2 16,6",null,P(blue,2));dc.DrawEllipse(yellow,line,new Point(12,11),3.5,3.5);break;
 case "Flip":dc.DrawLine(P(red,1.5),new Point(12,2),new Point(12,22));Path(dc,"M3,7 L10,12 3,17 Z",light,line);Path(dc,"M21,7 L14,12 21,17 Z",B(185,213,226),P(blue,1.5));break;
 case "Offset":dc.DrawRectangle(light,line,new Rect(2,3,20,18));dc.DrawRectangle(null,P(blue,1.5),new Rect(7,8,10,8));Path(dc,"M5,6 L10,11 M6,11 L10,11 10,7",null,P(red,1.3));break;
 case "Erase":Path(dc,"M4,14 L13,3 22,10 12,21 5,21 1,17 Z",B(224,149,156),line);Path(dc,"M4,14 L12,21 5,21 1,17 Z",Brushes.White,line);break;
 case "Measure":dc.DrawRoundedRectangle(yellow,line,new Rect(3,8,14,12),4,4);dc.DrawEllipse(ink,null,new Point(10,13),2.5,2.5);Path(dc,"M14,8 L22,3 22,11 16,14",light,line);dc.DrawLine(line,new Point(19,5),new Point(19,9));break;
 case "Paint":Path(dc,"M4,10 L13,2 22,13 12,21 Z",light,line);Path(dc,"M4,10 L22,13 12,21 Z",blue,line);Path(dc,"M3,14 Q-1,19 3,21 Q7,19 3,14 Z",yellow,line);dc.DrawLine(line,new Point(9,5),new Point(18,5));break;
 case "Orbit":dc.DrawEllipse(null,P(green,1.6),new Point(12,12),10,5);dc.PushTransform(new RotateTransform(60,12,12));dc.DrawEllipse(null,P(red,1.6),new Point(12,12),10,5);dc.Pop();dc.DrawEllipse(blue,null,new Point(12,12),2,2);Path(dc,"M19,8 L22,12 18,13",null,P(green,1.5));break;
 case "Pan":Path(dc,"M7,13 L6,8 Q6,6 8,7 L9,11 9,3 Q10,1 11,3 L11,10 12,2 Q14,1 14,3 L14,10 15,4 Q17,3 17,5 L17,11 18,8 Q20,6 20,9 L19,17 Q18,22 12,22 L7,20 3,14 Q2,12 4,12 Z",B(237,208,163),line);break;
 case "Zoom":dc.DrawEllipse(Brushes.White,P(ink,1.7),new Point(10,10),7,7);dc.DrawLine(P(blue,3),new Point(15,15),new Point(22,22));dc.DrawLine(line,new Point(6,10),new Point(14,10));dc.DrawLine(line,new Point(10,6),new Point(10,14));break;
 case "Fit":Path(dc,"M8,3 L3,3 3,8 M16,3 L21,3 21,8 M3,16 L3,21 8,21 M21,16 L21,21 16,21",null,P(blue,1.8));Path(dc,"M8,9 L13,6 18,10 18,16 12,19 7,15 Z",light,line);break;
 case "New":Path(dc,"M5,2 L15,2 20,7 20,22 5,22 Z",Brushes.White,line);Path(dc,"M15,2 L15,7 20,7",null,line);break;
 case "Open":Path(dc,"M2,7 L9,7 11,4 20,4 20,19 2,19 Z",yellow,line);Path(dc,"M2,10 L23,10 20,20 2,20 Z",B(242,207,112),line);break;
 case "Save":Path(dc,"M3,2 L19,2 22,5 22,22 3,22 Z",blue,line);dc.DrawRectangle(Brushes.White,null,new Rect(7,3,10,6));dc.DrawRectangle(light,line,new Rect(7,14,11,8));dc.DrawRectangle(ink,null,new Rect(14,3,2,5));break;
 case "Undo":Path(dc,"M8,5 L3,10 8,15 M3,10 L14,10 Q22,10 20,19",null,P(blue,2));break;
 case "Redo":dc.PushTransform(new ScaleTransform(-1,1,12,12));Paint(dc,"Undo");dc.Pop();break;
 case "Export":Path(dc,"M3,13 L3,22 21,22 21,13 M12,18 L12,2 M7,7 L12,2 17,7",null,P(blue,1.8));break;
 case "Mesh":Path(dc,"M3,7 L12,2 21,7 21,17 12,22 3,17 Z M3,7 L12,12 21,7 M12,12 L12,22",light,P(blue,1.5));break;
 case "Render":dc.DrawRoundedRectangle(ink,null,new Rect(2,6,20,15),2,2);dc.DrawRectangle(ink,null,new Rect(6,3,6,4));dc.DrawEllipse(light,null,new Point(13,13),5,5);dc.DrawEllipse(blue,null,new Point(13,13),3.5,3.5);break;
 case "Sketch":Paint(dc,"Mesh");dc.DrawLine(P(red,2),new Point(4,22),new Point(21,4));break;
 case "Studio":dc.DrawEllipse(B(209,198,170),null,new Point(12,19),10,3);dc.DrawEllipse(B(110,158,185),line,new Point(12,11),8,8);dc.DrawEllipse(B(207,230,240),null,new Point(9,8),2.5,2.5);break;
 case "Top":case "Front":case "Right":case "Iso":case "Perspective":Paint(dc,"Mesh");if(kind=="Top")Path(dc,"M3,7 L12,2 21,7 12,12 Z",blue,line);else if(kind=="Front")Path(dc,"M3,7 L12,12 12,22 3,17 Z",blue,line);else if(kind=="Right")Path(dc,"M12,12 L21,7 21,17 12,22 Z",blue,line);break;
 case "FacePlane":Path(dc,"M3,7 L19,4 22,17 6,20 Z",B(181,213,231),line);Path(dc,"M12,17 L12,2 M8,6 L12,2 16,6",null,P(blue,1.7));break;
 case "Axes":dc.DrawLine(P(red,2),new Point(11,14),new Point(22,19));dc.DrawLine(P(green,2),new Point(11,14),new Point(2,19));dc.DrawLine(P(blue,2),new Point(11,14),new Point(11,2));break;
 case "Copy":Path(dc,"M3,2 L15,2 15,17 3,17 Z",Brushes.White,line);Path(dc,"M9,7 L21,7 21,22 9,22 Z",light,line);break;
 case "Hide":dc.DrawEllipse(null,line,new Point(12,12),10,6);dc.DrawEllipse(blue,null,new Point(12,12),3,3);dc.DrawLine(P(red,2),new Point(3,22),new Point(21,2));break;
 case "Search":Paint(dc,"Zoom");break;
 case "Text3D":Path(dc,"M6,6 L21,6 21,9 15,9 15,21 12,21 12,9 6,9 Z",B(181,213,231),P(blue,1.1));Path(dc,"M4,4 L19,4 19,7 13,7 13,19 10,19 10,7 4,7 Z",yellow,line);break;
 case "Note":Path(dc,"M3,4 L21,4 21,16 11,16 6,21 6,16 3,16 Z",B(255,243,176),line);dc.DrawLine(P(ink,1.4),new Point(7,8),new Point(17,8));dc.DrawLine(P(blue,1.4),new Point(7,12),new Point(14,12));break;
 case "Settings":dc.DrawEllipse(null,P(ink,4),new Point(12,12),6,6);for(int i=0;i<8;i++){double t=i*Math.PI/4;dc.DrawLine(P(ink,3),new Point(12+7*Math.Cos(t),12+7*Math.Sin(t)),new Point(12+10*Math.Cos(t),12+10*Math.Sin(t)));}break;
 default:dc.DrawEllipse(light,line,new Point(12,12),9,9);dc.DrawEllipse(blue,null,new Point(12,8),1.5,1.5);dc.DrawLine(P(blue,2),new Point(12,12),new Point(12,17));break;
 }}
}
public static class ToolCursors {
 static Dictionary<string,Cursor> cache=new Dictionary<string,Cursor>();
 public static Cursor Get(string tool){if(tool=="Select")return Cursors.Arrow;if(tool=="Pan")return Cursors.Hand;if(tool=="Zoom")return Cursors.SizeNS;Cursor found;if(cache.TryGetValue(tool,out found))return found;DrawingVisual visual=new DrawingVisual();using(DrawingContext dc=visual.RenderOpen()){dc.PushTransform(new ScaleTransform(.65,.65));ToolIcon.Paint(dc,"Select");dc.Pop();dc.PushTransform(new TranslateTransform(13,12));dc.PushTransform(new ScaleTransform(.75,.75));ToolIcon.Paint(dc,tool);dc.Pop();dc.Pop();}RenderTargetBitmap bitmap=new RenderTargetBitmap(32,32,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);byte[] pixels=new byte[32*32*4];bitmap.CopyPixels(pixels,128,0);using(MemoryStream stream=new MemoryStream()){BinaryWriter writer=new BinaryWriter(stream);writer.Write((ushort)0);writer.Write((ushort)2);writer.Write((ushort)1);writer.Write((byte)32);writer.Write((byte)32);writer.Write((byte)0);writer.Write((byte)0);writer.Write((ushort)2);writer.Write((ushort)2);writer.Write(40+pixels.Length+128);writer.Write(22);writer.Write(40);writer.Write(32);writer.Write(64);writer.Write((ushort)1);writer.Write((ushort)32);writer.Write(0);writer.Write(pixels.Length+128);writer.Write(0);writer.Write(0);writer.Write(0);writer.Write(0);for(int y=31;y>=0;y--)writer.Write(pixels,y*128,128);for(int y=31;y>=0;y--)for(int block=0;block<4;block++){byte mask=0;for(int bit=0;bit<8;bit++)if(pixels[(y*32+block*8+bit)*4+3]==0)mask|=(byte)(1<<(7-bit));writer.Write(mask);}writer.Flush();stream.Position=0;found=new Cursor(stream);cache[tool]=found;return found;}}
}
public class NavigationCube : FrameworkElement {
 Workspace workspace;System.Windows.Media.Geometry top=System.Windows.Media.Geometry.Parse("M45,8 L80,28 45,48 10,28 Z"),front=System.Windows.Media.Geometry.Parse("M10,28 L45,48 45,84 10,64 Z"),right=System.Windows.Media.Geometry.Parse("M45,48 L80,28 80,64 45,84 Z");
 public NavigationCube(Workspace view){workspace=view;Width=90;Height=106;HorizontalAlignment=HorizontalAlignment.Right;VerticalAlignment=VerticalAlignment.Top;Margin=new Thickness(0,20,16,0);Cursor=Cursors.Hand;ToolTip="View orientation - click a face to change the view";}
 void Text(DrawingContext dc,string value,Point p){dc.DrawText(new FormattedText(value,System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),9,Brushes.SlateGray,VisualTreeHelper.GetDpi(this).PixelsPerDip),p);}
 protected override void OnRender(DrawingContext dc){base.OnRender(dc);Pen pen=new Pen(new SolidColorBrush(Color.FromRgb(163,180,192)),1);dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(235,247,250,252)),pen,top);dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(235,230,237,242)),pen,front);dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(235,214,226,235)),pen,right);Text(dc,"TOP",new Point(34,23));Text(dc,"FRONT",new Point(13,49));Text(dc,"RIGHT",new Point(49,49));Text(dc,"HOME",new Point(29,92));}
 protected override void OnMouseDown(MouseButtonEventArgs e){if(e.ChangedButton!=MouseButton.Left)return;Point p=e.GetPosition(this);if(top.FillContains(p))workspace.SetView("Top");else if(front.FillContains(p))workspace.SetView("Front");else if(right.FillContains(p))workspace.SetView("Right");else{workspace.Yaw=-55;workspace.Pitch=30;workspace.SetView("Perspective");workspace.Fit();}workspace.Focus();e.Handled=true;}
}
}
