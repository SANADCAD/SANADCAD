using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Xml;

namespace CadSketch {
public class EditorCommand {
 public string Id,Title,Description,Icon,Tool;public Key Key;public ModifierKeys Modifiers;public Action Action;public Func<bool> Enabled;public Key DefaultKey;public ModifierKeys DefaultModifiers;
 public string Shortcut {get{if(Key==Key.None)return "";return ((Modifiers&ModifierKeys.Control)!=0?"Ctrl+":"")+((Modifiers&ModifierKeys.Alt)!=0?"Alt+":"")+((Modifiers&ModifierKeys.Shift)!=0?"Shift+":"")+(Key==Key.Space?"Space":Key.ToString());}}
}
public partial class MainWindow {
 List<EditorCommand> commands=new List<EditorCommand>();Dictionary<string,List<ToggleButton>> toolToggles=new Dictionary<string,List<ToggleButton>>();Dictionary<string,ToggleButton> axisToggles=new Dictionary<string,ToggleButton>();
 TextBlock coordinates=new TextBlock(),measurementTitle=new TextBlock(),axisState=new TextBlock(),documentState=new TextBlock(),texScaleLabel=new TextBlock{Text="Pattern Repeat",FontSize=11,Margin=new Thickness(0,6,0,2)};Slider texScale=new Slider{Minimum=0.1,Maximum=20.0,Value=3.0};Border inspectorPanel;Grid body;string measurementBuffer="",activeFinish="Paint";Color activeColor=Color.FromRgb(220,218,205);bool controlAlone,firstActivationComplete;
 public IList<EditorCommand> Commands {get{return commands.AsReadOnly();}}
 void BuildProfessionalShell(){
  Title="SANAD CAD";Icon=ProgramBranding.AppIcon;Language=System.Windows.Markup.XmlLanguage.GetLanguage("en-US");FlowDirection=FlowDirection.LeftToRight;Width=1240;Height=820;MinWidth=920;MinHeight=580;WindowState=WindowState.Maximized;WindowStartupLocation=WindowStartupLocation.CenterScreen;FontFamily=new FontFamily("Segoe UI");FontSize=12;Foreground=Ink;Background=Brush(238,240,242);UseLayoutRounding=true;SnapsToDevicePixels=true;
  InstallStyles();Workspace=new Workspace(Document){Studio=false};RegisterCommands();LoadShortcuts();
  DockPanel root=new DockPanel();Content=root;
  DockPanel menuRow=new DockPanel{Background=Brushes.White};DockPanel.SetDock(menuRow,Dock.Top);root.Children.Add(menuRow);
  Button product=CreateBrandButton();DockPanel.SetDock(product,Dock.Right);menuRow.Children.Add(product);
  Menu menu=new Menu{Background=Brushes.White,Padding=new Thickness(6,1,0,1),VerticalAlignment=VerticalAlignment.Center};menuRow.Children.Add(menu);BuildMenus(menu);
  ToolBarTray tray=new ToolBarTray{Background=Brush(235,238,240)};DockPanel.SetDock(tray,Dock.Top);root.Children.Add(tray);
  ToolBar fileTools=Bar(tray,0,0);foreach(string id in new[]{"new","open","save","|","undo","redo","|","exportCad","exportMesh","render"})BarItem(fileTools,id);
  ToolBar modelTools=Bar(tray,0,1);foreach(string id in new[]{"Select","Line","Rectangle","Circle","Polygon","createText3D","addNote","|","PushPull","Move","Rotate","Scale","VertexEdit","Offset","|","Orbit","Pan","Zoom","fit"})BarItem(modelTools,id);
  ToolBar viewTools=Bar(tray,1,0);foreach(string id in new[]{"Perspective","twoPointPersp","Iso","Top","Front","Right","quadViewport","|","sectionPlane","sketch","studio","gpuLive","xray"})BarItem(viewTools,id);
  ToolBar construction=Bar(tray,1,1);construction.Items.Add(new TextBlock{Text="Plane",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(7,0,5,0),Foreground=Muted});foreach(string value in new[]{"XY","XZ","YZ"})plane.Items.Add(value);plane.SelectedIndex=0;plane.Width=62;plane.ToolTip="Construction plane";plane.SelectionChanged+=(s,e)=>{if(!updating){Workspace.SetPlane((string)plane.SelectedItem);Workspace.Focus();}};construction.Items.Add(plane);Button facePlane=IconButton(Find("facePlane"));construction.Items.Add(facePlane);construction.Items.Add(new Separator());
  foreach(string value in new[]{"X","Y","Z"}){string selectedAxis=value;ToggleButton button=new ToggleButton{Content=value,Width=28,Height=28,FontWeight=FontWeights.Bold,Foreground=value=="X"?Brushes.IndianRed:value=="Y"?Brushes.SeaGreen:Brushes.RoyalBlue,Focusable=false,ToolTip="Lock "+value+" axis"};button.Click+=(s,e)=>Workspace.SetAxis(selectedAxis);axisToggles[value]=button;construction.Items.Add(button);}axisState.Margin=new Thickness(7,0,4,0);axisState.VerticalAlignment=VerticalAlignment.Center;axisState.Foreground=Muted;construction.Items.Add(axisState);
  ToolBar utility=Bar(tray,1,2);utility.Items.Add(IconButton(Find("search")));utility.Items.Add(IconButton(Find("shortcuts")));utility.Items.Add(new Separator());toolText.Margin=new Thickness(6,0,8,0);toolText.FontWeight=FontWeights.SemiBold;toolText.VerticalAlignment=VerticalAlignment.Center;utility.Items.Add(toolText);AddProParameters(tray);
  BuildStatus(root);
  body=new Grid();body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(84)});body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star),MinWidth=360});body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(5)});body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(268),MinWidth=0,MaxWidth=450});root.Children.Add(body);
  Border rail=new Border{Background=Brush(248,249,250),BorderBrush=Brush(210,216,220),BorderThickness=new Thickness(0,0,1,0)};body.Children.Add(rail);ScrollViewer railScroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};rail.Child=railScroll;StackPanel railPanel=new StackPanel{Margin=new Thickness(3,5,3,5)};railScroll.Content=railPanel;
  RailGroup(railPanel,"DRAW",new[]{"Select","Erase","Line","Freehand","Rectangle","Circle","createText3D","addNote","Merge","Measure"});RailGroup(railPanel,"CURVES",new[]{"Square","RoundedRect","Polygon","Ellipse","Arc","Bezier","Spline","createHelix"});RailGroup(railPanel,"MODIFY",new[]{"PushPull","Offset","Move","Rotate","Scale","VertexEdit","subdivide","mirror","fillSelection","extrudeEdges","Paint"});RailGroup(railPanel,"SOLIDS",new[]{"createBox","createRoundedBox","createSphere","createCylinder","createCone","createTorus","createDome","createCapsule","createHollowTube","createHexNut","createSpring","createWedge","createStar","createFrustum","createPyramid","createArch","createTruss","createGear","createIBeam","createLBracket","createCChannel","booleanUnion","booleanSubtract","booleanIntersect","shell","slicer","loftProfiles","tube","revolve","filletProfile","smooth","linearArray","printExport"});RailGroup(railPanel,"CAMERA",new[]{"Orbit","Pan","Zoom","fit"});
  Grid.SetColumn(Workspace,1);body.Children.Add(Workspace);GridSplitter splitter=new GridSplitter{Width=5,HorizontalAlignment=HorizontalAlignment.Stretch,Background=Brush(217,223,228),ResizeDirection=GridResizeDirection.Columns,ResizeBehavior=GridResizeBehavior.PreviousAndNext};Grid.SetColumn(splitter,2);body.Children.Add(splitter);
  inspectorPanel=new Border{Background=Brush(248,249,250),BorderBrush=Brush(211,217,222),BorderThickness=new Thickness(1,0,0,0)};Grid.SetColumn(inspectorPanel,3);body.Children.Add(inspectorPanel);BuildInspector();
  BuildContextMenu();Workspace.Status=t=>status.Text=t;Workspace.SelectionChanged=UpdateInspector;Workspace.InteractionChanged=UpdateWorkspaceReadouts;Workspace.PaintRequested=(i,f,whole)=>PaintObject(i,f,whole);
  Document.Changed=()=>{Workspace.Refresh();UpdateTitle();documentState.Text=(filePath==null?"Untitled":Path.GetFileName(filePath))+" · "+Document.Unit+(Document.Dirty?" · Modified":"");};
  Loaded+=(s,e)=>{string[] cmdArgs=Environment.GetCommandLineArgs();bool hasStartupFile=cmdArgs.Skip(1).Any(a=>!a.StartsWith("-",StringComparison.Ordinal)&&File.Exists(a));if(cmdArgs.Contains("--demo")){Document.Items=ModelIO.Demo();Document.Dirty=false;}else if(cmdArgs.Contains("--product")){Document.Items=ProExamples.LoadTemplate(false);Document.Unit=ModelIO.LastLoadedUnit;Document.Dirty=false;Workspace.Studio=true;}else if(cmdArgs.Contains("--print-demo")){Document.Items=ProExamples.LoadTemplate(true);Document.Unit=ModelIO.LastLoadedUnit;Document.Dirty=false;Workspace.Studio=true;}else if(!hasStartupFile){RestoreLastSession();}Workspace.Fit();ActivateWorkspaceTool("Select");UpdateInspector();UpdateWorkspaceReadouts();UpdateTitle();CheckCrashRecovery();Workspace.Report("Ready · GPU: "+GpuInfo.DetectGpuName());Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,new Action(()=>Keyboard.Focus(Workspace)));};
  Activated+=(s,e)=>{if(!firstActivationComplete){firstActivationComplete=true;Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input,new Action(()=>Keyboard.Focus(Workspace)));}};PreviewKeyDown+=EditorKeyDown;PreviewKeyUp+=EditorKeyUp;PreviewTextInput+=EditorTextInput;Closing+=(s,e)=>{if(!Discard()){e.Cancel=true;return;}AutoSaveManager.SaveSessionState(this,filePath);AutoSaveManager.Clear();};
 }

 void InstallStyles(){
  Style button=new Style(typeof(Button));button.Setters.Add(new Setter(Control.FontFamilyProperty,new FontFamily("Segoe UI")));button.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(8,5,8,5)));button.Setters.Add(new Setter(Control.BackgroundProperty,Brushes.White));button.Setters.Add(new Setter(Control.BorderBrushProperty,Brush(203,212,219)));button.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(1)));button.Setters.Add(new Setter(Control.ForegroundProperty,Ink));Resources.Add(typeof(Button),button);
  Style box=new Style(typeof(TextBox));box.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(6,5,6,5)));box.Setters.Add(new Setter(Control.BorderBrushProperty,Brush(205,213,219)));Resources.Add(typeof(TextBox),box);
  Style toggle=new Style(typeof(ToggleButton));toggle.Setters.Add(new Setter(Control.BackgroundProperty,Brushes.Transparent));toggle.Setters.Add(new Setter(Control.BorderBrushProperty,Brushes.Transparent));toggle.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(1)));toggle.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(1)));ControlTemplate template=new ControlTemplate(typeof(ToggleButton));FrameworkElementFactory border=new FrameworkElementFactory(typeof(Border));border.Name="Chrome";border.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});border.SetBinding(Border.BorderBrushProperty,new System.Windows.Data.Binding("BorderBrush"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});border.SetValue(Border.BorderThicknessProperty,new Thickness(1));border.SetValue(Border.CornerRadiusProperty,new CornerRadius(3));FrameworkElementFactory content=new FrameworkElementFactory(typeof(ContentPresenter));content.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);content.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(content);template.VisualTree=border;Trigger hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};hover.Setters.Add(new Setter(Border.BackgroundProperty,Brush(230,239,246),"Chrome"));template.Triggers.Add(hover);Trigger check=new Trigger{Property=ToggleButton.IsCheckedProperty,Value=true};check.Setters.Add(new Setter(Border.BackgroundProperty,Brush(208,230,245),"Chrome"));check.Setters.Add(new Setter(Border.BorderBrushProperty,Brush(73,137,181),"Chrome"));template.Triggers.Add(check);toggle.Setters.Add(new Setter(Control.TemplateProperty,template));Resources.Add(typeof(ToggleButton),toggle);
 }
 ToolBar Bar(ToolBarTray tray,int band,int index){ToolBar toolbar=new ToolBar{Band=band,BandIndex=index,Background=Brush(247,248,249),Padding=new Thickness(2),Margin=new Thickness(0,0,2,1)};ToolBarTray.SetIsLocked(tray,false);tray.ToolBars.Add(toolbar);return toolbar;}
 void BarItem(ToolBar toolbar,string id){if(id=="|"){toolbar.Items.Add(new Separator());return;}EditorCommand command=Find(id);toolbar.Items.Add(command.Tool!=null?(object)ToolToggle(command,30):IconButton(command));}
 object Tooltip(EditorCommand command){StackPanel panel=new StackPanel{MaxWidth=270,Margin=new Thickness(4)};panel.Children.Add(new TextBlock{Text=command.Title,FontWeight=FontWeights.SemiBold});panel.Children.Add(new TextBlock{Text=command.Description,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,0)});if(command.Shortcut.Length>0)panel.Children.Add(new TextBlock{Text=command.Shortcut,Foreground=Muted,Margin=new Thickness(0,7,0,0)});return panel;}
 Button IconButton(EditorCommand command){Button button=new Button{Content=new ToolIcon(command.Icon,22),Width=32,Height=31,Padding=new Thickness(3),Margin=new Thickness(1),Focusable=false,Background=Brushes.Transparent,BorderThickness=new Thickness(0),ToolTip=Tooltip(command)};AutomationProperties.SetName(button,command.Title);AutomationProperties.SetAutomationId(button,"Command_"+command.Id);button.Click+=(s,e)=>Execute(command);return button;}
 ToggleButton ToolToggle(EditorCommand command,double size){ToggleButton button=new ToggleButton{Content=new ToolIcon(command.Icon,size>=35?25:22),Width=size,Height=size,Focusable=false,ToolTip=Tooltip(command)};AutomationProperties.SetName(button,command.Title);AutomationProperties.SetAutomationId(button,"Tool_"+command.Id);button.Click+=(s,e)=>Execute(command);if(!toolToggles.ContainsKey(command.Tool))toolToggles[command.Tool]=new List<ToggleButton>();toolToggles[command.Tool].Add(button);return button;}
 void RailGroup(Panel rail,string heading,string[] ids){rail.Children.Add(new TextBlock{Text=heading,FontSize=9,Foreground=Muted,Margin=new Thickness(5,9,0,5),FontWeight=FontWeights.SemiBold});UniformGrid group=new UniformGrid{Columns=2};rail.Children.Add(group);foreach(string id in ids){EditorCommand command=Find(id);group.Children.Add(command.Tool!=null?(UIElement)ToolToggle(command,35):IconButton(command));}}
 void BuildMenus(Menu menu){
  MenuItem file=Menu(menu,"_File");Items(file,new[]{"new","open","importMesh","importStepIfc","save","saveAs","|","exportCad","exportStep","exportSheetPdf","exportMesh","render","|","demo","|","exit"});
  MenuItem recentMenu=new MenuItem{Header="Open _Recent",Icon=new ToolIcon("Open",18)};
  recentMenu.SubmenuOpened+=(s,e)=>{
   recentMenu.Items.Clear();
   List<string> recents=AutoSaveManager.GetRecentFiles(true);
   if(recents.Count==0){
    recentMenu.Items.Add(new MenuItem{Header="(No recent files)",IsEnabled=false});
   }else{
    for(int ri=0;ri<recents.Count;ri++){
     string rp=recents[ri];
     string dir=Path.GetDirectoryName(rp)??"";
     MenuItem mi=new MenuItem{Header=(ri+1)+". "+Path.GetFileName(rp)+"  ("+dir+")",ToolTip=rp};
     mi.Click+=(cs,ce)=>Run(()=>{if(!Discard())return;OpenFile(rp);});
     recentMenu.Items.Add(mi);
    }
    recentMenu.Items.Add(new Separator());
    MenuItem clr=new MenuItem{Header="Clear Recent Files"};
    clr.Click+=(cs,ce)=>AutoSaveManager.ClearRecentFiles();
    recentMenu.Items.Add(clr);
   }
  };
  file.Items.Insert(2,recentMenu);
  MenuItem edit=Menu(menu,"_Edit");Items(edit,new[]{"undo","redo","undoHistory","|","copy","paste","duplicate","|","selectAll","invertSelection","clearSelection","|","delete","hide","isolate","showAll","toggleLock","|","shortcuts"});
  MenuItem view=Menu(menu,"_View");Items(view,new[]{"sketch","studio","gpuLive","xray","|","sectionPlane","twoPointPersp","quadViewport","walkthroughAnim","|","toggleInspector","fit","zoomSelected","isolate","showAll"});
  MenuItem camera=Menu(menu,"_Camera");Items(camera,new[]{"Perspective","Iso","Top","Bottom","Front","Back","Left","Right","|","Orbit","Pan","Zoom","fit","zoomSelected"});
  MenuItem draw=Menu(menu,"_Draw");Items(draw,new[]{"Line","Freehand","Rectangle","Circle","closePath","|","createText3D","weldTextLetters","addNote","manageNotes","|","planeXY","planeXZ","planeYZ","facePlane","level"});
  MenuItem toolsMenu=Menu(menu,"_Tools");Items(toolsMenu,new[]{"Select","Erase","PushPull","Offset","Move","Rotate","Scale","VertexEdit","Paint","Merge","Measure","|","transformExact","alignObjects","dropToGround","centerOrigin","|","axisX","axisY","axisZ","axisFree"});
  MenuItem window=Menu(menu,"_Window");Items(window,new[]{"toggleInspector","search","shortcuts","|","ws2dCad","ws3dModel","wsBimArch","wsGpuRender"});
  MenuItem help=Menu(menu,"_Help");Items(help,new[]{"help","about"});AddProMenus(menu,draw,toolsMenu);
 }
 MenuItem Menu(ItemsControl parent,string title){MenuItem item=new MenuItem{Header=title,Padding=new Thickness(8,5,8,5)};parent.Items.Add(item);return item;}
 void Items(MenuItem parent,IEnumerable<string> ids){foreach(string id in ids){if(id=="|"){parent.Items.Add(new Separator());continue;}EditorCommand command=Find(id);MenuItem item=new MenuItem{Header=command.Title,Icon=new ToolIcon(command.Icon,18),InputGestureText=command.Shortcut,Tag=command};item.Click+=(s,e)=>{Execute(command);e.Handled=true;};parent.Items.Add(item);}parent.SubmenuOpened+=(s,e)=>{foreach(object child in parent.Items){MenuItem item=child as MenuItem;if(item==null)continue;EditorCommand command=item.Tag as EditorCommand;if(command==null)continue;item.IsEnabled=command.Enabled==null||command.Enabled();item.InputGestureText=command.Shortcut;if(command.Tool!=null){item.IsCheckable=true;item.IsChecked=Workspace.Tool==command.Tool;}}};}
 void BuildStatus(DockPanel root){
  Border border=new Border{Background=Brush(243,245,246),BorderBrush=Brush(205,213,220),BorderThickness=new Thickness(0,1,0,0)};DockPanel.SetDock(border,Dock.Bottom);root.Children.Add(border);DockPanel row=new DockPanel{Margin=new Thickness(7,3,8,3)};border.Child=row;
  StackPanel measurement=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(measurement,Dock.Right);row.Children.Add(measurement);measurementTitle.Width=70;measurementTitle.VerticalAlignment=VerticalAlignment.Center;measurementTitle.TextAlignment=TextAlignment.Right;measurementTitle.Margin=new Thickness(0,0,7,0);measurement.Children.Add(measurementTitle);dimensions.Width=173;dimensions.Height=27;dimensions.FontFamily=new FontFamily("Consolas");dimensions.ToolTip="Measurements - type dimensions while drawing, then press Enter";AutomationProperties.SetName(dimensions,"Measurements");AutomationProperties.SetAutomationId(dimensions,"Measurements");measurement.Children.Add(dimensions);dimensions.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){measurementBuffer=dimensions.Text;CommitMeasurements();e.Handled=true;}else if(e.Key==Key.Escape){measurementBuffer="";Workspace.Focus();e.Handled=true;}};
  coordinates.FontFamily=new FontFamily("Consolas");coordinates.FontSize=10;coordinates.Foreground=Muted;coordinates.VerticalAlignment=VerticalAlignment.Center;coordinates.Margin=new Thickness(8,0,12,0);DockPanel.SetDock(coordinates,Dock.Right);row.Children.Add(coordinates);status.VerticalAlignment=VerticalAlignment.Center;status.TextTrimming=TextTrimming.CharacterEllipsis;status.Margin=new Thickness(5,0,5,0);row.Children.Add(status);
 }
 Expander CreateSection(Panel parent,string title,bool expanded){Expander expander=new Expander{Header=title,IsExpanded=expanded,Background=Brush(248,249,250),BorderBrush=Brush(210,217,222),BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(5)};parent.Children.Add(expander);return expander;}
 StackPanel ContentPanel(Expander expander){StackPanel panel=new StackPanel{Margin=new Thickness(8,7,8,10)};expander.Content=panel;return panel;}
 void PopulateObjectContextMenu(ContextMenu cm){
  cm.Items.Clear();
  Func<string,Action,MenuItem> mk=(lbl,act)=>{var mi=new MenuItem{Header=lbl};mi.Click+=(s,e)=>Run(act);return mi;};
  if(Workspace.Selected>=0&&Workspace.Selected<Document.Items.Count){
   Model m=Document.Items[Workspace.Selected];
   if(m.BimMetadata!=null&&m.BimMetadata.ContainsKey("Text3D:Text"))cm.Items.Add(mk("Edit 3D Text / Font…",()=>Create3DTextDialog(m)));
   cm.Items.Add(mk("Weld / Connect Letters & Faces",()=>Workspace.WeldAndUnifySelected()));
   cm.Items.Add(mk("Add 3D Note Here…",()=>AddOrEditNoteDialog(null)));
   cm.Items.Add(mk("Zoom to Selected",()=>Workspace.ZoomSelected()));
   cm.Items.Add(mk("Isolate Selected",()=>Workspace.IsolateSelected()));
   if(Document.Items.Any(it=>!it.Visible||it.HiddenFaces.Count>0))cm.Items.Add(mk("Show All Hidden",()=>Workspace.ShowAllObjects()));
   cm.Items.Add(new Separator());
   if(!string.IsNullOrEmpty(m.GroupId)){
    string gname=Document.Graph.GroupNames.ContainsKey(m.GroupId)?Document.Graph.GroupNames[m.GroupId]:m.GroupId;
    cm.Items.Add(mk("Select All in Group ("+gname+")",()=>Workspace.SelectSameGroup()));
    cm.Items.Add(mk("Ungroup ("+gname+")",()=>Workspace.UngroupSelected()));
    cm.Items.Add(mk("Remove from Group",()=>Workspace.RemoveFromGroupSelected()));
    if(Document.ActiveGroupId!=m.GroupId)cm.Items.Add(mk("Set '"+gname+"' as Active Group",()=>{Document.ActiveGroupId=m.GroupId;Document.Notify();Workspace.Report("Active Group: "+gname);}));
    else cm.Items.Add(mk("Exit Active Group (Root)",()=>{Document.ActiveGroupId="";Document.Notify();Workspace.Report("Exited Group (drawing at Root).");}));
   }else{
    cm.Items.Add(mk("+ Move into New Group",()=>Workspace.SeparateOrCreateObject()));
    if(!string.IsNullOrEmpty(Document.ActiveGroupId)){
     string agn=Document.Graph.GroupNames.ContainsKey(Document.ActiveGroupId)?Document.Graph.GroupNames[Document.ActiveGroupId]:Document.ActiveGroupId;
     cm.Items.Add(mk("Add to Active Group ("+agn+")",()=>Workspace.MoveSelectedToActiveGroup()));
    }
   }
   cm.Items.Add(new Separator());
   if(string.IsNullOrEmpty(m.ComponentId))cm.Items.Add(mk("Make Component",()=>Workspace.MakeComponentSelected()));
   else cm.Items.Add(mk("Make Unique (Detach Component)",()=>Workspace.MakeUniqueSelected()));
   if(Workspace.Face>=0&&Workspace.Face<m.Faces.Count)cm.Items.Add(mk("Separate Selected Face into Group",()=>Workspace.SeparateOrCreateObject()));
   cm.Items.Add(new Separator());
   cm.Items.Add(mk("Exact 3D Transform…",TransformExactDialog));
   cm.Items.Add(mk("Drop to Ground (Z = 0)",()=>Workspace.DropToGround()));
   cm.Items.Add(mk("Center at Origin",()=>Workspace.CenterAtOrigin()));
   cm.Items.Add(mk("Mirror X",()=>Workspace.MirrorAxis("X")));
   cm.Items.Add(mk("Mirror Y",()=>Workspace.MirrorAxis("Y")));
   cm.Items.Add(mk("Mirror Z",()=>Workspace.MirrorAxis("Z")));
   cm.Items.Add(new Separator());
   cm.Items.Add(mk("Duplicate",()=>Workspace.Duplicate()));
   cm.Items.Add(mk("Copy",()=>Workspace.CopySelection()));
   if(Workspace.CanPaste)cm.Items.Add(mk("Paste",()=>Workspace.PasteClipboard()));
   if(Workspace.Face>=0&&Workspace.Face<m.Faces.Count)cm.Items.Add(mk("Hide Selected Face",()=>Workspace.ToggleVisibilitySelected(false)));
   if(m.HiddenFaces.Count>0)cm.Items.Add(mk("Show Hidden Faces ("+m.HiddenFaces.Count+")",()=>Workspace.ShowHiddenFacesSelected()));
   cm.Items.Add(mk(m.Visible?"Hide Whole Object":"Show Whole Object",()=>Workspace.ToggleVisibilitySelected(true)));
   cm.Items.Add(mk(m.Locked?"Unlock Object":"Lock Object",()=>Workspace.ToggleLockSelected()));
   cm.Items.Add(new Separator());
   cm.Items.Add(mk("Delete",()=>Workspace.Delete()));
  }else{
   if(Workspace.CanPaste)cm.Items.Add(mk("Paste",()=>Workspace.PasteClipboard()));
   if(Document.Items.Any(it=>!it.Visible||it.HiddenFaces.Count>0))cm.Items.Add(mk("Show All Hidden",()=>Workspace.ShowAllObjects()));
   cm.Items.Add(mk("Zoom Extents",()=>Workspace.Fit()));
   cm.Items.Add(mk("+ New Empty Group",()=>Workspace.SeparateOrCreateObject()));
   if(!string.IsNullOrEmpty(Document.ActiveGroupId))cm.Items.Add(mk("Exit Active Group (Root)",()=>{Document.ActiveGroupId="";Document.Notify();Workspace.Report("Exited Group (drawing at Root).");}));
  }
 }
 void BuildInspector(){
  DockPanel inspector=new DockPanel();inspectorPanel.Child=inspector;DockPanel caption=new DockPanel{Background=Brush(225,231,236),Margin=new Thickness(0)};DockPanel.SetDock(caption,Dock.Top);inspector.Children.Add(caption);caption.Children.Add(new TextBlock{Text="DEFAULT TRAY",FontSize=10,FontWeight=FontWeights.SemiBold,Margin=new Thickness(11,9,0,9)});Button close=new Button{Content="×",Width=28,Padding=new Thickness(0),BorderThickness=new Thickness(0),Background=Brushes.Transparent,Focusable=false,HorizontalAlignment=HorizontalAlignment.Right};close.Click+=(s,e)=>ToggleInspector();caption.Children.Add(close);ScrollViewer scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};inspector.Children.Add(scroll);StackPanel panels=new StackPanel();scroll.Content=panels;
  StackPanel outliner=ContentPanel(CreateSection(panels,"Outliner",true));summary.Foreground=Muted;summary.FontSize=11;summary.Margin=new Thickness(0,0,0,6);outliner.Children.Add(summary);DockPanel grpBar=new DockPanel{Margin=new Thickness(0,0,0,5)};grpBar.Children.Add(new TextBlock{Text="Active Group:",FontSize=10,Foreground=Muted,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,5,0)});activeGroupDrop.FontSize=10;activeGroupDrop.Padding=new Thickness(4,2,4,2);activeGroupDrop.ToolTip="New shapes you draw or add go inside the active Group";activeGroupDrop.SelectionChanged+=(s,e)=>{if(!updating){var item=activeGroupDrop.SelectedItem as ComboBoxItem;Document.ActiveGroupId=(item!=null&&item.Tag is string)?(string)item.Tag:"";Workspace.Report(string.IsNullOrEmpty(Document.ActiveGroupId)?"Exited Group (drawing at Root).":"Active Group: "+item.Content);}};grpBar.Children.Add(activeGroupDrop);outliner.Children.Add(grpBar);DockPanel filterBar=new DockPanel{Margin=new Thickness(0,0,0,5)};filterBar.Children.Add(new TextBlock{Text="Filter:",FontSize=10,Foreground=Muted,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0)});outlinerFilter.FontSize=11;outlinerFilter.Padding=new Thickness(4,2,4,2);outlinerFilter.ToolTip="Filter Outliner by object name, group, or layer";outlinerFilter.TextChanged+=(s,e)=>{if(!updating)UpdateInspector();};filterBar.Children.Add(outlinerFilter);outliner.Children.Add(filterBar);objects.Height=154;objects.FontSize=11;objects.BorderBrush=Brush(211,218,224);objects.Background=Brushes.White;VirtualizingPanel.SetIsVirtualizing(objects,true);VirtualizingPanel.SetVirtualizationMode(objects,VirtualizationMode.Recycling);ScrollViewer.SetCanContentScroll(objects,true);AutomationProperties.SetName(objects,"Outliner");objects.SelectionChanged+=(s,e)=>{if(!updating){OutlinerRow orow=objects.SelectedItem as OutlinerRow;FrameworkElement fe=objects.SelectedItem as FrameworkElement;int idx=orow!=null?orow.Index:(fe!=null&&fe.Tag is int?(int)fe.Tag:-1);if(idx!=Workspace.Selected)Workspace.Select(idx,-1);}};objects.PreviewMouseRightButtonDown+=(s,e)=>{DependencyObject dep=e.OriginalSource as DependencyObject;while(dep!=null&&!(dep is ListBoxItem))dep=VisualTreeHelper.GetParent(dep);ListBoxItem item=dep as ListBoxItem;if(item!=null){OutlinerRow orow=(item.DataContext as OutlinerRow)??(item.Content as OutlinerRow);FrameworkElement fe=item.Content as FrameworkElement;int idx=orow!=null?orow.Index:(fe!=null&&fe.Tag is int?(int)fe.Tag:objects.ItemContainerGenerator.IndexFromContainer(item));if(idx>=0&&idx<Document.Items.Count){objects.SelectedItem=orow??item.Content;Workspace.Select(idx,-1);}}};objects.ContextMenu=new ContextMenu();objects.ContextMenuOpening+=(s,e)=>PopulateObjectContextMenu(objects.ContextMenu);Workspace.ContextMenuRequested+=()=>{ContextMenu cm=new ContextMenu();PopulateObjectContextMenu(cm);if(cm.Items.Count>0){cm.PlacementTarget=Workspace;cm.IsOpen=true;}};outliner.Children.Add(objects);WrapPanel objectActions=new WrapPanel{Margin=new Thickness(0,5,0,0)};outliner.Children.Add(objectActions);foreach(string id in new[]{"copy","paste","duplicate","booleanSubtract","booleanUnion","merge","hide","delete"})objectActions.Children.Add(IconButton(Find(id)));Button newSepBtn=new Button{Content="+ New Group",Padding=new Thickness(7,3,7,3),Margin=new Thickness(4,2,0,0),FontSize=11,Focusable=false,ToolTip="Create a new Group and move selected shape(s) inside it (or separate selected face)"};newSepBtn.Click+=(s,e)=>Run(()=>Workspace.SeparateOrCreateObject());objectActions.Children.Add(newSepBtn);Button addToGrpBtn=new Button{Content="Add to Group",Padding=new Thickness(7,3,7,3),Margin=new Thickness(4,2,0,0),FontSize=11,Focusable=false,ToolTip="Move selected shape(s) into the currently Active Group"};addToGrpBtn.Click+=(s,e)=>Run(()=>Workspace.MoveSelectedToActiveGroup());objectActions.Children.Add(addToGrpBtn);Button showAllBtn=new Button{Content="Show All",Padding=new Thickness(7,3,7,3),Margin=new Thickness(4,2,0,0),FontSize=11,Focusable=false,ToolTip="Reveal all hidden objects"};showAllBtn.Click+=(s,e)=>Run(()=>Workspace.ShowAllObjects());objectActions.Children.Add(showAllBtn);
  StackPanel entity=ContentPanel(CreateSection(panels,"Entity Info",true));
  entity.Children.Add(new TextBlock{Text="Object Name",Foreground=Muted,Margin=new Thickness(0,0,0,4)});
  name.ToolTip="Object name (press Enter or click away to rename)";
  Action commitObjName=()=>{if(!updating&&Workspace.Selected>=0&&Workspace.Selected<Document.Items.Count&&Document.Items[Workspace.Selected].Name!=name.Text){Document.Checkpoint();Document.Items[Workspace.Selected].Name=name.Text;Document.Notify();}};
  name.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){commitObjName();Workspace.Focus();e.Handled=true;}};
  name.LostFocus+=(s,e)=>commitObjName();
  entity.Children.Add(name);
  entity.Children.Add(new TextBlock{Text="Selected Face",Foreground=Muted,Margin=new Thickness(0,8,0,4)});
  facePicker.ToolTip="Pick a specific face on the selected object to highlight it in 3D";
  facePicker.SelectionChanged+=(s,e)=>{if(!updating&&Workspace.Selected>=0){var item=facePicker.SelectedItem as ComboBoxItem;int fIdx=item!=null&&item.Tag is int?(int)item.Tag:-1;Workspace.Select(Workspace.Selected,fIdx);}};
  entity.Children.Add(facePicker);
  entity.Children.Add(new TextBlock{Text="Face Name",Foreground=Muted,Margin=new Thickness(0,8,0,4)});
  faceName.ToolTip="Custom name for the selected face (press Enter or click away)";
  Action commitFaceName=()=>{if(!updating&&Workspace.Selected>=0&&Workspace.Selected<Document.Items.Count&&Workspace.Face>=0&&Workspace.Face<Document.Items[Workspace.Selected].Faces.Count){Model cm=Document.Items[Workspace.Selected];if(cm.GetFaceName(Workspace.Face)!=faceName.Text.Trim()){Document.Checkpoint();cm.SetFaceName(Workspace.Face,faceName.Text);Document.Notify();}}};
  faceName.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){commitFaceName();Workspace.Focus();e.Handled=true;}};
  faceName.LostFocus+=(s,e)=>commitFaceName();
  entity.Children.Add(faceName);
  entity.Children.Add(new TextBlock{Text="Layer",Foreground=Muted,Margin=new Thickness(0,8,0,4)});
  layerPicker.ToolTip="Assign object to a scene layer";
  layerPicker.SelectionChanged+=(s,e)=>{if(!updating&&Workspace.Selected>=0&&Workspace.Selected<Document.Items.Count&&layerPicker.SelectedItem!=null){string ln=(string)layerPicker.SelectedItem;if(Document.Items[Workspace.Selected].LayerName!=ln){Document.Checkpoint();Document.Items[Workspace.Selected].LayerName=ln;Document.Notify();}}};
  entity.Children.Add(layerPicker);
  lockBox.Click+=(s,e)=>{if(!updating&&Workspace.Selected>=0&&Workspace.Selected<Document.Items.Count){Document.Checkpoint();Document.Items[Workspace.Selected].Locked=(lockBox.IsChecked==true);Document.Notify();}};
  entity.Children.Add(lockBox);
  info.Foreground=Muted;info.Margin=new Thickness(0,8,0,0);info.FontSize=11;info.TextWrapping=TextWrapping.Wrap;entity.Children.Add(info);
  StackPanel materials=ContentPanel(CreateSection(panels,"Materials & Colors",true));
  WrapPanel lightButtons=new WrapPanel{Margin=new Thickness(0,0,0,5)};materials.Children.Add(lightButtons);
  Button warmLight=new Button{Content="+ Warm light",Padding=new Thickness(7,4,7,4),Margin=new Thickness(0,0,4,4),Focusable=false,ToolTip="Add an editable area light above the selected object; use Move to position it."};
  warmLight.Click+=(s,e)=>Run(()=>{Workspace.AddAreaLight("Emissive · Warm LED");ActivateWorkspaceTool("Move");});lightButtons.Children.Add(warmLight);
  Button coolLight=new Button{Content="+ Cool light",Padding=new Thickness(7,4,7,4),Margin=new Thickness(0,0,4,4),Focusable=false,ToolTip="Add an editable cool area light above the selected object; use Move to position it."};
  coolLight.Click+=(s,e)=>Run(()=>{Workspace.AddAreaLight("Emissive · Cool LED");ActivateWorkspaceTool("Move");});lightButtons.Children.Add(coolLight);
  foreach(string value in Surfaces.Names)finish.Items.Add(value);
  finish.SelectedIndex=0;finish.Padding=new Thickness(4);
  finish.SelectionChanged+=(s,e)=>{if(!updating&&finish.SelectedItem!=null){activeFinish=(string)finish.SelectedItem;activeColor=Surfaces.DefaultColor(activeFinish);}};
  ComboBox matCategory=new ComboBox{Margin=new Thickness(0,0,0,5),Padding=new Thickness(4)};
  foreach(string cat in new[]{"All Materials","Tile & Mosaic","Wood & Parquet","Marble & Stone","Brick & Concrete","Metals","Plastic","Glass & Water","Lighting & Paint"})matCategory.Items.Add(cat);
  // Generate a small category first; other thumbnails are created on demand.
  matCategory.SelectedIndex=1;
  materials.Children.Add(matCategory);
  materials.Children.Add(finish);
  WrapPanel matThumbs=new WrapPanel{Margin=new Thickness(0,6,0,4)};
  Action rebuildMatThumbs=()=>{
   matThumbs.Children.Clear();
   string cat=(string)matCategory.SelectedItem??"All Materials";
   IEnumerable<string> list=Surfaces.Names;
   if(cat=="Tile & Mosaic")list=Surfaces.Names.Where(n=>n.StartsWith("Tile"));
   else if(cat=="Wood & Parquet")list=Surfaces.Names.Where(n=>n.StartsWith("Wood"));
   else if(cat=="Marble & Stone")list=Surfaces.Names.Where(n=>n.StartsWith("Marble")||MaterialProfiles.Stone(n)||n=="Asphalt");
   else if(cat=="Brick & Concrete")list=Surfaces.Names.Where(n=>n.StartsWith("Brick")||n=="Concrete");
   else if(cat=="Metals")list=Surfaces.Names.Where(n=>MaterialProfiles.Metal(n));
   else if(cat=="Plastic")list=Surfaces.Names.Where(n=>MaterialProfiles.Plastic(n));
   else if(cat=="Glass & Water")list=Surfaces.Names.Where(n=>MaterialProfiles.Transparent(n));
   else if(cat=="Lighting & Paint")list=Surfaces.Names.Where(n=>MaterialProfiles.Emissive(n)||n=="Grass"||n=="Paint");
   foreach(string matName in list){
    string mn=matName;
    Color mc=Surfaces.DefaultColor(mn);
    Brush tb=Surfaces.Textured(mn)?(Brush)new ImageBrush(Surfaces.Texture(mn,mc,96)){Stretch=Stretch.UniformToFill}:new SolidColorBrush(mc);
    StackPanel card=new StackPanel{Width=78};
    card.Children.Add(new Border{Width=74,Height=56,Background=tb,BorderBrush=Brush(150,160,170),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(2)});
    string shortLbl=mn.Replace("Tile · ","").Replace("Wood · ","").Replace("Marble · ","").Replace("Brick · ","");
    card.Children.Add(new TextBlock{Text=shortLbl,FontSize=10,TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,MaxHeight=28,Foreground=Ink,Margin=new Thickness(0,2,0,0)});
    Button thumb=new Button{Width=82,Margin=new Thickness(2),Padding=new Thickness(2),Background=Brushes.White,BorderBrush=Brush(205,212,218),Focusable=false,ToolTip=mn+" (Click to paint or apply)",Content=card};
    thumb.Click+=(s,e)=>{
     finish.SelectedItem=mn;activeFinish=mn;activeColor=mc;
     if(Workspace.Tool=="Paint"||Workspace.Selected<0){
      ActivateWorkspaceTool("Paint");
      Workspace.Report("Paint Bucket ("+mn+"): Click any face to apply, or Ctrl+Click for whole object.");
     }else{
      Run(()=>ApplyFinish(false));
     }
    };
    matThumbs.Children.Add(thumb);
   }
  };
  matCategory.SelectionChanged+=(s,e)=>rebuildMatThumbs();
  rebuildMatThumbs();
  materials.Children.Add(matThumbs);
  Color[] palette={
   Color.FromRgb(245,245,242),Color.FromRgb(225,221,207),Color.FromRgb(185,190,194),Color.FromRgb(115,122,128),Color.FromRgb(58,62,68),Color.FromRgb(28,30,34),
   Color.FromRgb(215,178,132),Color.FromRgb(176,118,65),Color.FromRgb(124,78,42),Color.FromRgb(179,111,90),Color.FromRgb(158,66,54),Color.FromRgb(218,176,68),
   Color.FromRgb(228,196,102),Color.FromRgb(166,192,130),Color.FromRgb(128,158,126),Color.FromRgb(74,126,64),Color.FromRgb(64,135,151),Color.FromRgb(42,96,138),
   Color.FromRgb(122,174,212),Color.FromRgb(164,207,215),Color.FromRgb(138,118,168),Color.FromRgb(198,134,158),Color.FromRgb(255,240,195),Color.FromRgb(184,115,51)
  };
  WrapPanel swatches=new WrapPanel{Margin=new Thickness(0,4,0,5)};materials.Children.Add(swatches);
  foreach(Color value in palette){
   Color color=value;
   Button swatch=new Button{Width=24,Height=22,Margin=new Thickness(2),Padding=new Thickness(0),Background=new SolidColorBrush(color),BorderBrush=Brush(170,180,188),Focusable=false,ToolTip="#"+color.R.ToString("X2")+color.G.ToString("X2")+color.B.ToString("X2")};
   swatch.Click+=(s,e)=>{
    activeColor=color;
    if(Workspace.Tool=="Paint"||Workspace.Selected<0){
     ActivateWorkspaceTool("Paint");
     Workspace.Report("Paint Bucket ("+activeFinish+" · Custom Color): Click any face to paint.");
    }else{
     ApplyColorToSelection(color,false);
    }
   };
   swatches.Children.Add(swatch);
  }
  WrapPanel matButtons=new WrapPanel{Margin=new Thickness(0,4,0,4)};materials.Children.Add(matButtons);
  Button apply=new Button{Content="Apply",Padding=new Thickness(7,4,7,4),Margin=new Thickness(0,0,4,4),Focusable=false,ToolTip="Apply to selected face (or whole object if whole object is selected)"};apply.Click+=(s,e)=>Run(()=>ApplyFinish(false));matButtons.Children.Add(apply);
  Button applyWhole=new Button{Content="Whole Object",Padding=new Thickness(7,4,7,4),Margin=new Thickness(0,0,4,4),Focusable=false,ToolTip="Apply material & color to entire component"};applyWhole.Click+=(s,e)=>Run(()=>ApplyFinish(true));matButtons.Children.Add(applyWhole);
  Button customCol=new Button{Content="Color…",Padding=new Thickness(7,4,7,4),Margin=new Thickness(0,0,4,4),Focusable=false};customCol.Click+=(s,e)=>PickCustomColor();matButtons.Children.Add(customCol);
  Button loadTex=new Button{Content="Load Image…",Padding=new Thickness(7,4,7,4),Margin=new Thickness(0,0,4,4),Focusable=false,ToolTip="Load a real JPG/PNG texture image"};
  loadTex.Click+=(s,e)=>{
   Microsoft.Win32.OpenFileDialog od=new Microsoft.Win32.OpenFileDialog{Filter="Images|*.png;*.jpg;*.jpeg;*.bmp"};
   if(od.ShowDialog(this)==true){
    string texKey=Surfaces.RegisterCustomTexture(od.FileName);
    if(!finish.Items.Contains(texKey))finish.Items.Add(texKey);
    finish.SelectedItem=texKey;activeFinish=texKey;activeColor=Colors.White;
    if(Workspace.Tool=="Paint"||Workspace.Selected<0){
     ActivateWorkspaceTool("Paint");
     Workspace.Report("Paint Bucket ("+texKey+"): Click any face to apply.");
    }else{
     Run(()=>ApplyFinish(false));
    }
   }
  };
  matButtons.Children.Add(loadTex);
  texScaleLabel.Foreground=Muted;
  texScale.ToolTip="Pattern repeat size in model units. Square tile patterns contain 4 tiles across each repeat; smaller values create more repetitions.";
  materials.Children.Add(texScaleLabel);
  texScale.ValueChanged+=(s,e)=>{
   if(updating||Workspace.Selected<0||Workspace.Selected>=Document.Items.Count)return;
   Document.Items[Workspace.Selected].TextureSize=texScale.Value;
   texScaleLabel.Text="Pattern Repeat · "+texScale.Value.ToString("0.##",CultureInfo.InvariantCulture)+" u";
   Document.Dirty=true;
   Workspace.Rebuild();
  };
  materials.Children.Add(texScale);
  DockPanel uvRow=new DockPanel{Margin=new Thickness(0,6,0,2)};
  uvRow.Children.Add(new TextBlock{Text="UV Mode:",FontSize=11,Foreground=Muted,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0)});
  Button uvEditBtn=new Button{Content="2D UV…",Padding=new Thickness(6,2,6,2),FontSize=11,Focusable=false,ToolTip="Open interactive 2D UV Mapping Editor"};
  DockPanel.SetDock(uvEditBtn,Dock.Right);
  uvEditBtn.Click+=(s,e)=>Run(OpenUvEditorDialog);
  uvRow.Children.Add(uvEditBtn);
  ComboBox uvModeDrop=new ComboBox{FontSize=11,Padding=new Thickness(3,2,3,2),Margin=new Thickness(0,0,6,0)};
  foreach(string um in UvMappingEngine.ModeNames)uvModeDrop.Items.Add(um);
  uvModeDrop.SelectedIndex=0;
  uvModeDrop.SelectionChanged+=(s,e)=>{
   if(updating||Workspace.Selected<0||Workspace.Selected>=Document.Items.Count||uvModeDrop.SelectedIndex<0)return;
   Document.RecordUndoStep("Set UV Mode");
   Document.Items[Workspace.Selected].UvMode=(UvMappingMode)uvModeDrop.SelectedIndex;
   Document.Items[Workspace.Selected].TouchMaterial();
   Document.Notify();
  };
  uvRow.Children.Add(uvModeDrop);
  materials.Children.Add(uvRow);
  StackPanel transform=ContentPanel(CreateSection(panels,"Transform",false));StackPanel rotation=new StackPanel{Orientation=Orientation.Horizontal};transform.Children.Add(rotation);foreach(string value in new[]{"X","Y","Z"})axis.Items.Add(value);axis.SelectedItem="Z";axis.Width=48;rotation.Children.Add(axis);angle.Width=72;angle.Margin=new Thickness(6,0,0,0);rotation.Children.Add(angle);Button rotate=new Button{Content="Rotate",Margin=new Thickness(6,0,0,0),Focusable=false};rotate.Click+=(s,e)=>Run(()=>Workspace.Rotate(Geometry.Parse(angle.Text),(string)axis.SelectedItem));rotation.Children.Add(rotate);StackPanel scaleRow=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,8,0,0)};transform.Children.Add(scaleRow);scale.Width=80;scaleRow.Children.Add(scale);Button scaleButton=new Button{Content="Scale",Margin=new Thickness(6,0,0,0),Focusable=false};scaleButton.Click+=(s,e)=>Run(()=>Workspace.ScaleObject(Geometry.Parse(scale.Text)));scaleRow.Children.Add(scaleButton);Button opening=new Button{Content="Rectangular opening…",Margin=new Thickness(0,9,0,0),Focusable=false};opening.Click+=(s,e)=>Run(Opening);transform.Children.Add(opening);
  StackPanel settings=ContentPanel(CreateSection(panels,"Model Settings",false));CheckBox snap=new CheckBox{Content="Object snapping",IsChecked=Workspace.Snap,Margin=new Thickness(0,4,0,7)};snap.Click+=(s,e)=>{Workspace.SetSnapping(snap.IsChecked==true);};settings.Children.Add(snap);Workspace.AddSnapSettings(settings);settings.Children.Add(new TextBlock{Text="Project units",Foreground=Muted,Margin=new Thickness(0,9,0,4)});ComboBox projectUnits=new ComboBox();foreach(string u in new[]{"mm","cm","m","in","ft"})projectUnits.Items.Add(u);projectUnits.SelectedItem=Document.Unit;projectUnits.SelectionChanged+=(s,e)=>{if(!updating&&projectUnits.SelectedItem!=null){Document.SetUnit((string)projectUnits.SelectedItem);documentState.Text=(filePath==null?"Untitled":Path.GetFileName(filePath))+" · "+Document.Unit+(Document.Dirty?" · Modified":"");UpdateWorkspaceReadouts();}};settings.Children.Add(projectUnits);settings.Children.Add(new TextBlock{Text="Grid spacing · u",Foreground=Muted,Margin=new Thickness(0,9,0,4)});ComboBox spacing=new ComboBox();foreach(double step in new[]{.01,.1,1.0,10.0,100.0,1000.0})spacing.Items.Add(step);spacing.SelectedItem=Workspace.GridSize;spacing.SelectionChanged+=(s,e)=>{Workspace.GridSize=(double)spacing.SelectedItem;Workspace.Rebuild();Workspace.Focus();};settings.Children.Add(spacing);CheckBox gridSnap=new CheckBox{Content="Snap to grid",IsChecked=Workspace.GridSnap,Margin=new Thickness(0,8,0,5)};gridSnap.Click+=(s,e)=>{Workspace.GridSnap=gridSnap.IsChecked==true;Workspace.Focus();};settings.Children.Add(gridSnap);settings.Children.Add(new TextBlock{Text="Edge width · pixels",Foreground=Muted,Margin=new Thickness(0,9,0,4)});ComboBox edgeWidth=new ComboBox();foreach(double value in new[]{.5,.75,1.0,1.25,1.5,2.0})edgeWidth.Items.Add(value);edgeWidth.SelectedItem=Workspace.LineWidth;edgeWidth.SelectionChanged+=(s,e)=>{Workspace.SetEdgeWidth((double)edgeWidth.SelectedItem);Workspace.Focus();};settings.Children.Add(edgeWidth);settings.Children.Add(new TextBlock{Text="Wheel zoom per notch",Foreground=Muted,Margin=new Thickness(0,9,0,4)});ComboBox zoomSpeed=new ComboBox();foreach(double value in new[]{1.1,1.22,1.4})zoomSpeed.Items.Add(value);zoomSpeed.SelectedItem=Workspace.ZoomFactor;zoomSpeed.SelectionChanged+=(s,e)=>{Workspace.ZoomFactor=(double)zoomSpeed.SelectedItem;Workspace.Focus();};settings.Children.Add(zoomSpeed);documentState.Foreground=Muted;documentState.Margin=new Thickness(1,8,1,0);documentState.Text="Untitled · "+Document.Unit;settings.Children.Add(documentState);
 }

 void RegisterCommands(){
  Add("new","New","New","Create a new model",Key.N,ModifierKeys.Control,New);Add("open","Open…","Open","Open a model or CAD file",Key.O,ModifierKeys.Control,Open);Add("save","Save","Save","Save the model",Key.S,ModifierKeys.Control,Save);Add("saveAs","Save As…","Save","Save a copy with a new name",Key.S,ModifierKeys.Control|ModifierKeys.Shift,()=>{string previous=filePath;filePath=null;Save();if(filePath==null)filePath=previous;});
  Add("undo","Undo","Undo","Undo the last change",Key.Z,ModifierKeys.Control,Document.Undo);Add("redo","Redo","Redo","Redo the last change",Key.Y,ModifierKeys.Control,Document.Redo);Add("exportCad","Export CAD Lines…","Export","Export DXF lines, projections or a section",Key.None,0,Export);Add("exportMesh","Export 3D Model…","Mesh","Export a mesh with materials as DAE or OBJ",Key.None,0,ExportMesh);Add("render","Render…","Render","Render an image with materials, lighting and shadows",Key.F12,0,Render);
  Add("selectAll","Select All","Select","Select every visible object",Key.A,ModifierKeys.Control,Workspace.SelectAll);Add("clearSelection","Deselect All","Select","Clear selection",Key.None,0,Workspace.ClearSelection);AddTool("Select","Select","Select an edge, face or object",Key.Space);AddTool("Erase","Eraser","Erase the object under the pointer",Key.E);AddTool("Line","Line","Draw 3D edges and closed planar faces",Key.L);AddTool("Freehand","Freehand","Draw continuous freehand curves or closed faces",Key.None);AddTool("Rectangle","Rectangle","Draw a rectangle on a plane or existing face",Key.R);AddTool("Circle","Circle","Draw a circular face",Key.C);AddTool("Merge","Merge Tool","Pick overlapping or touching shapes to merge",Key.None);Add("merge","Merge Shapes","Merge","Merge selected overlapping shapes or touching solids into one single shape",Key.U,ModifierKeys.Control,Workspace.MergeShapes);AddTool("PushPull","Push/Pull","Extrude a face or adjust its depth",Key.P);AddTool("Move","Move","Move an object; Ctrl toggles Copy",Key.M);AddTool("Rotate","Rotate","Rotate an object around an axis",Key.Q);AddTool("Scale","Scale","Scale an object interactively",Key.S);AddTool("VertexEdit","Vertex Move","Interactively drag or lift any vertex point in 3D while keeping solids closed",Key.V);AddTool("Offset","Offset","Inset a convex face on a closed solid",Key.F);AddTool("Paint","Paint Bucket","Apply the current material to an object",Key.B);AddTool("Measure","Tape Measure","Measure a distance between two 3D points",Key.T);AddTool("Orbit","Orbit","Orbit the model",Key.O);AddTool("Pan","Pan","Pan the view",Key.H);AddTool("Zoom","Zoom","Zoom the view",Key.Z);
  Add("closePath","Close Line Path","Line","Close the current planar Line path as a separate face",Key.None,0,Workspace.CloseLine,()=>Workspace.Tool=="Line"&&Workspace.Draft.Count>=3);Add("fit","Zoom Extents","Fit","Fit all visible objects",Key.Z,ModifierKeys.Shift,Workspace.Fit);
  foreach(string value in new[]{"Perspective","Iso","Top","Front","Right"}){string view=value;Add(view,view,view,"Change the camera orientation",Key.None,0,()=>Workspace.SetView(view));}
  Add("sketch","Shaded with Edges","Sketch","Show shaded faces, thin edges and construction grid",Key.None,0,()=>{Workspace.Wireframe=false;Workspace.SetStyle(false);});Add("studio","Studio Shading","Studio","Preview materials in studio lighting",Key.None,0,()=>{Workspace.Wireframe=false;Workspace.SetStyle(true);});Add("gpuLive","GPU Realistic Live","Render","Real-time Direct3D 11 GPU PBR shading with shadows, SSAO and reflections in the modeling workspace",Key.G,ModifierKeys.Shift,()=>Workspace.SetGpuLive(!Workspace.GpuLive));Add("xray","X-Ray","Mesh","Show edges through faces",Key.K,0,()=>{Workspace.Wireframe=!Workspace.Wireframe;Workspace.Rebuild();});
  foreach(string value in new[]{"XY","XZ","YZ"}){string drawingPlane=value;Add("plane"+value,value+" Plane","Axes","Drawing plane "+value,Key.None,0,()=>{Workspace.SetPlane(drawingPlane);updating=true;plane.SelectedItem=drawingPlane;updating=false;});}
  Add("facePlane","Align to Face","FacePlane","Align the drawing plane to the selected face",Key.None,0,Workspace.UseFacePlane);Add("level","Plane Elevation…","Axes","Set the XY drawing plane elevation",Key.None,0,ChooseLevel);
  Add("axisX","Lock Red Axis","Axes","Lock direction to X",Key.None,0,()=>Workspace.SetAxis("X"));Add("axisY","Lock Green Axis","Axes","Lock direction to Y",Key.None,0,()=>Workspace.SetAxis("Y"));Add("axisZ","Lock Blue Axis","Axes","Lock direction to Z",Key.None,0,()=>Workspace.SetAxis("Z"));Add("axisFree","Release Axis","Axes","Release the axis constraint",Key.None,0,Workspace.ReleaseAxis);
  Add("copy","Copy","Copy","Copy selected faces, edges, or objects",Key.C,ModifierKeys.Control,Workspace.CopySelection,()=>Workspace.CanCopy);Add("paste","Paste","Paste","Paste copied faces, edges, or objects",Key.V,ModifierKeys.Control,Workspace.PasteClipboard,()=>Workspace.CanPaste);Add("duplicate","Duplicate","Copy","Duplicate the selected face or object",Key.D,ModifierKeys.Control,Workspace.Duplicate,()=>Workspace.Selected>=0||Workspace.SelectionCount>0);Add("delete","Delete","Erase","Delete selected edges, faces or objects",Key.Delete,0,Workspace.Delete,()=>Workspace.Selected>=0);Add("hide","Hide / Show","Hide","Show or hide an object",Key.None,0,ToggleVisibility,()=>Workspace.Selected>=0);
  Add("toggleInspector","Default Tray","Settings","Show or hide the inspector tray",Key.None,0,ToggleInspector);Add("search","Search Commands…","Search","Find a tool or command",Key.F3,0,ShowCommandSearch);Add("shortcuts","Keyboard Shortcuts…","Settings","Customize keyboard shortcuts",Key.None,0,ShowShortcuts);Add("demo","Architectural Example","Mesh","Open the architectural example",Key.None,0,Demo);Add("help","Modeling Guide","Help","Guide to tools, dimensions and axes",Key.F1,0,ShowGuide);Add("about","About SANAD CAD","Help","Version information and supported features",Key.None,0,ShowAbout);Add("exit","Exit","Help","Close the application",Key.F4,ModifierKeys.Alt,Close);RegisterProCommands();
 }
 void Add(string id,string title,string icon,string description,Key key,ModifierKeys modifiers,Action action,Func<bool> enabled=null){commands.Add(new EditorCommand{Id=id,Title=title,Icon=icon,Description=description,Key=key,Modifiers=modifiers,DefaultKey=key,DefaultModifiers=modifiers,Action=action,Enabled=enabled});}
 void AddTool(string id,string title,string description,Key key){Add(id,title,id,description,key,0,()=>ActivateWorkspaceTool(id));Find(id).Tool=id;}
 EditorCommand Find(string id){return commands.First(c=>c.Id==id);}
 public void ExecuteCommand(string id){Execute(Find(id));}
 void Execute(EditorCommand command){if(command.Enabled!=null&&!command.Enabled())return;measurementBuffer="";Run(command.Action);Workspace.Focus();UpdateWorkspaceReadouts();}
 void ActivateWorkspaceTool(string tool){measurementBuffer="";Workspace.SetTool(tool);toolText.Text=tool=="Scale"?Workspace.ScaleModeTitle:(commands.FirstOrDefault(c=>c.Tool==tool)==null?tool:commands.First(c=>c.Tool==tool).Title);foreach(var group in toolToggles)foreach(ToggleButton button in group.Value)button.IsChecked=group.Key==tool;UpdateWorkspaceReadouts();}
 void UpdateWorkspaceReadouts(){if(Workspace==null)return;measurementTitle.Text=Workspace.MeasurementLabel;if(!dimensions.IsKeyboardFocusWithin)dimensions.Text=measurementBuffer.Length>0?measurementBuffer:Workspace.MeasurementValue;Point3D p=Workspace.WorldCursor;coordinates.Text="X "+p.X.ToString("0.#",CultureInfo.InvariantCulture)+"  Y "+p.Y.ToString("0.#",CultureInfo.InvariantCulture)+"  Z "+p.Z.ToString("0.#",CultureInfo.InvariantCulture);updating=true;plane.SelectedItem=Workspace.Plane=="Face"?null:Workspace.Plane;updating=false;axisState.Text=Workspace.AxisConstraint.Length>0?Workspace.AxisConstraint+" locked":Workspace.Plane;foreach(var pair in axisToggles)pair.Value.IsChecked=Workspace.AxisConstraint==pair.Key;}
 bool EditingText(){DependencyObject element=Keyboard.FocusedElement as DependencyObject;while(element!=null){if(element is TextBoxBase||element is ComboBox||element is PasswordBox||element is MenuItem||element is MenuBase)return true;if(element is Visual||element is System.Windows.Media.Media3D.Visual3D)element=VisualTreeHelper.GetParent(element);else break;}return false;}
 public bool ExecuteShortcut(Key key,ModifierKeys modifiers){EditorCommand command=commands.FirstOrDefault(c=>c.Key!=Key.None&&c.Key==key&&c.Modifiers==modifiers);if(command==null)return false;Execute(command);return true;}
 void EditorKeyDown(object sender,KeyEventArgs e){if(EditingText())return;Key key=e.Key==Key.System?e.SystemKey:e.Key;ModifierKeys modifiers=Keyboard.Modifiers;
  if(key==Key.LeftCtrl||key==Key.RightCtrl){controlAlone=true;return;}if((modifiers&ModifierKeys.Control)!=0)controlAlone=false;
  if(key==Key.LeftShift||key==Key.RightShift){Workspace.HoldInference(true);return;}
  if(modifiers==ModifierKeys.None){if(key==Key.Right||key==Key.Left||key==Key.Up){Workspace.SetAxis(key==Key.Right?"X":key==Key.Left?"Y":"Z");e.Handled=true;return;}if(key==Key.Down){Workspace.ReleaseAxis();e.Handled=true;return;}if(key==Key.Escape){measurementBuffer="";Workspace.Cancel();if(Workspace.Tool=="Select")Workspace.ClearSelection();Workspace.Report("Current operation canceled.");e.Handled=true;return;}if(key==Key.Enter){if(measurementBuffer.Length>0)CommitMeasurements();else Run(()=>Workspace.FinishPath(false));e.Handled=true;return;}if(key==Key.Back){if(measurementBuffer.Length>0)measurementBuffer=measurementBuffer.Substring(0,measurementBuffer.Length-1);else Workspace.RemoveLastPoint();UpdateWorkspaceReadouts();e.Handled=true;return;}}
  if(ExecuteShortcut(key,modifiers))e.Handled=true;
 }
 void EditorKeyUp(object sender,KeyEventArgs e){if(e.Key==Key.LeftShift||e.Key==Key.RightShift)Workspace.HoldInference(false);if((e.Key==Key.LeftCtrl||e.Key==Key.RightCtrl)&&controlAlone){controlAlone=false;Workspace.ToggleCopy();}}
 void EditorTextInput(object sender,TextCompositionEventArgs e){if(EditingText()||(Keyboard.Modifiers&(ModifierKeys.Control|ModifierKeys.Alt))!=0)return;string text=Workspace.NormalizeNumber(e.Text);if(text.Length>0&&text.All(c=>char.IsDigit(c)||".,-+ xX*/@#".Contains(c))){measurementBuffer+=text.Replace(" ","");Workspace.PreviewInput(measurementBuffer);UpdateWorkspaceReadouts();e.Handled=true;}}
 void CommitMeasurements(){Run(()=>{if(Workspace.Numeric(measurementBuffer)){measurementBuffer="";Workspace.PreviewInput("");dimensions.Text="";Workspace.Focus();}else Workspace.Report("Begin the operation, then enter dimensions appropriate to the active tool.");});UpdateWorkspaceReadouts();}
 void ToggleInspector(){if(body==null)return;bool show=inspectorPanel.Visibility!=Visibility.Visible;inspectorPanel.Visibility=show?Visibility.Visible:Visibility.Collapsed;body.ColumnDefinitions[3].Width=new GridLength(show?268:0);body.ColumnDefinitions[2].Width=new GridLength(show?5:0);}
 void ApplyColorToSelection(Color c,bool forceWholeObject){
  if(Workspace.Selected<0||Workspace.Selected>=Document.Items.Count)return;
  Document.Checkpoint();
  var faceSels=Workspace.Selection.Where(s=>s.Face>=0&&s.Model!=null).ToList();
  if(!forceWholeObject&&faceSels.Count>0&&!Workspace.Selection.Any(s=>s.IsObject)){
   foreach(var s in faceSels)s.Model.SetFaceColor(s.Face,c);
   Workspace.Report("Color applied to selected face(s).");
  }else if(!forceWholeObject&&Workspace.Face>=0&&Workspace.Face<Document.Items[Workspace.Selected].Faces.Count){
   Document.Items[Workspace.Selected].SetFaceColor(Workspace.Face,c);
   Workspace.Report("Color applied to face "+Workspace.Face+".");
  }else{
   Model m=Document.Items[Workspace.Selected];
   m.Color=c;
   m.FaceColors.Clear();
   Workspace.Report("Color applied to whole object.");
  }
  Document.Notify();
 }
 void PaintObject(int index,int face,bool wholeObject){
  if(index<0||index>=Document.Items.Count)return;
  Document.Checkpoint();
  Model m=Document.Items[index];
  CalibrateTextureScale(m);
  if(!wholeObject&&face>=0&&face<m.Faces.Count){
   m.SetFaceMaterial(face,activeFinish,activeColor);
   Workspace.Select(index,face);
   Workspace.Report("Painted face "+face+" ("+activeFinish+"). Ctrl+Click or Double-Click paints whole object.");
  }else{
   m.Finish=activeFinish;m.Color=activeColor;m.ClearFaceMaterials();
   Workspace.Select(index,-1);
   Workspace.Report("Painted whole object "+m.Name+" ("+activeFinish+").");
  }
  Document.Notify();
 }
 void PickCustomColor(){
  Color cur=Workspace.Selected>=0&&Workspace.Selected<Document.Items.Count?Document.Items[Workspace.Selected].Color:activeColor;
  Window dlg=new Window{Owner=this,Title="Custom Color Picker",Width=320,Height=250,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner};
  StackPanel root=new StackPanel{Margin=new Thickness(16)};dlg.Content=root;
  Border preview=new Border{Height=36,CornerRadius=new CornerRadius(4),BorderBrush=Brushes.Gray,BorderThickness=new Thickness(1),Background=new SolidColorBrush(cur),Margin=new Thickness(0,0,0,10)};
  root.Children.Add(preview);
  Slider sr=new Slider{Minimum=0,Maximum=255,Value=cur.R},sg=new Slider{Minimum=0,Maximum=255,Value=cur.G},sb=new Slider{Minimum=0,Maximum=255,Value=cur.B};
  Action sync=()=>{Color c=Color.FromRgb((byte)sr.Value,(byte)sg.Value,(byte)sb.Value);preview.Background=new SolidColorBrush(c);};
  foreach(var pair in new[]{Tuple.Create("Red",sr),Tuple.Create("Green",sg),Tuple.Create("Blue",sb)}){
   DockPanel row=new DockPanel{Margin=new Thickness(0,3,0,3)};
   TextBlock lbl=new TextBlock{Text=pair.Item1,Width=48};DockPanel.SetDock(lbl,Dock.Left);row.Children.Add(lbl);
   pair.Item2.ValueChanged+=(s,e)=>sync();row.Children.Add(pair.Item2);root.Children.Add(row);
  }
  Button ok=new Button{Content="Apply Color",IsDefault=true,HorizontalAlignment=HorizontalAlignment.Right,MinWidth=90,Margin=new Thickness(0,12,0,0)};
  ok.Click+=(s,e)=>{dlg.DialogResult=true;};root.Children.Add(ok);
  if(dlg.ShowDialog()==true){
   Color c=Color.FromRgb((byte)sr.Value,(byte)sg.Value,(byte)sb.Value);
   activeColor=c;
   ApplyColorToSelection(c,false);
  }
 }
 void BuildContextMenu(){ContextMenu context=new ContextMenu();Workspace.ContextMenu=context;foreach(string id in new[]{"Select","PushPull","Move","Rotate","Scale","Offset","facePlane","|","copy","paste","duplicate","repeatMove","linearArray","hide","delete","|","fit"}){if(id=="|"){context.Items.Add(new Separator());continue;}EditorCommand command=Find(id);MenuItem item=new MenuItem{Header=command.Title,Icon=new ToolIcon(command.Icon,18),InputGestureText=command.Shortcut,Tag=command};item.Click+=(s,e)=>Execute(command);context.Items.Add(item);}context.Opened+=(s,e)=>{foreach(object child in context.Items){MenuItem item=child as MenuItem;if(item==null)continue;EditorCommand command=item.Tag as EditorCommand;item.IsEnabled=command.Enabled==null||command.Enabled();}};}
 void ChooseLevel(){string value=AskValue("Construction Plane","XY plane elevation · u",Workspace.PlaneOrigin.Z.ToString("0.###",CultureInfo.InvariantCulture));if(value!=null)Workspace.SetLevel(Geometry.Parse(Workspace.NormalizeNumber(value)));}
 string AskValue(string title,string label,string initial){Window dialog=new Window{Owner=this,Title=title,Width=350,Height=180,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner};StackPanel panel=new StackPanel{Margin=new Thickness(18)};dialog.Content=panel;panel.Children.Add(new TextBlock{Text=label,Margin=new Thickness(0,0,0,9)});TextBox input=new TextBox{Text=initial};panel.Children.Add(input);Button apply=new Button{Content="Apply",IsDefault=true,Margin=new Thickness(0,12,0,0),HorizontalAlignment=HorizontalAlignment.Right,MinWidth=80};apply.Click+=(s,e)=>dialog.DialogResult=true;panel.Children.Add(apply);dialog.Loaded+=(s,e)=>{input.Focus();input.SelectAll();};return dialog.ShowDialog()==true?input.Text:null;}
 void ShowGuide(){MessageBox.Show(this,"Choose a tool from its icon or keyboard shortcut.\n\nL Line - R Rectangle - C Circle - P Push/Pull\nM Move - Q Rotate - S Scale - F Offset\nB Paint - E Eraser - T Measure\nO Orbit - H Pan - Z Zoom - Shift+Z Zoom Extents\n\nHover to highlight a face. Drag and release to apply Push/Pull, Move, Rotate, Scale or Offset. A short click starts click-move-click mode. Esc cancels a preview.\n\nType dimensions directly and press Enter: rectangle 10,6; Push/Pull 3; Move dx,dy,dz; Rotate angle; Scale factor.\n\nDraw a closed shape inside an existing planar face to divide it into selectable regions.\n\nRight arrow: X; left: Y; up: Z. Down releases the axis. Shift holds the inference direction.\n\nMiddle mouse orbits; Shift + middle mouse pans. The wheel zooms at the pointer.\nF3 searches commands. Window > Keyboard Shortcuts customizes keys.\n\nMesh exports: DAE/OBJ, STL/3MF. CAD lines: DXF. CNC toolpaths and general solid Booleans are not implemented.","Modeling Guide");}
}
}
