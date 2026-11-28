#include "LightingProbe.hlsli"
cbuffer FrameCB : register(b0) {
 row_major float4x4 ViewProj;
 row_major float4x4 ShadowVP;
 float3 CamPos; float Exposure;
 float3 SunDir; float SkyMode;
 float3 SunCol; float GroundMode;
 float3 SkyTop; float GroundZ;
 float3 SkyBot; float SceneSize;
 float FrameSeed; float SunSoftness; float AnalysisMode; float AmbientIntensity;
 float ReliefScale; float IndirectScale; float ShadowMapSize; float InvScreenW;
 float InvScreenH; float SsrEnabled; float SsaoEnabled; float EmissiveStrength;
 float4 SectionPlane;
};
cbuffer LightCB : register(b1) {
 float4 LampPosArea[8];
 float4 LampColor[8];
 float4 LampNormal[8];
};
struct VSIn {
 float3 pos    : POSITION;
 float3 nrm    : NORMAL;
 float2 uv     : TEXCOORD0;
 float4 col    : COLOR0;
 float4 mat    : TEXCOORD1;
 float4 pbrExt : TEXCOORD2;
 float4 edge   : TEXCOORD3;
};
struct VSOut {
 float4 svPos  : SV_POSITION;
 float3 wPos   : TEXCOORD0;
 float3 wNrm   : TEXCOORD1;
 float2 uv     : TEXCOORD2;
 float4 col    : COLOR0;
 float4 mat    : TEXCOORD3;
 float4 shPos  : TEXCOORD4;
 float4 pbrExt : TEXCOORD5;
 float4 edge   : TEXCOORD6;
};
VSOut VSMain(VSIn i) {
 VSOut o;
 o.svPos = mul(float4(i.pos, 1.0), ViewProj);
 o.wPos = i.pos;
 o.wNrm = normalize(i.nrm);
 o.uv = i.uv;
 o.col = i.col;
 o.mat = i.mat;
 o.shPos = mul(float4(i.pos, 1.0), ShadowVP);
 o.pbrExt = i.pbrExt;
 o.edge = i.edge;
 return o;
}
float4 VSShadow(VSIn i) : SV_POSITION {
 return mul(float4(i.pos, 1.0), ShadowVP);
}
Texture2D ShadowMap  : register(t0);
Texture2D MatTex     : register(t1);
Texture2D MatPbrTex  : register(t2);
Texture2D GBufferTex : register(t3);
Texture2D SceneRadiance : register(t4);
Texture2D OpaqueScene : register(t6);
SamplerState SampLinear : register(s0);
SamplerState SampClamp  : register(s1);
float3 EnvDiffuse(float3 n);
float ShadowFactor(float4 shPos,float ndl,float2 screenPos);

struct GBufferOutput {
 float4 normalDepth : SV_Target0;
 float3 radiance : SV_Target1;
};
GBufferOutput PSGBuffer(VSOut i) {
 float3 dp1 = ddx(i.wPos);
 float3 dp2 = ddy(i.wPos);
 if (dot(SectionPlane.xyz, SectionPlane.xyz) > 0.25) {
  clip(dot(i.wPos, SectionPlane.xyz) - SectionPlane.w);
 }
 float3 N = normalize(i.wNrm);
 float3 V = normalize(CamPos - i.wPos);
 if (dot(N, V) < 0.0) N = -N;
 float effMatW = i.mat.w >= 3.5 ? (i.mat.w - 4.0) : i.mat.w;
 float3 tex;
 if (i.mat.w >= 3.5) {
  float ts = max(1e-4, -i.edge.w);
  float3 tw = pow(abs(N), 4.0);
  tw /= max(1e-5, tw.x + tw.y + tw.z);
  float3 tx = MatTex.SampleGrad(SampLinear, float2(i.wPos.y * ts, 1.0 - i.wPos.z * ts), float2(dp1.y, -dp1.z) * ts, float2(dp2.y, -dp2.z) * ts).rgb;
  float3 ty = MatTex.SampleGrad(SampLinear, float2(i.wPos.x * ts, 1.0 - i.wPos.z * ts), float2(dp1.x, -dp1.z) * ts, float2(dp2.x, -dp2.z) * ts).rgb;
  float3 tz = MatTex.SampleGrad(SampLinear, float2(i.wPos.x * ts, 1.0 - i.wPos.y * ts), float2(dp1.x, -dp1.y) * ts, float2(dp2.x, -dp2.y) * ts).rgb;
  tex = tx * tw.x + ty * tw.y + tz * tw.z;
 } else {
  tex = MatTex.Sample(SampLinear, float2(i.uv.x, 1.0-i.uv.y)).rgb;
 }
 float3 albedo = pow(saturate(i.col.rgb * lerp(1.0, tex, saturate(effMatW))), 2.2);
 GBufferOutput o;
 o.normalDepth = float4(N, min(64000.0, length(CamPos-i.wPos)/SceneSize));
 float nl=saturate(dot(N,SunDir));
 float visibility=ShadowFactor(i.shPos,nl,i.svPos.xy);
 float3 fill=EnvDiffuse(N);
 o.radiance=albedo*(fill+SunCol*(nl*visibility*0.318309886)+i.mat.z*EmissiveStrength*3.2);
 return o;
}
float SoftBox(float3 d, float3 center, float2 halfExt, float softness, float3 col) {
 float3 n = normalize(center);
 float denom = dot(d, n);
 if (denom <= 0.01) return 0.0;
 float3 up = abs(n.z) < 0.9 ? float3(0, 0, 1) : float3(0, 1, 0);
 float3 u = normalize(cross(up, n));
 float3 v = cross(n, u);
 float3 hit = d / denom - n;
 float2 p = float2(dot(hit, u), dot(hit, v));
 float2 q = abs(p) - halfExt;
 float dist = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0);
 return smoothstep(softness, -softness * 0.25, dist);
}
float Hash21(float2 p) {
 float3 p3 = frac(float3(p.xyx) * 0.1031);
 p3 += dot(p3, p3.yzx + 33.33);
 return frac((p3.x + p3.y) * p3.z);
}
float SmoothNoise2(float2 p) {
 float2 i = floor(p);
 float2 f = frac(p);
 f = f * f * (3.0 - 2.0 * f);
 float a = Hash21(i);
 float b = Hash21(i + float2(1.0, 0.0));
 float c = Hash21(i + float2(0.0, 1.0));
 float d = Hash21(i + float2(1.0, 1.0));
 return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}
float Fbm2(float2 p) {
 float v = 0.0, a = 0.5;
 [unroll] for (int k = 0; k < 4; k++) {
  v += a * SmoothNoise2(p);
  p = p * 2.03 + float2(1.7, 9.2);
  a *= 0.5;
 }
 return v;
}
float3 EnvColor(float3 d, float rough) {
 if(ProbeX.w>0.5)return ProbeRadiance(d,rough);
 float rMix = saturate(rough * 1.15);
 float3 sharpSky = lerp(SkyBot, SkyTop, pow(saturate(d.z), 0.72));
 float horizonGlow = exp(-abs(d.z) * 5.5) * 0.22;
 sharpSky += lerp(SkyBot, SunCol * 0.55, 0.4) * horizonGlow;
 if (d.z < 0.0) {
  float3 groundCol = lerp(float3(0.28, 0.27, 0.24), SkyBot * 0.45, 0.35);
  sharpSky = lerp(SkyBot * 0.65, groundCol, saturate(-d.z * 2.2));
 }
 if (SkyMode > 0.5) {
  float sweep = smoothstep(-0.6,0.35,d.z);
  sharpSky = lerp(float3(0.62,0.60,0.57),float3(0.22,0.26,0.31),sweep);
  float sbBlur = lerp(0.14, 0.72, rMix);
  sharpSky += float3(1.18,1.13,1.06) * SoftBox(d,float3(-0.42,-0.92,0.06),float2(0.78,0.28),sbBlur,1.0) * (1.0-rMix*0.45);
  sharpSky += float3(2.15, 2.10, 2.02) * SoftBox(d, float3(0.25, -0.35, 0.90), float2(0.58, 0.36), sbBlur, 1.0) * lerp(1.0, 0.42, rMix);
  sharpSky += float3(1.25, 1.38, 1.58) * SoftBox(d, float3(-0.85, 0.40, 0.35), float2(0.42, 0.56), sbBlur + 0.04, 1.0) * lerp(1.0, 0.48, rMix);
  sharpSky += float3(1.05, 0.98, 0.90) * SoftBox(d, float3(0.75, 0.55, 0.25), float2(0.34, 0.48), sbBlur + 0.04, 1.0) * lerp(1.0, 0.48, rMix);
  sharpSky += float3(0.55, 0.62, 0.72) * saturate(d.z * 0.5 + 0.5) * rMix * 0.45;
  return sharpSky*AmbientIntensity;
 }
 if (d.z > 0.03 && rMix < 0.85) {
  float2 cUv = d.xy / (d.z + 0.18) * 1.8;
  float c1 = Fbm2(cUv * 1.35 + float2(3.1, 7.4));
  float c2 = Fbm2(cUv * 2.70 - float2(1.9, 4.2));
  float cloud = saturate((c1 * 0.7 + c2 * 0.3 - 0.46) * 2.6) * saturate((d.z - 0.03) * 3.5) * (1.0 - rMix * 0.85);
  float3 cloudCol = lerp(float3(0.96, 0.98, 1.00), SunCol * 0.85, 0.28);
  sharpSky = lerp(sharpSky, cloudCol, cloud * 0.36);
 }
 float sunDot = max(0.0, dot(d, normalize(SunDir)));
 float lobe1 = pow(sunDot, lerp(16.0, 2.5, rMix)) * 0.24;
 float lobe2 = pow(sunDot, lerp(220.0, 8.0, rMix)) * lerp(1.05, 0.14, rMix);
 float3 blurrySky = lerp(float3(0.28, 0.27, 0.25), SkyBot * 0.72 + SkyTop * 0.32, saturate(d.z * 0.5 + 0.5));
 float3 baseEnv = lerp(sharpSky, blurrySky, saturate(rough * 0.85));
 return (baseEnv+SunCol*(lobe1+lobe2))*AmbientIntensity;
}
float3 EnvBRDFApprox(float3 F0, float rough, float ndv) {
 float4 c0 = float4(-1.0, -0.0275, -0.572, 0.022);
 float4 c1 = float4(1.0, 0.0425, 1.04, -0.04);
 float4 r = rough * c0 + c1;
 float a004 = min(r.x * r.x, exp2(-9.28 * ndv)) * r.x + r.y;
 float2 AB = float2(-1.04, 1.04) * a004 + r.zw;
 return F0 * AB.x + AB.y;
}
float3 EnvDiffuse(float3 n) {
 if(ProbeX.w>0.5)return ProbeIrradiance(n);
 float3 upCol = lerp(SkyBot, float3(0.95, 0.96, 0.98), 0.55) * 0.58 + SkyTop * 0.22;
 float3 dnCol = float3(0.28, 0.26, 0.24);
 return lerp(dnCol, upCol, n.z * 0.5 + 0.5)*AmbientIntensity;
}
float ShadowFactor(float4 shPos, float ndl, float2 screenPos) {
 float3 proj = shPos.xyz / max(1e-5, shPos.w);
 float2 suv = proj.xy * float2(0.5, -0.5) + 0.5;
 if (suv.x < 0.005 || suv.x > 0.995 || suv.y < 0.005 || suv.y > 0.995 || proj.z < 0.0 || proj.z > 1.0) return 1.0;
 float smSize = max(1024.0, ShadowMapSize);
 float bias = max(0.00008,0.00030*(1.0-ndl));
 float lit = 0.0;
 float wsum = 0.0;
 float angle = frac(sin(dot(screenPos, float2(12.9898, 78.233)) + FrameSeed * 1.6180339) * 43758.5453) * 6.2831853;
 float cs = cos(angle), sn = sin(angle);
 float spread = clamp(SunSoftness, 0.2, 5.0) * (smSize / 2048.0) * 2.4;
 int maxIdx = (int)(smSize - 1.0);
 int2 baseCoord = int2(suv * smSize);
 [unroll] for (int x = -2; x <= 2; x++) {
  [unroll] for (int y = -2; y <= 2; y++) {
   float w = 1.0 / (1.0 + 0.35 * (x * x + y * y));
   float2 rot = float2(x * cs - y * sn, x * sn + y * cs) * spread;
   int2 c = clamp(baseCoord + int2(round(rot.x), round(rot.y)), int2(0, 0), int2(maxIdx, maxIdx));
   float d = ShadowMap.Load(int3(c, 0)).r;
   lit += ((proj.z - bias <= d) ? 1.0 : 0.0) * w;
   wsum += w;
  }
 }
 return lit / wsum;
}
float ComputeSSAO(float3 wPos, float3 N, float viewDist, float2 screenPos) {
 if (SsaoEnabled < 0.5) return 1.0;
 float3 up = abs(N.z) < 0.9 ? float3(0, 0, 1) : float3(0, 1, 0);
 float3 T = normalize(cross(up, N));
 float3 B = cross(N, T);
 float radius = clamp(SceneSize * 0.045, max(0.02, viewDist * 0.018), max(0.05, viewDist * 0.14));
 float bias = max(0.002, viewDist * 0.0025);
 float rotAngle = frac(sin(dot(screenPos, float2(19.313, 47.917)) + FrameSeed * 2.71828) * 43758.5453) * 6.2831853;
 float occ = 0.0;
 [unroll] for (int k = 0; k < 12; k++) {
  float fk = (float)k;
  float r = sqrt((fk + 0.5) / 12.0);
  float ang = fk * 2.3999632 + rotAngle;
  float elev = 0.25 + 0.70 * frac(fk * 0.381966 + 0.17);
  float rHoriz = sqrt(max(0.0, 1.0 - elev * elev));
  float3 dir = T * (cos(ang) * rHoriz) + B * (sin(ang) * rHoriz) + N * elev;
  float scale = (0.2 + 0.8 * r * r) * radius;
  float3 sp = wPos + dir * scale;
  float4 sc = mul(float4(sp, 1.0), ViewProj);
  float2 suv = sc.xy / max(1e-4, sc.w) * float2(0.5, -0.5) + 0.5;
  float4 g = GBufferTex.SampleLevel(SampClamp, suv, 0);
  float spDist = length(sp - CamPos);
  float hitDist = g.w * SceneSize;
  bool valid = (suv.x > 0.01 && suv.x < 0.99 && suv.y > 0.01 && suv.y < 0.99 && g.w > 0.0 && spDist > 0.001);
  float diff = spDist - hitDist;
  float rangeW = smoothstep(radius * 2.6, 0.0, abs(diff));
  float contrib = (valid && diff > bias) ? rangeW : 0.0;
  occ += contrib;
 }
 return saturate(1.0 - (occ / 12.0) * 1.45);
}
float4 TraceSSR(float3 wPos, float3 N, float3 R, float viewDist, float3 L) {
 if (SsrEnabled < 0.5) return float4(0, 0, 0, 0);
 float baseStep = clamp(SceneSize * 0.018, 0.02, max(0.1, viewDist * 0.08));
 float3 origin = wPos + N * max(0.004, viewDist * 0.002);
 float marchDist = baseStep;
 [unroll] for (int s = 0; s < 10; s++) {
  float stepLen = baseStep * pow(1.38, (float)s);
  marchDist += stepLen;
  float3 rp = origin + R * marchDist;
  float4 rc = mul(float4(rp, 1.0), ViewProj);
  float2 ruv = rc.xy / max(1e-4, rc.w) * float2(0.5, -0.5) + 0.5;
  if (ruv.x < 0.02 || ruv.x > 0.98 || ruv.y < 0.02 || ruv.y > 0.98 || rc.w <= 0.001) break;
  float4 g = GBufferTex.SampleLevel(SampClamp, ruv, 0);
  float rpDist = length(rp - CamPos);
  float hitDist = g.w * SceneSize;
  if (g.w > 0.0 && rpDist > hitDist && (rpDist - hitDist) < stepLen * 1.85 && dot(R, g.xyz) < 0.35) {
   float3 bounceCol = SceneRadiance.SampleLevel(SampClamp, ruv, 0).rgb;
   float fade = (1.0 - (float)s / 10.0) * smoothstep(0.0, 0.08, min(min(ruv.x, 1.0 - ruv.x), min(ruv.y, 1.0 - ruv.y)));
   return float4(bounceCol, saturate(fade * 0.72));
  }
 }
 return float4(0, 0, 0, 0);
}
float3 ACES(float3 x) {
 return saturate((x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14));
}
float4 TransmittedScene(float3 pos,float3 view,float3 normal,float eta,float rough,float2 uv,float viewDist) {
 if(SsrEnabled<0.5)return 0.0;
 float backgroundDist=GBufferTex.SampleLevel(SampClamp,uv,0).w*SceneSize;
 if(backgroundDist<=viewDist)return 0.0;
 float3 ray=refract(-view,normal,eta);
 float lengthInView=min(backgroundDist-viewDist,SceneSize*.6)/max(0.35,dot(ray,-view));
 float4 clip=mul(float4(pos+ray*lengthInView,1),ViewProj);
 if(clip.w<=0.0)return 0.0;
 float2 dst=clip.xy/clip.w*float2(.5,-.5)+.5;
 float edge=min(min(dst.x,1.0-dst.x),min(dst.y,1.0-dst.y));
 if(edge<=0.0)return 0.0;
 float hit=GBufferTex.SampleLevel(SampClamp,dst,0).w*SceneSize;
 if(hit>0.0 && hit<viewDist)dst=uv;
 float4 sampleColor=OpaqueScene.SampleLevel(SampClamp,dst,0);
 if(rough>0.15) {
  float2 blur=float2(InvScreenW,InvScreenH)*min(6.0,rough*lengthInView/max(viewDist,0.001)*80.0);
  sampleColor=(sampleColor*2.0+OpaqueScene.SampleLevel(SampClamp,dst+blur,0)+OpaqueScene.SampleLevel(SampClamp,dst-blur,0)
     +OpaqueScene.SampleLevel(SampClamp,dst+float2(blur.x,-blur.y),0)+OpaqueScene.SampleLevel(SampClamp,dst+float2(-blur.x,blur.y),0))/6.0;
 }
 // Recover scene light from the tone-mapped opaque pass before applying absorption.
 float3 radiance=sampleColor.rgb/max(sampleColor.a,0.001);
 return float4(radiance,sampleColor.a*smoothstep(0.0,0.035,edge));
}
float4 PSMain(VSOut i) : SV_TARGET {
 // Compute screen derivatives before any conditional branches (required by ps_4_0)
 float3 dp1 = ddx(i.wPos);
 float3 dp2 = ddy(i.wPos);
 float2 duv1 = ddx(i.uv);
 float2 duv2 = ddy(i.uv);
 float3 dndx = ddx(i.wNrm);
 float3 dndy = ddy(i.wNrm);
 float minEdge = min(i.edge.x, min(i.edge.y, i.edge.z));
 float dEdgeX = ddx(minEdge);
 float dEdgeY = ddy(minEdge);
 if (dot(SectionPlane.xyz, SectionPlane.xyz) > 0.25) {
  clip(dot(i.wPos, SectionPlane.xyz) - SectionPlane.w);
 }

 float3 N = normalize(i.wNrm);
 float3 V = normalize(CamPos - i.wPos);
 if (dot(N, V) < 0.0) N = -N;
 float3 L = normalize(SunDir);
 float3 H = normalize(V + L);
 float viewDist = length(CamPos - i.wPos);

 // Procedural CAD Sharp-Edge Micro-Beveling (rounds sharp polygon boundary edges like rounded studio models)
 if (minEdge < 0.035 && i.edge.w < 0.5) {
  float3 edgeGrad = dEdgeX * dp1 + dEdgeY * dp2;
  float3 inPlane = edgeGrad - N * dot(edgeGrad, N);
  float gLen = length(inPlane);
  if (gLen > 1e-7) {
   float3 inward = inPlane / gLen;
   float bt = saturate((0.035 - minEdge) / 0.035);
   bt = bt * bt * (3.0 - 2.0 * bt);
   N = normalize(N - inward * (bt * 0.34));
   H = normalize(V + L);
  }
 }

 float effMatW = i.mat.w >= 3.5 ? (i.mat.w - 4.0) : i.mat.w;
 float2 texUV = float2(i.uv.x, 1.0 - i.uv.y);
 float4 texCol;
 float4 pbrSample;
 if (i.mat.w >= 3.5) {
  float ts = max(1e-4, -i.edge.w);
  float3 tw = pow(abs(N), 4.0);
  tw /= max(1e-5, tw.x + tw.y + tw.z);
  float2 ux = float2(i.wPos.y * ts, 1.0 - i.wPos.z * ts);
  float2 uy = float2(i.wPos.x * ts, 1.0 - i.wPos.z * ts);
  float2 uz = float2(i.wPos.x * ts, 1.0 - i.wPos.y * ts);
  texCol = MatTex.SampleGrad(SampLinear, ux, float2(dp1.y, -dp1.z) * ts, float2(dp2.y, -dp2.z) * ts) * tw.x
         + MatTex.SampleGrad(SampLinear, uy, float2(dp1.x, -dp1.z) * ts, float2(dp2.x, -dp2.z) * ts) * tw.y
         + MatTex.SampleGrad(SampLinear, uz, float2(dp1.x, -dp1.y) * ts, float2(dp2.x, -dp2.y) * ts) * tw.z;
  pbrSample = MatPbrTex.SampleGrad(SampLinear, ux, float2(dp1.y, -dp1.z) * ts, float2(dp2.y, -dp2.z) * ts) * tw.x
            + MatPbrTex.SampleGrad(SampLinear, uy, float2(dp1.x, -dp1.z) * ts, float2(dp2.x, -dp2.z) * ts) * tw.y
            + MatPbrTex.SampleGrad(SampLinear, uz, float2(dp1.x, -dp1.y) * ts, float2(dp2.x, -dp2.y) * ts) * tw.z;
 } else {
  texCol = MatTex.Sample(SampLinear, texUV);
  pbrSample = MatPbrTex.Sample(SampLinear, texUV);
 }
 float3 baseCol = lerp(i.col.rgb, texCol.rgb * i.col.rgb, saturate(effMatW));
 float3 albedo = pow(max(baseCol, 0.001), 2.2);

 // Build orthonormal tangent frame aligned with actual surface UVs
 float detSign = sign(duv1.x * duv2.y - duv1.y * duv2.x);
 float3 T = (dp1 * duv2.y - dp2 * duv1.y) * detSign;
 float3 vAxis = (dp2 * duv1.x - dp1 * duv2.x) * detSign;
 T -= N * dot(N,T);
 float3 B;
 if (dot(T,T) > 1e-20) {
  T = normalize(T);
  B = cross(N,T);
  if (dot(B,vAxis) < 0.0) B = -B;
 } else {
  T = normalize(cross(N, abs(N.z) < 0.9 ? float3(0, 0, 1) : float3(0, 1, 0)));
  B = cross(N, T);
 }

 float uvRate = max(length(duv1), length(duv2));
 float reliefFade = saturate(1.0 - uvRate * 28.0);
 float3 nGeom = N;
 if (effMatW > 0.5 && reliefFade > 0.01 && ReliefScale > 0.01) {
  float2 nXY = (pbrSample.rg * 2.0 - 1.0) * clamp(ReliefScale, 0.0, 3.0) * reliefFade * 1.15;
  N = normalize(N + T * nXY.x + B * nXY.y);
 }

 float geomRough = sqrt(saturate(max(dot(dndx, dndx), dot(dndy, dndy))));
 bool scanned = effMatW > 1.5;
 bool isMortar = !scanned && (effMatW > 0.5) && (pbrSample.b > 0.92);
 float roughMod = (effMatW > 0.5) ? (pbrSample.b - 0.5) * 0.42 : 0.0;
 float rough = clamp(max(scanned ? pbrSample.b : i.mat.x+roughMod, geomRough*0.55),0.04,0.98);
 if (isMortar) rough = max(rough, 0.88);
 float metal = isMortar ? 0.0 : saturate(i.mat.y);
 float emis = i.mat.z * EmissiveStrength;
 float cavityAo = (effMatW > 0.5) ? lerp(0.55, 1.0, pbrSample.a) : 1.0;

 // Anisotropic brushed metal or clear-coat encoding in i.pbrExt.w
 float aniso = i.pbrExt.w < -0.02 ? saturate(-i.pbrExt.w) : 0.0;
 float3 F0 = i.mat.y > 0.5 ? lerp(albedo, i.pbrExt.rgb, 0.65) : i.pbrExt.rgb;
 if (isMortar) F0 = float3(0.03, 0.03, 0.03);

 float ndv = max(dot(N, V), 0.001);
 float ndl = max(dot(N, L), 0.0);
 float ndh = max(dot(N, H), 0.0);
 float vdh = max(dot(V, H), 0.0);

 float a = rough * rough;
 float ax = max(0.002, a * (1.0 + aniso * 0.85));
 float ay = max(0.002, a * (1.0 - aniso * 0.72));
 float D;
 if (aniso > 0.05) {
  float tdh = dot(T, H);
  float bdh = dot(B, H);
  float dAni = (tdh * tdh) / (ax * ax) + (bdh * bdh) / (ay * ay) + ndh * ndh;
  D = 1.0 / max(3.14159265 * ax * ay * dAni * dAni, 1e-5);
 } else {
  float a2 = a * a;
  float denom = ndh * ndh * (a2 - 1.0) + 1.0;
  D = a2 / max(3.14159265 * denom * denom, 1e-5);
 }
 float k = (rough + 1.0) * (rough + 1.0) / 8.0;
 float G = (ndv / (ndv * (1.0 - k) + k)) * (ndl / (ndl * (1.0 - k) + k));
 float3 F = F0 + (1.0 - F0) * pow(1.0 - vdh, 5.0);

 float3 spec = (D * G * F) / max(4.0 * ndv * ndl, 0.001);
 // Kulla-Conty multi-scattering energy compensation (eliminates dark metallic edges)
 float3 ess = EnvBRDFApprox(F0, rough, ndv);
 float ems = 1.0 - max(ess.r, max(ess.g, ess.b));
 spec += spec * ems * F0 * 0.55;

 float3 kD = (1.0 - F) * (1.0 - metal);
 float shadow = ShadowFactor(i.shPos, ndl, i.svPos.xy);
 float effShadow = i.edge.w > 0.5 ? lerp(0.48, 1.0, shadow) : lerp(0.10, 1.0, shadow);
 float3 direct=(kD*albedo/3.14159265+spec*(ProbeX.w>.5?0:1))*SunCol*ndl*effShadow;
 if (EmissiveStrength > 0.0 && i.mat.z < 0.5) {
  [loop] for (int lamp = 0; lamp < 8; ++lamp) {
   float area = LampPosArea[lamp].w;
   if (area <= 0.0) break;
   float3 toLamp = LampPosArea[lamp].xyz - i.wPos;
   float dist2 = max(dot(toLamp,toLamp), 1e-12);
   float3 wi = toLamp * rsqrt(dist2);
   float incidence = saturate(dot(N,wi));
   float projectedArea = area * abs(dot(LampNormal[lamp].xyz,wi));
   float solidAngle = projectedArea / (dist2 + area / 3.14159);
   float3 halfV = normalize(wi + V);
   float alpha2 = clamp(a*a + area / (dist2 * 6.28318 + area), 0.002, 1.0);
   float nh = saturate(dot(N,halfV));
   float d = nh*nh*(alpha2-1.0)+1.0;
   float3 fl = F0 + (1.0-F0) * pow(1.0-saturate(dot(wi,halfV)),5.0);
   float3 localSpec = fl * alpha2 / max(0.002, 12.56637*d*d*(incidence*(1.0-k)+k)*(ndv*(1.0-k)+k));
   direct += ((1.0-fl)*(1.0-metal)*albedo/3.14159 + localSpec) * LampColor[lamp].rgb * (4.5*EmissiveStrength*incidence*solidAngle);
  }
 }
 if (i.edge.w > 0.5) {
  float backLit = saturate(dot(normalize(float3(-N.x, -N.y, max(0.35, N.z))), L));
  float3 sss = float3(albedo.r * 1.18, albedo.g * 1.28, albedo.b * 0.64);
  direct += sss * SunCol * (backLit * 0.28 * effShadow);
 }

 float3 R = reflect(-V, N);
 if (AnalysisMode > 0.5) {
  if (AnalysisMode < 1.5) {
   float stripe = smoothstep(-0.08, 0.08, sin(R.z * 28.0 + R.x * 10.0));
   return float4(lerp(float3(0.06, 0.07, 0.09), float3(0.95, 0.97, 1.0), stripe), 1.0);
  } else if (AnalysisMode < 2.5) {
   float curv = saturate(geomRough * 4.5);
   return float4(lerp(float3(0.10, 0.35, 0.75), float3(0.95, 0.25, 0.12), curv), 1.0);
  } else {
   float draft = dot(N, float3(0, 0, 1));
   float3 dcol = draft > 0.05 ? lerp(float3(0.95, 0.82, 0.18), float3(0.16, 0.72, 0.36), saturate(draft * 2.0)) : float3(0.86, 0.22, 0.20);
   return float4(dcol, 1.0);
  }
 }

 float ambScale = max(0.05, AmbientIntensity);
 float indScale = IndirectScale > 0.01 ? 1.0 : 0.35;
 float ssao = ComputeSSAO(i.wPos, nGeom, viewDist, i.svPos.xy);
 float3 envDiff=EnvDiffuse(N)*indScale;
 float3 envSpec=ProbeX.w>.5?ProbeReflection(R,rough,shadow):EnvColor(R,rough);

 float coatWeight = (!isMortar && metal < 0.1 && i.pbrExt.w > 0.02) ? saturate(i.pbrExt.w) : 0.0;
 if (effMatW < 0.1 && metal < 0.1 && i.mat.x < 0.28) coatWeight = max(coatWeight, saturate((0.28 - i.mat.x) * 3.2));

 // Real Screen-Space Reflections blended with HDRI reflection for shiny surfaces
 if (i.col.a >= 0.99 && (rough < 0.42 || coatWeight > 0.15)) {
  float4 ssr = TraceSSR(i.wPos, nGeom, R, viewDist, L);
  float ssrMix = ssr.a * saturate(1.0 - rough * 2.2) * (i.col.a < 0.99 ? 0.75 : 0.65);
  envSpec = lerp(envSpec, ssr.rgb * ambScale * 1.15, ssrMix);
 }

 float horizonFade = saturate(1.0 + 1.3 * dot(R, nGeom));
 horizonFade *= horizonFade;
 float groundContactAo = (GroundMode > 0.5 && i.wPos.z > GroundZ + 0.001) ? lerp(0.64, 1.0, saturate((i.wPos.z - GroundZ) / max(0.05, SceneSize * 0.045))) : 1.0;
 float totalAo = min(groundContactAo, ssao) * cavityAo;
 float3 ambient = (kD * albedo * envDiff + ess * envSpec * horizonFade * (metal > 0.5 ? 1.25 : 1.0)) * totalAo;

 // Clear Coat Dielectric Lobe (Porcelain, Marble, Glossy Ceramic, Car-paint)
 if (coatWeight > 0.01) {
  float Fc = 0.04 + 0.96 * pow(1.0 - ndv, 5.0);
  float3 coatEnv=ProbeX.w>.5?ProbeReflection(R,.05,shadow):EnvColor(R,.05);
  float coatSun=ProbeX.w>.5?0:pow(ndh,320.0)*1.15*shadow;
  float3 coatSpec = (coatEnv * Fc * horizonFade + SunCol * coatSun * Fc) * totalAo;
  ambient = ambient * (1.0 - coatWeight * Fc * 0.65) + coatSpec * coatWeight;
 }

 float outAlpha = i.col.a;
 if (outAlpha < 0.99) {
  if (outAlpha > 0.55) {
   float wScale = 6.28318 / max(1.0, SceneSize * 0.06);
   float3 wN = normalize(N + float3(sin(i.wPos.x * wScale + i.wPos.y * wScale * 0.4) * 0.045, cos(i.wPos.y * wScale - i.wPos.x * wScale * 0.35) * 0.045, 0.0));
   float3 wR = reflect(-V, wN);
   float wFres = 0.02 + 0.98 * pow(1.0 - max(dot(wN, V), 0.001), 5.0);
   float wSun = pow(max(0.0, dot(wR, L)), 200.0) * 2.1;
   float4 wSsr = TraceSSR(i.wPos, wN, wR, viewDist, L);
   float3 wEnv=lerp(ProbeX.w>.5?ProbeReflection(wR,.04,shadow):EnvColor(wR,.04),wSsr.rgb,wSsr.a*.6);
   float2 screenUV=i.svPos.xy*float2(InvScreenW,InvScreenH);
   float4 bed = TransmittedScene(i.wPos,V,wN,1.0/1.333,rough,screenUV,viewDist);
   float bedDistance=GBufferTex.SampleLevel(SampClamp,screenUV,0).w*SceneSize;
   float thickness=bedDistance>viewDist ? min(5.0,(bedDistance-viewDist)/max(SceneSize*0.12,0.0001)) : 1.0;
   float3 transmittance=exp(-thickness*((1.0-albedo)*float3(1.5,0.86,0.54)+0.04));
   float absorption=1.0-dot(transmittance,float3(0.2126,0.7152,0.0722));
   float coverage=saturate(wFres+(1.0-wFres)*(absorption+bed.a*(1.0-absorption)));
   direct=ProbeX.w>.5?0:SunCol*wSun*shadow*wFres/max(coverage,0.02);
   ambient=(wEnv*wFres+(1.0-wFres)*(bed.rgb*bed.a*transmittance+albedo*envDiff*(1.0-transmittance)))/max(coverage,0.02);
   outAlpha=coverage;
  } else {
   float fres = 0.04 + 0.96 * pow(1.0 - ndv, 5.0);
   float4 gSsr = TraceSSR(i.wPos, nGeom, R, viewDist, L);
   float3 gEnv=lerp(ProbeX.w>.5?ProbeReflection(R,rough,shadow):EnvColor(R,rough),gSsr.rgb,gSsr.a*(1-rough));
   float4 through = TransmittedScene(i.wPos,V,N,1.0/1.52,rough,i.svPos.xy*float2(InvScreenW,InvScreenH),viewDist);
   float3 tint = pow(max(albedo,0.01), 0.15/max(ndv,0.3));
   direct *= 0.22;
   float coverage = saturate(0.14 + rough*0.45 + fres + through.a*(1.0-fres));
   ambient=(gEnv*fres+tint*(through.rgb*through.a+albedo*envDiff*rough*0.18)*(1.0-fres))/max(coverage,0.01);
   outAlpha = coverage;
  }
 }

 float3 color=direct+ambient+albedo*emis*3.2;
 float fog = saturate(1.0 - exp(-max(0.0, viewDist - SceneSize * 3.5) / max(1.0, SceneSize * 12.0)));
 color=lerp(color,EnvColor(normalize(i.wPos-CamPos),0.15),fog);
 return float4(min(max(color,0.0),240.0),outAlpha);
}

// A fullscreen triangle uses the resolved scene colour as the sample source.
float4 VSScreen(uint id : SV_VertexID) : SV_Position {
 return float4(id == 1 ? 3.0 : -1.0, id == 2 ? -3.0 : 1.0, 0.0, 1.0);
}
float4 PSSky(float4 pos:SV_Position):SV_Target {
 float2 ndc=pos.xy*float2(InvScreenW,InvScreenH)*float2(2,-2)+float2(-1,1);
 float3 dir=CameraForward.xyz;
 if(CameraForward.w>0.5)dir=normalize(dir+CameraRight.xyz*(ndc.x*CameraRight.w)+CameraUp.xyz*(ndc.y*CameraUp.w));
 return float4(ProbeX.w>.5?ProbeBackground(dir):EnvColor(dir,0),1);
}
Texture2D PostSource : register(t5);
cbuffer PostCB : register(b2) {
 float SampleCount; float Denoise; float Bloom; float PostPad;
};
float4 PSAccumulate(float4 pos : SV_Position) : SV_Target {
 float4 s = PostSource.Load(int3(int2(pos.xy),0));
 return s;
}
float4 MeanSample(int2 p) {
 float4 s = PostSource.Load(int3(p,0));
 return float4(s.rgb/max(s.a,1e-5),saturate(s.a/SampleCount));
}
float4 PSResolve(float4 pos : SV_Position) : SV_Target {
 int2 p = int2(pos.xy);
 float4 center = MeanSample(p);
 if(center.a<=0.0)return 0.0;
 float3 sum = center.rgb, glow = 0.0;
 float weight = 1.0;
 uint w,h;
 PostSource.GetDimensions(w,h);
 [unroll] for(int y=-1;y<=1;y++) [unroll] for(int x=-1;x<=1;x++) {
  if (x==0 && y==0) continue;
  float4 n = MeanSample(clamp(p+int2(x,y),int2(0,0),int2(w-1,h-1)));
  float diff = dot(abs(n.rgb-center.rgb),float3(1,1,1));
  float k = 0.45*saturate(1.0-diff*9.1)*saturate(1.0-abs(n.a-center.a)*15.0)*Denoise;
  weight += k; sum += k*n.rgb;
  glow += n.rgb*n.a*max(0.0,dot(n.rgb,float3(0.2126,0.7152,0.0722))-0.78);
 }
 float3 radiance=sum/weight+glow*(Bloom*0.008);
 float3 mapped=AnalysisMode>0.5?saturate(radiance):pow(ACES(radiance*Exposure),1.0/2.2);
 return float4(mapped,center.a);
}
