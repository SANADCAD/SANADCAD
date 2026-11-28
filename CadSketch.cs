using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Microsoft.Win32;

namespace CadSketch {
public partial class MainWindow:Window {
 public Scene Document=new Scene();public Workspace Workspace;
 TextBlock status=new TextBlock(),info=new TextBlock(),summary=new TextBlock(),toolText=new TextBlock();
 TextBox dimensions=new TextBox(),name=new TextBox(),faceName=new TextBox(),outlinerFilter=new TextBox(),angle=new TextBox{Text="90"},scale=new TextBox{Text="1.5"};
 ComboBox axis=new ComboBox(),plane=new ComboBox(),finish=new ComboBox(),facePicker=new ComboBox(),activeGroupDrop=new ComboBox(),layerPicker=new ComboBox();CheckBox lockBox=new CheckBox{Content="Lock object (prevent move/delete)",Margin=new Thickness(0,8,0,0),Focusable=false};ListBox objects=new ListBox();Dictionary<string,Button> tools=new Dictionary<string,Button>();
 bool updating;string filePath;
 internal string CurrentFilePath => filePath;
 static SolidColorBrush Ink=Brush(30,46,60),Panel=Brush(241,245,247),Accent=Brush(0,122,153),Muted=Brush(104,123,136);
 static SolidColorBrush Brush(byte r,byte g,byte b){return new SolidColorBrush(Color.FromRgb(r,g,b));}
 AutoSaveManager autoSaver;
 public MainWindow(){
  BuildProfessionalShell();
  autoSaver=new AutoSaveManager(this);
  AiAgentBridge.Start(this);
  Closed+=(s,e)=>{AiAgentBridge.Stop();};
  AllowDrop=true;
  DragOver+=(s,e)=>{e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
  Drop+=(s,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop)){string[] files=(string[])e.Data.GetData(DataFormats.FileDrop);if(files!=null&&files.Length>0)Run(()=>OpenFile(files[0]));}};
 }
 void UpdateTitle(){Title="SANAD CAD — "+(filePath==null?"Untitled":Path.GetFileName(filePath))+" · "+Document.Unit+(Document.Dirty?" *":"");}
 void RestoreLastSession(){
  SessionState st=AutoSaveManager.LoadSessionState();
  if(st==null)return;
  try{
   bool loaded=false;
   if(!string.IsNullOrEmpty(st.LastFilePath)&&File.Exists(st.LastFilePath)){
    OpenFile(st.LastFilePath);
    loaded=true;
   }else if(st.HasUnsavedScene&&File.Exists(AutoSaveManager.LastSessionModelPath)){
    List<Model> models=ModelIO.Decode(File.ReadAllText(AutoSaveManager.LastSessionModelPath));
    Document.Unit=ModelIO.LastLoadedUnit;
    filePath=null;
    Document.Replace(models);
    Document.Notes.Clear();
    foreach(SceneNote sn in MaterialModelIO.LastLoadedNotes)Document.Notes.Add(sn);
    foreach(var kv in MaterialModelIO.LastLoadedGroupNames)Document.Graph.GroupNames[kv.Key]=kv.Value;
    foreach(Model m in models)Document.Graph.EnsureLayer(m.LayerName);
    Document.Dirty=false;
    loaded=models.Count>0;
   }
   if(loaded){
    CameraFrame cam=Workspace.Frame;
    cam.Target=new Point3D(st.CamTargetX,st.CamTargetY,st.CamTargetZ);
    cam.Yaw=st.CamYaw;cam.Pitch=st.CamPitch;
    if(st.CamWidth>1e-3)cam.Width=st.CamWidth;
    if(st.CamFov>5&&st.CamFov<150)cam.FieldOfView=st.CamFov;
    cam.Perspective=st.CamPerspective;
    Workspace.TwoPointPerspective=st.TwoPointPerspective;
    Workspace.Studio=st.Studio;
    Workspace.SetGpuLive(st.GpuLive);
    Workspace.Refresh();
    UpdateTitle();
    Workspace.Report("Restored previous session"+(filePath!=null?": "+Path.GetFileName(filePath):""));
   }
  }catch{}
 }
 void CheckCrashRecovery(){
  if(AutoSaveManager.HasRecovery()){
   string ts=AutoSaveManager.GetRecoveryTimestamp();
   try{
    List<Model> recovered=ModelIO.Decode(File.ReadAllText(AutoSaveManager.FilePath));
    if(recovered.Count>0&&Document.Items.Count==0){
     Document.Replace(recovered);
     Document.Unit=ModelIO.LastLoadedUnit;
     Workspace.Fit();
     Workspace.Report("Recovered unsaved session from "+ts+" · AI Bridge: http://127.0.0.1:"+AiAgentBridge.DefaultPort);
    }
   }catch{}
   AutoSaveManager.Clear();
  }
 }
 void Tool(Panel panel,string id,string title,string shortcut){Button b=AddButton(panel,title+"  ["+shortcut+"]",()=>ActivateTool(id));b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Padding=new Thickness(10,9,6,9);tools[id]=b;}
 void ActivateTool(string id){ActivateWorkspaceTool(id);}
 static void Section(Panel p,string text){p.Children.Add(new TextBlock{Text=text,FontWeight=FontWeights.SemiBold,Margin=new Thickness(12,14,10,9),Foreground=Ink});}
 Button AddButton(Panel p,string text,Action action,bool primary=false){Button b=new Button{Content=text,Margin=new Thickness(5,4,5,4),Padding=new Thickness(10,7,10,7),BorderThickness=new Thickness(0),Background=primary?Accent:Brushes.White,Foreground=primary?Brushes.White:Ink,Cursor=Cursors.Hand};b.Click+=(s,e)=>Run(action);p.Children.Add(b);return b;}
 void Run(Action action){try{action();}catch(Exception ex){MessageBox.Show(this,ex.Message,"CadSketch 3D",MessageBoxButton.OK,MessageBoxImage.Information);}}
 internal sealed class OutlinerRow {
  public int Index;
  public string Label;
  public override string ToString(){return Label;}
 }
 void UpdateInspector(){
  updating=true;
  activeGroupDrop.Items.Clear();
  activeGroupDrop.Items.Add(new ComboBoxItem{Content="Root (No Group)",Tag=""});
  int agIdx=0;
  if(Document.Graph.GroupNames.Count>0){
   Dictionary<string,int> groupCounts=new Dictionary<string,int>(Document.Graph.GroupNames.Count);
   for(int i=0;i<Document.Items.Count;i++){
    string gid=Document.Items[i].GroupId;
    if(!string.IsNullOrEmpty(gid)){int c;groupCounts.TryGetValue(gid,out c);groupCounts[gid]=c+1;}
   }
   foreach(var gkv in Document.Graph.GroupNames){
    int cnt;groupCounts.TryGetValue(gkv.Key,out cnt);
    activeGroupDrop.Items.Add(new ComboBoxItem{Content="📁 "+gkv.Value+" ("+cnt+")",Tag=gkv.Key});
    if(Document.ActiveGroupId==gkv.Key)agIdx=activeGroupDrop.Items.Count-1;
   }
  }
  activeGroupDrop.SelectedIndex=agIdx;

  // True Hardware-Virtualized Data-Driven Outliner (VirtualizingStackPanel Recycling):
  // Plain C# OutlinerRow objects let WPF recycle only the ~8 visible rows instead of allocating 1,000+ UIElements!
  string filterTxt=(outlinerFilter.Text??"").Trim();
  List<OutlinerRow> rows=new List<OutlinerRow>(Document.Items.Count);
  OutlinerRow selectedRow=null;
  int totalFaces=0;
  for(int k=0;k<Document.Items.Count;k++){
   Model m=Document.Items[k];
   totalFaces+=m.Faces.Count;
   bool isSel=(Workspace.Selected==k);
   bool hasFaceSel=(isSel&&Workspace.Face>=0&&Workspace.Face<m.Faces.Count);
   bool inGroup=!string.IsNullOrEmpty(m.GroupId);
   string grpTag="";
   if(inGroup){string gn;if(Document.Graph.GroupNames.TryGetValue(m.GroupId,out gn))grpTag="📁 "+gn+" › ";else grpTag="📁 ";}
   if(filterTxt.Length>0&&!isSel){
    if(m.Name.IndexOf(filterTxt,StringComparison.OrdinalIgnoreCase)<0&&
       grpTag.IndexOf(filterTxt,StringComparison.OrdinalIgnoreCase)<0&&
       (m.LayerName==null||m.LayerName.IndexOf(filterTxt,StringComparison.OrdinalIgnoreCase)<0)&&
       (m.BimCategory==null||m.BimCategory.IndexOf(filterTxt,StringComparison.OrdinalIgnoreCase)<0))continue;
   }
   string rowText=(inGroup?"  ":"")+grpTag+(m.Locked?"🔒 ":"")+(m.Visible?"◉ ":"○ ")+m.Name+(m.Faces.Count>0?"  ("+m.Faces.Count+"f)":"");
   if(hasFaceSel){
    int sf=Workspace.Face;Vector3D sfn=m.Normal(sf);string scn=m.GetFaceName(sf);
    string sdir=scn.Length>0?scn:(sfn.Z>0.8?"Top":sfn.Z<-0.8?"Bottom":sfn.Y>0.8?"Back":sfn.Y<-0.8?"Front":sfn.X>0.8?"Right":sfn.X<-0.8?"Left":"Face "+sf);
    rowText+="   [● Face "+sf+": "+sdir+"]";
   }
   OutlinerRow rowObj=new OutlinerRow{Index=k,Label=rowText};
   rows.Add(rowObj);
   if(isSel)selectedRow=rowObj;
  }
  objects.ItemsSource=rows;
  objects.SelectedItem=selectedRow;
  summary.Text=Document.Items.Count+" objects · "+totalFaces+" faces";
  facePicker.Items.Clear();layerPicker.Items.Clear();
  foreach(LayerInfo l in Document.Graph.Layers)layerPicker.Items.Add(l.Name);
  if(Workspace.Selected>=0&&Workspace.Selected<Document.Items.Count){
   Model m=Document.Items[Workspace.Selected];name.Text=m.Name;finish.SelectedItem=m.Finish;layerPicker.IsEnabled=true;
   Document.Graph.EnsureLayer(m.LayerName);if(!layerPicker.Items.Contains(m.LayerName))layerPicker.Items.Add(m.LayerName);layerPicker.SelectedItem=m.LayerName;
   lockBox.IsEnabled=true;lockBox.IsChecked=m.Locked;facePicker.IsEnabled=m.Faces.Count>0;
   facePicker.Items.Add(new ComboBoxItem{Content="Object (All)",Tag=-1});
   int maxE=Math.Min(m.Faces.Count,64);
   for(int f=0;f<maxE;f++){Vector3D fn=m.Normal(f);string cn=m.GetFaceName(f);string dir=cn.Length>0?cn:(fn.Z>0.8?"Top":fn.Z<-0.8?"Bottom":fn.Y>0.8?"Back":fn.Y<-0.8?"Front":fn.X>0.8?"Right":fn.X<-0.8?"Left":"Face "+f);facePicker.Items.Add(new ComboBoxItem{Content=f+": "+dir,Tag=f});}
   if(Workspace.Face>=0&&Workspace.Face<m.Faces.Count){if(Workspace.Face>=maxE){string cn=m.GetFaceName(Workspace.Face);facePicker.Items.Add(new ComboBoxItem{Content=Workspace.Face+": "+(cn.Length>0?cn:"Face "+Workspace.Face),Tag=Workspace.Face});facePicker.SelectedIndex=facePicker.Items.Count-1;}else facePicker.SelectedIndex=Workspace.Face+1;faceName.IsEnabled=true;faceName.Text=m.GetFaceName(Workspace.Face);}
   else{facePicker.SelectedIndex=0;faceName.IsEnabled=false;faceName.Text="";}
   var b=m.Bounds();double diag=b.IsEmpty?10:Math.Sqrt(b.SizeX*b.SizeX+b.SizeY*b.SizeY+b.SizeZ*b.SizeZ);
   texScale.IsEnabled=true;texScale.Minimum=Math.Max(0.05,diag*0.015);texScale.Maximum=Math.Max(10.0,diag*1.5);texScale.Value=Math.Max(texScale.Minimum,Math.Min(texScale.Maximum,m.TextureSize));
   texScaleLabel.Text="Pattern Repeat · "+m.TextureSize.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+" u";
   double areaSum=0;for(int f=0;f<m.Faces.Count;f++)areaSum+=m.FaceArea(f);
   info.Text="X: "+b.SizeX.ToString("N1")+" u\nY: "+b.SizeY.ToString("N1")+" u\nZ: "+b.SizeZ.ToString("N1")+" u\n"+Workspace.CachedEdges(m).Count+" edges · "+m.Faces.Count+" faces\nSurface Area: "+areaSum.ToString("N1")+" u²"+(m.IsClosed()?"\nVolume: "+Math.Abs(MeshHealth.Volume(m)).ToString("N1")+" u³ (Closed)":"\nOpen profile / lines")+(string.IsNullOrEmpty(m.ComponentId)?"":"\nComponent: Linked")+(m.Locked?"\nStatus: 🔒 Locked":"")+(Workspace.Face>=0&&Workspace.Face<m.Faces.Count?"\nFace area: "+m.RegionArea(Workspace.Face).ToString("N1")+" u²":"");
  }else{layerPicker.IsEnabled=false;lockBox.IsEnabled=false;lockBox.IsChecked=false;facePicker.IsEnabled=false;faceName.IsEnabled=false;faceName.Text="";texScale.IsEnabled=false;texScaleLabel.Text="Pattern Repeat";name.Text="";info.Text="Select an edge, face or object to inspect its dimensions.\nCoordinates and dimensions use generic model units.";}
  if(Workspace.SelectionCount>0){info.Text=Workspace.SelectionSummary+"\n\n"+info.Text;ComponentSelection active=Workspace.Selection.Last();if(active.IsEdge&&active.Model!=null&&active.A>=0&&active.B>=0&&active.A<active.Model.Vertices.Count&&active.B<active.Model.Vertices.Count)info.Text="Edge length: "+(active.Model.Vertices[active.A]-active.Model.Vertices[active.B]).Length.ToString("N3")+" u\n"+info.Text;}
  updating=false;
 }
 void Opening(){if(Workspace.Selected<0||Workspace.Face<0)throw new Exception("Select a rectangular face on a box without existing openings.");Model model=Document.Items[Workspace.Selected];int face=Workspace.Face;int[] f=model.Faces[face];if(f.Length!=4)throw new Exception("Choose a rectangular face.");double w=(model.Vertices[f[1]]-model.Vertices[f[0]]).Length,h=(model.Vertices[f[3]]-model.Vertices[f[0]]).Length;
 Window dialog=new Window{Owner=this,Title="Rectangular through opening",Width=440,Height=405,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize};StackPanel form=new StackPanel{Margin=new Thickness(22)};dialog.Content=form;form.Children.Add(new TextBlock{Text="Rectangular through opening",FontSize=20,Margin=new Thickness(0,0,0,15)});List<TextBox> fields=new List<TextBox>();string[] labels={"Width U / u","Height V / u","Offset U / u","Offset V / u"};double[] defaults={w/3,h/2,w/3,h/4};for(int i=0;i<4;i++){DockPanel row=new DockPanel{Margin=new Thickness(0,4,0,4)};row.Children.Add(new TextBlock{Text=labels[i],Width=145,VerticalAlignment=VerticalAlignment.Center});TextBox field=new TextBox{Text=defaults[i].ToString("0.###",System.Globalization.CultureInfo.InvariantCulture),Padding=new Thickness(5)};row.Children.Add(field);fields.Add(field);form.Children.Add(row);}form.Children.Add(new TextBlock{Text="Offsets start at the first face corner along U and V.\nLeave a frame around the opening. Supports a box with one opening.\nThe opening passes through the box.",Foreground=Muted,Margin=new Thickness(0,12,0,12),TextWrapping=TextWrapping.Wrap});Button apply=new Button{Content="Create Opening",Padding=new Thickness(15,8,15,8)};form.Children.Add(apply);apply.Click+=(s,e)=>{try{Model copy=model.Copy();copy.Opening(face,Geometry.Parse(fields[0].Text),Geometry.Parse(fields[1].Text),Geometry.Parse(fields[2].Text),Geometry.Parse(fields[3].Text));Document.Checkpoint();Document.Items[Workspace.Selected]=copy;Workspace.Face=-1;Document.Notify();dialog.DialogResult=true;}catch(Exception ex){MessageBox.Show(dialog,ex.Message,"Opening");}};dialog.ShowDialog();}
 void ToggleVisibility(){if(Workspace.Selected<0)return;Workspace.ToggleVisibilitySelected();}
 bool Discard(){if(!Document.Dirty)return true;MessageBoxResult answer=MessageBox.Show(this,"Save changes before continuing?","CadSketch 3D",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);if(answer==MessageBoxResult.Cancel)return false;if(answer==MessageBoxResult.Yes){Save();return !Document.Dirty;}return true;}
 void New(){if(!Discard())return;Document.Notes.Clear();Document.Replace(new List<Model>());Document.Dirty=false;filePath=null;Workspace.Select(-1,-1);Workspace.SetPlane("XY");Workspace.Fit();UpdateTitle();}
 void Demo(){if(!Discard())return;Document.Notes.Clear();Document.Replace(ModelIO.Demo());filePath=null;Workspace.SetView("Perspective");Workspace.Fit();Workspace.Report("Example: hover a face, press P, then drag or type a positive or negative distance.");}
 void Save(){if(filePath==null){SaveFileDialog d=new SaveFileDialog{Filter="CadSketch 3D model|*.cadsketch",DefaultExt=".cadsketch"};if(d.ShowDialog(this)!=true)return;filePath=d.FileName;}MaterialModelIO.ActiveGroupNames=Document.Graph.GroupNames;MaterialModelIO.ActiveNotes=Document.Notes;ModelIO.Save(filePath,Document.Items,Document.Unit);AutoSaveManager.AddRecentFile(filePath);AutoSaveManager.Clear();Document.Dirty=false;UpdateTitle();Workspace.Report("Saved: "+filePath);}
 void Open(){if(!Discard())return;OpenFileDialog d=new OpenFileDialog{Filter="Model / CAD / BIM / 3D Mesh|*.cadsketch;*.step;*.stp;*.ifc;*.dxf;*.obj;*.stl|CadSketch model|*.cadsketch|STEP / IFC CAD|*.step;*.stp;*.ifc|ASCII DXF|*.dxf|3D Mesh (OBJ, STL)|*.obj;*.stl"};if(d.ShowDialog(this)!=true)return;OpenFile(d.FileName);}
 public void ImportMeshFile(){OpenFileDialog d=new OpenFileDialog{Filter="3D Mesh (*.obj;*.stl)|*.obj;*.stl|Wavefront OBJ|*.obj|STL Mesh|*.stl"};if(d.ShowDialog(this)!=true)return;List<Model> imported=MeshImport.ImportFile(d.FileName);Document.Checkpoint();foreach(Model m in imported){if(!string.IsNullOrEmpty(Document.ActiveGroupId))m.GroupId=Document.ActiveGroupId;Document.Add(m);}Workspace.Select(Document.Items.Count-1,-1);Workspace.ZoomSelected();Workspace.Report("Imported "+imported.Count+" mesh object(s) from "+Path.GetFileName(d.FileName)+".");}
 public void OpenFile(string path){if(string.IsNullOrWhiteSpace(path)||!File.Exists(path))throw new Exception("File not found: "+path);AutoSaveManager.AddRecentFile(path);string ext=Path.GetExtension(path).ToLowerInvariant();if(ext==".step"||ext==".stp"||ext==".ifc"){List<Model> stepImp=StepAndIfcExchange.ImportStepOrIfc(path);if(stepImp.Count==0)throw new Exception("No STEP/IFC entities found.");Document.RecordUndoStep("Import "+ext.ToUpperInvariant());foreach(Model m in stepImp)Document.Items.Add(m);Document.Notify();Workspace.Select(Document.Items.Count-1,-1);Workspace.Fit();Workspace.Report("Imported "+stepImp.Count+" CAD/BIM object(s) from "+Path.GetFileName(path)+".");return;}if(ext==".obj"||ext==".stl"){List<Model> imported=MeshImport.ImportFile(path);Document.Checkpoint();foreach(Model m in imported){if(!string.IsNullOrEmpty(Document.ActiveGroupId))m.GroupId=Document.ActiveGroupId;Document.Add(m);}Workspace.Select(Document.Items.Count-1,-1);Workspace.ZoomSelected();Workspace.Report("Imported "+imported.Count+" mesh object(s) from "+Path.GetFileName(path)+".");return;}List<Model> models;if(ext==".dxf"){int skipped;models=CadExchange.Import(path,out skipped);if(models.Count==0)throw new Exception("No supported entities found. DXF import supports LINE, 3DFACE and XY CIRCLE. DWG and blocks are not supported.");if(skipped>0)MessageBox.Show(this,"Imported "+models.Count+" entities. Skipped "+skipped+" unsupported entities. Supported: LINE, 3DFACE, XY CIRCLE.","DXF import");filePath=null;}else{models=ModelIO.Decode(File.ReadAllText(path));Document.Unit=ModelIO.LastLoadedUnit;filePath=path;}Document.Replace(models);Document.Notes.Clear();foreach(SceneNote sn in MaterialModelIO.LastLoadedNotes)Document.Notes.Add(sn);foreach(var kv in MaterialModelIO.LastLoadedGroupNames)Document.Graph.GroupNames[kv.Key]=kv.Value;foreach(Model m in models)Document.Graph.EnsureLayer(m.LayerName);AutoSaveManager.Clear();Document.Dirty=filePath==null;Workspace.Select(-1,-1);Workspace.SetView("Perspective");Workspace.Fit();UpdateTitle();Workspace.Report("Opened: "+path);}
 static void CalibrateTextureScale(Model m){
  Rect3D b=m.Bounds();if(b.IsEmpty)return;
  double diag=Math.Sqrt(b.SizeX*b.SizeX+b.SizeY*b.SizeY+b.SizeZ*b.SizeZ);
  if(diag>1e-4&&(m.TextureSize>diag*1.8||m.TextureSize<diag*0.005)){
   m.TextureSize=Math.Max(0.5,Math.Round(diag*0.22,2));
  }
 }
 void ApplyFinish(bool forceWholeObject=false){
  if(Workspace.Selected<0||Workspace.Selected>=Document.Items.Count)throw new Exception("Select a face or object first.");
  string chosenFinish=(string)finish.SelectedItem??activeFinish;
  Color chosenColor=Surfaces.DefaultColor(chosenFinish);
  activeFinish=chosenFinish;activeColor=chosenColor;
  Document.Checkpoint();
  var faceSels=Workspace.Selection.Where(s=>s.Face>=0&&s.Model!=null).ToList();
  if(!forceWholeObject&&faceSels.Count>0&&!Workspace.Selection.Any(s=>s.IsObject)){
   foreach(var s in faceSels){CalibrateTextureScale(s.Model);s.Model.SetFaceMaterial(s.Face,chosenFinish,chosenColor);}
   Workspace.Report("Material "+chosenFinish+" applied to selected face(s).");
  }else if(!forceWholeObject&&Workspace.Face>=0&&Workspace.Face<Document.Items[Workspace.Selected].Faces.Count){
   Model m=Document.Items[Workspace.Selected];CalibrateTextureScale(m);
   m.SetFaceMaterial(Workspace.Face,chosenFinish,chosenColor);
   Workspace.Report("Material "+chosenFinish+" applied to face "+Workspace.Face+".");
  }else{
   Model m=Document.Items[Workspace.Selected];
   CalibrateTextureScale(m);
   m.Finish=chosenFinish;m.Color=chosenColor;m.ClearFaceMaterials();
   Workspace.Report("Material "+chosenFinish+" applied to whole object "+m.Name+".");
  }
  Document.Notify();
 }
 void Render(){if(!Document.Items.Any(m=>m.Visible&&m.Faces.Count>0))throw new Exception("Create a model with visible faces first.");new OutputWindow(this,Document.Items,Workspace.Frame).ShowDialog();}
 void ExportMesh(){if(!Document.Items.Any(m=>m.Visible))throw new Exception("No visible objects to export.");ExportOptions options=UnitPicker.Choose(this,Document.Items,"3D Model");if(options==null)return;SaveFileDialog d=new SaveFileDialog{Filter="COLLADA / SketchUp|*.dae|Wavefront / 3ds Max|*.obj",DefaultExt=".dae",FileName="model.dae"};if(d.ShowDialog(this)!=true)return;UnitExport.Mesh(d.FileName,Document.Items,options);Workspace.Report("3D model exported · "+options.Unit.Name+" · scale "+options.Scale); }
 void Export(){if(Document.Items.Count==0)throw new Exception("Draw a face or solid first.");new ExportWindow(this,Document.Items).ShowDialog();}
 void Help(){MessageBox.Show(this,"R: draw a rectangle. Type width,depth and press Enter.\nP: hover a face, drag and release to add depth. Type a signed distance for exact dimensions.\nL: draw connected edges; close a planar loop to make a face.\nDraw inside a face to create independently selectable regions.\nM: move; Q: rotate; S: scale; F: offset. Drag and release, or click an anchor then click the destination.\nMiddle mouse: orbit. Shift + middle mouse: pan. Wheel: zoom at the pointer.\nArrow keys lock X, Y or Z. Shift holds the current direction. Esc cancels.\nDXF exports CAD lines. DAE/OBJ export meshes and materials. STL/3MF require closed meshes.\nGeneral solid Booleans, native DWG/SKP/MAX and CNC toolpaths are not implemented.","CadSketch Pro - Modeling Guide");}
 [STAThread] public static void Main(string[] args){System.Threading.Thread.CurrentThread.CurrentCulture=System.Globalization.CultureInfo.GetCultureInfo("en-US");System.Threading.Thread.CurrentThread.CurrentUICulture=System.Globalization.CultureInfo.GetCultureInfo("en-US");if(args!=null&&args.Any(a=>string.Equals(a,"--mcp",StringComparison.OrdinalIgnoreCase))){Environment.Exit(McpProtocolServer.RunStdioServer());return;}if(args!=null&&args.Any(a=>a.StartsWith("--",StringComparison.Ordinal)||a=="-c"||a=="-s")){try{Environment.Exit(AiAgentBridge.RunCliArgs(args));}catch(Exception ex){Console.Error.WriteLine("AI CLI Error: "+ex.Message);Environment.Exit(1);}return;}System.Windows.Media.RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.Default;try{System.Windows.Media.Animation.Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(System.Windows.Media.Animation.Timeline),new FrameworkPropertyMetadata(120));}catch{}Application app=new Application();app.DispatcherUnhandledException+=(s,e)=>{MessageBox.Show(e.Exception.Message,"CadSketch 3D");e.Handled=true;};MainWindow win=new MainWindow();if(args!=null&&args.Length>0&&File.Exists(args[0])){win.Loaded+=(s,e)=>{try{win.OpenFile(args[0]);}catch(Exception ex){MessageBox.Show(win,ex.Message,"Open File");}};}app.Run(win);}
}
}
