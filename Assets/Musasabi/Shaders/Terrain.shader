Shader "Musasabi/Terrain"
{
    Properties
    {
        [NoScaleOffset] _GrassA("草 A", 2D) = "white" {} [NoScaleOffset] _GrassN("草 N", 2D) = "bump" {} [NoScaleOffset] _GrassM("草 M", 2D) = "white" {}
        [NoScaleOffset] _SoilA("土 A", 2D) = "white" {} [NoScaleOffset] _SoilN("土 N", 2D) = "bump" {} [NoScaleOffset] _SoilM("土 M", 2D) = "white" {}
        [NoScaleOffset] _CliffA("崖 A", 2D) = "white" {} [NoScaleOffset] _CliffN("崖 N", 2D) = "bump" {} [NoScaleOffset] _CliffM("崖 M", 2D) = "white" {}
        [NoScaleOffset] _PebbleA("小石 A", 2D) = "white" {} [NoScaleOffset] _PebbleN("小石 N", 2D) = "bump" {} [NoScaleOffset] _PebbleM("小石 M", 2D) = "white" {}
        _Scale("繰り返し (草,土,崖,小石)", Vector) = (0.16, 0.17, 0.075, 0.2)
        _GrassTint("草の色", Color) = (1,1,1,1) _CliffTint("崖の色", Color) = (1,1,1,1)
        _Soft("階調の柔らかさ", Range(0.01,0.3)) = 0.14
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        HLSLINCLUDE
        #include "MusasabiCommon.hlsl"
        CBUFFER_START(UnityPerMaterial)
        float4 _Scale; half4 _GrassTint, _CliffTint; float _Soft;
        CBUFFER_END
        TEXTURE2D(_GrassA); SAMPLER(sampler_GrassA); TEXTURE2D(_GrassN); TEXTURE2D(_GrassM); TEXTURE2D(_SoilA); TEXTURE2D(_SoilN); TEXTURE2D(_SoilM);
        TEXTURE2D(_CliffA); TEXTURE2D(_CliffN); TEXTURE2D(_CliffM); TEXTURE2D(_PebbleA); TEXTURE2D(_PebbleN); TEXTURE2D(_PebbleM);
        struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
        float3 MsDeform(Attributes i) { return TransformObjectToWorld(i.positionOS.xyz); }
        void MsClip(float2 uv, float4 cs) {}
        ENDHLSL
        Pass
        {
            Name "Forward" Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            struct Varyings { float4 cs : SV_POSITION; float3 wp : TEXCOORD0; float3 n : TEXCOORD1; float2 w : TEXCOORD2; half4 col : COLOR; };
            Varyings vert(Attributes i) { Varyings o; o.wp = MsDeform(i); o.cs = TransformWorldToHClip(o.wp); o.n = TransformObjectToWorldNormal(i.normalOS); o.w = i.uv2; o.col = i.color; return o; }
            #define SG(t, uv, dx, dy) SAMPLE_TEXTURE2D_GRAD(t, sampler_GrassA, uv, dx, dy)
            half4 frag(Varyings i) : SV_Target
            {
                half3 N = normalize(i.n); float3 p = i.wp; float2 xz = p.xz, dx = ddx(xz), dy = ddy(xz);
                float macro = MsFbm(xz * .035), mid = MsFbm(xz * .16 + 31);
                half4 w = saturate(i.col); half4 a[4], m[4]; half3 n[4]; [unroll] for (int k = 0; k < 4; k++) { a[k] = 0; m[k] = half4(0, 1, 0, 0); n[k] = N; }
                [branch] if (w.x > .01)
                {
                    float2 u = xz * _Scale.x; float2 u2 = float2(u.y, -u.x) * .37;
                    a[0] = lerp(SG(_GrassA, u, dx * _Scale.x, dy * _Scale.x), SG(_GrassA, u2, dx.yx * _Scale.x * .37, dy.yx * _Scale.x * .37), .35 + mid * .3);
                    m[0] = SG(_GrassM, u, dx * _Scale.x, dy * _Scale.x); half3 t = MsUnpackN(SG(_GrassN, u, dx * _Scale.x, dy * _Scale.x), 1); n[0] = normalize(N + half3(t.x, 0, t.y));
                    a[0].rgb *= _GrassTint.rgb * lerp(half3(.72, .86, .70), half3(1.28, 1.16, .82), macro);                  // 日なたと湿った窪地の色差
                }
                [branch] if (w.y > .01) { float2 u = xz * _Scale.y; a[1] = SG(_SoilA, u, dx * _Scale.y, dy * _Scale.y); m[1] = SG(_SoilM, u, dx * _Scale.y, dy * _Scale.y); half3 t = MsUnpackN(SG(_SoilN, u, dx * _Scale.y, dy * _Scale.y), 1.1); n[1] = normalize(N + half3(t.x, 0, t.y)); a[1].rgb *= lerp(.82, 1.22, mid); }
                [branch] if (w.z > .01)
                {
                    // 崖は横から投影して地層を水平に見せる
                    float s = _Scale.z; half bx = smoothstep(.35, .65, abs(N.x) / (abs(N.x) + abs(N.z) + 1e-3)); float2 ux = float2(p.z, p.y) * s, uz = float2(p.x, p.y) * s;
                    float2 dux = float2(ddx(p.z), ddx(p.y)) * s, duy = float2(ddy(p.z), ddy(p.y)) * s, dvx = float2(ddx(p.x), ddx(p.y)) * s, dvy = float2(ddy(p.x), ddy(p.y)) * s;
                    a[2] = lerp(SG(_CliffA, uz, dvx, dvy), SG(_CliffA, ux, dux, duy), bx); m[2] = lerp(SG(_CliffM, uz, dvx, dvy), SG(_CliffM, ux, dux, duy), bx);
                    half3 t = MsUnpackN(lerp(SG(_CliffN, uz, dvx, dvy), SG(_CliffN, ux, dux, duy), bx), 1.4); n[2] = normalize(N + lerp(half3(t.x, t.y, 0), half3(0, t.y, t.x), bx));
                    a[2].rgb *= _CliffTint.rgb * lerp(.76, 1.24, MsNoise(float2(p.y * .42, macro * 3))) * lerp(.9, 1.1, mid);
                }
                [branch] if (w.w > .01) { float2 u = xz * _Scale.w; a[3] = SG(_PebbleA, u, dx * _Scale.w, dy * _Scale.w); m[3] = SG(_PebbleM, u, dx * _Scale.w, dy * _Scale.w); half3 t = MsUnpackN(SG(_PebbleN, u, dx * _Scale.w, dy * _Scale.w), 1.2); n[3] = normalize(N + half3(t.x, 0, t.y)); }
                // 高さブレンド: 石や草の凹凸に沿って混ざる
                half4 h = half4(m[0].b, m[1].b, m[2].b, m[3].b) * .55 + w; h *= step(.01, w); half top = max(max(h.x, h.y), max(h.z, h.w)) - .28; h = max(h - top, 0); h /= h.x + h.y + h.z + h.w;
                half3 alb = a[0].rgb * h.x + a[1].rgb * h.y + a[2].rgb * h.z + a[3].rgb * h.w; half4 mk = m[0] * h.x + m[1] * h.y + m[2] * h.z + m[3] * h.w; half3 nn = normalize(n[0] * h.x + n[1] * h.y + n[2] * h.z + n[3] * h.w);
                MsSurface s = (MsSurface)0; float damp = smoothstep(1.3, -.1, p.y); s.albedo = alb * lerp(1, .55, damp); s.normal = nn; s.metallic = mk.r; s.smooth = lerp(mk.a, max(mk.a, .7), damp); s.ao = mk.g; s.trans = h.x * .25; s.soft = _Soft;
                half3 c = MsShade(s, p, GetNormalizedScreenSpaceUV(i.cs));
                // 水中の光の網目
                float under = saturate(-p.y * .8) * saturate(1.4 + p.y * .18); if (under > .01) { float2 q = xz * .32; float t = _MsTime * .55; float ca = 1 - abs(MsNoise(q + t) - MsNoise(q * 1.3 - t * .8 + 9)) * 3.2; c += pow(saturate(ca), 5) * under * _MainLightColor.rgb * alb * .55; }
                return half4(MsApplyFog(c, p), 1);
            }
            ENDHLSL
        }
        Pass { Name "ShadowCaster" Tags { "LightMode"="ShadowCaster" } ColorMask 0
            HLSLPROGRAM
            #pragma vertex MsShadowVert
            #pragma fragment MsDepthFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #include "MusasabiPasses.hlsl"
            ENDHLSL }
        Pass { Name "DepthOnly" Tags { "LightMode"="DepthOnly" } ColorMask R
            HLSLPROGRAM
            #pragma vertex MsDepthVert
            #pragma fragment MsDepthFrag
            #include "MusasabiPasses.hlsl"
            ENDHLSL }
        Pass { Name "DepthNormals" Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma vertex MsDepthVert
            #pragma fragment MsDepthNormalsFrag
            #include "MusasabiPasses.hlsl"
            ENDHLSL }
    }
}
