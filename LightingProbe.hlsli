Texture2D ProbeFill : register(t7);
Texture2D ProbeKey : register(t8);
Texture2D ProbeDiffuse : register(t9);
Texture2D ProbeBackgroundTexture:register(t10);
SamplerState ProbeSampler : register(s2);
cbuffer ProbeCB : register(b3) {
 float4 ProbeX;
 float4 ProbeY;
 float4 ProbeZ;
 float4 ProbeFlux;
 float4 CameraForward;
 float4 CameraRight;
 float4 CameraUp;
 float4 BackgroundX;
 float4 BackgroundY;
};
float2 ProbeUV(float3 dir) {
 float3 p=float3(dot(dir,ProbeX.xyz),dot(dir,ProbeY.xyz),dot(dir,ProbeZ.xyz));
 return float2(0.5+atan2(p.y,p.x)*0.159154943,acos(clamp(p.z,-1.0,1.0))*0.318309886);
}
float3 ProbeRadiance(float3 dir,float rough) {
 float2 uv=ProbeUV(dir);
 float mip=saturate(rough)*ProbeFlux.w;
 return ProbeFill.SampleLevel(ProbeSampler,uv,mip).rgb*ProbeZ.w
       +ProbeKey.SampleLevel(ProbeSampler,uv,mip).rgb*ProbeY.w;
}
float3 ProbeReflection(float3 dir,float rough,float visibility) {
 float2 uv=ProbeUV(dir);float mip=saturate(rough)*ProbeFlux.w;
 return ProbeFill.SampleLevel(ProbeSampler,uv,mip).rgb*ProbeZ.w
       +ProbeKey.SampleLevel(ProbeSampler,uv,mip).rgb*(ProbeY.w*visibility);
}
float3 ProbeIrradiance(float3 normal) {
 return ProbeDiffuse.SampleLevel(ProbeSampler,ProbeUV(normal),0).rgb*ProbeZ.w;
}
float3 ProbeBackground(float3 dir) {
 if(BackgroundX.w<.5)return ProbeRadiance(dir,0);
 float2 uv=float2(.5+atan2(dot(dir,BackgroundY.xyz),dot(dir,BackgroundX.xyz))*.159154943,acos(clamp(dir.z,-1.0,1.0))*.318309886);
 float3 logarithmic=ProbeBackgroundTexture.SampleLevel(ProbeSampler,uv,0).rgb;
 return (exp2(logarithmic*8)-1)*(.125*ProbeZ.w);
}
