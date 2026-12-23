Shader "Musasabi/Glow"
{
    // 光の柱(巣の目印)と、どんぐりの遠目用のきらめき。_Mode 0=柱 1=きらめき
    Properties { [HDR] _Color("色", Color) = (1,0.8,0.3,0.4) _Mode("0=柱 1=きらめき", Float) = 0 _Size("きらめきの大きさ", Float) = 1 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+5" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" } Blend SrcAlpha One ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "MusasabiCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Color; float _Mode, _Size;
            CBUFFER_END
            struct A { float4 p : POSITION; float2 uv : TEXCOORD0; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 wp : TEXCOORD1; float3 n : TEXCOORD2; float2 k : TEXCOORD3; };
            V vert(A i)
            {
                UNITY_SETUP_INSTANCE_ID(i); V o; o.uv = i.uv; o.k = 0;
                if (_Mode > .5)
                {
                    // 遠くでも見失わないように、距離に応じて大きくする
                    float3 c = UNITY_MATRIX_M._m03_m13_m23; float d = distance(c, _WorldSpaceCameraPos); float ph = frac(dot(c, float3(.137, .311, .271)) * 7); float tw = pow(saturate(sin((_MsTime * .55 + ph) * 6.2832)), 6);
                    float s = _Size * (.65 + tw * .9) * clamp(d * .055, .9, 9); float a = _MsTime * .35 + ph * 6; float2 q = i.p.xy; q = float2(q.x * cos(a) - q.y * sin(a), q.x * sin(a) + q.y * cos(a)) * s;
                    o.wp = c + float3(0, .15, 0) + UNITY_MATRIX_V._m00_m01_m02 * q.x + UNITY_MATRIX_V._m10_m11_m12 * q.y + normalize(_WorldSpaceCameraPos - c) * 1.2; o.k = float2(tw, saturate((d - 6) / 18) * saturate(1.15 - d / 260)); o.n = 0;
                }
                else { o.wp = TransformObjectToWorld(i.p.xyz); o.n = TransformObjectToWorldNormal(i.n); }
                o.cs = TransformWorldToHClip(o.wp); return o;
            }
            half4 frag(V i) : SV_Target
            {
                if (_Mode > .5) { float2 p = abs(i.uv * 2 - 1); float star = saturate(1 - (sqrt(p.x) + sqrt(p.y))) ; float core = smoothstep(.55, 0, length(p)); half a = saturate(smoothstep(.02, .16, star) + core * .35); return half4(_Color.rgb * (1 + i.k.x * .8), a * i.k.y * _Color.a * (.45 + i.k.x * .55)); }
                float3 v = normalize(_WorldSpaceCameraPos - i.wp); half f = pow(saturate(abs(dot(normalize(i.n * float3(1, 0, 1) + 1e-4), normalize(v * float3(1, 0, 1) + 1e-4)))), 1.6); float h = saturate(i.uv.y); half st = .75 + .25 * sin(h * 40 - _MsTime * 3.2);
                half fade = pow(1 - h, 1.4) * smoothstep(0, .02, h) * saturate((distance(i.wp, _WorldSpaceCameraPos) - 6) / 22); return half4(_Color.rgb * 1.25, saturate(f * fade * st * _Color.a));
            }
            ENDHLSL
        }
    }
}
