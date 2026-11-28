using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Xml;

namespace CadSketch {
public static class MeshExport {
 const string Ns="http://www.collada.org/2005/11/COLLADASchema";
 sealed class ExportMaterial {
  internal string Id,Name,Finish,Texture,Normal,Roughness;
  internal Color Tint;
  internal bool Textured {get{return Surfaces.Textured(Finish);}}
 }
 sealed class ExportObject {
  internal Model Model;
  internal ExportMaterial Default;
  internal ExportMaterial[] Faces;
 }
 static string N(double value){return Geometry.N(value);}
 static string Stem(string path){return Regex.Replace(Path.GetFileNameWithoutExtension(path),"[^A-Za-z0-9_-]","_");}
 static string Assets(string path) {
  string folder=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),Stem(path)+"_assets");
  Directory.CreateDirectory(folder);return folder;
 }
 static string ColorValue(Color color){return N(color.R/255.0)+" "+N(color.G/255.0)+" "+N(color.B/255.0)+" 1";}
 static void Start(XmlWriter writer,string name){writer.WriteStartElement(name,Ns);}
 static void Element(XmlWriter writer,string name,string value){writer.WriteElementString(name,Ns,value);}
 static void Parameter(XmlWriter writer,string name,string child,string value){Start(writer,name);Element(writer,child,value);writer.WriteEndElement();}
 static void Input(XmlWriter writer,string semantic,string source,int offset,int? set) {
  Start(writer,"input");writer.WriteAttributeString("semantic",semantic);writer.WriteAttributeString("source",source);
  if(offset>=0)writer.WriteAttributeString("offset",offset.ToString(CultureInfo.InvariantCulture));
  if(set.HasValue)writer.WriteAttributeString("set",set.Value.ToString(CultureInfo.InvariantCulture));
  writer.WriteEndElement();
 }
 static void Source(XmlWriter writer,string id,IEnumerable<double> values,int stride,string[] parameters) {
  double[] numbers=values.ToArray();
  Start(writer,"source");writer.WriteAttributeString("id",id);
  Start(writer,"float_array");writer.WriteAttributeString("id",id+"-array");
  writer.WriteAttributeString("count",numbers.Length.ToString(CultureInfo.InvariantCulture));
  writer.WriteString(string.Join(" ",numbers.Select(N)));writer.WriteEndElement();
  Start(writer,"technique_common");Start(writer,"accessor");writer.WriteAttributeString("source","#"+id+"-array");
  writer.WriteAttributeString("count",(numbers.Length/stride).ToString(CultureInfo.InvariantCulture));
  writer.WriteAttributeString("stride",stride.ToString(CultureInfo.InvariantCulture));
  foreach(string name in parameters) {
   Start(writer,"param");writer.WriteAttributeString("name",name);writer.WriteAttributeString("type","float");writer.WriteEndElement();
  }
  writer.WriteEndElement();writer.WriteEndElement();writer.WriteEndElement();
 }
 public static void Obj(string path,IEnumerable<Model> source,string unitName="Millimetres"){ObjMaterialExport.Write(path,source,unitName);}

 static ExportMaterial Material(string finish,Color color,List<ExportMaterial> materials,Dictionary<string,ExportMaterial> lookup) {
  string key=finish+"|"+color;ExportMaterial material;
  if(lookup.TryGetValue(key,out material))return material;
  string id="material_"+materials.Count;
  string label=MaterialProfiles.Metal(finish)&&!finish.StartsWith("Metal")?"Metal "+finish:finish;
  material=new ExportMaterial{Id=id,Name=XmlConvert.EncodeLocalName(label.Replace(' ','_')+"__"+materials.Count),Finish=finish,Tint=color};
  if(material.Textured)material.Texture=id+".png";
  materials.Add(material);lookup.Add(key,material);return material;
 }
 static void SaveBitmap(string path,BitmapSource bitmap) {
  var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
  using(var stream=File.Create(path))encoder.Save(stream);
 }
 static void SaveSurfaceMaps(string folder,ExportMaterial material) {
  var map=SurfaceMapData.Create(material.Finish);
  byte[] normals=new byte[map.Width*map.Height*4],roughness=new byte[map.Width*map.Height];
  bool scanned=ScannedMaterial.For(material.Finish)!=null;
  double baseRoughness=PbrMaterialLibrary.GetProfile(material.Finish).Roughness;
  for(int p=0,i=0;p<map.Pixels.Length;p+=4,i++) {
   double nx=map.Pixels[p+2]/255.0*2-1,ny=map.Pixels[p+1]/255.0*2-1;
   double nz=Math.Sqrt(Math.Max(0,1-nx*nx-ny*ny));
   normals[p]=(byte)Math.Round((nz*.5+.5)*255);
   normals[p+1]=map.Pixels[p+1];normals[p+2]=map.Pixels[p+2];normals[p+3]=255;
   double value=scanned?map.Pixels[p]/255.0:map.Pixels[p]>234?.88:baseRoughness+(map.Pixels[p]/255.0-.5)*.42;
   roughness[i]=(byte)Math.Round(Math.Max(.04,Math.Min(.98,value))*255);
  }
  material.Normal=material.Id+"_normal.png";material.Roughness=material.Id+"_roughness.png";
  SaveBitmap(Path.Combine(folder,material.Normal),BitmapSource.Create(map.Width,map.Height,96,96,PixelFormats.Bgra32,null,normals,map.Width*4));
  SaveBitmap(Path.Combine(folder,material.Roughness),BitmapSource.Create(map.Width,map.Height,96,96,PixelFormats.Gray8,null,roughness,map.Width));
 }
 static string Csv(string value){return "\""+(value??"").Replace("\"","\"\"")+"\"";}
 static void SaveMaps(string folder,IList<ExportMaterial> materials) {
  var surfaces=new Dictionary<string,ExportMaterial>();
  var manifest=new StringBuilder("SketchUpMaterial,OriginalFinish,Albedo,Normal,Roughness,RoughnessDefault,Metallic,Opacity,IOR,EnscapeType\r\n");
  foreach(var material in materials) {
   if(material.Textured) {
    Surfaces.SaveTexture(Path.Combine(folder,material.Texture),new Model{Finish=material.Finish,Color=material.Tint});
    ExportMaterial shared;
    if(surfaces.TryGetValue(material.Finish,out shared)){material.Normal=shared.Normal;material.Roughness=shared.Roughness;}
    else {SaveSurfaceMaps(folder,material);surfaces.Add(material.Finish,material);}
   }
   string finish=material.Finish;
   bool glass=MaterialProfiles.Transparent(finish);
   string type=MaterialProfiles.Water(finish)?"Water":MaterialProfiles.Glass(finish)?"Glass":finish=="Grass"?"Grass":"Generic";
   manifest.AppendLine(string.Join(",",Csv(material.Name),Csv(finish),Csv(material.Texture),Csv(material.Normal),Csv(material.Roughness),
    N(PbrMaterialLibrary.GetProfile(finish).Roughness),MaterialProfiles.Metal(finish)?"1":"0",glass?".3":"1",MaterialProfiles.Water(finish)?"1.333":glass?"1.5":"1",Csv(type)));
  }
  File.WriteAllText(Path.Combine(folder,"materials.csv"),manifest.ToString(),new UTF8Encoding(true));
 }
 static void WriteEffect(XmlWriter writer,ExportMaterial material) {
  string id=material.Id,finish=material.Finish;
  Start(writer,"effect");writer.WriteAttributeString("id",id+"-effect");Start(writer,"profile_COMMON");
  if(material.Textured) {
   Start(writer,"newparam");writer.WriteAttributeString("sid",id+"-surface");Start(writer,"surface");
   writer.WriteAttributeString("type","2D");Element(writer,"init_from",id+"-image");writer.WriteEndElement();writer.WriteEndElement();
   Start(writer,"newparam");writer.WriteAttributeString("sid",id+"-sampler");Start(writer,"sampler2D");Element(writer,"source",id+"-surface");
   Element(writer,"wrap_s","WRAP");Element(writer,"wrap_t","WRAP");writer.WriteEndElement();writer.WriteEndElement();
  }
  Start(writer,"technique");writer.WriteAttributeString("sid","common");Start(writer,"phong");
  Parameter(writer,"emission","color",MaterialProfiles.Emissive(finish)?ColorValue(material.Tint):"0 0 0 1");
  Parameter(writer,"ambient","color","0.1 0.1 0.1 1");
  Start(writer,"diffuse");
  if(material.Textured) {
   Start(writer,"texture");writer.WriteAttributeString("texture",id+"-sampler");writer.WriteAttributeString("texcoord","UVSET0");writer.WriteEndElement();
  } else Element(writer,"color",ColorValue(material.Tint));
  writer.WriteEndElement();
  double roughness=Math.Max(.04,PbrMaterialLibrary.GetProfile(finish).Roughness);
  Parameter(writer,"specular","color",MaterialProfiles.Metal(finish)?"0.65 0.65 0.65 1":"0.12 0.12 0.12 1");
  Parameter(writer,"shininess","float",N(Math.Min(1000,Math.Max(1,2/(roughness*roughness)-2))));
  Start(writer,"transparent");writer.WriteAttributeString("opaque","A_ONE");Element(writer,"color","1 1 1 1");writer.WriteEndElement();
  Parameter(writer,"transparency","float",MaterialProfiles.Transparent(finish)?"0.3":"1");
  Parameter(writer,"index_of_refraction","float",MaterialProfiles.Water(finish)?"1.333":MaterialProfiles.Glass(finish)?"1.5":"1");
  writer.WriteEndElement();writer.WriteEndElement();writer.WriteEndElement();writer.WriteEndElement();
 }
 static void WriteGeometry(XmlWriter writer,ExportObject item,int index) {
  Model model=item.Model;string id="mesh_"+index;
  Start(writer,"geometry");writer.WriteAttributeString("id",id);writer.WriteAttributeString("name",XmlConvert.EncodeLocalName(model.Name.Replace(' ','_')));
  Start(writer,"mesh");Source(writer,id+"-positions",model.Vertices.SelectMany(v=>new[]{v.X,v.Y,v.Z}),3,new[]{"X","Y","Z"});
  var smooth=model.CornerNormals();var normals=new List<Vector3D>();var uv=new List<Point>();var maps=new List<Dictionary<int,int>>();
  for(int face=0;face<model.Faces.Count;face++) {
   var map=new Dictionary<int,int>();int[] loop=model.Faces[face];
   for(int corner=0;corner<loop.Length;corner++) {
    int vertex=loop[corner];map[vertex]=uv.Count;normals.Add(smooth[face][corner]);
    uv.Add(Surfaces.UV(model.Vertices[vertex],model.Normal(face),model,face));
   }
   maps.Add(map);
  }
  if(normals.Count>0) {
   Source(writer,id+"-normals",normals.SelectMany(n=>new[]{n.X,n.Y,n.Z}),3,new[]{"X","Y","Z"});
   Source(writer,id+"-uv",uv.SelectMany(p=>new[]{p.X,p.Y}),2,new[]{"S","T"});
  }
  Start(writer,"vertices");writer.WriteAttributeString("id",id+"-vertices");Input(writer,"POSITION","#"+id+"-positions",-1,null);writer.WriteEndElement();
  var batches=new Dictionary<string,List<string>>();
  for(int face=0;face<model.Faces.Count;face++) {
   if(model.IsFaceHidden(face))continue;
   string symbol=item.Faces[face].Id;List<string> indices;
   if(!batches.TryGetValue(symbol,out indices)){indices=new List<string>();batches.Add(symbol,indices);}
   foreach(int[] triangle in model.Triangles(face))foreach(int vertex in triangle)
    indices.Add(vertex+" "+maps[face][vertex]+" "+maps[face][vertex]);
  }
  foreach(var batch in batches) {
   if(batch.Value.Count==0)continue;
   Start(writer,"triangles");writer.WriteAttributeString("material",batch.Key);
   writer.WriteAttributeString("count",(batch.Value.Count/3).ToString(CultureInfo.InvariantCulture));
   Input(writer,"VERTEX","#"+id+"-vertices",0,null);Input(writer,"NORMAL","#"+id+"-normals",1,null);Input(writer,"TEXCOORD","#"+id+"-uv",2,0);
   Element(writer,"p",string.Join(" ",batch.Value));writer.WriteEndElement();
  }
  var lines=new List<string>();
  foreach(int[] wire in model.Wires)for(int i=1;i<wire.Length;i++)lines.Add(wire[i-1]+" "+wire[i]);
  if(lines.Count>0) {
   Start(writer,"lines");writer.WriteAttributeString("material",item.Default.Id);writer.WriteAttributeString("count",lines.Count.ToString(CultureInfo.InvariantCulture));
   Input(writer,"VERTEX","#"+id+"-vertices",0,null);Element(writer,"p",string.Join(" ",lines));writer.WriteEndElement();
  }
  writer.WriteEndElement();writer.WriteEndElement();
 }
 public static void Collada(string path,IEnumerable<Model> source,double metersPerUnit=.001,string unitName="millimeter") {
  var models=source.Where(m=>m.Visible).ToList();
  if(models.Count==0)throw new Exception("No visible geometry to export.");
  var materials=new List<ExportMaterial>();var lookup=new Dictionary<string,ExportMaterial>();var objects=new List<ExportObject>();
  foreach(var model in models) {
   var item=new ExportObject{Model=model,Default=Material(model.Finish,model.Color,materials,lookup),Faces=new ExportMaterial[model.Faces.Count]};
   for(int face=0;face<model.Faces.Count;face++)if(!model.IsFaceHidden(face))
    item.Faces[face]=Material(model.GetFaceFinish(face),model.GetFaceColor(face),materials,lookup);
   objects.Add(item);
  }
  string folder=Assets(path);SaveMaps(folder,materials);
  using(var writer=XmlWriter.Create(path,new XmlWriterSettings{Indent=true,Encoding=new UTF8Encoding(false)})) {
   writer.WriteStartDocument();Start(writer,"COLLADA");writer.WriteAttributeString("version","1.4.1");
   Start(writer,"asset");Start(writer,"contributor");Element(writer,"authoring_tool","CadSketch 3D");writer.WriteEndElement();
   string date=DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ",CultureInfo.InvariantCulture);
   Element(writer,"created",date);Element(writer,"modified",date);
   Start(writer,"unit");writer.WriteAttributeString("name",unitName);writer.WriteAttributeString("meter",N(metersPerUnit));writer.WriteEndElement();
   Element(writer,"up_axis","Z_UP");writer.WriteEndElement();
   if(materials.Any(m=>m.Textured)) {
    Start(writer,"library_images");
    foreach(var material in materials.Where(m=>m.Textured)) {
     Start(writer,"image");writer.WriteAttributeString("id",material.Id+"-image");
     Element(writer,"init_from",Uri.EscapeDataString(Path.GetFileName(folder))+"/"+Uri.EscapeDataString(material.Texture));writer.WriteEndElement();
    }
    writer.WriteEndElement();
   }
   Start(writer,"library_effects");foreach(var material in materials)WriteEffect(writer,material);writer.WriteEndElement();
   Start(writer,"library_materials");
   foreach(var material in materials) {
    Start(writer,"material");writer.WriteAttributeString("id",material.Id);writer.WriteAttributeString("name",material.Name);
    Start(writer,"instance_effect");writer.WriteAttributeString("url","#"+material.Id+"-effect");writer.WriteEndElement();writer.WriteEndElement();
   }
   writer.WriteEndElement();
   Start(writer,"library_geometries");for(int i=0;i<objects.Count;i++)WriteGeometry(writer,objects[i],i);writer.WriteEndElement();
   Start(writer,"library_visual_scenes");Start(writer,"visual_scene");writer.WriteAttributeString("id","Scene");
   for(int i=0;i<objects.Count;i++) {
    var item=objects[i];Start(writer,"node");writer.WriteAttributeString("id","object_"+i);
    writer.WriteAttributeString("name",XmlConvert.EncodeLocalName(item.Model.Name.Replace(' ','_')));writer.WriteAttributeString("type","NODE");
    Start(writer,"instance_geometry");writer.WriteAttributeString("url","#mesh_"+i);Start(writer,"bind_material");Start(writer,"technique_common");
    foreach(var material in item.Faces.Where(m=>m!=null).Concat(new[]{item.Default}).Distinct()) {
     Start(writer,"instance_material");writer.WriteAttributeString("symbol",material.Id);writer.WriteAttributeString("target","#"+material.Id);
     if(item.Model.Faces.Count>0) {
      Start(writer,"bind_vertex_input");writer.WriteAttributeString("semantic","UVSET0");writer.WriteAttributeString("input_semantic","TEXCOORD");
      writer.WriteAttributeString("input_set","0");writer.WriteEndElement();
     }
     writer.WriteEndElement();
    }
    writer.WriteEndElement();writer.WriteEndElement();writer.WriteEndElement();writer.WriteEndElement();
   }
   writer.WriteEndElement();writer.WriteEndElement();Start(writer,"scene");Start(writer,"instance_visual_scene");
   writer.WriteAttributeString("url","#Scene");writer.WriteEndElement();writer.WriteEndElement();writer.WriteEndElement();writer.WriteEndDocument();
  }
 }
}
}
