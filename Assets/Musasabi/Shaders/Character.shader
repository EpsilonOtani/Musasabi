Shader "Musasabi/Character"
{
    Properties
    {
        [MainTexture] [NoScaleOffset] _PaintMap("塗り分け R=クリーム G=濃 B=白 A=ピンク", 2D) = "black" {} _BaseMap("毛並み", 2D) = "white" {} [NoScaleOffset] _NormalMap("毛並みノーマル", 2D) = "bump" {} [NoScaleOffset] _MaskMap("マスク", 2D) = "white" {}
        [MainColor] _Color("毛色", Color) = (0.7,0.45,0.27,1) _BellyColor("クリーム", Color) = (0.99,0.87,0.71,1) _DarkColor("濃い毛", Color) = (0.56,0.31,0.2,1) _WhiteColor("頬の白", Color) = (0.98,0.96,0.94,1) _EarColor("ピンク", Color) = (0.94,0.56,0.55,1)
        _ShadeTint("影の色味", Color) = (0.84,0.72,0.84,1)
        _FurAmount("毛並みの強さ", Range(0,1)) = 0.35
        _Gloss("艶", Range(0,1)) = 0.25 _Rim("リム", Range(0,2)) = 0.9 _Trans("透け(膜)", Range(0,2)) = 0
        [HDR] _Emission("発光", Color) = (0,0,0,0)
        _OutlineColor("輪郭線", Color) = (0.23,0.14,0.09,1) _OutlineWidth("輪郭線の太さ(px)", Range(0,8)) = 2.6
        _Flash("被弾フラッシュ", Range(0,1)) = 0
        _Flutter("膜のはためき", Float) = 0 _Billow("膜のふくらみ(ワールド)", Vector) = (0,0,0,0)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull("カリング", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+10" }
        HLSLINCLUDE
        #include "MusasabiCommon.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST; half4 _Color, _BellyColor, _DarkColor, _WhiteColor, _EarColor, _ShadeTint, _Emission, _OutlineColor; float _FurAmount, _Gloss, _Rim, _Trans, _OutlineWidth, _Flash, _Cull, _Flutter; float4 _Billow;
        CBUFFER_END
        TEXTURE2D(_PaintMap); SAMPLER(sampler_PaintMap); TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap); TEXTURE2D(_NormalMap); TEXTURE2D(_MaskMap);
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
        // 頂点カラーG = 膜の外側ほど1。風でふくらみ、縁がはためく
        float3 MsDeform(Attributes i)
        {
            float3 wp = TransformObjectToWorld(i.positionOS.xyz); float g = i.color.g; if (g < .001) return wp;
            float3 up = normalize(_Billow.xyz + float3(0, 1e-3, 0)); float w = sin(_MsTime * 34 + wp.x * 9 + wp.z * 7) + .6 * sin(_MsTime * 51 + wp.z * 15); return wp + _Billow.xyz * (g * (1.15 - g) * 3.2) + up * (w * g * g * _Flutter);
        }
        void MsClip(float2 uv, float4 cs) {}
        ENDHLSL
        Pass
        {
            Name "Forward" Tags { "LightMode"="UniversalForward" } Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            struct Varyings { float4 cs : SV_POSITION; float4 uv : TEXCOORD0; float3 wp : TEXCOORD1; float3 n : TEXCOORD2; float4 t : TEXCOORD3; half4 col : COLOR; };
            Varyings vert(Attributes i) { Varyings o; o.wp = MsDeform(i); o.cs = TransformWorldToHClip(o.wp); o.uv = float4(TRANSFORM_TEX(i.uv2, _BaseMap), i.uv); o.n = TransformObjectToWorldNormal(i.normalOS); o.t = float4(TransformObjectToWorldDir(i.tangentOS.xyz), i.tangentOS.w); o.col = i.color; return o; }
            half4 frag(Varyings i, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                half3 N = normalize(i.n) * IS_FRONT_VFACE(face, 1, -1); half3 tn = MsUnpackN(SAMPLE_TEXTURE2D(_NormalMap, sampler_BaseMap, i.uv.xy), _FurAmount); half4 fur = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv.xy); half4 m = SAMPLE_TEXTURE2D(_MaskMap, sampler_BaseMap, i.uv.xy);
                half3 T = normalize(i.t.xyz), B = cross(N, T) * i.t.w; half3 n = normalize(T * tn.x + B * tn.y + N * tn.z);
                // 毛の凹凸で境目をわずかに乱し、塗り分けを毛並みに馴染ませる
                half jag = (m.b - .5) * .35 * _FurAmount; half3 alb = _Color.rgb;
                // マスクは 0.5 が境目。画面上の1画素分だけなじませるので、寄っても境界がぼけない
                half4 pm = SAMPLE_TEXTURE2D(_PaintMap, sampler_PaintMap, i.uv.zw); half4 e = clamp(fwidth(pm) * .75, .012, .35); half4 k = smoothstep(.5 - e, .5 + e, pm + half4(jag, jag, jag * .5, 0));
                alb = lerp(alb, _BellyColor.rgb, k.r); alb = lerp(alb, _DarkColor.rgb, k.g); alb = lerp(alb, _WhiteColor.rgb, k.b); alb = lerp(alb, _EarColor.rgb, k.a);
                alb *= lerp(1, fur.rgb * 1.42, _FurAmount);
                Light l = GetMainLight(TransformWorldToShadowCoord(i.wp)); half3 v = normalize(_WorldSpaceCameraPos - i.wp);
                half ndl = dot(n, l.direction); half sh = smoothstep(.3, .6, l.shadowAttenuation); half aa = max(fwidth(ndl), .012);
                half b1 = smoothstep(-.02 - aa, -.02 + aa, ndl) * sh, b2 = smoothstep(.62 - aa * 1.5, .62 + aa * 1.5, ndl) * sh;                         // くっきり3階調
                half3 amb = MsAmbient(half3(0, .35 + n.y * .35, 0)) + .04; half3 light = l.color; half3 shade = alb * _ShadeTint.rgb * (amb * 1.55 + light * .24);
                half3 c = lerp(shade, alb * (amb * .62 + light * .82), b1); c += alb * light * .15 * b2;
                // 毛の艶 (帯状ハイライト)
                half3 h = normalize(l.direction + v); half nh = saturate(dot(n, h)); half sp = smoothstep(.86, .90, nh + (m.b - .5) * .10) * _Gloss * b1; c += sp * light * (.35 + alb * .45);
                half fr = 1 - saturate(dot(n, v)); half rim = smoothstep(.62, .70, fr * (ndl * .35 + .72)) * _Rim; c += rim * (alb * .55 + .20) * (light * .55 * sh + _MsSkyAmb.rgb * .75);
                half thin = _Trans * i.col.g; half back = saturate(dot(-v, l.direction) * .6 + .5) * saturate(-ndl + .55); c += alb * half3(1.35, .72, .42) * light * back * thin * sh;       // 膜が夕日に透ける
                c += _Emission.rgb; c = lerp(c, half3(1.6, 1.5, 1.35), _Flash); return half4(MsApplyFog(c, i.wp), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "Outline" Tags { "LightMode"="SRPDefaultUnlit" } Cull Front
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Varyings { float4 cs : SV_POSITION; float3 wp : TEXCOORD0; };
            Varyings vert(Attributes i)
            {
                Varyings o; o.wp = MsDeform(i); float3 n = TransformObjectToWorldNormal(i.normalOS); o.cs = TransformWorldToHClip(o.wp); float2 d = mul((float3x3)UNITY_MATRIX_VP, n).xy;
                // 画面上の太さを一定に保ちつつ、遠いときは細くして潰れを防ぐ
                float w = _OutlineWidth * i.color.r * saturate(26 / max(o.cs.w, .1)) * _ScreenParams.y / 1080; o.cs.xy += normalize(d + 1e-5) / _ScreenParams.xy * 2 * w * o.cs.w; o.cs.z -= .00006 * o.cs.w * (UNITY_REVERSED_Z ? 1 : -1); return o;
            }
            half4 frag(Varyings i) : SV_Target { half3 c = _OutlineColor.rgb * (MsAmbient(half3(0, .5, 0)) * .8 + _MainLightColor.rgb * .28); return half4(MsApplyFog(c, i.wp), 1); }
            ENDHLSL
        }
        Pass { Name "ShadowCaster" Tags { "LightMode"="ShadowCaster" } ColorMask 0 Cull Off
            HLSLPROGRAM
            #pragma vertex MsShadowVert
            #pragma fragment MsDepthFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "MusasabiPasses.hlsl"
            ENDHLSL }
        Pass { Name "DepthOnly" Tags { "LightMode"="DepthOnly" } ColorMask R Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex MsDepthVert
            #pragma fragment MsDepthFrag
            #include "MusasabiPasses.hlsl"
            ENDHLSL }
        Pass { Name "DepthNormals" Tags { "LightMode"="DepthNormals" } Cull [_Cull]
            HLSLPROGRAM
            #pragma vertex MsDepthVert
            #pragma fragment MsDepthNormalsFrag
            #include "MusasabiPasses.hlsl"
            ENDHLSL }
    }
}
