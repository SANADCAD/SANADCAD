#include "LightingProbe.hlsli"
cbuffer PathTraceParams:register(b0) {
 float4 CamPos,CamForward,CamRight,CamUp;
 float4 SunDir,SunColor,SkyZenith,SkyHorizon;
 uint Width,Height,SampleIndex,MaxBounces;
 uint TriCount,NodeCount,AovMode;float Exposure;
 float RayEpsilon,SceneScale,GroundEnabled,EmissiveScale;
 float ReliefScale,GroundLayer,GroundRoughness,GroundTexture;
 float DenoiseEnabled,Transparent,GroundRepeat,GroundScanned;
 uint LightCount,EnvironmentWidth,EnvironmentHeight;float EnvironmentPad;
 float LensRadius,FocusDistance,DiffuseBounces,PostBloom;
};
struct PtTriangle {
 float4 A,B,C,Normal,Albedo;
 float4 Na,Nb,Nc,UVs,Extra,Mapping;
};
struct PtBvhNode {float4 MinPt,MaxPt;};
StructuredBuffer<PtTriangle> Triangles:register(t0);
StructuredBuffer<PtBvhNode> BvhNodes:register(t1);
Texture2DArray MaterialColor:register(t2);
Texture2DArray MaterialSurface:register(t3);
StructuredBuffer<float4> Lights:register(t4);
StructuredBuffer<float4> EnvironmentDistribution:register(t5);
SamplerState MaterialSampler:register(s0);
RWStructuredBuffer<float4> AccumBuffer:register(u0);
RWStructuredBuffer<uint> OutputBgra:register(u1);
RWStructuredBuffer<float4> NormalDepth:register(u2);
RWStructuredBuffer<float4> AlbedoGuide:register(u3);
RWStructuredBuffer<float4> FilterBuffer:register(u4);
static const float PI=3.14159265359;

uint HashUint(uint v) {
 v=(v^61u)^(v>>16u);v*=9u;v^=v>>4u;v*=0x27d4eb2du;return v^(v>>15u);
}
float Rand01(inout uint state) {
 state=HashUint(state);return (float)(state&0x00ffffffu)/16777216.0;
}
float PowerWeight(float a,float b){return a*a/max(1e-20,a*a+b*b);}
float3 Fresnel(float3 f0,float c){return f0+(1-f0)*pow(1-saturate(c),5);}
void Tangents(float3 n,out float3 t,out float3 b) {
 t=normalize(cross(abs(n.z)<.99?float3(0,0,1):float3(1,0,0),n));b=cross(n,t);
}
float3 CosineDirection(float3 n,inout uint rng) {
 float r=sqrt(Rand01(rng)),phi=2*PI*Rand01(rng);float3 t,b;Tangents(n,t,b);
 return normalize(t*(r*cos(phi))+b*(r*sin(phi))+n*sqrt(max(0,1-r*r)));
}
bool RayBoxHit(float3 ro,float3 invD,float3 lo,float3 hi,float maxT) {
 float3 a=(lo-ro)*invD,b=(hi-ro)*invD;
 float3 nearT=min(a,b),farT=max(a,b);
 return min(farT.x,min(farT.y,farT.z))>=max(0,max(nearT.x,max(nearT.y,nearT.z)))&&max(nearT.x,max(nearT.y,nearT.z))<maxT;
}
bool IntersectTri(float3 ro,float3 rd,PtTriangle tri,inout float best,out float2 bary) {
 float3 e1=tri.B.xyz-tri.A.xyz,e2=tri.C.xyz-tri.A.xyz,p=cross(rd,e2);float det=dot(e1,p);
 bary=0;if(abs(det)<1e-16)return false;
 float3 q=ro-tri.A.xyz;float u=dot(q,p)/det;
 if(u<0||u>1)return false;
 float3 c=cross(q,e1);float v=dot(rd,c)/det;
 if(v<0||u+v>1)return false;
 float t=dot(e2,c)/det;
 if(t<=RayEpsilon||t>=best)return false;
 best=t;bary=float2(u,v);return true;
}
bool TraceScene(float3 ro,float3 rd,float maxT,out float hitT,out int hitIdx,out float2 bary) {
 hitT=maxT;hitIdx=-1;bary=0;if(NodeCount==0||TriCount==0)return false;
 float3 safeDir=sign(rd)*max(abs(rd),1e-20);
 safeDir+=float3(rd.x==0?1e-20:0,rd.y==0?1e-20:0,rd.z==0?1e-20:0);
 float3 invD=1/safeDir;
 uint stack[64];int sp=0;stack[sp++]=0;
 [loop] while(sp>0) {
  PtBvhNode node=BvhNodes[stack[--sp]];
  if(!RayBoxHit(ro,invD,node.MinPt.xyz,node.MaxPt.xyz,hitT))continue;
  uint count=asuint(node.MaxPt.w),first=asuint(node.MinPt.w);
  if(count>0) {
   [loop]for(uint k=0;k<count;k++) {
    float2 uv;
    if(IntersectTri(ro,rd,Triangles[first+k],hitT,uv)){hitIdx=(int)(first+k);bary=uv;}
   }
  } else {
   stack[sp++]=first;stack[sp++]=first+1;
  }
 }
 return hitIdx>=0;
}
float3 Visibility(float3 origin,float3 wi,float distance) {
 if(GroundEnabled>.5&&wi.z<-.00001) {
  float t=(SkyHorizon.w-origin.z)/wi.z;
  if(t>RayEpsilon&&t<distance)return 0;
 }
 float3 transmission=1;
 [loop]for(int i=0;i<8;i++) {
  float t;int index;float2 bary;
  if(!TraceScene(origin,wi,distance,t,index,bary))return transmission;
  PtTriangle tri=Triangles[index];if(tri.C.w<.5)return 0;
  transmission*=lerp(1.0,max(tri.Albedo.rgb,.01),.10)*.94;
  float step=t+RayEpsilon*4;origin+=wi*step;distance-=step;
  if(distance<=RayEpsilon)return transmission;
 }
 return 0;
}
float3 EvalSky(float3 rd) {
 if(ProbeX.w>.5)return ProbeRadiance(rd,0);
 float t=saturate(rd.z*.5+.5);
 return lerp(SkyHorizon.rgb,SkyZenith.rgb,pow(t,.65))*SkyZenith.w
       +SunColor.rgb*SunDir.w*pow(saturate(dot(rd,SunDir.xyz)),96)*1.4;
}
float EnvironmentPdf(float3 rd) {
 if(EnvironmentWidth==0)return 0;
 float2 uv=ProbeUV(rd);
 uint x=(uint)(frac(uv.x)*EnvironmentWidth),y=min(EnvironmentHeight-1,(uint)(saturate(uv.y)*EnvironmentHeight));
 return EnvironmentDistribution[y*EnvironmentWidth+x].z;
}
float3 SampleEnvironment(inout uint rng,out float pdf) {
 uint count=EnvironmentWidth*EnvironmentHeight;
 float pick=Rand01(rng)*count;uint cell=min(count-1,(uint)pick);
 float4 entry=EnvironmentDistribution[cell];
 if(frac(pick)>=entry.x)cell=(uint)entry.y;
 uint x=cell%EnvironmentWidth,y=cell/EnvironmentWidth;
 float az=((x+Rand01(rng))/EnvironmentWidth-.5)*2*PI;
 float z=lerp(cos(PI*y/EnvironmentHeight),cos(PI*(y+1)/EnvironmentHeight),Rand01(rng));
 float r=sqrt(max(0,1-z*z));float3 local=float3(cos(az)*r,sin(az)*r,z);
 pdf=EnvironmentDistribution[cell].z;
 return normalize(ProbeX.xyz*local.x+ProbeY.xyz*local.y+ProbeZ.xyz*local.z);
}
struct Surface {
 float3 color,N,Ng,T,B,F0;
 float rough,metal,trans,ior,emission,coat,aniso;
};
float TextureLod(PtTriangle tri,float footprint) {
 float2 ua=float2(tri.Na.w,tri.Nb.w),ub=float2(tri.Nc.w,tri.UVs.x),uc=tri.UVs.yz;
 float density=max(length(ub-ua)/max(length(tri.B.xyz-tri.A.xyz),1e-10),length(uc-ua)/max(length(tri.C.xyz-tri.A.xyz),1e-10));
 return clamp(log2(max(1,footprint*density*512)),0,9);
}
Surface EvaluateSurface(int index,float2 bary,float3 pos,float3 ray,float footprint,bool ground) {
 Surface s=(Surface)0;
 float4 tex=1,map=float4(.5,.5,.5,1);float3 n;
 if(ground) {
  s.Ng=float3(0,0,1);n=s.Ng;Tangents(n,s.T,s.B);
  s.color=pow(float3(.8157,.8157,.8),2.2);s.F0=.04;s.rough=GroundRoughness;s.ior=1.5;
  if(GroundTexture>.5) {
   float3 uv=float3(pos.x/GroundRepeat,1-pos.y/GroundRepeat,GroundLayer);
   float lod=clamp(log2(max(1,footprint*512/GroundRepeat)),0,9);
   tex=MaterialColor.SampleLevel(MaterialSampler,uv,lod);map=MaterialSurface.SampleLevel(MaterialSampler,uv,lod);
   s.color=tex.rgb;s.rough=GroundScanned>.5?map.b:clamp(s.rough+(map.b-.5)*.42,.04,.98);
  }
 } else {
  PtTriangle tri=Triangles[index];
  s.Ng=normalize(tri.Normal.xyz);
  n=normalize(tri.Na.xyz*(1-bary.x-bary.y)+tri.Nb.xyz*bary.x+tri.Nc.xyz*bary.y);
  if(dot(n,s.Ng)<0)n=-n;
  s.color=tri.Albedo.rgb;s.F0=tri.Extra.rgb;s.rough=tri.A.w;s.metal=tri.B.w;
  s.trans=tri.C.w;s.ior=tri.Normal.w;s.emission=tri.Albedo.w*EmissiveScale;
  s.coat=max(0,tri.Extra.w);s.aniso=max(0,-tri.Extra.w);
  float2 ua=float2(tri.Na.w,tri.Nb.w),ub=float2(tri.Nc.w,tri.UVs.x),uc=tri.UVs.yz;
  float2 uv=ua*(1-bary.x-bary.y)+ub*bary.x+uc*bary.y;
  float2 du=ub-ua,dv=uc-ua;float det=du.x*dv.y-du.y*dv.x;
  float3 tangent=(tri.B.xyz-tri.A.xyz)*dv.y-(tri.C.xyz-tri.A.xyz)*du.y;
  tangent*=sign(det);tangent-=n*dot(n,tangent);
  if(dot(tangent,tangent)>1e-18) {
   s.T=normalize(tangent);s.B=cross(n,s.T);
   float3 vb=((tri.C.xyz-tri.A.xyz)*du.x-(tri.B.xyz-tri.A.xyz)*dv.x)*sign(det);
   if(dot(s.B,vb)<0)s.B=-s.B;
  } else Tangents(n,s.T,s.B);
  float lod=TextureLod(tri,footprint);
  if(tri.Mapping.y>.5) {
   float3 coord=float3(uv.x,1-uv.y,tri.UVs.w);
   tex=MaterialColor.SampleLevel(MaterialSampler,coord,lod);map=MaterialSurface.SampleLevel(MaterialSampler,coord,lod);
   if(tri.Mapping.x>.5) {
    float3 weights=pow(abs(n),4);weights/=max(1e-8,weights.x+weights.y+weights.z);
    float3 q=pos*tri.Mapping.z;float layer=tri.UVs.w;
    tex=MaterialColor.SampleLevel(MaterialSampler,float3(q.y,1-q.z,layer),lod)*weights.x
       +MaterialColor.SampleLevel(MaterialSampler,float3(q.x,1-q.z,layer),lod)*weights.y
       +MaterialColor.SampleLevel(MaterialSampler,float3(q.x,1-q.y,layer),lod)*weights.z;
    map=MaterialSurface.SampleLevel(MaterialSampler,float3(q.y,1-q.z,layer),lod)*weights.x
       +MaterialSurface.SampleLevel(MaterialSampler,float3(q.x,1-q.z,layer),lod)*weights.y
       +MaterialSurface.SampleLevel(MaterialSampler,float3(q.x,1-q.y,layer),lod)*weights.z;
   }
   s.color=tex.rgb;
   s.rough=tri.Mapping.y>1.5?map.b:clamp(s.rough+(map.b-.5)*.42,.04,.98);
   if(tri.Mapping.y<1.5&&map.b>.92){s.metal=0;s.F0=.03;s.rough=.88;s.coat=0;}
  }
 }
 if(dot(s.Ng,ray)>0){s.Ng=-s.Ng;n=-n;s.B=-s.B;}
 float2 nxy=(map.rg*2-1)*ReliefScale;
 float nz=sqrt(max(.05,1-dot(nxy,nxy)));
 s.N=normalize(n*nz+s.T*nxy.x+s.B*nxy.y);
 if(dot(s.N,-ray)<.02)s.N=n;
 s.T=normalize(s.T-s.N*dot(s.T,s.N));s.B=normalize(cross(s.N,s.T));
 s.rough=clamp(s.rough,.04,.98);
 return s;
}
float3 Local(float3 v,Surface s){return float3(dot(v,s.T),dot(v,s.B),dot(v,s.N));}
float Distribution(float3 h,float ax,float ay) {
 float den=(h.x/ax)*(h.x/ax)+(h.y/ay)*(h.y/ay)+h.z*h.z;
 return 1/max(1e-16,PI*ax*ay*den*den);
}
float SmithG1(float3 v,float ax,float ay) {
 if(v.z<=0)return 0;
 return 2/(1+sqrt(1+(ax*ax*v.x*v.x+ay*ay*v.y*v.y)/(v.z*v.z)));
}
void Alpha(Surface s,out float ax,out float ay) {
 float a=s.rough*s.rough;float aspect=sqrt(1-.85*s.aniso);
 ax=max(.001,a/aspect);ay=max(.001,a*aspect);
}
float3 SampleGgx(float3 view,Surface s,bool coat,inout uint rng) {
 float ax,ay;Alpha(s,ax,ay);if(coat){ax=.0064;ay=ax;}
 float3 v=Local(view,s);float3 vh=normalize(float3(ax*v.x,ay*v.y,max(.001,v.z)));
 float len=vh.x*vh.x+vh.y*vh.y;
 float3 t=len>1e-12?float3(-vh.y,vh.x,0)*rsqrt(len):float3(1,0,0),b=cross(vh,t);
 float r=sqrt(Rand01(rng)),phi=2*PI*Rand01(rng),p=r*cos(phi),q=r*sin(phi);
 float blend=.5*(1+vh.z);q=(1-blend)*sqrt(max(0,1-p*p))+blend*q;
 float3 nh=t*p+b*q+vh*sqrt(max(0,1-p*p-q*q));
 float3 h=normalize(float3(ax*nh.x,ay*nh.y,max(0,nh.z)));
 return normalize(s.T*h.x+s.B*h.y+s.N*h.z);
}
void Probabilities(Surface s,out float spec,out float coat) {
 spec=s.metal>.5?1:.25;coat=s.metal>.5?0:.12*s.coat;
 spec*=1-coat;
}
float3 EvalBrdf(Surface s,float3 v,float3 l,out float pdf) {
 pdf=0;float nv=dot(s.N,v),nl=dot(s.N,l);
 if(nv<=0||nl<=0||dot(s.Ng,l)<=0)return 0;
 float3 h=normalize(v+l),vh=Local(h,s),vv=Local(v,s),vl=Local(l,s);
 float ax,ay;Alpha(s,ax,ay);
 float d=Distribution(vh,ax,ay),g=SmithG1(vv,ax,ay)*SmithG1(vl,ax,ay);
 float3 f=Fresnel(s.F0,dot(v,h));
 float3 brdf=(1-f)*(1-s.metal)*s.color/PI+d*g*f/max(4*nv*nl,1e-8);
 float specProb,coatProb;Probabilities(s,specProb,coatProb);
 pdf=(1-specProb-coatProb)*nl/PI+specProb*d*SmithG1(vv,ax,ay)/max(4*nv,1e-8);
 if(s.coat>.001) {
  float dc=Distribution(vh,.0064,.0064),gc=SmithG1(vv,.0064,.0064)*SmithG1(vl,.0064,.0064);
  float fc=Fresnel(.04,dot(v,h)).r;
  brdf=brdf*(1-s.coat*fc)+s.coat*fc*dc*gc/max(4*nv*nl,1e-8);
  pdf+=coatProb*dc*SmithG1(vv,.0064,.0064)/max(4*nv,1e-8);
 }
 return brdf;
}
float3 DirectLight(Surface s,float3 pos,float3 view,inout uint rng) {
 float3 sum=0,origin=pos+s.Ng*(RayEpsilon*4);
 float pdf;float3 wi;
 if(EnvironmentWidth>0) {
  wi=SampleEnvironment(rng,pdf);
  if(dot(s.N,wi)>0) {
   float bp;float3 f=EvalBrdf(s,view,wi,bp);
   sum+=f*EvalSky(wi)*Visibility(origin,wi,SceneScale*10000)*(saturate(dot(s.N,wi))*PowerWeight(pdf,bp)/max(pdf,1e-12));
  }
 } else {
  wi=normalize(SunDir.xyz+CosineDirection(SunDir.xyz,rng)*SunColor.w);
  float bp;sum+=EvalBrdf(s,view,wi,bp)*SunColor.rgb*SunDir.w*Visibility(origin,wi,SceneScale*10000)*saturate(dot(s.N,wi));
 }
 if(LightCount>0&&EmissiveScale>0) {
  float pick=Rand01(rng);uint lo=0,hi=LightCount-1;
  [loop]while(lo<hi){uint mid=(lo+hi)/2;if(Lights[mid].y<pick)lo=mid+1;else hi=mid;}
  float4 lamp=Lights[lo];PtTriangle tri=Triangles[(uint)lamp.x];
  float r=sqrt(Rand01(rng)),b=Rand01(rng);
  float3 lightPos=tri.A.xyz*(1-r)+tri.B.xyz*(r*(1-b))+tri.C.xyz*(r*b);
  float3 to=lightPos-pos;float dist2=dot(to,to),dist=sqrt(dist2);wi=to/max(dist,1e-12);
  float facing=abs(dot(tri.Normal.xyz,-wi)),nl=saturate(dot(s.N,wi));
  if(facing>1e-5&&nl>0&&dist>RayEpsilon*8) {
   float lp=lamp.w*dist2/max(lamp.z*facing,1e-12),bp;
   float3 f=EvalBrdf(s,view,wi,bp);
   sum+=f*tri.Albedo.rgb*tri.Albedo.w*EmissiveScale*Visibility(origin,wi,max(RayEpsilon,dist-RayEpsilon*8))*nl*PowerWeight(lp,bp)/max(lp,1e-12);
  }
 }
 return sum;
}
float3 AcesToneMap(float3 x){return saturate((x*(2.51*x+.03))/(x*(2.43*x+.59)+.14));}
[numthreads(8,8,1)]
void CSPathTrace(uint3 id:SV_DispatchThreadID) {
 if(id.x>=Width||id.y>=Height)return;
 uint pixel=id.y*Width+id.x,rng=HashUint(pixel*1973u+SampleIndex*9277u+26699u);
 // Item 9: Variance-Guided Adaptive Sampling — converged smooth pixels reuse running mean after 16 SPP!
 if(DenoiseEnabled>.5&&AovMode==0&&SampleIndex>=16&&id.x>0&&id.x+1<Width&&id.y>0&&id.y+1<Height) {
  float4 prevAcc=AccumBuffer[pixel];
  float3 meanCol=prevAcc.rgb/max(1.0,prevAcc.w);
  float lumC=dot(meanCol,float3(.2126,.7152,.0722));
  float3 lumN=AccumBuffer[pixel-1].rgb/max(1.0,AccumBuffer[pixel-1].w);
  float3 lumR=AccumBuffer[pixel+1].rgb/max(1.0,AccumBuffer[pixel+1].w);
  float diff=abs(lumC-dot(lumN,float3(.2126,.7152,.0722)))+abs(lumC-dot(lumR,float3(.2126,.7152,.0722)));
  if(diff<0.0025*max(0.1,lumC)) {
   AccumBuffer[pixel]=prevAcc+float4(meanCol,prevAcc.w>0.5?1.0:0.0);
   return;
  }
 }
 float2 jitter=float2(Rand01(rng),Rand01(rng));
 float2 ndc=(float2(id.xy)+jitter)/float2(Width,Height)*float2(2,-2)+float2(-1,1);
 float3 ro=CamPos.xyz,rd=CamForward.xyz;
 float halfW=tan(CamPos.w*.5),halfH=halfW/CamForward.w;
 if(CamUp.w>.5)rd=normalize(rd+CamRight.xyz*(ndc.x*halfW)+CamUp.xyz*(ndc.y*halfH));
 else ro+=CamRight.xyz*(ndc.x*CamRight.w*.5)+CamUp.xyz*(ndc.y*CamRight.w*.5/CamForward.w);
 if(CamUp.w>.5&&LensRadius>0) {
  float3 focus=ro+rd*(FocusDistance/max(.001,dot(rd,CamForward.xyz)));
  float radius=sqrt(Rand01(rng))*LensRadius,angle=2*PI*Rand01(rng);
  ro+=CamRight.xyz*(radius*cos(angle))+CamUp.xyz*(radius*sin(angle));rd=normalize(focus-ro);
 }
 float cone=CamUp.w>.5?2*halfW/Width:0;
 float footprint=CamUp.w>.5?0:CamRight.w/Width;
 float3 result=0,throughput=1,absorption=0;
 float lastPdf=0,coverage=Transparent>.5?0:1;bool delta=true;
 uint diffuseEvents=0;
 if(SampleIndex==0){NormalDepth[pixel]=float4(0,0,0,-1);AlbedoGuide[pixel]=float4(1,1,1,1);}
 [loop]for(uint bounce=0;bounce<MaxBounces;bounce++) {
  float t;int index;float2 bary;
  bool hit=TraceScene(ro,rd,SceneScale*10000,t,index,bary),ground=false;
  if(GroundEnabled>.5&&rd.z<-1e-8) {
   float gt=(SkyHorizon.w-ro.z)/rd.z;
   if(gt>RayEpsilon&&gt<t){t=gt;ground=true;hit=true;}
  }
  if(!hit) {
   if(AovMode==0&&(bounce>0||Transparent<.5)) {
    float3 light=throughput*((bounce==0&&ProbeX.w>.5)?ProbeBackground(rd):EvalSky(rd))*(delta?1:PowerWeight(lastPdf,EnvironmentPdf(rd)));
    // Limit rare indirect caustic outliers for the denoised interactive output.
    // Disabling denoising preserves the complete unclamped estimator.
    if(DenoiseEnabled>.5&&bounce>=2)light*=min(1,12/max(1e-8,dot(light,float3(.2126,.7152,.0722))));
    result+=light;
   }
   break;
  }
  throughput*=exp(-absorption*t);
  float3 pos=ro+rd*t;footprint+=cone*t;
  Surface s=EvaluateSurface(index,bary,pos,rd,footprint,ground);
  if(bounce==0) {
   coverage=1;
   if(SampleIndex==0){NormalDepth[pixel]=float4(s.N,t);AlbedoGuide[pixel]=float4(max(s.color,.04),max(s.metal,s.trans));}
   if(AovMode>0) {
    result=AovMode==1?s.color:AovMode==2?s.N*.5+.5:saturate(t/max(1e-5,SceneScale)).xxx;break;
   }
  }
  if(s.emission>0) {
   float weight=1;
   if(!delta&&!ground) {
    float lp=Triangles[index].Mapping.w*t*t/max(abs(dot(Triangles[index].Normal.xyz,-rd)),1e-8);
    weight=PowerWeight(lastPdf,lp);
   }
   result+=throughput*s.color*s.emission*weight;break;
  }
  if(s.trans>.5) {
   bool entering=dot(rd,Triangles[index].Normal.xyz)<0;
   float3 h=s.N;if(s.rough>.12)h=SampleGgx(-rd,s,false,rng);
   float eta=entering?1/s.ior:s.ior;
   float3 refracted=refract(rd,h,eta);
   float f0=(s.ior-1)/(s.ior+1);f0*=f0;
   float f=Fresnel(f0,saturate(dot(-rd,h))).r;
   if(dot(refracted,refracted)<1e-8||Rand01(rng)<f) {
    rd=normalize(reflect(rd,h));ro=pos+s.Ng*(RayEpsilon*4);
   } else {
    rd=normalize(refracted);ro=pos-s.Ng*(RayEpsilon*4);
    absorption=entering?-log(max(s.color,.01))*(s.ior<1.4?.45:.08)/max(SceneScale*.05,1e-6):0;
   }
   delta=true;continue;
  }
  result+=throughput*DirectLight(s,pos,-rd,rng);
  float pSpec,pCoat;Probabilities(s,pSpec,pCoat);float pick=Rand01(rng);
  float3 next;
  if(pick<pCoat)next=reflect(rd,SampleGgx(-rd,s,true,rng));
  else if(pick<pCoat+pSpec)next=reflect(rd,SampleGgx(-rd,s,false,rng));
  else {
   if(diffuseEvents>=(uint)DiffuseBounces)break;
   diffuseEvents++;next=CosineDirection(s.N,rng);
  }
  float pdf;float3 brdf=EvalBrdf(s,-rd,next,pdf);
  if(pdf<1e-12||dot(s.Ng,next)<=0)break;
  throughput*=brdf*saturate(dot(s.N,next))/pdf;
  if(!all(isfinite(throughput))||max(throughput.r,max(throughput.g,throughput.b))<=0)break;
  lastPdf=pdf;delta=false;
  ro=pos+s.Ng*(RayEpsilon*4);rd=normalize(next);cone=max(cone,s.rough*s.rough*.12);
  if(bounce>=2) {
   float survive=clamp(max(throughput.r,max(throughput.g,throughput.b)),.05,.95);
   if(Rand01(rng)>survive)break;throughput/=survive;
  }
 }
 if(!all(isfinite(result)))result=0;
 float4 contribution=float4(max(0,result),coverage);
 AccumBuffer[pixel]=SampleIndex==0?contribution:AccumBuffer[pixel]+contribution;
}
float3 MeanColor(uint index) {
 float4 acc=AccumBuffer[index];return acc.rgb/max(1,acc.w);
}
[numthreads(8,8,1)]
void CSPathDenoise(uint3 id:SV_DispatchThreadID) {
 if(id.x>=Width||id.y>=Height)return;
 uint pixel=id.y*Width+id.x;float4 guide=NormalDepth[pixel],albedo=AlbedoGuide[pixel],acc=AccumBuffer[pixel];
 float3 center=MeanColor(pixel),col=center;
 if(guide.w>0) {
  bool diffuse=albedo.w<.5;
  float3 modulator=diffuse?max(albedo.rgb,.08):1;
  float3 sum=center/modulator*36;float weight=36;
  int stride=(int)EnvironmentPad;
  [loop]for(int y=-2;y<=2;y++)[loop]for(int x=-2;x<=2;x++) {
   if(x==0&&y==0)continue;
   int2 q=int2(id.xy)+int2(x,y)*stride;
   if(q.x<0||q.x>=(int)Width||q.y<0||q.y>=(int)Height)continue;
   uint neighbor=q.y*Width+q.x;float4 ng=NormalDepth[neighbor],na=AlbedoGuide[neighbor];
   if(ng.w<=0||abs(na.w-albedo.w)>.4)continue;
   float nw=pow(saturate(dot(guide.xyz,ng.xyz)),64);
   float dw=exp(-abs(ng.w-guide.w)/max(RayEpsilon*8,guide.w*.002*stride));
   float3 color=MeanColor(neighbor);
   float3 signal=color/(diffuse?max(na.rgb,.08):1);
   float deltaColor=length(color-center);
   float cw=diffuse?1:exp(-deltaColor*8);
   float kx=x==0?6:abs(x)==1?4:1,ky=y==0?6:abs(y)==1?4:1;
   float w=kx*ky*nw*dw*cw;
   sum+=signal*w;weight+=w;
  }
  col=sum/weight*modulator;
 }
 FilterBuffer[pixel]=float4(col*max(1,acc.w),acc.w);
}
[numthreads(8,8,1)]
void CSPathResolve(uint3 id:SV_DispatchThreadID) {
 if(id.x>=Width||id.y>=Height)return;
 uint pixel=id.y*Width+id.x;float4 acc=AccumBuffer[pixel];float3 col=MeanColor(pixel);
 if(AovMode==0) {
  if(PostBloom>0) {
   float3 glow=0;float weight=0;
   [unroll]for(int y=-1;y<=1;y++)[unroll]for(int x=-1;x<=1;x++) {
    int2 q=clamp(int2(id.xy)+int2(x,y)*3,int2(0,0),int2(Width-1,Height-1));
    float3 light=MeanColor(q.y*Width+q.x);float luminance=dot(light,float3(.2126,.7152,.0722));
    glow+=light*max(0,1-2.0/max(luminance,1e-6));weight++;
   }
   col+=glow*(PostBloom*.04/weight);
  }
  col=pow(AcesToneMap(max(0,col)*Exposure),1/2.2);
 }
 else if(AovMode==1)col=pow(saturate(col),1/2.2);
 col=saturate(col);float alpha=saturate(acc.w/(SampleIndex+1));
 uint r=(uint)(col.r*255+.5),g=(uint)(col.g*255+.5),b=(uint)(col.b*255+.5),a=(uint)(alpha*255+.5);
 OutputBgra[pixel]=(a<<24)|(r<<16)|(g<<8)|b;
}
