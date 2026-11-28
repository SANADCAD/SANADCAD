using System;
using System.Windows.Media;

namespace CadSketch {
// Procedural material samples share the same periodic layout in the preview,
// CPU renderer and exported color maps. Coordinates span one pattern repeat.
public static class TileMaterials {
 struct Layout { public double Edge,LocalX,LocalY;public int Column,Row; }
 static double Frac(double x){return x-Math.Floor(x);}
 static int Mod(int x,int n){int r=x%n;return r<0?r+n:r;}
 internal static double Hash(int x,int y){unchecked{uint h=(uint)(x*374761393+y*668265263);h=(h^(h>>13))*1274126177;return (h&65535)/65535.0;}}
 static double Smooth(double x){return x*x*(3-2*x);}
 internal static double PeriodicNoise(double u,double v,int nx,int ny){
  double x=Frac(u)*nx,y=Frac(v)*ny;int ix=(int)Math.Floor(x),iy=(int)Math.Floor(y);double a=Smooth(x-ix),b=Smooth(y-iy);
  double p=Hash(Mod(ix,nx),Mod(iy,ny)),q=Hash(Mod(ix+1,nx),Mod(iy,ny)),r=Hash(Mod(ix,nx),Mod(iy+1,ny)),s=Hash(Mod(ix+1,nx),Mod(iy+1,ny));
  return (p+(q-p)*a)*(1-b)+(r+(s-r)*a)*b;
 }
 static Layout Grid(string finish,double u,double v){
  u=Frac(u);v=Frac(v);
  if(finish=="Tile · Hexagon"){
   // Six even rows and six columns form a rectangular, exactly repeating hex lattice.
   const int columns=6,rows=6;double px=u*columns,py=v*rows*0.866025403784;
   int row=(int)Math.Floor(py/0.866025403784),col=(int)Math.Floor(px-((row&1)!=0?0.5:0));
   double best=double.MaxValue,dx=0,dy=0;int bestRow=0,bestCol=0;
   for(int dr=-1;dr<=1;dr++)for(int dc=-1;dc<=1;dc++){
    int rr=row+dr,cc=col+dc;double x=px-(cc+((rr&1)!=0?0.5:0)+0.5),y=py-(rr+0.5)*0.866025403784,d=x*x+y*y;
    if(d<best){best=d;dx=x;dy=y;bestRow=rr;bestCol=cc;}
   }
   return new Layout{Edge=0.5-Math.Max(Math.Abs(dx),Math.Abs(dx)*0.5+Math.Abs(dy)*0.866025403784),LocalX=dx+0.5,LocalY=dy+0.5,Column=Mod(bestCol,columns),Row=Mod(bestRow,rows)};
  }
  bool subway=finish=="Tile · Subway"||finish=="Tile · Zellige";
  int cols=subway?4:4,rowsGrid=subway?8:4;double fy=v*rowsGrid;int rowGrid=(int)Math.Floor(fy);double fx=u*cols+(subway&&(rowGrid&1)!=0?0.5:0);
  int column=(int)Math.Floor(fx);double xlocal=Frac(fx),ylocal=Frac(fy);
  return new Layout{Edge=Math.Min(Math.Min(xlocal,1-xlocal),Math.Min(ylocal,1-ylocal)),LocalX=xlocal,LocalY=ylocal,Column=Mod(column,cols),Row=Mod(rowGrid,rowsGrid)};
 }
 static double JointWidth(string finish){return finish=="Tile · Hexagon"?0.020:finish=="Tile · Subway"||finish=="Tile · Zellige"?0.018:0.012;}
 public static bool Seam(string finish,double u,double v){return Grid(finish,u,v).Edge<JointWidth(finish);}
 public static double Height(string finish,double u,double v){
  Layout l=Grid(finish,u,v);double joint=JointWidth(finish);if(l.Edge<joint)return 0.30;
  double bevel=Math.Max(0,Math.Min(1,(l.Edge-joint)/0.030));
  double relief=finish=="Tile · Zellige"?0.035*(PeriodicNoise(u,v,24,24)-0.5):0.006*(PeriodicNoise(u,v,20,20)-0.5);
  return 0.30+0.69*Smooth(bevel)+relief*bevel;
 }
 static double Chips(double u,double v){
  const int n=22;double x=Frac(u)*n,y=Frac(v)*n;int ix=(int)Math.Floor(x),iy=(int)Math.Floor(y);double result=0;
  for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){
   int gx=ix+dx,gy=iy+dy,wx=Mod(gx,n),wy=Mod(gy,n);
   double cx=gx+0.18+0.64*Hash(wx+31,wy),cy=gy+0.18+0.64*Hash(wx,wy+71);
   double radius=0.13+0.18*Hash(wx+17,wy+43),rx=(x-cx)/(radius*1.35),ry=(y-cy)/radius;
   double shape=rx*rx+ry*ry;if(shape<1)result=Math.Max(result,(1-shape)*(.55+.45*Hash(wx+9,wy+7)));
  }return result;
 }
 static byte Channel(double value){return (byte)Math.Max(0,Math.Min(255,Math.Round(value)));}
 public static Color Texel(string finish,Color color,double u,double v){
  Layout tile=Grid(finish,u,v);double joint=JointWidth(finish);
  double fine=PeriodicNoise(u,v,64,64)-.5,cloud=PeriodicNoise(u,v,9,9)-.5;
  if(tile.Edge<joint){double shade=.90+.06*fine;double gray=(color.R+color.G+color.B)/3.0;double grout=Math.Max(115,Math.Min(205,gray*.78+38));return Color.FromRgb(Channel(grout*shade),Channel(grout*shade),Channel(grout*shade*.98));}
  double variance=Hash(tile.Column+41,tile.Row+73)-.5;
  double tone=1+variance*.055+cloud*.035+fine*.025;
  if(finish=="Tile · Checker"&&((tile.Column+tile.Row)&1)!=0)tone*=0.25;
  if(finish=="Tile · Porcelain Calacatta"){
   double warp=(PeriodicNoise(u,v,2,2)-.5)*2.8+(PeriodicNoise(u,v,5,5)-.5)*.8;
   double vein=Math.Pow(Math.Max(0,1-Math.Abs(Math.Sin(2*Math.PI*(u+v)+warp))*6),2);
   double veil=Math.Max(0,Math.Min(1,(PeriodicNoise(u,v,3,3)-.30)*2.4));
   tone-=vein*.24*veil;
  }else if(finish=="Tile · Warm Travertine"){
   double bands=Math.Sin(2*Math.PI*(v*10+(PeriodicNoise(u,v,3,3)-.5)*.18));tone+=bands*.035+cloud*.045;
  }else if(finish=="Tile · Terrazzo")tone-=Chips(u,v)*.27;
  else if(finish=="Tile · Slate")tone+=cloud*.12+fine*.06;
  else if(finish=="Tile · Zellige")tone+=variance*.10+cloud*.06;
  // A narrow bevel reads clearly in the viewport without a strong baked shadow.
  double bevel=Math.Max(0,Math.Min(1,(tile.Edge-joint)/.028));tone*=.96+.04*Smooth(bevel);
  return Color.FromRgb(Channel(color.R*tone),Channel(color.G*tone),Channel(color.B*tone));
 }
 public static double Roughness(string finish){return finish=="Tile · Warm Travertine"||finish=="Tile · Terrazzo"?.45:finish=="Tile · Slate"?.62:finish=="Tile · Zellige"?.22:finish=="Tile · Porcelain Calacatta"?.17:.28;}
}
}
