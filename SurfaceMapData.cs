using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
namespace CadSketch {
internal sealed class SurfaceMapData {
 internal byte[] Pixels;
 internal int Width,Height;
 internal static SurfaceMapData Create(string finish) {
  var scanned=ScannedMaterial.For(finish);
  if(scanned!=null)return new SurfaceMapData {Pixels=scanned.SurfacePixels,Width=scanned.SurfaceWidth,Height=scanned.SurfaceHeight};
  if(!Surfaces.Textured(finish))return new SurfaceMapData {Pixels=new byte[]{128,128,128,255},Width=1,Height=1};
  int size = 512;
  byte[] px = new byte[size * size * 4];
  if (finish.StartsWith("Tex:")) {
   BitmapSource bmp = Surfaces.Texture(finish, Colors.White);
   FormatConvertedBitmap fcb = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
   fcb.Freeze();
   int bw = fcb.PixelWidth, bh = fcb.PixelHeight;
   byte[] src = new byte[bw * bh * 4];
   fcb.CopyPixels(src, bw * 4, 0);
   Func<int, int, double> lum = delegate(int x, int y) {
    int wx = ((x % bw) + bw) % bw, wy = ((y % bh) + bh) % bh;
    int idx = (wy * bw + wx) * 4;
    return (src[idx + 2] * 0.299 + src[idx + 1] * 0.587 + src[idx] * 0.114) / 255.0;
   };
   double invS = 1.0 / size;
   System.Threading.Tasks.Parallel.For(0, size, delegate(int y) {
    int sy = Math.Min(bh - 1, (int)(y * invS * bh));
    for (int x = 0; x < size; x++) {
     int sx = Math.Min(bw - 1, (int)(x * invS * bw));
     double h0 = lum(sx, sy);
     double dx = (lum(sx + 1, sy) - lum(sx - 1, sy)) * 1.8;
     double dy = (lum(sx, sy - 1) - lum(sx, sy + 1)) * 1.8;
     Vector3D nv = new Vector3D(-dx, -dy, 1.0); nv.Normalize();
     byte r = (byte)Math.Max(0, Math.Min(255, Math.Round((nv.X * 0.5 + 0.5) * 255.0)));
     byte g = (byte)Math.Max(0, Math.Min(255, Math.Round((nv.Y * 0.5 + 0.5) * 255.0)));
     byte b = (byte)Math.Max(90, Math.Min(185, Math.Round(128.0 + (0.5 - h0) * 44.0)));
     byte a = (byte)Math.Max(180, Math.Min(255, Math.Round((0.86 + 0.14 * h0) * 255.0)));
     int p = (y * size + x) * 4;
     px[p] = b; px[p + 1] = g; px[p + 2] = r; px[p + 3] = a;
    }
   });
  } else {
   double inv = 1.0 / size;
   var heights = new float[size*size];
   System.Threading.Tasks.Parallel.For(0, size, delegate(int y) {
    double v = 1.0 - (y+0.5)*inv;
    for (int x=0;x<size;x++) heights[y*size+x]=(float)Surfaces.Height(finish,(x+0.5)*inv,v);
   });
   double strength = (finish.StartsWith("Marble") || MaterialProfiles.Water(finish)) ? 0.65 : (MaterialProfiles.Metal(finish) ? 1.15 : 2.65);
   System.Threading.Tasks.Parallel.For(0, size, delegate(int y) {
    double v = 1.0 - (y+0.5)*inv;
    for (int x = 0; x < size; x++) {
     double u = (x+0.5)*inv;
     double h0=heights[y*size+x];
     double dx=(heights[y*size+(x+1)%size]-heights[y*size+(x+size-1)%size])*strength;
     double dy=(heights[((y+size-1)%size)*size+x]-heights[((y+1)%size)*size+x])*strength;
     Vector3D nv = new Vector3D(-dx, -dy, 1.0); nv.Normalize();
     bool seam = Surfaces.IsMortarOrSeam(finish, u, v);
     byte r = (byte)Math.Max(0, Math.Min(255, Math.Round((nv.X * 0.5 + 0.5) * 255.0)));
     byte g = (byte)Math.Max(0, Math.Min(255, Math.Round((nv.Y * 0.5 + 0.5) * 255.0)));
     byte b = seam ? (byte)245 : (byte)Math.Max(85, Math.Min(185, Math.Round(128.0 + (0.5 - h0) * 40.0)));
     double ao = seam ? 0.68 : Math.Max(0.72, Math.Min(1.0, 0.84 + 0.16 * h0));
     byte a = (byte)Math.Max(140, Math.Min(255, Math.Round(ao * 255.0)));
     int p = (y * size + x) * 4;
     px[p] = b; px[p + 1] = g; px[p + 2] = r; px[p + 3] = a;
    }
   });
  }
  return new SurfaceMapData {Pixels=px,Width=size,Height=size};
 }
}
}