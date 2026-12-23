Shader "Musasabi/Cloud"
{
    Properties { [MainTexture] _BaseMap("雲アトラス", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-60" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" } Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "MusasabiCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap); float4 _MsCloudLit, _MsCloudShade; float _MsCloudiness;
            struct A { float4 p : POSITION; float2 uv : TEXCOORD0; half4 c : COLOR; }; struct V { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 wp : TEXCOORD1; half4 c : COLOR; };
            V vert(A i) { V o; o.wp = TransformObjectToWorld(i.p.xyz); o.cs = TransformWorldToHClip(o.wp); o.uv = i.uv; o.c = i.c; return o; }
            half4 frag(V i) : SV_Target
            {
                half4 a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv); half l = saturate(dot(a.rgb, .333)); half k = smoothstep(.30, .55, l) * .5 + smoothstep(.62, .85, l) * .5; half3 c = lerp(_MsCloudShade.rgb, _MsCloudLit.rgb, k); float3 v = normalize(i.wp - _WorldSpaceCameraPos);
                c += _MsFogSun.rgb * pow(saturate(dot(v, _MainLightPosition.xyz)), 10) * .5 * (1 - l * .5); c = lerp(c, _MsFogColor.rgb, saturate(.62 - v.y * 2.6) * .85); half vis = saturate((i.c.a - 1 + saturate(.55 + _MsCloudiness)) * 4); return half4(c, a.a * vis * smoothstep(-.02, .07, v.y));
            }
            ENDHLSL
        }
    }
}
