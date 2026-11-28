using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CadSketch {
// OBJ uses a material assignment per face and an MTL definition per unique finish/color.
public static class ObjMaterialExport {
 static string N(double value){return Geometry.N(value);}
 static string Vector(Point3D p){return N(p.X)+" "+N(p.Y)+" "+N(p.Z);}
 static string Vector(Vector3D p){return N(p.X)+" "+N(p.Y)+" "+N(p.Z);}
 static string Material(StringBuilder mtl,string folder,int objectIndex,Dictionary<string,string> materials,string finish,Color color){
  string key=finish+"|"+color.ToString(),name;
  if(materials.TryGetValue(key,out name))return name;
  name="material_"+objectIndex+(materials.Count==0?"":"_"+materials.Count);materials.Add(key,name);
  bool textured=Surfaces.Textured(finish),metal=MaterialProfiles.Metal(finish),glass=MaterialProfiles.Transparent(finish);
  mtl.AppendLine("newmtl "+name);mtl.AppendLine("Ka 0.1 0.1 0.1");
  mtl.AppendLine("Kd "+(textured?"1 1 1":N(color.R/255.0)+" "+N(color.G/255.0)+" "+N(color.B/255.0)));
  mtl.AppendLine("Ks "+(metal?"0.65 0.65 0.65":"0.12 0.12 0.12"));
  double roughness=Math.Max(.04,MaterialProfiles.Roughness(finish));mtl.AppendLine("Ns "+N(Math.Min(1000,Math.Max(1,2/(roughness*roughness)-2))));
  mtl.AppendLine("d "+(glass?"0.3":"1"));mtl.AppendLine("Ni "+(MaterialProfiles.Water(finish)?"1.333":glass?"1.5":"1"));mtl.AppendLine("illum "+(glass?"4":"2"));
  if(MaterialProfiles.Emissive(finish))mtl.AppendLine("Ke "+N(color.R/255.0)+" "+N(color.G/255.0)+" "+N(color.B/255.0));
  if(textured){string image=name+".png";Surfaces.SaveTexture(Path.Combine(folder,image),new Model{Finish=finish,Color=color});mtl.AppendLine("map_Kd "+Path.GetFileName(folder)+"/"+image);}
  mtl.AppendLine();return name;
 }
 public static void Write(string path,IEnumerable<Model> source,string unitName){
  List<Model> models=source.Where(m=>m.Visible).ToList();if(models.Count==0)throw new Exception("No visible geometry to export.");
  string stem=Regex.Replace(Path.GetFileNameWithoutExtension(path),"[^A-Za-z0-9_-]","_"),directory=Path.GetDirectoryName(Path.GetFullPath(path));
  string folder=Path.Combine(directory,stem+"_assets"),mtlName=stem+".mtl";Directory.CreateDirectory(folder);
  StringBuilder obj=new StringBuilder("# CadSketch 3D mesh. Units: "+unitName+". Up axis: Z.\nmtllib "+mtlName+"\n"),mtl=new StringBuilder("# CadSketch materials and texture maps\n");
  int vbase=1,tbase=1,nbase=1;
  for(int k=0;k<models.Count;k++){
   Model m=models[k];Dictionary<string,string> materials=new Dictionary<string,string>();
   string defaultMaterial=Material(mtl,folder,k,materials,m.Finish,m.Color);
   obj.AppendLine("o "+Regex.Replace(m.Name,"[\\r\\n\\t #]","_")+"_"+k);
   foreach(Point3D v in m.Vertices)obj.AppendLine("v "+Vector(v));
   List<Dictionary<int,int>> uvIndices=new List<Dictionary<int,int>>();
   for(int f=0;f<m.Faces.Count;f++){
    Dictionary<int,int> uv=new Dictionary<int,int>();
    foreach(int index in m.Faces[f]){Point q=Surfaces.UV(m.Vertices[index],m.Normal(f),m);obj.AppendLine("vt "+N(q.X)+" "+N(q.Y));uv[index]=tbase++;}
    uvIndices.Add(uv);
   }
   Vector3D[][] smooth=m.CornerNormals();int normalStart=nbase,textureStart=tbase-m.Faces.Sum(f=>f.Length);
   for(int f=0;f<m.Faces.Count;f++)foreach(Vector3D normal in smooth[f])obj.AppendLine("vn "+Vector(normal));
   obj.AppendLine("s off");string active=null;
   for(int f=0;f<m.Faces.Count;f++){
    string material=Material(mtl,folder,k,materials,m.GetFaceFinish(f),m.GetFaceColor(f));
    if(material!=active){obj.AppendLine("usemtl "+material);active=material;}
    int face=f;obj.AppendLine("f "+string.Join(" ",m.Faces[f].Select(i=>(vbase+i)+"/"+uvIndices[face][i]+"/"+(normalStart+uvIndices[face][i]-textureStart))));
   }
   if(m.Wires.Count>0&&active!=defaultMaterial)obj.AppendLine("usemtl "+defaultMaterial);
   foreach(int[] wire in m.Wires)obj.AppendLine("l "+string.Join(" ",wire.Select(i=>(i+vbase).ToString(CultureInfo.InvariantCulture))));
   vbase+=m.Vertices.Count;nbase+=m.Faces.Sum(f=>f.Length);
  }
  File.WriteAllText(Path.Combine(directory,mtlName),mtl.ToString(),new UTF8Encoding(false));File.WriteAllText(path,obj.ToString(),new UTF8Encoding(false));
 }
}
}
