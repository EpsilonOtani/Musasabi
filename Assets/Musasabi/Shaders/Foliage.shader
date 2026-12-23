Shader "Musasabi/Foliage"
{
    Properties
    {
        [MainTexture] _BaseMap("葉 (A=切り抜き)", 2D) = "white" {}
        [NoScaleOffset] _NormalMap("ノーマル", 2D) = "bump" {}
        [MainColor] _Color("色", Color) = (1,1,1,1) _ColorB("個体差の色", Color) = (1,1,1,1)
        _Cutoff("切り抜き", Range(0,1)) = 0.42
        _Wind("揺れ", Range(0,3)) = 1 _Trans("透け", Range(0,2)) = 0.8
        _Smooth("滑らかさ", Range(0,1)) = 0.3 _Soft("階調の柔らかさ", Range(0.01,0.3)) = 0.10
        _FadeStart("縮小開始距離 (0=なし)", Float) = 0 _FadeEnd("縮小終了距離", Float) = 1
        [Toggle] _Push("ムササビに押される", Float) = 0
        _NearFade("手前で透ける距離 (0=なし)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull Off
        HLSLINCLUDE
        #include "MusasabiCommon.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST; half4 _Color, _ColorB; float _Cutoff, _Wind, _Trans, _Smooth, _Soft, _FadeStart, _FadeEnd, _Push, _NearFade;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap); TEXTURE2D(_NormalMap);
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
        float3 MsDeform(Attributes i)
        {
            float3 os = i.positionOS.xyz, root = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
            if (_FadeStart > 0) os *= 1 - smoothstep(_FadeStart, _FadeEnd, distance(root, _WorldSpaceCameraPos));
            float3 wp = TransformObjectToWorld(os); wp += MsWindOffset(wp, i.color.r * _Wind, i.color.g);
            if (_Push > .5) [unroll] for (int k = 0; k < 4; k++) { float3 d = wp - _MsPush[k].xyz; float r = max(_MsPush[k].w, .01); float q = saturate(1 - length(d) / r) * i.color.r; wp.xz += normalize(d.xz + 1e-3) * q * r * .55; wp.y -= q * r * .30; }
            return wp;
        }
        // カメラのすぐ近くの葉は網目状に抜いて、視界を塞がないようにする
        void MsNear(float4 cs)
        {
            #ifndef MS_SHADOW
            if (_NearFade <= 0) return; float d = LinearEyeDepth(cs.z, _ZBufferParams); if (d > _NearFade) return;
            float2 uv = GetNormalizedScreenSpaceUV(cs) - .5; float edge = saturate(length(uv * float2(1.2, 1)) * 1.7); float k = saturate((d - _NearFade * lerp(.55, .22, edge)) / (_NearFade * .45));
            uint2 p = uint2(cs.xy) & 3; static const float B[16] = { 0,8,2,10, 12,4,14,6, 3,11,1,9, 15,7,13,5 }; clip(k - (B[p.y * 4 + p.x] + .5) / 16);
            #endif
        }
        void MsClip(float2 uv, float4 cs) { clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a - _Cutoff); MsNear(cs); }
        ENDHLSL
        Pass
        {
            Name "Forward" Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            struct Varyings { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 wp : TEXCOORD1; float3 n : TEXCOORD2; half4 col : COLOR; half tint : TEXCOORD3; };
            Varyings vert(Attributes i) { Varyings o; UNITY_SETUP_INSTANCE_ID(i); o.wp = MsDeform(i); o.cs = TransformWorldToHClip(o.wp); o.uv = i.uv; o.n = TransformObjectToWorldNormal(i.normalOS); o.col = i.color; o.tint = MsHash(float2(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m23)); return o; }
            half4 frag(Varyings i) : SV_Target
            {
                half4 a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv); clip(a.a - _Cutoff); MsNear(i.cs);
                half3 tn = MsUnpackN(SAMPLE_TEXTURE2D(_NormalMap, sampler_BaseMap, i.uv), 1); half3 N = normalize(i.n);
                half3 v = normalize(_WorldSpaceCameraPos - i.wp); half3 T = normalize(cross(half3(0, 1, 0), v)), B = cross(v, T); N = normalize(N + (T * tn.x + B * tn.y) * .55);
                MsSurface s = (MsSurface)0; half var = saturate(i.tint * .6 + MsFbm(i.wp.xz * .05) * .6 + i.col.g * .12 - .15);
                s.albedo = a.rgb * lerp(_Color.rgb, _ColorB.rgb, var) * lerp(.62, 1.1, i.col.b); s.normal = N; s.smooth = _Smooth; s.ao = lerp(.40, 1, i.col.b); s.trans = _Trans * i.col.b; s.soft = _Soft;
                half3 c = MsShade(s, i.wp, GetNormalizedScreenSpaceUV(i.cs)); return half4(MsApplyFog(c, i.wp), 1);
            }
            ENDHLSL
        }
        Pass { Name "ShadowCaster" Tags { "LightMode"="ShadowCaster" } ColorMask 0
            HLSLPROGRAM
            #define MS_SHADOW
            #pragma vertex MsShadowVert
            #pragma fragment MsDepthFrag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "MusasabiPasses.hlsl"
            ENDHLSL }
        Pass { Name "DepthOnly" Tags { "LightMode"="DepthOnly" } ColorMask R
            HLSLPROGRAM
            #pragma vertex MsDepthVert
            #pragma fragment MsDepthFrag
            #pragma multi_compile_instancing
            #include "MusasabiPasses.hlsl"
            ENDHLSL }
        Pass { Name "DepthNormals" Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma vertex MsDepthVert
            #pragma fragment MsDepthNormalsFrag
            #pragma multi_compile_instancing
            #include "MusasabiPasses.hlsl"
            ENDHLSL }
    }
}
