using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CadSketch;

class GrassPreview {
 [STAThread] static void Main(string[] args){
  BitmapSource grass=Surfaces.Texture("Grass",Surfaces.DefaultColor("Grass"));
  DrawingVisual visual=new DrawingVisual();using(DrawingContext dc=visual.RenderOpen())
   for(int y=0;y<2;y++)for(int x=0;x<2;x++)dc.DrawImage(grass,new Rect(x*300,y*300,300,300));
  RenderTargetBitmap result=new RenderTargetBitmap(600,600,96,96,PixelFormats.Pbgra32);result.Render(visual);
  PngBitmapEncoder png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(result));using(FileStream stream=File.Create(args[0]))png.Save(stream);
 }
}
