using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CadSketch;

class MaterialPreview {
 [STAThread] static void Main(string[] args){
  string[] finishes=Surfaces.Names.ToArray();
  int cols=3,rows=(finishes.Length+cols-1)/cols,cell=300,img=272,header=30;
  DrawingVisual visual=new DrawingVisual();
  using(DrawingContext dc=visual.RenderOpen()){
   dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(239,240,238)),null,new Rect(0,0,cols*cell,rows*(img+header+16)));
   for(int i=0;i<finishes.Length;i++){
    double x=(i%cols)*cell+14,y=(i/cols)*(img+header+16)+10;
    string name=finishes[i];BitmapSource texture=Surfaces.Texture(name,Surfaces.DefaultColor(name));
    for(int yy=0;yy<2;yy++)for(int xx=0;xx<2;xx++)dc.DrawImage(texture,new Rect(x+xx*img/2,y+yy*img/2,img/2,img/2));
    dc.DrawRectangle(null,new Pen(Brushes.Gray,1),new Rect(x,y,img,img));
    var label=new FormattedText(name,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),14,Brushes.Black,1);
    dc.DrawText(label,new Point(x,y+img+4));
   }
  }
  RenderTargetBitmap canvas=new RenderTargetBitmap(cols*cell,rows*(img+header+16),96,96,PixelFormats.Pbgra32);canvas.Render(visual);
  PngBitmapEncoder png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(canvas));using(FileStream stream=File.Create(args[0]))png.Save(stream);
 }
}
