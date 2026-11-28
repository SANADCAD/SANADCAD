using System;
using System.Windows.Media;

namespace CadSketch {
public static class MaterialProfiles {
 public static bool Glass(string f){return f=="Glass"||f.StartsWith("Glass · ");}
 public static bool Water(string f){return f=="Water"||f.StartsWith("Water · ");}
 public static bool Transparent(string f){return Glass(f)||Water(f);}
 public static bool Metal(string f){return f=="Metal"||f=="Gold"||f=="Copper"||f.StartsWith("Metal · ");}
 public static bool Emissive(string f){return f=="Emissive"||f.StartsWith("Emissive · ");}
 public static bool Plastic(string f){return f.StartsWith("Plastic · ");}
 public static bool Stone(string f){return f.StartsWith("Stone · ");}
 public static double Roughness(string f){
  if(f=="Grass Blade")return .46;
  if(f=="Glass · Frosted")return .32;
  if(f=="Metal · Chrome")return .05;
  if(f=="Metal · Rose Gold")return .12;
  if(f=="Ceramic · Glossy")return .08;
  if(f=="Metal · Brushed Steel")return .30;
  if(f=="Metal · Black Steel")return .26;
  if(f=="Metal · Aluminium")return .25;
  if(f=="Plastic · Matte")return .62;
  if(f=="Plastic · Glossy")return .16;
  if(Stone(f))return f=="Stone · Polished Granite"?.25:.78;
  if(Metal(f))return .12;
  if(f.StartsWith("Tile"))return TileMaterials.Roughness(f);
  if(f.StartsWith("Marble"))return .12;
  if(f.StartsWith("Wood"))return .36;
  if(f=="Paint")return .22;
  return .82;
 }
 public static Color Default(string f){switch(f){
  case "Tile · Honed Marble":case "Tile · Polished Slate":return ScannedMaterial.For(f).DefaultTint;
  case "Stone · Limestone":return Color.FromRgb(191,181,159);
  case "Stone · Polished Granite":return Color.FromRgb(137,137,133);
  case "Stone · Basalt":return Color.FromRgb(83,87,89);
  case "Stone · Rough Rock":return Color.FromRgb(147,137,119);
  case "Wood · Oak":return Color.FromRgb(193,151,103);
  case "Wood · Ash":return Color.FromRgb(205,186,154);
  case "Wood · Teak":return Color.FromRgb(157,96,52);
  case "Plastic · Matte":return Color.FromRgb(180,190,194);
  case "Plastic · Glossy":return Color.FromRgb(58,112,157);
  case "Metal · Brushed Steel":return Color.FromRgb(165,174,179);
  case "Metal · Black Steel":return Color.FromRgb(70,76,79);
  case "Metal · Aluminium":return Color.FromRgb(188,193,196);
  case "Metal · Brass":return Color.FromRgb(205,166,83);
  case "Metal · Chrome":return Color.FromRgb(226,232,238);
  case "Metal · Rose Gold":return Color.FromRgb(218,158,142);
  case "Ceramic · Glossy":return Color.FromRgb(242,240,236);
  case "Glass · Clear":return Color.FromRgb(220,239,242);
  case "Glass · Smoked":return Color.FromRgb(94,114,123);
  case "Glass · Frosted":return Color.FromRgb(211,229,229);
  case "Water · Pool":return Color.FromRgb(75,165,183);
  case "Water · Deep":return Color.FromRgb(38,100,142);
  case "Emissive · Warm LED":return Color.FromRgb(255,205,145);
  case "Emissive · Cool LED":return Color.FromRgb(215,235,255);
  default:return Colors.Transparent;
 }}
}

// Seamless procedural surface detail. These are lightweight approximations,
// not measured PBR maps or geometry displacement.
public static class ExtraMaterialTextures {
 static double F(double x){return x-Math.Floor(x);}
 static double N(double u,double v,int x,int y){return TileMaterials.PeriodicNoise(u,v,x,y);}
 static byte B(double n){return (byte)Math.Max(0,Math.Min(255,Math.Round(n)));}
 public static bool Supports(string f){return MaterialProfiles.Stone(f)||MaterialProfiles.Water(f)||MaterialProfiles.Metal(f);}
 public static double Height(string f,double u,double v){
  if(MaterialProfiles.Water(f)){
   double distortion=(N(u,v,5,5)-.5)*1.5;
   return .5+.14*Math.Sin(2*Math.PI*(u*5+v*3)+distortion)+.08*Math.Cos(2*Math.PI*(u*3-v*7)-distortion);
  }
  if(MaterialProfiles.Metal(f))return .5+(N(u,v,4,96)-.5)*.04;
  double baseNoise=N(u,v,8,8),detail=N(u,v,40,40);
  if(f=="Stone · Rough Rock")return .36+baseNoise*.35+detail*.18;
  if(f=="Stone · Basalt")return .5+baseNoise*.15+detail*.10;
  return .65+baseNoise*.08+detail*.05;
 }
 public static Color Texel(string f,Color c,double u,double v){
  double broad=N(u,v,7,7)-.5,fine=N(u,v,48,48)-.5,tone=1;
  if(MaterialProfiles.Water(f))tone=.94+(Height(f,u,v)-.5)*.22;
  else if(MaterialProfiles.Metal(f))tone=.96+(N(u,v,3,128)-.5)*(f=="Metal · Brushed Steel"?.15:.07);
  else if(f=="Stone · Polished Granite"){
   double aggregate=N(u,v,64,64);tone=.80+broad*.12+fine*.11+(aggregate<.27?-.20:aggregate>.72?.14:0);
  }else if(f=="Stone · Rough Rock")tone=.91+broad*.23+fine*.08;
  else if(f=="Stone · Basalt")tone=.92+broad*.14+fine*.06;
  else tone=.96+broad*.10+fine*.04;
  return Color.FromRgb(B(c.R*tone),B(c.G*tone),B(c.B*tone));
 }
}

// Item 11: Composable PBR Material Nodes Graph
public sealed class CompiledMaterialNodeResult {
 public Color BaseColor;
 public double Roughness;
 public double Metallic;
 public double ClearCoat;
 public double DirtStrength;
}

public abstract class MaterialNode {
 public string Name = "MatNode";
 public abstract CompiledMaterialNodeResult Evaluate();
}

public sealed class ColorInputNode : MaterialNode {
 public Color Albedo = Colors.Silver;
 public double Roughness = 0.35;
 public double Metallic = 0.0;
 public double ClearCoat = 0.0;
 public override CompiledMaterialNodeResult Evaluate() {
  return new CompiledMaterialNodeResult { BaseColor = Albedo, Roughness = Roughness, Metallic = Metallic, ClearCoat = ClearCoat };
 }
}

public sealed class MixMaterialNode : MaterialNode {
 public MaterialNode InputA, InputB;
 public double Factor = 0.5;
 public override CompiledMaterialNodeResult Evaluate() {
  var a = InputA != null ? InputA.Evaluate() : new CompiledMaterialNodeResult { BaseColor = Colors.White, Roughness = 0.5 };
  var b = InputB != null ? InputB.Evaluate() : a;
  double t = Math.Max(0.0, Math.Min(1.0, Factor));
  return new CompiledMaterialNodeResult {
   BaseColor = Color.FromRgb(
    (byte)Math.Round(a.BaseColor.R * (1 - t) + b.BaseColor.R * t),
    (byte)Math.Round(a.BaseColor.G * (1 - t) + b.BaseColor.G * t),
    (byte)Math.Round(a.BaseColor.B * (1 - t) + b.BaseColor.B * t)),
   Roughness = a.Roughness * (1 - t) + b.Roughness * t,
   Metallic = a.Metallic * (1 - t) + b.Metallic * t,
   ClearCoat = a.ClearCoat * (1 - t) + b.ClearCoat * t,
   DirtStrength = a.DirtStrength * (1 - t) + b.DirtStrength * t
  };
 }
}

public sealed class WeatheringNode : MaterialNode {
 public MaterialNode BaseInput;
 public double DirtAmount = 0.25;
 public override CompiledMaterialNodeResult Evaluate() {
  var r = BaseInput != null ? BaseInput.Evaluate() : new CompiledMaterialNodeResult { BaseColor = Colors.Gray, Roughness = 0.5 };
  double d = Math.Max(0.0, Math.Min(1.0, DirtAmount));
  r.Roughness = Math.Min(1.0, r.Roughness + d * 0.35);
  r.BaseColor = Color.FromRgb((byte)(r.BaseColor.R * (1 - d * 0.25)), (byte)(r.BaseColor.G * (1 - d * 0.28)), (byte)(r.BaseColor.B * (1 - d * 0.32)));
  r.DirtStrength = d;
  return r;
 }
}
}
