using System;
using System.Windows.Media;

namespace CadSketch {
// Seamless procedural finishes use periodic noise so a pattern can repeat in both directions.
public static class NaturalMaterials {
 static double Frac(double x){return x-Math.Floor(x);}
 static double Noise(double u,double v,int x,int y){return TileMaterials.PeriodicNoise(u,v,x,y);}
 static byte C(double x){return (byte)Math.Max(0,Math.Min(255,Math.Round(x)));}
 public static bool Supports(string finish){return finish=="Concrete"||finish.StartsWith("Marble")||(finish.StartsWith("Wood")&&finish!="Wood · Herringbone");}
 public static bool Seam(string finish,double u,double v){if(!finish.StartsWith("Wood"))return false;double plank=Frac(Frac(u)*6);return Math.Min(plank,1-plank)<.012;}
 static double GrowthRing(double u,double v){
  double board=Frac(u)*6, across=Frac(board);
  int id=(int)board;
  double phase=TileMaterials.Hash(id,17)*2*Math.PI;
  double axis=.18+.64*TileMaterials.Hash(id,57)+.09*Math.Sin(2*Math.PI*v+phase);
  double length=.16+.24*(1-Math.Cos(2*Math.PI*v+phase));
  double radius=Math.Sqrt((across-axis)*(across-axis)+length*length);
  double rings=radius*(10+5*TileMaterials.Hash(id,71))+.38*(Noise(u,v,18,3)-.5);
  return Math.Pow(.5+.5*Math.Cos(2*Math.PI*rings),4);
 }
 public static double Height(string finish,double u,double v){
  if(finish.StartsWith("Wood")){
   if(Seam(finish,u,v))return .32;
   double plank=Frac(Frac(u)*6);double edge=Math.Min(plank,1-plank);
   double bevel=edge<.022?0.32+0.58*((edge-.012)/.010):1.0;
   double ring=GrowthRing(u,v),pore=Noise(u,v,144,14);
   return Math.Max(.30,Math.Min(1.0,(.92-ring*.055+pore*.025)*Math.Max(0,Math.Min(1,bevel))));
  }
  if(finish=="Concrete"){
   double pore=Noise(u,v,96,96)<0.06?-0.18:0.0;
   return Math.Max(0.2,0.68+Noise(u,v,28,28)*.14+Noise(u,v,7,7)*.10+pore);
  }
  return .985+(Noise(u,v,16,16)-.5)*.004;
 }
 public static Color Texel(string finish,Color color,double u,double v){
  u=Frac(u);v=Frac(v);
  double broad=Noise(u,v,5,5)-.5,fine=Noise(u,v,48,48)-.5;
  if(finish.StartsWith("Wood")){
   int plank=(int)(u*6);if(Seam(finish,u,v))return Color.FromRgb(C(color.R*.52),C(color.G*.52),C(color.B*.52));
   double ring=GrowthRing(u,v);
   double streaks=(Noise(u,v,144,14)-.5)*.11;
   double plankTone=(TileMaterials.Hash(plank,33)-.5)*.16;
   double contrast=finish=="Wood · Ash"?.12:finish=="Wood · Walnut"?.21:.17;
   double shade=.99+plankTone-ring*contrast+streaks+broad*.07+fine*.018;
   return Color.FromRgb(C(color.R*shade*1.03),C(color.G*shade*.99),C(color.B*shade*.95));
  }
  if(finish=="Concrete"){
   double cloud=(Noise(u,v,4,4)*.60+Noise(u,v,8,8)*.28+Noise(u,v,16,16)*.12)-.5;
   double aggregate=(Noise(u,v,96,96)-.5)*.09;
   double warmTint=(Noise(u,v,11,11)-.5)*.04;
   double shade=.94+cloud*.14+broad*.10+fine*.05+aggregate;
   return Color.FromRgb(C(color.R*shade*(1+warmTint)),C(color.G*shade),C(color.B*shade*(1-warmTint)));
  }
  double mineral=Noise(u,v,3,3)*.55+Noise(u,v,6,6)*.29+Noise(u,v,12,12)*.16;
  double marbleWarp=(mineral-.5)*3.2+(Noise(u,v,8,8)-.5)*.7;
  double phase=2*Math.PI*(u+v)+marbleWarp;
  double veil=Math.Max(0,Math.Min(1,(Noise(u,v,3,3)-.26)*2.5));
  double vein=Math.Pow(Math.Max(0,1-Math.Abs(Math.Sin(phase))*5.8),2.2)*veil;
  double subVein=Math.Pow(Math.Max(0,1-Math.Abs(Math.Sin(phase*2+(Noise(u,v,7,7)-.5)+.8))*12.0),2.1)*veil;
  double hairVein=Math.Pow(Math.Max(0,1-Math.Abs(Math.Cos(phase*4+(Noise(u,v,9,9)-.5)-1.1))*18.0),1.8)*veil;
  if(finish=="Marble · Nero Gold"){
   double gold=Math.Min(.90,vein*.72+subVein*.24+hairVein*.10),shade=.88+broad*.15+fine*.04+(mineral-.5)*.08;
   return Color.FromRgb(C(color.R*shade*(1-gold)+218*gold),C(color.G*shade*(1-gold)+172*gold),C(color.B*shade*(1-gold)+94*gold));
  }
  if(finish=="Marble · Emerald"){
   double wMix=Math.Min(.82,vein*.55+subVein*.25),shade=.88+broad*.12+(mineral-.5)*.10;
   return Color.FromRgb(C(color.R*shade*(1-wMix)+224*wMix),C(color.G*shade*(1-wMix)+238*wMix),C(color.B*shade*(1-wMix)+226*wMix));
  }
  double marbleShade=1+broad*.04+(mineral-.5)*.05+fine*.014-vein*.24-subVein*.08-hairVein*.04;
  return Color.FromRgb(C(color.R*marbleShade),C(color.G*marbleShade),C(color.B*marbleShade));
 }
}
}
