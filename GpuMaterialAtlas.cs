using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CadSketch {
internal sealed class GpuMaterialAtlas : IDisposable {
 const int Size=512,Mips=10;
 [StructLayout(LayoutKind.Sequential)] struct TextureDesc {
  public uint Width,Height,MipLevels,ArraySize;
  public int Format;
  public uint Samples,Quality;
  public int Usage;
  public uint Bind,Cpu,Misc;
 }
 [StructLayout(LayoutKind.Sequential)] struct ViewDesc {public int Format,Dimension;public uint Mip,Mips,Slice,Slices;}
 [StructLayout(LayoutKind.Sequential)] struct SamplerDesc {
  public int Filter,U,V,W;public float Bias;public uint Anisotropy;public int Comparison;
  public float B0,B1,B2,B3,Min,Max;
 }
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateTex(IntPtr d,ref TextureDesc desc,IntPtr data,out IntPtr texture);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateView(IntPtr d,IntPtr tex,ref ViewDesc desc,out IntPtr view);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateSampler(IntPtr d,ref SamplerDesc desc,out IntPtr sampler);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void Update(IntPtr c,IntPtr tex,uint sub,IntPtr box,IntPtr data,uint pitch,uint depth);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void Generate(IntPtr c,IntPtr view);
 [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void BindResources(IntPtr c,uint slot,uint count,[In] IntPtr[] objects);
 readonly IntPtr device,context;
 readonly IntPtr[] textures=new IntPtr[2],views=new IntPtr[2];
 readonly List<Tuple<string,Color>> materials=new List<Tuple<string,Color>>();
 readonly Dictionary<string,int> indices=new Dictionary<string,int>();
 IntPtr sampler;

 static T Call<T>(IntPtr p,int slot) where T:Delegate {
  return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(p),slot*IntPtr.Size));
 }
 internal GpuMaterialAtlas(IntPtr d,IntPtr c){device=d;context=c;}
 internal int Add(string finish,Color color) {
  // Untextured surfaces keep their colour and optical parameters in the triangle data.
  if(!Surfaces.Textured(finish)){finish="Paint";color=Colors.White;}
  string key=finish+"|"+color;
  int index;if(indices.TryGetValue(key,out index))return index;
  index=materials.Count;indices[key]=index;materials.Add(Tuple.Create(finish,color));return index;
 }
 static byte[] Resample(BitmapSource bitmap) {
  if(bitmap.PixelWidth!=Size||bitmap.PixelHeight!=Size)bitmap=new TransformedBitmap(bitmap,new ScaleTransform(Size/(double)bitmap.PixelWidth,Size/(double)bitmap.PixelHeight));
  var rgba=new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);
  var bytes=new byte[Size*Size*4];rgba.CopyPixels(bytes,Size*4,0);return bytes;
 }
 internal void Upload() {
  if(materials.Count==0)Add("Paint",Colors.White);
  for(int channel=0;channel<2;channel++) {
   // sRGB colour mips are generated in linear light. Surface parameters remain linear.
   int format=channel==0?91:87;
   var td=new TextureDesc{Width=Size,Height=Size,MipLevels=Mips,ArraySize=(uint)materials.Count,Format=format,Samples=1,Bind=0x28,Misc=1};
   Marshal.ThrowExceptionForHR(Call<CreateTex>(device,5)(device,ref td,IntPtr.Zero,out textures[channel]));
   var vd=new ViewDesc{Format=format,Dimension=5,Mips=Mips,Slices=(uint)materials.Count};
   Marshal.ThrowExceptionForHR(Call<CreateView>(device,7)(device,textures[channel],ref vd,out views[channel]));
   for(int layer=0;layer<materials.Count;layer++) {
    var material=materials[layer];byte[] pixels;
    if(channel==0)pixels=Resample(Surfaces.Texture(material.Item1,material.Item2));
    else {
     var map=SurfaceMapData.Create(material.Item1);
     var bitmap=BitmapSource.Create(map.Width,map.Height,96,96,PixelFormats.Bgra32,null,map.Pixels,map.Width*4);
     pixels=Resample(bitmap);
    }
    var pin=GCHandle.Alloc(pixels,GCHandleType.Pinned);
    try{Call<Update>(context,48)(context,textures[channel],(uint)(layer*Mips),IntPtr.Zero,pin.AddrOfPinnedObject(),Size*4,0);}
    finally{pin.Free();}
   }
   Call<Generate>(context,54)(context,views[channel]);
  }
  var sd=new SamplerDesc{Filter=0x15,U=1,V=1,W=3,Anisotropy=1,Max=float.MaxValue};
  Marshal.ThrowExceptionForHR(Call<CreateSampler>(device,23)(device,ref sd,out sampler));
 }
 internal void Bind() {
  Call<BindResources>(context,67)(context,2,2,views);
  Call<BindResources>(context,70)(context,0,1,new[]{sampler});
 }
 public void Dispose(){
  for(int i=0;i<2;i++){if(views[i]!=IntPtr.Zero)Marshal.Release(views[i]);if(textures[i]!=IntPtr.Zero)Marshal.Release(textures[i]);views[i]=textures[i]=IntPtr.Zero;}
  if(sampler!=IntPtr.Zero){Marshal.Release(sampler);sampler=IntPtr.Zero;}
 }
}
}
