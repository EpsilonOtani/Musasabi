Shader "Musasabi/Environment"
{
    Properties
    {
        [MainTexture] _BaseMap("アルベド", 2D) = "white" {}
        [NoScaleOffset] _NormalMap("ノーマル", 2D) = "bump" {}
        [NoScaleOffset] _MaskMap("マスク R=Metal G=AO B=Height A=Smooth", 2D) = "white" {}
        [MainColor] _Color("色", Color) = (1,1,1,1)
        _Tiling("繰り返し", Float) = 1
        _NormalScale("ノーマルの強さ", Range(0,2)) = 1
        _SmoothScale("滑らかさ", Range(0,2)) = 1
        _Soft("階調の柔らかさ", Range(0.01,0.3)) = 0.13
        [Toggle(_TRIPLANAR)] _Triplanar("三平面投影", Float) = 0
        [Header(Moss)] [NoScaleOffset] _MossMap("苔", 2D) = "white" {}
        [NoScaleOffset] _MossNormal("苔ノーマル", 2D) = "bump" {}
        _MossAmount("苔の量", Range(0,1)) = 0
        _MossTiling("苔の繰り返し", Float) = 0.25
        _Emission("発光", Color) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "MusasabiCommon.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST; half4 _Color, _Emission; float _Tiling, _NormalScale, _SmoothScale, _Soft, _MossAmount, _MossTiling;
        CBUFFER_END
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap); TEXTURE2D(_NormalMap); TEXTURE2D(_MaskMap); TEXTURE2D(_MossMap); TEXTURE2D(_MossNormal);
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
        float3 MsDeform(Attributes i) { return TransformObjectToWorld(i.positionOS.xyz); }
        void MsClip(float2 uv, float4 cs) {}
        ENDHLSL
        Pass
        {
            Name "Forward" Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma shader_feature_local _TRIPLANAR
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            struct Varyings { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 wp : TEXCOORD1; float3 n : TEXCOORD2; float4 t : TEXCOORD3; half4 col : COLOR; };
            Varyings vert(Attributes i)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(i); o.wp = MsDeform(i); o.cs = TransformWorldToHClip(o.wp); o.uv = i.uv * _Tiling * _BaseMap_ST.xy + _BaseMap_ST.zw;
                o.n = TransformObjectToWorldNormal(i.normalOS); o.t = float4(TransformObjectToWorldDir(i.tangentOS.xyz), i.tangentOS.w * GetOddNegativeScale()); o.col = i.color; return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half3 N = normalize(i.n); half4 a, m; half3 n;
                #if _TRIPLANAR
                float3 p = i.wp * _Tiling; half3 w = pow(abs(N), 5); w /= w.x + w.y + w.z; half3 sg = sign(N);
                a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.zy) * w.x + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.xz) * w.y + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, p.xy) * w.z;
                m = SAMPLE_TEXTURE2D(_MaskMap, sampler_BaseMap, p.zy) * w.x + SAMPLE_TEXTURE2D(_MaskMap, sampler_BaseMap, p.xz) * w.y + SAMPLE_TEXTURE2D(_MaskMap, sampler_BaseMap, p.xy) * w.z;
                half3 nx = MsUnpackN(SAMPLE_TEXTURE2D(_NormalMap, sampler_BaseMap, p.zy), _NormalScale), ny = MsUnpackN(SAMPLE_TEXTURE2D(_NormalMap, sampler_BaseMap, p.xz), _NormalScale), nz = MsUnpackN(SAMPLE_TEXTURE2D(_NormalMap, sampler_BaseMap, p.xy), _NormalScale);
                n = normalize(half3(0, nx.y, nx.x) * w.x + half3(ny.x, 0, ny.y) * w.y + half3(nz.x, nz.y, 0) * w.z + N);
                #else
                a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv); m = SAMPLE_TEXTURE2D(_MaskMap, sampler_BaseMap, i.uv);
                half3 tn = MsUnpackN(SAMPLE_TEXTURE2D(_NormalMap, sampler_BaseMap, i.uv), _NormalScale); half3 T = normalize(i.t.xyz), B = cross(N, T) * i.t.w;
                n = normalize(T * tn.x + B * tn.y + N * tn.z);
                #endif
                half ao = m.g * lerp(.35, 1, i.col.b); half3 alb = a.rgb * _Color.rgb;
                // 大きな色ムラで単調さを消す
                alb *= lerp(.84, 1.14, MsFbm(i.wp.xz * .09 + i.wp.y * .07));
                float2 mu = i.wp.xz * _MossTiling; half mk = smoothstep(.52, .74, n.y * .55 + MsFbm(i.wp.xz * .35) * .45 + m.b * .16 - (1 - _MossAmount) * .55) * step(.001, _MossAmount);
                half3 moss = SAMPLE_TEXTURE2D(_MossMap, sampler_BaseMap, mu).rgb; half3 mn = MsUnpackN(SAMPLE_TEXTURE2D(_MossNormal, sampler_BaseMap, mu), 1);
                alb = lerp(alb, moss, mk); n = normalize(lerp(n, normalize(N + half3(mn.x, 0, mn.y)), mk * .8));
                MsSurface s = (MsSurface)0; s.albedo = alb; s.normal = n; s.metallic = m.r * (1 - mk); s.smooth = saturate(m.a * _SmoothScale) * (1 - mk * .7); s.ao = ao; s.trans = mk * .2; s.soft = _Soft; s.emission = _Emission.rgb;
                half3 c = MsShade(s, i.wp, GetNormalizedScreenSpaceUV(i.cs)); return half4(MsApplyFog(c, i.wp), 1);
            }
            ENDHLSL
        }
        Pass { Name "ShadowCaster" Tags { "LightMode"="ShadowCaster" } ColorMask 0
            HLSLPROGRAM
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
