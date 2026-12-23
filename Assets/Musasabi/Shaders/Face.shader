Shader "Musasabi/Face"
{
    // 目と口。表情アトラス(4列x2行)のセルをずらして表情を切り替える
    Properties
    {
        [MainTexture] [NoScaleOffset] _BaseMap("表情アトラス", 2D) = "white" {}
        _Eye("目 0通常 1にっこり 2ぐるぐる 3まばたき", Float) = 0
        _Mouth("口 0笑顔 1閉じ 2大きく開く 3へろへろ", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="Geometry+20" }
        Pass
        {
            Name "Forward" Tags { "LightMode"="UniversalForward" } Blend SrcAlpha OneMinusSrcAlpha Offset -1, -1
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "MusasabiCommon.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _Eye, _Mouth;
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 wp : TEXCOORD1; float3 n : TEXCOORD2; };
            Varyings vert(Attributes i)
            {
                Varyings o; o.wp = TransformObjectToWorld(i.positionOS.xyz); o.cs = TransformWorldToHClip(o.wp); o.n = TransformObjectToWorldNormal(i.normalOS);
                o.uv = i.uv + float2(round(i.uv.y > .5 ? _Eye : _Mouth) * .25, 0); return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv); clip(c.a - .02);
                // 目は陰に沈ませず、周囲の明るさだけを拾う
                half3 l = saturate(MsAmbient(half3(0, .5, 0)) * .75 + _MainLightColor.rgb * .55); l = max(l, .42); return half4(MsApplyFog(c.rgb * lerp(1, l, .85), i.wp), c.a);
            }
            ENDHLSL
        }
    }
}
