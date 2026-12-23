Shader "Musasabi/Water"
{
    Properties
    {
        _Shallow("浅い色", Color) = (0.36,0.72,0.60,1) _Deep("深い色", Color) = (0.07,0.30,0.32,1) _Foam("泡の色", Color) = (0.95,1,0.96,1)
        _DepthRange("深さの目安", Float) = 4.5 _FoamWidth("岸の泡の幅", Float) = 0.9 _Distort("屈折", Range(0,0.1)) = 0.025
        _RiverPos("滝つぼ xz / 半径", Vector) = (0, 298, 26, 0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-20" }
        Pass
        {
            Name "Forward" Tags { "LightMode"="UniversalForward" } ZWrite On Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "MusasabiCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Shallow, _Deep, _Foam; float _DepthRange, _FoamWidth, _Distort; float4 _RiverPos;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 cs : SV_POSITION; float3 wp : TEXCOORD0; float4 sp : TEXCOORD1; };
            float wave(float2 p, float t) { return MsNoise(p * .22 + t * .35) + MsNoise(p * .55 - t * .42 + 5) * .5 + MsNoise(p * 1.5 + float2(t, -t) * .6) * .22; }
            Varyings vert(Attributes i) { Varyings o; o.wp = TransformObjectToWorld(i.positionOS.xyz); o.wp.y += (wave(o.wp.xz, _MsTime) - .86) * .14; o.cs = TransformWorldToHClip(o.wp); o.sp = ComputeScreenPos(o.cs); return o; }
            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.wp.xz; float t = _MsTime; float fall = saturate(1 - distance(p, _RiverPos.xy) / _RiverPos.z);
                // 川の流れに沿って模様を送る
                float2 flow = float2(.1, -.35) * (p.y > 0 ? 3.2 : .8); float2 q = p - flow * t; float e = .22; float h0 = wave(q, t), hx = wave(q + float2(e, 0), t), hz = wave(q + float2(0, e), t); float amp = .32 + fall * 1.5 + _MsWind.w * .12;
                float3 n = normalize(float3((h0 - hx) / e * amp, 1, (h0 - hz) / e * amp));
                if (_MsWet > .05) { float2 c = floor(p * 1.4), f = frac(p * 1.4) - .5; float ph = frac(t * 1.3 + MsHash(c)); float r = length(f + (MsHash(c + 3) - .5) * .4); float ring = smoothstep(.05, 0, abs(r - ph * .45)) * (1 - ph); n.xz += normalize(f + 1e-3) * ring * _MsWet * .9; n = normalize(n); }
                float2 uv = i.sp.xy / i.sp.w; float eye = i.sp.w; float raw = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams); float2 du = n.xz * _Distort * saturate((raw - eye) * .5) * 3 / max(1, eye * .05); float raw2 = LinearEyeDepth(SampleSceneDepth(uv + du), _ZBufferParams); if (raw2 < eye) { du = 0; raw2 = raw; }
                float3 v = normalize(_WorldSpaceCameraPos - i.wp); float depth = (raw2 - eye) * max(v.y, .16); float edge = (raw - eye) * max(v.y, .22);
                half3 scene = SampleSceneColor(uv + du); half k = 1 - exp(-max(depth, 0) / _DepthRange * 1.9); Light l = GetMainLight(TransformWorldToShadowCoord(i.wp)); half sh = lerp(.55, 1, l.shadowAttenuation);
                half3 amb = _MsSkyAmb.rgb * .8 + _MsEquAmb.rgb * .4; half3 body = lerp(_Shallow.rgb, _Deep.rgb, smoothstep(.1, 1, k)) * (amb * .9 + l.color * .55 * sh); half3 c = lerp(scene * lerp(1, _Shallow.rgb * 1.25, saturate(k * 1.4)), body, saturate(k * .93 + .05));
                half fr = .03 + .60 * pow(1 - saturate(dot(n, v)), 4.2); half3 refl = lerp(_MsFogColor.rgb, _MsSkyAmb.rgb * 1.5, saturate(reflect(-v, n).y * 1.6)); refl *= lerp(half3(1,1,1), _Shallow.rgb * 1.55, .55); c = lerp(c, refl, fr);
                float3 hv = normalize(l.direction + v); float sp = pow(saturate(dot(n, hv)), 340); c += smoothstep(.18, .5, sp) * l.color * 2.2 * sh;                                              // 粒のきらめき
                // 泡: 岸・滝つぼ・さざ波の筋をくっきり塗る
                float nz = MsNoise(q * 1.1 + t * .3) * .6 + MsNoise(q * 2.7 - t * .4) * .4; float f1 = 1 - saturate(edge / _FoamWidth); float foam = smoothstep(.02, .08, f1 - nz * .72) * step(0, edge);
                float band = frac(edge * .75 - t * .22); foam = max(foam, smoothstep(.86, .93, band) * saturate(1 - edge / (_FoamWidth * 2.6)) * step(nz, .52) * .75); foam = max(foam, smoothstep(.10, .20, fall * 1.15 - nz * .92));
                float str = abs(MsNoise(q * float2(.55, .30)) - MsNoise(q * float2(.6, .26) + 17)); foam = max(foam, smoothstep(.030, .012, str) * smoothstep(.45, .7, MsNoise(p * .06 + 3)) * .42);
                c = lerp(c, _Foam.rgb * (amb * .9 + l.color * .62 * sh), saturate(foam)); return half4(MsApplyFog(c, i.wp), 1);
            }
            ENDHLSL
        }
    }
}
