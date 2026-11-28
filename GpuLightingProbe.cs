using System;
using System.Runtime.InteropServices;

namespace CadSketch {
// Lighting resources are uploaded once per environment and shared by the graphics and compute shader layouts.
internal sealed class GpuLightingProbe : IDisposable {
 [StructLayout(LayoutKind.Sequential)] struct TextureDesc {
  public uint Width,Height,MipLevels,ArraySize;
  public int Format;
  public uint SampleCount,SampleQuality;
  public int Usage;
  public uint BindFlags,CpuAccess,Misc;
 }
 [StructLayout(LayoutKind.Sequential)] struct ResourceData {public IntPtr Data;public uint Pitch,SlicePitch;}
 [StructLayout(LayoutKind.Sequential)] struct ViewDesc {public int Format,Dimension;public uint FirstMip,Mips,Pad0,Pad1;}
 [StructLayout(LayoutKind.Sequential)] struct BufferDesc {public uint Size;public int Usage;public uint Bind,Cpu,Misc,Stride;}
 [StructLayout(LayoutKind.Sequential)] struct SamplerDesc {
  public int Filter,U,V,W;public float Bias;public uint Anisotropy;public int Comparison;
  public float Border0,Border1,Border2,Border3,MinLod,MaxLod;
 }
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateTexture(IntPtr d,ref TextureDesc desc,IntPtr data,out IntPtr texture);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateView(IntPtr d,IntPtr texture,ref ViewDesc desc,out IntPtr view);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateBuffer(IntPtr d,ref BufferDesc desc,IntPtr data,out IntPtr buffer);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateSampler(IntPtr d,ref SamplerDesc desc,out IntPtr sampler);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void Update(IntPtr c,IntPtr b,uint sub,IntPtr box,IntPtr data,uint pitch,uint depth);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void Bind(IntPtr c,uint start,uint count,[In] IntPtr[] objects);
 readonly IntPtr device;
 readonly IntPtr[] textures=new IntPtr[4],views=new IntPtr[4];
 readonly float[] constants=new float[36];
 IntPtr buffer,sampler;
 LightProbe loaded;

 static T Call<T>(IntPtr p,int slot) where T:Delegate {
  return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(p),slot*IntPtr.Size));
 }
 public GpuLightingProbe(IntPtr gpuDevice) {
  device=gpuDevice;
  var cb=new BufferDesc{Size=144,Bind=4};
  Marshal.ThrowExceptionForHR(Call<CreateBuffer>(device,3)(device,ref cb,IntPtr.Zero,out buffer));
  var sd=new SamplerDesc{Filter=0x15,U=1,V=3,W=3,Anisotropy=1,MaxLod=float.MaxValue};
  Marshal.ThrowExceptionForHR(Call<CreateSampler>(device,23)(device,ref sd,out sampler));
 }
 void Upload(int slot,uint[][] levels,int width,int format=67) {
  var pins=new GCHandle[levels.Length];
  IntPtr data=Marshal.AllocHGlobal(Marshal.SizeOf<ResourceData>()*levels.Length);
  try {
   for(int i=0;i<levels.Length;i++) {
    pins[i]=GCHandle.Alloc(levels[i],GCHandleType.Pinned);
    var sub=new ResourceData{Data=pins[i].AddrOfPinnedObject(),Pitch=(uint)(width>>i)*4};
    Marshal.StructureToPtr(sub,IntPtr.Add(data,i*Marshal.SizeOf<ResourceData>()),false);
   }
   var td=new TextureDesc{Width=(uint)width,Height=(uint)width/2,MipLevels=(uint)levels.Length,ArraySize=1,Format=format,SampleCount=1,Usage=1,BindFlags=8};
   Marshal.ThrowExceptionForHR(Call<CreateTexture>(device,5)(device,ref td,data,out textures[slot]));
   var vd=new ViewDesc{Format=format,Dimension=4,Mips=(uint)levels.Length};
   Marshal.ThrowExceptionForHR(Call<CreateView>(device,7)(device,textures[slot],ref vd,out views[slot]));
  } finally {
   foreach(var pin in pins)if(pin.IsAllocated)pin.Free();
   Marshal.FreeHGlobal(data);
  }
 }
 static void Release(ref IntPtr p){if(p!=IntPtr.Zero){Marshal.Release(p);p=IntPtr.Zero;}}
 internal ProbeFrame Apply(IntPtr context,RenderSettings settings,CameraFrame camera,double aspect,bool compute=false) {
  var frame=ProbeFrame.For(settings);
  var probe=frame==null?null:frame.Probe;
  if(probe!=loaded) {
   for(int i=0;i<4;i++){Release(ref views[i]);Release(ref textures[i]);}
   loaded=null;
   if(probe!=null) {
    Upload(0,probe.Fill,probe.Width);Upload(1,probe.Key,probe.Width);Upload(2,probe.Diffuse,probe.DiffuseWidth);
    if(probe.IsOutdoor)Upload(3,new[]{probe.Background.Value},LightProbe.BackgroundWidth,87);
    loaded=probe;
   }
  }
  Array.Clear(constants);
  if(frame!=null) {
   constants[0]=(float)frame.X.X;constants[1]=(float)frame.X.Y;constants[2]=(float)frame.X.Z;constants[3]=1;
   constants[4]=(float)frame.Y.X;constants[5]=(float)frame.Y.Y;constants[6]=(float)frame.Y.Z;constants[7]=(float)settings.SunIntensity;
   constants[8]=(float)frame.Z.X;constants[9]=(float)frame.Z.Y;constants[10]=(float)frame.Z.Z;constants[11]=(float)settings.AmbientIntensity;
   constants[12]=(float)(probe.KeyFlux.R*settings.SunIntensity);
   constants[13]=(float)(probe.KeyFlux.G*settings.SunIntensity);
   constants[14]=(float)(probe.KeyFlux.B*settings.SunIntensity);constants[15]=probe.Fill.Length-1;
   double yaw=settings.SunAzimuth*Math.PI/180-Math.Atan2(probe.KeyDirection.Y,probe.KeyDirection.X);
   constants[28]=(float)Math.Cos(yaw);constants[29]=(float)Math.Sin(yaw);constants[31]=probe.IsOutdoor?1:0;
   constants[32]=(float)-Math.Sin(yaw);constants[33]=(float)Math.Cos(yaw);
  }
  var forward=-camera.Radial;var right=camera.Right;var up=camera.Up;
  constants[16]=(float)forward.X;constants[17]=(float)forward.Y;constants[18]=(float)forward.Z;constants[19]=camera.Perspective?1:0;
  constants[20]=(float)right.X;constants[21]=(float)right.Y;constants[22]=(float)right.Z;constants[23]=(float)Math.Tan(camera.FieldOfView*Math.PI/360);
  constants[24]=(float)up.X;constants[25]=(float)up.Y;constants[26]=(float)up.Z;constants[27]=constants[23]/(float)Math.Max(.001,aspect);
  var pinned=GCHandle.Alloc(constants,GCHandleType.Pinned);
  try{Call<Update>(context,48)(context,buffer,0,IntPtr.Zero,pinned.AddrOfPinnedObject(),0,0);}
  finally{pinned.Free();}
  Call<Bind>(context,compute?71:16)(context,3,1,new[]{buffer});
  Call<Bind>(context,compute?67:8)(context,7,4,views);
  Call<Bind>(context,compute?70:10)(context,2,1,new[]{sampler});
  return frame;
 }
 public void Dispose(){
  for(int i=0;i<4;i++){Release(ref views[i]);Release(ref textures[i]);}
  Release(ref sampler);Release(ref buffer);loaded=null;
 }
}
}
