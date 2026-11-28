using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Media;

namespace CadSketch {
// Version 5 extends the version 4 geometry records with embedded images and face overrides.
public static class MaterialModelIO {
 static string B64(string value){return Convert.ToBase64String(Encoding.UTF8.GetBytes(value??""));}
 static string UnB64(string value){return string.IsNullOrEmpty(value)?"":Encoding.UTF8.GetString(Convert.FromBase64String(value));}
 public static Dictionary<string,string> ActiveGroupNames=new Dictionary<string,string>();
 public static Dictionary<string,string> LastLoadedGroupNames=new Dictionary<string,string>();
 public static List<SceneNote> ActiveNotes=new List<SceneNote>();
 public static List<SceneNote> LastLoadedNotes=new List<SceneNote>();
 public static string Encode(IEnumerable<Model> source,string unit){
  List<Model> models=source.ToList();string legacy=ModelIO.EncodeV4(models,unit);
  StringBuilder b=new StringBuilder();int objectIndex=-1;
  foreach(string line in legacy.Replace("\r","").Split('\n')){
   if(line.StartsWith("CADSKETCH 4 ")){
    b.Append("CADSKETCH 5 "+line.Substring(12)+"\n");
    IEnumerable<string> finishes=models.SelectMany(m=>new[]{m.Finish}.Concat(m.FaceFinishes.Values));
    foreach(string key in finishes.Where(f=>f.StartsWith("Tex:")).Distinct().OrderBy(f=>f,StringComparer.Ordinal))
     b.AppendLine("TEXTURE;"+B64(key)+";"+Convert.ToBase64String(Surfaces.CustomTextureData(key)));
    if(ActiveNotes!=null){
     foreach(SceneNote n in ActiveNotes){
      b.AppendLine("NOTE;"+B64(n.Id)+";"+Geometry.N(n.Anchor.X)+";"+Geometry.N(n.Anchor.Y)+";"+Geometry.N(n.Anchor.Z)+";"+B64(n.FontFamily)+";"+Geometry.N(n.FontSize)+";"+(n.Bold?"1":"0")+";"+(n.Italic?"1":"0")+";"+n.Color.ToString()+";"+(n.Visible?"1":"0")+";"+B64(n.Text));
     }
    }
   }else if(line.StartsWith("OBJECT;")){objectIndex++;b.AppendLine(line);}
   else if(line=="END"){
    Model m=models[objectIndex];
    foreach(int face in m.FaceFinishes.Keys.Union(m.FaceColors.Keys).OrderBy(i=>i)){
     if(face<0||face>=m.Faces.Count)throw new Exception("Invalid face material index.");
     string finish;Color color;bool hasFinish=m.FaceFinishes.TryGetValue(face,out finish),hasColor=m.FaceColors.TryGetValue(face,out color);
     b.AppendLine("FM;"+face.ToString(CultureInfo.InvariantCulture)+";"+(hasFinish?B64(finish):"")+";"+(hasColor?color.ToString():""));
    }
    if(m.BimMetadata!=null){
     foreach(var kv in m.BimMetadata.Where(k=>k.Key.StartsWith("FaceName:")).OrderBy(k=>k.Key,StringComparer.Ordinal))
      b.AppendLine("FN;"+kv.Key.Substring(9)+";"+B64(kv.Value));
     foreach(var kv in m.BimMetadata.Where(k=>k.Key.StartsWith("Text3D:")).OrderBy(k=>k.Key,StringComparer.Ordinal))
      b.AppendLine("BM;"+B64(kv.Key)+";"+B64(kv.Value));
    }
    string gname="";if(!string.IsNullOrEmpty(m.GroupId)&&ActiveGroupNames!=null)ActiveGroupNames.TryGetValue(m.GroupId,out gname);
    if(!string.IsNullOrEmpty(m.GroupId)||m.LayerName!="Default"||!string.IsNullOrEmpty(m.ComponentId)||!string.IsNullOrEmpty(m.BimCategory)||m.Locked)
     b.AppendLine("META;"+B64(m.GroupId)+";"+B64(m.LayerName)+";"+B64(m.ComponentId)+";"+B64(m.BimCategory)+";"+(m.Locked?"1":"0")+";"+B64(gname));
    if(m.HiddenFaces!=null&&m.HiddenFaces.Count>0){
     b.AppendLine("HF;"+string.Join(";",m.HiddenFaces.OrderBy(i=>i).Select(i=>i.ToString(CultureInfo.InvariantCulture))));
    }
    if(m.UvMode!=UvMappingMode.Planar||Math.Abs(m.UvScaleU-1)>1e-6||Math.Abs(m.UvScaleV-1)>1e-6||Math.Abs(m.UvRotationDeg)>1e-6||Math.Abs(m.UvOffsetU)>1e-6||Math.Abs(m.UvOffsetV)>1e-6){
     b.AppendLine("UVM;"+(int)m.UvMode+";"+Geometry.N(m.UvScaleU)+";"+Geometry.N(m.UvScaleV)+";"+Geometry.N(m.UvRotationDeg)+";"+Geometry.N(m.UvOffsetU)+";"+Geometry.N(m.UvOffsetV));
    }
    if(m.FaceUvs!=null&&m.FaceUvs.Count>0){
     foreach(var fuv in m.FaceUvs.OrderBy(kv=>kv.Key)){
      if(fuv.Value!=null&&fuv.Key>=0&&fuv.Key<m.Faces.Count)
       b.AppendLine("FUV;"+fuv.Key.ToString(CultureInfo.InvariantCulture)+";"+(int)fuv.Value.Mode+";"+Geometry.N(fuv.Value.ScaleU)+";"+Geometry.N(fuv.Value.ScaleV)+";"+Geometry.N(fuv.Value.RotationDeg)+";"+Geometry.N(fuv.Value.OffsetU)+";"+Geometry.N(fuv.Value.OffsetV));
     }
    }
    b.AppendLine(line);
   }else if(line.Length>0)b.AppendLine(line);
  }
  string bodyText=b.ToString().Replace("\r","");
  using(var sha=System.Security.Cryptography.SHA256.Create()){
   string sum=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(bodyText))).Replace("-","").ToLowerInvariant();
   return bodyText+"CHECKSUM;"+sum+"\n";
  }
 }
 public static bool LastChecksumValid=true;
 public static bool VerifyChecksum(string text){
  if(string.IsNullOrEmpty(text))return false;
  string normalized=text.Replace("\r","");
  int chkIdx=normalized.LastIndexOf("\nCHECKSUM;",StringComparison.Ordinal);
  if(chkIdx<0)return true;
  string bodyOnly=normalized.Substring(0,chkIdx+1);
  string sumLine=normalized.Substring(chkIdx+10).Trim();
  using(var sha=System.Security.Cryptography.SHA256.Create()){
   string expected=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(bodyOnly))).Replace("-","").ToLowerInvariant();
   return string.Equals(expected,sumLine,StringComparison.OrdinalIgnoreCase);
  }
 }
 public static List<Model> Decode(string text){
  string normalized=text.Replace("\r","");
  LastChecksumValid=true;
  int chkIdx=normalized.LastIndexOf("\nCHECKSUM;",StringComparison.Ordinal);
  if(chkIdx>=0){
   string bodyOnly=normalized.Substring(0,chkIdx+1);
   string sumLine=normalized.Substring(chkIdx+10).Trim();
   using(var sha=System.Security.Cryptography.SHA256.Create()){
    string expected=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(bodyOnly))).Replace("-","").ToLowerInvariant();
    LastChecksumValid=string.Equals(expected,sumLine,StringComparison.OrdinalIgnoreCase);
   }
   normalized=bodyOnly;
  }
  string[] lines=normalized.Split('\n');
  if(!lines[0].StartsWith("CADSKETCH 5 "))return ModelIO.DecodeV4(normalized);
  StringBuilder legacy=new StringBuilder("CADSKETCH 4 "+lines[0].Substring(12)+"\n");
  Dictionary<string,byte[]> textures=new Dictionary<string,byte[]>();
  List<string> objectFinishes=new List<string>();List<List<string[]>> faces=new List<List<string[]>>();List<List<string[]>> faceNames=new List<List<string[]>>();List<List<string[]>> bms=new List<List<string[]>>();List<string[]> metas=new List<string[]>();List<List<int>> hiddenFaces=new List<List<int>>();List<string[]> uvMetas=new List<string[]>();List<List<string[]>> faceUvs=new List<List<string[]>>();bool inside=false;
  LastLoadedGroupNames=new Dictionary<string,string>();
  LastLoadedNotes=new List<SceneNote>();
  foreach(string line in lines.Skip(1)){
   if(line.Length==0)continue;string[] p=line.Split(';');
   if(p[0]=="TEXTURE"){
    if(inside||objectFinishes.Count>0||p.Length!=3)throw new Exception("Invalid texture record.");
    string key=UnB64(p[1]);if(!key.StartsWith("Tex:")||textures.ContainsKey(key))throw new Exception("Invalid texture identifier.");
    textures.Add(key,Convert.FromBase64String(p[2]));
   }else if(p[0]=="NOTE"){
    if(!inside&&p.Length>=12){
     LastLoadedNotes.Add(new SceneNote{
      Id=UnB64(p[1]),
      Anchor=new System.Windows.Media.Media3D.Point3D(Geometry.Parse(p[2]),Geometry.Parse(p[3]),Geometry.Parse(p[4])),
      FontFamily=UnB64(p[5]),
      FontSize=Geometry.Parse(p[6]),
      Bold=p[7]=="1",
      Italic=p[8]=="1",
      Color=(Color)ColorConverter.ConvertFromString(p[9]),
      Visible=p[10]=="1",
      Text=UnB64(p[11])
     });
    }
   }else if(p[0]=="OBJECT"){
    if(inside||p.Length!=7)throw new Exception("Invalid object record.");inside=true;
    string finish=Surfaces.CanonicalFinish(p[4]);p[4]=finish;if(!Surfaces.Names.Contains(finish)&&!textures.ContainsKey(finish))throw new Exception("Unsupported or missing surface material.");
    objectFinishes.Add(finish);faces.Add(new List<string[]>());faceNames.Add(new List<string[]>());bms.Add(new List<string[]>());metas.Add(null);hiddenFaces.Add(new List<int>());uvMetas.Add(null);faceUvs.Add(new List<string[]>());if(textures.ContainsKey(finish))p[4]="Paint";
    legacy.AppendLine(string.Join(";",p));
   }else if(p[0]=="FM"){
    if(!inside||p.Length!=4)throw new Exception("Invalid face material record.");faces[faces.Count-1].Add(p);
   }else if(p[0]=="FN"){
    if(!inside||p.Length!=3)throw new Exception("Invalid face name record.");faceNames[faceNames.Count-1].Add(p);
   }else if(p[0]=="BM"){
    if(!inside||p.Length!=3)throw new Exception("Invalid metadata record.");bms[bms.Count-1].Add(p);
   }else if(p[0]=="META"){
    if(!inside||p.Length<6)throw new Exception("Invalid object metadata record.");metas[metas.Count-1]=p;
   }else if(p[0]=="UVM"){
    if(inside&&p.Length>=7)uvMetas[uvMetas.Count-1]=p;
   }else if(p[0]=="FUV"){
    if(inside&&p.Length>=8)faceUvs[faceUvs.Count-1].Add(p);
   }else if(p[0]=="HF"){
    if(inside){for(int hi=1;hi<p.Length;hi++){int hfIdx;if(int.TryParse(p[hi],NumberStyles.Integer,CultureInfo.InvariantCulture,out hfIdx))hiddenFaces[hiddenFaces.Count-1].Add(hfIdx);}}
   }else{if(p[0]=="END")inside=false;legacy.AppendLine(line);}
  }
  List<Model> models=ModelIO.DecodeV4(legacy.ToString());
  for(int i=0;i<models.Count;i++){
   Model m=models[i];m.Finish=objectFinishes[i];HashSet<int> seen=new HashSet<int>();
   foreach(string[] p in faces[i]){
    int face=int.Parse(p[1],CultureInfo.InvariantCulture);
    if(face<0||face>=m.Faces.Count||!seen.Add(face)||(p[2].Length==0&&p[3].Length==0))throw new Exception("Invalid face material index.");
    if(p[2].Length>0){string finish=Surfaces.CanonicalFinish(UnB64(p[2]));if(!Surfaces.Names.Contains(finish)&&!textures.ContainsKey(finish))throw new Exception("Unsupported or missing face material.");m.FaceFinishes.Add(face,finish);}
    if(p[3].Length>0)m.FaceColors.Add(face,(Color)ColorConverter.ConvertFromString(p[3]));
   }
   foreach(string[] p in faceNames[i]){
    int face=int.Parse(p[1],CultureInfo.InvariantCulture);
    if(face>=0&&face<m.Faces.Count)m.SetFaceName(face,UnB64(p[2]));
   }
   foreach(string[] p in bms[i]){
    m.BimMetadata[UnB64(p[1])]=UnB64(p[2]);
   }
   foreach(int hfIdx in hiddenFaces[i]){
    if(hfIdx>=0&&hfIdx<m.Faces.Count)m.HiddenFaces.Add(hfIdx);
   }
   string[] uvm=uvMetas[i];
   if(uvm!=null&&uvm.Length>=7){
    m.UvMode=(UvMappingMode)int.Parse(uvm[1],CultureInfo.InvariantCulture);
    m.UvScaleU=Geometry.Parse(uvm[2]);m.UvScaleV=Geometry.Parse(uvm[3]);
    m.UvRotationDeg=Geometry.Parse(uvm[4]);m.UvOffsetU=Geometry.Parse(uvm[5]);m.UvOffsetV=Geometry.Parse(uvm[6]);
   }
   foreach(string[] fp in faceUvs[i]){
    int fi=int.Parse(fp[1],CultureInfo.InvariantCulture);
    if(fi>=0&&fi<m.Faces.Count){
     m.FaceUvs[fi]=new FaceUvOverride{Mode=(UvMappingMode)int.Parse(fp[2],CultureInfo.InvariantCulture),ScaleU=Geometry.Parse(fp[3]),ScaleV=Geometry.Parse(fp[4]),RotationDeg=Geometry.Parse(fp[5]),OffsetU=Geometry.Parse(fp[6]),OffsetV=Geometry.Parse(fp[7])};
    }
   }
   string[] meta=metas[i];
   if(meta!=null){
    m.GroupId=UnB64(meta[1]);
    string ln=UnB64(meta[2]);if(!string.IsNullOrEmpty(ln))m.LayerName=ln;
    m.ComponentId=UnB64(meta[3]);
    m.BimCategory=UnB64(meta[4]);
    m.Locked=meta[5]=="1";
    if(meta.Length>=7&&!string.IsNullOrEmpty(m.GroupId)){
     string gn=UnB64(meta[6]);
     if(!string.IsNullOrEmpty(gn))LastLoadedGroupNames[m.GroupId]=gn;
    }
   }
  }
  foreach(var texture in textures)Surfaces.RegisterCustomTextureData(texture.Key,texture.Value);
  return models;
 }
}
}
