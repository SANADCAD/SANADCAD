using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Microsoft.Win32;

namespace CadSketch {
public class OutputWindow:Window {
 List<Model> models;CameraFrame camera,initialCamera;RenderWorld cachedWorld;
 GpuRenderViewport gpuView;
 Image raytraceOverlay=new Image{Stretch=Stretch.Uniform,Visibility=Visibility.Collapsed,IsHitTestVisible=false};
 ProgressBar progress=new ProgressBar{Height=5,Minimum=0,Maximum=100};
 TextBlock status=new TextBlock();
 ComboBox resolution=new ComboBox(),quality=new ComboBox(),lighting=new ComboBox(),groundStyle=new ComboBox(),analysisMode=new ComboBox();
 Slider exposure=new Slider{Minimum=.25,Maximum=2.5,Value=0.95},sunIntensity=new Slider{Minimum=0.0,Maximum=3.0,Value=1.15},ambientIntensity=new Slider{Minimum=0.1,Maximum=2.0,Value=0.65},softness=new Slider{Minimum=.2,Maximum=5,Value=1.5};
 Slider emissiveStrength=new Slider{Minimum=0,Maximum=4,Value=1,ToolTip="Controls emissive surfaces in the GPU renderer."};
 Slider reliefDepth=new Slider{Minimum=.25,Maximum=3,Value=1,ToolTip="Adjusts 3D material surface relief depth."};
 TextBox azimuth=new TextBox{Text="225"},elevation=new TextBox{Text="38"};
 CheckBox indirect=new CheckBox{Content="Indirect bounce lighting",IsChecked=true},denoise=new CheckBox{Content="Edge-aware denoise",IsChecked=true},floor=new CheckBox{Content="Ground & contact shadows",IsChecked=true},bloom=new CheckBox{Content="Atmospheric bloom & glow",IsChecked=true},autoRay=new CheckBox{Content="Auto Ultra refine on stop",IsChecked=false},transparent=new CheckBox{Content="Transparent background"},dof=new CheckBox{Content="Depth of field"};
 CheckBox relief3D=new CheckBox{Content="3D material relief",IsChecked=true,ToolTip="Enables surface normal relief and micro-texture depth on the GPU."};
 Button renderRayBtn,renderPathBtn,gpuSnapBtn,save,cancel,exportGifBtn;
 ToggleButton liveOrbitBtn,sunMotionBtn;
 CancellationTokenSource cancellation;
 BitmapSource bitmap;
 bool busy,updatingPreset,navigating,navPan,refreshPending,closing;
 static readonly int[] qualitySamples={16,48,128,256};
 Point navLast;
 DispatcherTimer animTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(16)};
 DispatcherTimer autoRefineTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(200)};
 DispatcherTimer navTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(16)};
 DispatcherTimer progressiveTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(35)};
 readonly HashSet<Key> heldKeys=new HashSet<Key>();
 double sunPhase=0;

 public OutputWindow(Window owner,IEnumerable<Model> source,CameraFrame frame){
  Owner=owner;models=source.Select(m=>m.Copy()).ToList();
  camera=new CameraFrame{Target=frame.Target,Yaw=frame.Yaw,Pitch=frame.Pitch,Width=frame.Width,FieldOfView=frame.FieldOfView,Perspective=frame.Perspective};
  initialCamera=new CameraFrame{Target=frame.Target,Yaw=frame.Yaw,Pitch=frame.Pitch,Width=frame.Width,FieldOfView=frame.FieldOfView,Perspective=frame.Perspective};
  gpuView=new GpuRenderViewport(models,true);
  string gpuName=gpuView.IsGpuAvailable?gpuView.EngineName:"CPU ray tracing";
  Title="CadSketch GPU 3D Render Studio · "+gpuName;
  Width=Math.Min(1280,SystemParameters.WorkArea.Width);Height=Math.Min(850,SystemParameters.WorkArea.Height);MinWidth=880;MinHeight=580;
  WindowStartupLocation=WindowStartupLocation.CenterOwner;
  Background=new SolidColorBrush(Color.FromRgb(27,34,43));Foreground=Brushes.White;
  DockPanel root=new DockPanel();Content=root;

  DockPanel header=new DockPanel{Margin=new Thickness(18,12,18,10)};DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
  StackPanel titleCol=new StackPanel();
  titleCol.Children.Add(new TextBlock{Text="3D RENDER PREVIEW",FontSize=20,FontWeight=FontWeights.SemiBold});
  titleCol.Children.Add(new TextBlock{Text="Display adapter: "+gpuName,FontSize=11,Foreground=new SolidColorBrush(Color.FromRgb(118,215,165))});
  header.Children.Add(titleCol);
  WrapPanel actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};header.Children.Add(actions);

  liveOrbitBtn=ToggleBtn(actions,"▶ Live 360° (GPU)");
  sunMotionBtn=ToggleBtn(actions,"☀ Sun Motion (GPU)");
  gpuSnapBtn=Button(actions,"Normal Render");gpuSnapBtn.ToolTip="Capture one Direct3D frame at the selected output resolution.";gpuSnapBtn.Click+=(s,e)=>CaptureGpuSnapshot();
  renderRayBtn=Button(actions,gpuView.IsHardwareGpu?"Ultra Render (GPU)":"Render (CPU)");renderRayBtn.Background=new SolidColorBrush(Color.FromRgb(46,160,104));renderRayBtn.Foreground=Brushes.White;renderRayBtn.FontWeight=FontWeights.SemiBold;renderRayBtn.ToolTip="Render with the selected sample count and soft shadows.";renderRayBtn.Click+=async(s,e)=>{if(gpuView.IsHardwareGpu)await RenderGpuUltra();else await RenderRaytrace();};
  renderPathBtn=Button(actions,"Path Traced Render");
  renderPathBtn.ToolTip="Render traced reflections, glass refraction and indirect light with the current materials and environment.";
  renderPathBtn.Click+=async(s,e)=>await RenderPathTraced();
  exportGifBtn=Button(actions,"Export 360° GIF");exportGifBtn.Click+=async(s,e)=>await ExportAnimatedGif();
  cancel=Button(actions,"Stop");cancel.IsEnabled=false;cancel.Click+=(s,e)=>{StopAnimations();if(cancellation!=null)cancellation.Cancel();};
  save=Button(actions,"Save PNG");save.Click+=(s,e)=>Save();
  Button mesh=Button(actions,"Export 3D");mesh.Click+=(s,e)=>Export();

  StackPanel bottom=new StackPanel{Margin=new Thickness(18,5,18,12)};DockPanel.SetDock(bottom,Dock.Bottom);root.Children.Add(bottom);
  bottom.Children.Add(progress);status.Margin=new Thickness(0,7,0,0);status.TextWrapping=TextWrapping.Wrap;bottom.Children.Add(status);

  Border side=new Border{Width=246,Background=new SolidColorBrush(Color.FromRgb(39,48,59)),Padding=new Thickness(14),Margin=new Thickness(0,0,16,4)};DockPanel.SetDock(side,Dock.Right);root.Children.Add(side);
  ScrollViewer scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto};side.Child=scroll;
  StackPanel settings=new StackPanel();scroll.Content=settings;
  Label(settings,"OUTPUT");
  foreach(int value in new[]{960,1440,1920,2560,3840})resolution.Items.Add(value);resolution.SelectedItem=1920;settings.Children.Add(resolution);
  foreach(int n in qualitySamples)quality.Items.Add(n+" samples");quality.SelectedIndex=0;quality.Margin=new Thickness(0,8,0,0);settings.Children.Add(quality);
  Label(settings,"ENVIRONMENT PRESET");
  foreach(string value in new[]{"Daylight","Golden Hour","Studio Softboxes","Overcast Soft","Night / Blue Hour"})lighting.Items.Add(value);lighting.SelectedIndex=0;settings.Children.Add(lighting);
  Label(settings,"GROUND SURFACE");
  foreach(string value in new[]{"Architectural Concrete","Grass Lawn","Reflective Plaza","Studio Floor"})groundStyle.Items.Add(value);groundStyle.SelectedIndex=0;settings.Children.Add(groundStyle);
  Label(settings,"SURFACE ANALYSIS (GPU)");
  foreach(string value in new[]{"PBR Realistic","Zebra Stripes (G2)","Curvature Map","Draft Angle"})analysisMode.Items.Add(value);analysisMode.SelectedIndex=0;settings.Children.Add(analysisMode);

  Action onSettingChanged=()=>{
   if(updatingPreset)return;
   if(busy&&cancellation!=null)cancellation.Cancel();
   raytraceOverlay.Visibility=Visibility.Collapsed;
   RefreshGpuFrame();
   if(IsLoaded&&autoRay.IsChecked==true&&liveOrbitBtn.IsChecked!=true&&sunMotionBtn.IsChecked!=true){autoRefineTimer.Stop();autoRefineTimer.Start();}
  };
  lighting.SelectionChanged+=(s,e)=>{
   if(updatingPreset)return;updatingPreset=true;
   if(lighting.SelectedIndex==1){azimuth.Text="255";elevation.Text="14";exposure.Value=1.0;sunIntensity.Value=1.10;ambientIntensity.Value=0.55;}
   else if(lighting.SelectedIndex==0){azimuth.Text="225";elevation.Text="38";exposure.Value=0.95;sunIntensity.Value=1.15;ambientIntensity.Value=0.65;}
   else if(lighting.SelectedIndex==2){exposure.Value=0.95;sunIntensity.Value=0.90;ambientIntensity.Value=0.80;groundStyle.SelectedIndex=3;}
   else if(lighting.SelectedIndex==3){elevation.Text="48";exposure.Value=1.05;sunIntensity.Value=0.55;ambientIntensity.Value=0.95;}
   else if(lighting.SelectedIndex==4){azimuth.Text="210";elevation.Text="18";exposure.Value=1.20;sunIntensity.Value=0.35;ambientIntensity.Value=0.45;}
   updatingPreset=false;
   onSettingChanged();
  };
  groundStyle.SelectionChanged+=(s,e)=>{if(!updatingPreset)onSettingChanged();};
  analysisMode.SelectionChanged+=(s,e)=>{if(!updatingPreset)onSettingChanged();};
  exposure.ValueChanged+=(s,e)=>onSettingChanged();
  sunIntensity.ValueChanged+=(s,e)=>onSettingChanged();
  ambientIntensity.ValueChanged+=(s,e)=>onSettingChanged();
  emissiveStrength.ValueChanged+=(s,e)=>onSettingChanged();
  softness.ValueChanged+=(s,e)=>onSettingChanged();
  azimuth.TextChanged+=(s,e)=>{if(!updatingPreset)onSettingChanged();};
  elevation.TextChanged+=(s,e)=>{if(!updatingPreset)onSettingChanged();};
  reliefDepth.ValueChanged+=(s,e)=>onSettingChanged();
  indirect.Click+=(s,e)=>onSettingChanged();
  denoise.Click+=(s,e)=>onSettingChanged();
  floor.Click+=(s,e)=>onSettingChanged();
  bloom.Click+=(s,e)=>onSettingChanged();
  transparent.Click+=(s,e)=>onSettingChanged();
  dof.Click+=(s,e)=>onSettingChanged();
  relief3D.Click+=(s,e)=>onSettingChanged();

  Label(settings,"Exposure");settings.Children.Add(exposure);
  Label(settings,"Sun intensity");settings.Children.Add(sunIntensity);
  Label(settings,"Sky / Ambient light");settings.Children.Add(ambientIntensity);
  Label(settings,"Sun azimuth / elevation");
  StackPanel sun=new StackPanel{Orientation=Orientation.Horizontal};azimuth.Width=92;elevation.Width=92;elevation.Margin=new Thickness(8,0,0,0);sun.Children.Add(azimuth);sun.Children.Add(elevation);settings.Children.Add(sun);
  Label(settings,"Sun softness");settings.Children.Add(softness);
  Label(settings,"Emissive light strength");settings.Children.Add(emissiveStrength);
  Label(settings,"Material relief depth");settings.Children.Add(reliefDepth);
  foreach(CheckBox option in new[]{autoRay,relief3D,indirect,denoise,floor,bloom,transparent,dof}){option.Foreground=Brushes.White;option.Margin=new Thickness(0,11,0,0);settings.Children.Add(option);}
  if(gpuView.IsHardwareGpu){
   Button cpu=Button(settings,"CPU Raytrace");cpu.Margin=new Thickness(0,10,0,0);
   cpu.ToolTip="Trace glass, off-screen reflections and shadows from emissive faces.";
   cpu.Click+=async(s,e)=>await RenderRaytrace();
  }
  settings.Children.Add(new TextBlock{Text="Navigation Shortcuts:\nW/A/S/D or Arrows: Walk/Fly\nE / Q: Fly Up / Down\nShift: Fast · Ctrl: Slow\nU / I: Sun Time of Day\nSpace: Reset View · R: 360°\nDrag: Orbit · Wheel: Zoom",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.LightSlateGray,FontSize=11,Margin=new Thickness(0,14,0,0)});

  gpuSnapBtn.IsEnabled=exportGifBtn.IsEnabled=gpuView.IsGpuAvailable;
  liveOrbitBtn.IsEnabled=sunMotionBtn.IsEnabled=gpuView.IsGpuAvailable;
  Grid viewportHost=new Grid{Background=new SolidColorBrush(Color.FromRgb(15,19,25))};
  viewportHost.Children.Add(gpuView);
  viewportHost.Children.Add(raytraceOverlay);
  Border picture=new Border{Margin=new Thickness(18,0,12,4),Background=new SolidColorBrush(Color.FromRgb(15,19,25)),Child=viewportHost,Cursor=Cursors.SizeAll,Focusable=true};
  root.Children.Add(picture);

  picture.MouseDown+=(s,e)=>{
   picture.Focus();
   if(e.ChangedButton==MouseButton.Left||e.ChangedButton==MouseButton.Middle||e.ChangedButton==MouseButton.Right){
    StopAnimations();
    autoRefineTimer.Stop();
    if(busy&&cancellation!=null)cancellation.Cancel();
    raytraceOverlay.Visibility=Visibility.Collapsed;
    navigating=true;navPan=(e.ChangedButton==MouseButton.Middle)||((e.ChangedButton==MouseButton.Left)&&(Keyboard.Modifiers&ModifierKeys.Shift)!=0);
    navLast=e.GetPosition(picture);picture.CaptureMouse();e.Handled=true;
   }
  };
  picture.MouseMove+=(s,e)=>{
   if(!navigating)return;
   Point p=e.GetPosition(picture);Vector d=p-navLast;navLast=p;
   if(d.Length<0.2)return;
   if(navPan){
    double ppu=Math.Max(1,picture.ActualWidth)/camera.Width;
    camera.Target-=camera.Right*(d.X/ppu)-camera.Up*(d.Y/ppu);
   }else{
    camera.Yaw-=d.X*0.45;
    camera.Pitch=Math.Max(-89.5,Math.Min(89.5,camera.Pitch+d.Y*0.35));
   }
   RefreshGpuFrame();
  };
  picture.MouseUp+=(s,e)=>{if(navigating){navigating=false;picture.ReleaseMouseCapture();progressiveTimer.Start();if(autoRay.IsChecked==true){autoRefineTimer.Stop();autoRefineTimer.Start();}}};
  picture.LostMouseCapture+=(s,e)=>{navigating=false;};
  picture.MouseWheel+=(s,e)=>{
   StopAnimations();
   autoRefineTimer.Stop();
   if(busy&&cancellation!=null)cancellation.Cancel();
   raytraceOverlay.Visibility=Visibility.Collapsed;
   camera.Width=Math.Max(0.05,Math.Min(1e7,camera.Width*Math.Pow(1.15,-e.Delta/120.0)));
   RefreshGpuFrame();
   if(autoRay.IsChecked==true){autoRefineTimer.Stop();autoRefineTimer.Start();}
   e.Handled=true;
  };
  autoRefineTimer.Tick+=async(s,e)=>{autoRefineTimer.Stop();if(!busy&&liveOrbitBtn.IsChecked!=true&&sunMotionBtn.IsChecked!=true&&autoRay.IsChecked==true)await RenderQuickRaytrace();};
  progressiveTimer.Tick+=(s,e)=>{if(busy||navigating||liveOrbitBtn.IsChecked==true||sunMotionBtn.IsChecked==true||raytraceOverlay.Visibility==Visibility.Visible||gpuView==null||!gpuView.StepProgressive())progressiveTimer.Stop();};

  animTimer.Tick+=(s,e)=>{
   raytraceOverlay.Visibility=Visibility.Collapsed;
   if(liveOrbitBtn.IsChecked==true)camera.Yaw=(camera.Yaw+1.2)%360.0;
   if(sunMotionBtn.IsChecked==true){
    sunPhase=(sunPhase+0.025)%(Math.PI*2);
    double az=180+Math.Sin(sunPhase)*85;
    double el=10+Math.Max(0,Math.Cos(sunPhase))*55;
    updatingPreset=true;
    azimuth.Text=az.ToString("0",System.Globalization.CultureInfo.InvariantCulture);
    elevation.Text=el.ToString("0",System.Globalization.CultureInfo.InvariantCulture);
    updatingPreset=false;
   }
   RefreshGpuFrame();
  };
  liveOrbitBtn.Click+=(s,e)=>SyncAnimTimer();
  sunMotionBtn.Click+=(s,e)=>SyncAnimTimer();

  navTimer.Tick+=(s,e)=>StepEnscapeNavigation();
  PreviewKeyDown+=(s,e)=>{
   if(Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase)return;
   Key k=e.Key==Key.System?e.SystemKey:e.Key;
   if(k==Key.Space||k==Key.Home){
    StopAnimations();
    camera.Target=initialCamera.Target;camera.Yaw=initialCamera.Yaw;camera.Pitch=initialCamera.Pitch;camera.Width=initialCamera.Width;
    raytraceOverlay.Visibility=Visibility.Collapsed;RefreshGpuFrame();
    e.Handled=true;return;
   }
   if(k==Key.R){
    liveOrbitBtn.IsChecked=liveOrbitBtn.IsChecked!=true;SyncAnimTimer();
    e.Handled=true;return;
   }
   if(k==Key.W||k==Key.S||k==Key.A||k==Key.D||k==Key.Q||k==Key.E||k==Key.Up||k==Key.Down||k==Key.Left||k==Key.Right||k==Key.PageUp||k==Key.PageDown||k==Key.U||k==Key.I){
    heldKeys.Add(k);
    if(!navTimer.IsEnabled)navTimer.Start();
    e.Handled=true;
   }
  };
  PreviewKeyUp+=(s,e)=>{
   Key k=e.Key==Key.System?e.SystemKey:e.Key;
   if(heldKeys.Remove(k)&&heldKeys.Count==0){
    navTimer.Stop();
    if(autoRay.IsChecked==true){autoRefineTimer.Stop();autoRefineTimer.Start();}
   }
  };
  Deactivated+=(s,e)=>{heldKeys.Clear();navTimer.Stop();};

  Loaded+=async(s,e)=>{
   picture.Focus();
   RefreshGpuFrame();
   status.Text=gpuName;
   if(autoRay.IsChecked==true)await RenderQuickRaytrace();
  };
  Closing+=(s,e)=>{closing=true;StopAnimations();navTimer.Stop();autoRefineTimer.Stop();progressiveTimer.Stop();if(cancellation!=null)cancellation.Cancel();};
 }

 Button Button(Panel parent,string text){Button button=new Button{Content=text,Padding=new Thickness(10,6,10,6),Margin=new Thickness(6,0,0,0),Foreground=Brushes.Black};parent.Children.Add(button);return button;}
 ToggleButton ToggleBtn(Panel parent,string text){ToggleButton button=new ToggleButton{Content=text,Padding=new Thickness(10,6,10,6),Margin=new Thickness(6,0,0,0),Foreground=Brushes.Black,Background=new SolidColorBrush(Color.FromRgb(220,234,245))};parent.Children.Add(button);return button;}
 void Label(Panel parent,string text){parent.Children.Add(new TextBlock{Text=text,Foreground=Brushes.LightSteelBlue,FontSize=11,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,14,0,6)});}
 void StopAnimations(){liveOrbitBtn.IsChecked=false;sunMotionBtn.IsChecked=false;animTimer.Stop();}
 void SyncAnimTimer(){
  bool on=liveOrbitBtn.IsChecked==true||sunMotionBtn.IsChecked==true;
  if(on){if(!animTimer.IsEnabled)animTimer.Start();}
  else {animTimer.Stop();progressiveTimer.Start();}
 }
 void StepEnscapeNavigation(){
  if(heldKeys.Count==0)return;
  StopAnimations();
  autoRefineTimer.Stop();
  if(busy&&cancellation!=null)cancellation.Cancel();
  raytraceOverlay.Visibility=Visibility.Collapsed;
  double mult=(Keyboard.Modifiers&ModifierKeys.Shift)!=0?3.0:((Keyboard.Modifiers&ModifierKeys.Control)!=0?0.3:1.0);
  double step=Math.Max(0.02,camera.Width*0.014)*mult;
  Vector3D fwd=-camera.Radial;fwd.Normalize();
  Vector3D right=camera.Right;right.Normalize();
  Vector3D up=new Vector3D(0,0,1);
  if(heldKeys.Contains(Key.W)||heldKeys.Contains(Key.Up))camera.Target+=fwd*step;
  if(heldKeys.Contains(Key.S)||heldKeys.Contains(Key.Down))camera.Target-=fwd*step;
  if(heldKeys.Contains(Key.D)||heldKeys.Contains(Key.Right))camera.Target+=right*step;
  if(heldKeys.Contains(Key.A)||heldKeys.Contains(Key.Left))camera.Target-=right*step;
  if(heldKeys.Contains(Key.E)||heldKeys.Contains(Key.PageUp))camera.Target+=up*step;
  if(heldKeys.Contains(Key.Q)||heldKeys.Contains(Key.PageDown))camera.Target-=up*step;
  if(heldKeys.Contains(Key.U)||heldKeys.Contains(Key.I)){
   double az=225,el=38;
   try{az=Geometry.Parse(Workspace.NormalizeNumber(azimuth.Text));el=Geometry.Parse(Workspace.NormalizeNumber(elevation.Text));}catch{}
   double dir=heldKeys.Contains(Key.I)?1.0:-1.0;
   az=(az+dir*1.8*mult+360.0)%360.0;
   el=Math.Max(4.0,Math.Min(86.0,el+dir*0.6*mult));
   updatingPreset=true;
   azimuth.Text=az.ToString("0.#",System.Globalization.CultureInfo.InvariantCulture);
   elevation.Text=el.ToString("0.#",System.Globalization.CultureInfo.InvariantCulture);
   updatingPreset=false;
  }
  RefreshGpuFrame();
 }

 RenderSettings BuildSettings(){
  double angle=Geometry.Parse(Workspace.NormalizeNumber(azimuth.Text)),heightAngle=Geometry.Parse(Workspace.NormalizeNumber(elevation.Text));
  if(heightAngle<=0||heightAngle>=90)throw new Exception("Sun elevation must be between 0 and 90 degrees.");
  string lightMode=new[]{"Daylight","Golden","Studio","Overcast","Night"}[Math.Max(0,lighting.SelectedIndex)];
  string gMode=new[]{"Concrete","Grass","Plaza","Studio"}[Math.Max(0,groundStyle.SelectedIndex)];
  return new RenderSettings{Lighting=lightMode,GroundStyle=gMode,Exposure=exposure.Value,SunAzimuth=angle,SunElevation=heightAngle,SunSoftness=softness.Value,SunIntensity=sunIntensity.Value,AmbientIntensity=ambientIntensity.Value,EmissiveStrength=emissiveStrength.Value,ReliefStrength=reliefDepth.Value,Denoise=denoise.IsChecked==true,Ground=floor.IsChecked==true,Transparent=transparent.IsChecked==true,Relief3D=relief3D.IsChecked==true,Bloom=bloom.IsChecked==true?0.22:0,Aperture=dof.IsChecked==true?.0035:0,IndirectBounces=indirect.IsChecked==true?(quality.SelectedIndex>=2?2:1):0,MaxDepth=quality.SelectedIndex>=3?8:(quality.SelectedIndex==2?6:4),AnalysisMode=Math.Max(0,analysisMode.SelectedIndex)};
 }

 void RefreshGpuFrame(){
  if(closing||gpuView==null||!gpuView.IsGpuAvailable)return;
  if(busy){refreshPending=true;return;}
  try{
   RenderSettings opts=BuildSettings();
   gpuView.ApplyCameraAndEnvironment(camera,opts,navigating||navTimer.IsEnabled||liveOrbitBtn.IsChecked==true||sunMotionBtn.IsChecked==true);
   if(liveOrbitBtn.IsChecked==true||sunMotionBtn.IsChecked==true){
    status.Text="Live Animation · Yaw "+camera.Yaw.ToString("0")+"° · Sun "+opts.SunElevation.ToString("0")+"°";
   }else if(!navigating&&!busy){
    progressiveTimer.Stop();
    progressiveTimer.Start();
   }
  }catch(Exception ex){status.Text=ex.Message;}
 }

 void FinishRender(){
  busy=false;cancel.IsEnabled=false;
  renderRayBtn.IsEnabled=true;gpuSnapBtn.IsEnabled=exportGifBtn.IsEnabled=gpuView.IsGpuAvailable;
  renderPathBtn.IsEnabled=true;
  if(cancellation!=null){cancellation.Dispose();cancellation=null;}
  if(refreshPending&&!closing){refreshPending=false;RefreshGpuFrame();}
 }

 void CaptureGpuSnapshot(){
  if(busy||!gpuView.IsGpuAvailable)return;
  StopAnimations();
  raytraceOverlay.Visibility=Visibility.Collapsed;
  int width=(int)resolution.SelectedItem,height=width*9/16;
  try{BuildSettings();bitmap=gpuView.CaptureGpuFrame(width,height);}catch(Exception ex){status.Text=ex.Message;return;}
  raytraceOverlay.Source=bitmap;
  raytraceOverlay.Visibility=Visibility.Visible;
  progress.Value=100;
  status.Text=gpuView.EngineName+" · "+width+" × "+height+" · Save PNG to export.";
 }

 async Task RenderQuickRaytrace(){
  if(busy)return;
  RenderSettings options;
  try{options=BuildSettings();}catch{return;}
  if(gpuView!=null&&gpuView.IsHardwareGpu){
   int gw=Math.Max(960,Math.Min(1600,(int)gpuView.ActualWidth));
   int gh=Math.Max(540,gw*9/16);
   busy=true;cancel.IsEnabled=true;progress.Value=0;
   cancellation=new CancellationTokenSource();CancellationToken gtoken=cancellation.Token;
   DateTime gstart=DateTime.UtcNow;
   IProgress<int> greporter=new Progress<int>(value=>{progress.Value=value;status.Text="GPU Auto-Refine · "+value+"% · "+gw+"×"+gh;});
   try{
    bitmap=await Task.Run(()=>gpuView.CaptureGpuUltraFrame(gw,gh,12,options,gtoken,p=>greporter.Report(p)),gtoken);
    gtoken.ThrowIfCancellationRequested();
    raytraceOverlay.Source=bitmap;
    raytraceOverlay.Visibility=Visibility.Visible;
    progress.Value=100;
    status.Text="GPU Auto-Refine Ready ("+(DateTime.UtcNow-gstart).TotalSeconds.ToString("0.0")+" s) · Drag to Orbit";
   }catch(OperationCanceledException){}
   catch(Exception ex){status.Text=ex.Message;}
   finally{FinishRender();}
   return;
  }
  int width=720,height=405,samples=6;
  busy=true;cancel.IsEnabled=true;progress.Value=0;
  cancellation=new CancellationTokenSource();CancellationToken token=cancellation.Token;
  DateTime start=DateTime.UtcNow;
  IProgress<int> reporter=new Progress<int>(value=>{progress.Value=value;status.Text="CPU Auto-Refine · "+value+"% · "+width+"×"+height;});
  try{
   if(cachedWorld==null||!cachedWorld.MatchesGeometry(options))cachedWorld=await Task.Run(()=>new RenderWorld(models,options,token),token);
   CameraFrame snapCam=new CameraFrame{Target=camera.Target,Yaw=camera.Yaw,Pitch=camera.Pitch,Width=camera.Width,FieldOfView=camera.FieldOfView,Perspective=camera.Perspective};
   byte[] pixels=await Task.Run(()=>Renderer.RenderWorldFrame(cachedWorld,snapCam,width,height,samples,token,p=>reporter.Report(p),options),token);
   token.ThrowIfCancellationRequested();
   bitmap=BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,pixels,width*4);bitmap.Freeze();
   raytraceOverlay.Source=bitmap;
   raytraceOverlay.Visibility=Visibility.Visible;
   progress.Value=100;
   status.Text="CPU Raytrace Refine Ready ("+(DateTime.UtcNow-start).TotalSeconds.ToString("0.0")+" s) · Drag to Orbit in preview";
  }catch(OperationCanceledException){}
  catch(Exception ex){status.Text=ex.Message;}
  finally{FinishRender();}
 }
 async Task RenderPathTraced(){
  if(busy)return;
  StopAnimations();progressiveTimer.Stop();
  RenderSettings options;
  try{options=BuildSettings();}catch(Exception ex){status.Text=ex.Message;return;}
  int width=(int)resolution.SelectedItem,height=width*9/16,samples=qualitySamples[quality.SelectedIndex];
  var frame=new CameraFrame{Target=camera.Target,Yaw=camera.Yaw,Pitch=camera.Pitch,Width=camera.Width,FieldOfView=camera.FieldOfView,Perspective=camera.Perspective};
  busy=true;renderPathBtn.IsEnabled=false;renderRayBtn.IsEnabled=false;gpuSnapBtn.IsEnabled=false;exportGifBtn.IsEnabled=false;cancel.IsEnabled=true;progress.Value=0;
  cancellation=new CancellationTokenSource();var token=cancellation.Token;
  var started=DateTime.UtcNow;
  IProgress<int> reporter=new Progress<int>(p=>{progress.Value=p;status.Text="Path Traced Render · "+p+"% · "+width+" × "+height+" · "+samples+" samples";});
  try{
   bitmap=await Task.Run(()=>{
    using(var tracer=new GpuPathTracer()){
     tracer.UploadScene(models,options);
     return tracer.Render(frame,width,height,samples,options.MaxDepth,0,options,token,p=>reporter.Report(p));
    }
   },token);
   token.ThrowIfCancellationRequested();
   raytraceOverlay.Source=bitmap;raytraceOverlay.Visibility=Visibility.Visible;progress.Value=100;
   status.Text="Path Traced Render complete · "+width+" × "+height+" · "+samples+" samples · "+(DateTime.UtcNow-started).TotalSeconds.ToString("0.0")+" s";
  }catch(OperationCanceledException){status.Text="Path Traced Render stopped.";}
  catch(Exception ex){status.Text=ex.Message;}
  finally{FinishRender();}
 }
 async Task RenderGpuUltra(){
  if(busy)return;
  StopAnimations();
  RenderSettings options;
  try{options=BuildSettings();}catch(Exception ex){status.Text=ex.Message;return;}
  int width=(int)resolution.SelectedItem,height=width*9/16,samples=qualitySamples[quality.SelectedIndex];
  busy=true;renderRayBtn.IsEnabled=false;gpuSnapBtn.IsEnabled=false;exportGifBtn.IsEnabled=false;cancel.IsEnabled=true;progress.Value=0;
  cancellation=new CancellationTokenSource();CancellationToken token=cancellation.Token;
  DateTime start=DateTime.UtcNow;status.Text="GPU Ultra Realistic Render on graphics card…";
  IProgress<int> reporter=new Progress<int>(value=>{progress.Value=value;status.Text="GPU Ultra Render · "+value+"% · "+width+" × "+height+" · "+samples+" samples";});
  try{
   bitmap=await Task.Run(()=>gpuView.CaptureGpuUltraFrame(width,height,samples,options,token,p=>reporter.Report(p)),token);
   token.ThrowIfCancellationRequested();
   raytraceOverlay.Source=bitmap;
   raytraceOverlay.Visibility=Visibility.Visible;
   progress.Value=100;
   status.Text="GPU Ultra Render complete · "+width+" × "+height+" · "+samples+" samples · "+(DateTime.UtcNow-start).TotalSeconds.ToString("0.0")+" s (Drag to return to live 3D)";
  }catch(OperationCanceledException){status.Text="GPU Ultra Render stopped.";}
  catch(Exception ex){status.Text=ex.Message;}
  finally{FinishRender();}
 }
 async Task RenderRaytrace(){
  if(busy)return;
  StopAnimations();
  RenderSettings options;
  try{options=BuildSettings();}catch(Exception ex){status.Text=ex.Message;return;}
  int width=(int)resolution.SelectedItem,height=width*9/16,samples=qualitySamples[quality.SelectedIndex];
  busy=true;renderRayBtn.IsEnabled=false;gpuSnapBtn.IsEnabled=false;exportGifBtn.IsEnabled=false;cancel.IsEnabled=true;progress.Value=0;
  cancellation=new CancellationTokenSource();CancellationToken token=cancellation.Token;
  DateTime start=DateTime.UtcNow;status.Text="CPU Raytrace rendering…";
  IProgress<int> reporter=new Progress<int>(value=>{progress.Value=value;status.Text="CPU Raytrace · "+value+"% · "+width+" × "+height+" · "+samples+" samples";});
  try{
   if(cachedWorld==null||!cachedWorld.MatchesGeometry(options))cachedWorld=await Task.Run(()=>new RenderWorld(models,options,token),token);
   CameraFrame snapCam=new CameraFrame{Target=camera.Target,Yaw=camera.Yaw,Pitch=camera.Pitch,Width=camera.Width,FieldOfView=camera.FieldOfView,Perspective=camera.Perspective};
   byte[] pixels=await Task.Run(()=>Renderer.RenderWorldFrame(cachedWorld,snapCam,width,height,samples,token,p=>reporter.Report(p),options),token);
   token.ThrowIfCancellationRequested();
   bitmap=BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,pixels,width*4);bitmap.Freeze();
   raytraceOverlay.Source=bitmap;
   raytraceOverlay.Visibility=Visibility.Visible;
   progress.Value=100;
   status.Text="CPU Raytrace complete · "+width+" × "+height+" · "+samples+" samples · "+(DateTime.UtcNow-start).TotalSeconds.ToString("0.0")+" s (Drag to return to live GPU 3D)";
  }catch(OperationCanceledException){status.Text="Raytrace stopped.";}
  catch(Exception ex){status.Text=ex.Message;}
  finally{FinishRender();}
 }

 async Task ExportAnimatedGif(){
  if(busy)return;
  StopAnimations();
  raytraceOverlay.Visibility=Visibility.Collapsed;
  SaveFileDialog dialog=new SaveFileDialog{Filter="Animated GIF|*.gif",DefaultExt=".gif",FileName="gpu-render-360.gif"};
  if(dialog.ShowDialog(this)!=true)return;
  RenderSettings options;
  try{options=BuildSettings();}catch(Exception ex){status.Text=ex.Message;return;}
  busy=true;renderRayBtn.IsEnabled=false;gpuSnapBtn.IsEnabled=false;exportGifBtn.IsEnabled=false;cancel.IsEnabled=true;progress.Value=0;
  int w=640,h=360,frames=36;
  try{
   GifBitmapEncoder enc=new GifBitmapEncoder();
   double startYaw=camera.Yaw;
   for(int i=0;i<frames;i++){
    camera.Yaw=(startYaw+i*(360.0/frames))%360.0;
    gpuView.ApplyCameraAndEnvironment(camera,options);
    await Dispatcher.Yield(DispatcherPriority.Render);
    BitmapSource frameBmp=gpuView.CaptureGpuFrame(w,h);
    enc.Frames.Add(BitmapFrame.Create(frameBmp));
    int pct=(int)Math.Round((i+1)*100.0/frames);
    progress.Value=pct;
    status.Text="GPU 360° GIF Capture · Frame "+(i+1)+"/"+frames+" ("+pct+"%)";
   }
   byte[] raw;
   using(MemoryStream ms=new MemoryStream()){enc.Save(ms);raw=ms.ToArray();}
   byte[] looped=InjectGifLoopAndDelay(raw,4);
   File.WriteAllBytes(dialog.FileName,looped);
   status.Text="Saved GPU 360° Animated GIF: "+dialog.FileName;
  }catch(Exception ex){status.Text=ex.Message;}
  finally{busy=false;renderRayBtn.IsEnabled=true;gpuSnapBtn.IsEnabled=true;exportGifBtn.IsEnabled=true;cancel.IsEnabled=false;}
 }

 static byte[] InjectGifLoopAndDelay(byte[] gif,ushort delayCs){
  if(gif==null||gif.Length<14)return gif;
  using(MemoryStream outMs=new MemoryStream()){
   int pos=13;
   if((gif[10]&0x80)!=0){int gctSize=3*(1<<((gif[10]&0x07)+1));pos+=gctSize;}
   outMs.Write(gif,0,Math.Min(pos,gif.Length));
   byte[] netscape={0x21,0xFF,0x0B,(byte)'N',(byte)'E',(byte)'T',(byte)'S',(byte)'C',(byte)'A',(byte)'P',(byte)'E',(byte)'2',(byte)'.',(byte)'0',0x03,0x01,0x00,0x00,0x00};
   outMs.Write(netscape,0,netscape.Length);
   byte dl=(byte)(delayCs&0xFF),dh=(byte)((delayCs>>8)&0xFF);
   for(int i=pos;i<gif.Length;i++){
    if(gif[i]==0x2C){
     byte[] gce={0x21,0xF9,0x04,0x04,dl,dh,0x00,0x00};
     outMs.Write(gce,0,gce.Length);
    }
    outMs.WriteByte(gif[i]);
   }
   return outMs.ToArray();
  }
 }

 void Save(){
  if(busy)return;
  try{
   if(!gpuView.IsGpuAvailable&&raytraceOverlay.Visibility!=Visibility.Visible){status.Text="Render an image before saving.";return;}
   int w=(int)resolution.SelectedItem,h=w*9/16;
   BitmapSource toSave=(raytraceOverlay.Visibility==Visibility.Visible&&bitmap!=null)?bitmap:gpuView.CaptureGpuFrame(w,h);
   SaveFileDialog dialog=new SaveFileDialog{Filter="PNG image|*.png",DefaultExt=".png",FileName="gpu-render.png"};
   if(dialog.ShowDialog(this)!=true)return;
   PngBitmapEncoder encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(toSave));
   using(FileStream stream=File.Create(dialog.FileName))encoder.Save(stream);
   status.Text="Saved: "+dialog.FileName;
  }catch(Exception ex){MessageBox.Show(this,ex.Message,"PNG export");}
 }
 void Export(){try{ExportOptions options=UnitPicker.Choose(this,models,"3D Model");if(options==null)return;SaveFileDialog dialog=new SaveFileDialog{Filter="COLLADA / SketchUp|*.dae|Wavefront / 3ds Max|*.obj",DefaultExt=".dae",FileName="model.dae"};if(dialog.ShowDialog(this)!=true)return;UnitExport.Mesh(dialog.FileName,models,options);status.Text="3D model exported · "+options.Unit.Name;}catch(Exception ex){MessageBox.Show(this,ex.Message,"3D export");}}
}
}
