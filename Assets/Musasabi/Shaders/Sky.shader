Shader "Musasabi/Sky"
{
    Properties { }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" } Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "MusasabiCommon.hlsl"
            float4 _MsZenith, _MsHorizon, _MsSunColor, _MsSunDir, _MsMoonDir; float _MsCloudiness;
            struct V { float4 cs : SV_POSITION; float3 d : TEXCOORD0; };
            V vert(float4 p : POSITION) { V o; o.cs = TransformObjectToHClip(p.xyz); o.d = p.xyz; return o; }
            half4 frag(V i) : SV_Target
            {
                float3 d = normalize(i.d); float y = d.y; half3 c = lerp(_MsHorizon.rgb, _MsZenith.rgb, pow(saturate(y), .55)); c = lerp(c, _MsFogColor.rgb, smoothstep(.16, -.02, y) * .9);
                float s = saturate(dot(d, _MsSunDir.xyz)); c += _MsSunColor.rgb * (pow(s, 6) * .16 + pow(s, 48) * .38) * (1 - _MsCloudiness * .7); c += _MsSunColor.rgb * smoothstep(.99935, .99955, s) * 9 * (1 - _MsCloudiness) * step(0, _MsSunDir.y + .08);
                // 刷毛で引いたような薄雲
                float2 u = d.xz / (y + .22); float ci = MsFbm(u * float2(1.1, 3.0) + _MsTime * .006); ci = smoothstep(.50, .80, ci + _MsCloudiness * .30) * saturate(y * 4); c = lerp(c, lerp(_MsHorizon.rgb, _MsFogSun.rgb, .4) * 1.08, ci * .42);
                if (_MsNight > .01)
                {
                    float2 g = float2(atan2(d.x, d.z) * 42, asin(y) * 56); float2 id = floor(g), f = frac(g) - .5; float r = MsHash(id); float tw = .6 + .4 * sin(_MsTime * (2 + r * 4) + r * 50); float st = smoothstep(.16 * r + .03, 0, length(f + (r - .5) * .5)) * step(.86, r) * tw; c += st * half3(.85, .92, 1.1) * _MsNight * (1 - _MsCloudiness) * saturate(y * 5) * 1.6;
                    float mo = dot(d, _MsMoonDir.xyz); half disc = smoothstep(.9988, .9990, mo); float3 mt = normalize(cross(float3(0, 1, 0), _MsMoonDir.xyz)); half cr = MsNoise(float2(dot(d, mt), d.y) * 90); c = lerp(c, half3(1.5, 1.45, 1.25) * lerp(.82, 1, cr), disc * _MsNight * (1 - _MsCloudiness * .8)); c += pow(saturate(mo), 180) * .35 * _MsNight * half3(.7, .8, 1);
                }
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
