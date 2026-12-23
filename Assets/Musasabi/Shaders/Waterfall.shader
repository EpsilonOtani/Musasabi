Shader "Musasabi/Waterfall"
{
    Properties { _ColorA("影", Color) = (0.40,0.68,0.72,1) _ColorB("光", Color) = (0.97,1,1,1) _Speed("速さ", Float) = 1.25 _Alpha("濃さ", Range(0,1)) = 0.93 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-10" }
        Pass
        {
            Name "Forward" Tags { "LightMode"="UniversalForward" } Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "MusasabiCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _ColorA, _ColorB; float _Speed, _Alpha;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 wp : TEXCOORD1; };
            Varyings vert(Attributes i) { Varyings o; o.uv = i.uv; o.wp = TransformObjectToWorld(i.positionOS.xyz); o.wp.z += (MsNoise(float2(i.uv.x * 9, i.uv.y * 5 + _MsTime * 2.4)) - .5) * 1.1; o.cs = TransformWorldToHClip(o.wp); return o; }
            half4 frag(Varyings i) : SV_Target
            {
                float t = _MsTime * _Speed; float y = i.uv.y; float acc = sqrt(1.02 - y) * 5.2;                                       // 下ほど速く、筋が伸びる
                float2 p = float2(i.uv.x * 15, acc * 1.6 - t * 2.3); float a = MsNoise(p) * .55 + MsNoise(p * float2(2.4, 1.7) + 9) * .30 + MsNoise(p * float2(5.5, 2.4) + 3) * .15;
                half k = smoothstep(.40, .44, a) * .5 + smoothstep(.60, .64, a) * .5; half3 light = _MainLightColor.rgb * .62 + _MsSkyAmb.rgb * .75 + .03; half3 c = lerp(_ColorA.rgb, _ColorB.rgb, k) * light;
                float side = abs(i.uv.x * 2 - 1); float hole = smoothstep(.62, 1, side + (MsNoise(p * float2(1.5, .7) + 21) - .5) * .55); float alpha = _Alpha * (1 - hole) * lerp(.72, 1, k); alpha *= smoothstep(1, .985, y) ; return half4(MsApplyFog(c, i.wp), saturate(alpha));
            }
            ENDHLSL
        }
    }
}
