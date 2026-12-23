#ifndef MUSASABI_PASSES_INCLUDED
#define MUSASABI_PASSES_INCLUDED
// 呼び出し側で MsVert(Attributes, out Varyings, inout positionWS) と MsClip(Varyings) を用意しておく
float3 _LightDirection;
struct SVar { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 n : TEXCOORD1; half4 col : COLOR; UNITY_VERTEX_OUTPUT_STEREO };
SVar MsShadowVert(Attributes i)
{
    SVar o = (SVar)0; UNITY_SETUP_INSTANCE_ID(i); float3 wp = MsDeform(i); float3 n = TransformObjectToWorldNormal(i.normalOS);
    o.cs = TransformWorldToHClip(ApplyShadowBias(wp, n, _LightDirection));
    #if UNITY_REVERSED_Z
    o.cs.z = min(o.cs.z, o.cs.w * UNITY_NEAR_CLIP_VALUE);
    #else
    o.cs.z = max(o.cs.z, o.cs.w * UNITY_NEAR_CLIP_VALUE);
    #endif
    o.uv = i.uv; o.n = n; o.col = i.color; return o;
}
SVar MsDepthVert(Attributes i) { SVar o = (SVar)0; UNITY_SETUP_INSTANCE_ID(i); float3 wp = MsDeform(i); o.cs = TransformWorldToHClip(wp); o.uv = i.uv; o.n = TransformObjectToWorldNormal(i.normalOS); o.col = i.color; return o; }
half4 MsDepthFrag(SVar i) : SV_Target { MsClip(i.uv, i.cs); return 0; }
half4 MsDepthNormalsFrag(SVar i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target { MsClip(i.uv, i.cs); return half4(normalize(i.n), 0); }
#endif
