Shader "Hidden/Musasabi/SpeedFx"
{
    // 速度のブラー・集中線・濡れたレンズ・気絶の揺らぎを1パスでまとめる
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" } ZTest Always ZWrite Off Cull Off
        Pass
        {
            Name "SpeedFx"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment frag
            #include "MusasabiCommon.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float4 _FxA;   // x=ブラー y=集中線 z=濡れ w=気絶
            float4 _FxB;   // xy=消失点(画面UV) z=線の速さ w=衝撃の色ずれ
            half4 _FxLine;
            half3 S(float2 u) { return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, u).rgb; }
            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord, c = _FxB.xy; float asp = _ScreenParams.x / _ScreenParams.y; float t = _MsTime;
                if (_FxA.w > .001) uv += float2(sin(uv.y * 11 + t * 7), cos(uv.x * 9 + t * 6)) * .006 * _FxA.w;
                if (_FxA.z > .001)
                {
                    // レンズを流れる水滴
                    [unroll] for (int k = 0; k < 2; k++) { float2 g = uv * float2(asp, 1) * (7 + k * 6); g.y += t * (.35 + k * .2); float2 id = floor(g); float r = MsHash(id + k * 17); float2 f = frac(g) - .5 - (float2(r, frac(r * 13)) - .5) * .5; f.y *= .65; float life = saturate(sin(t * .7 + r * 40) * 1.4); float rad = .20 * r * life * _FxA.z; float dd = length(f); if (r > .62 && dd < rad) uv += f / max(rad, .01) * (rad - dd) * .32; }
                }
                float2 d = uv - c; float r2 = length(d * float2(asp, 1)); float mask = smoothstep(.16, .85, r2); half3 col = 0;
                float amt = _FxA.x * mask * .11; float jit = InterleavedGradientNoise(i.positionCS.xy, 0);
                if (amt > .0005) { [unroll] for (int k = 0; k < 10; k++) { float s = (k + jit) / 10; col += S(uv - d * amt * s); } col /= 10; } else col = S(uv);
                if (_FxB.w > .001) { float2 o = d * _FxB.w * .035; col.r = lerp(col.r, S(uv + o).r, .9); col.b = lerp(col.b, S(uv - o).b, .9); }
                if (_FxA.y > .001)
                {
                    // 集中線: 角度方向の細かいノイズを、中心から外へ走らせる
                    float ang = atan2(d.y, d.x * asp); float seg = 92; float id = floor((ang / 6.2831853 + .5) * seg); float f = frac((ang / 6.2831853 + .5) * seg) - .5; float tick = floor(t * 17); float rnd = MsHash(float2(id, tick)); float rnd2 = MsHash(float2(id * 1.7, tick + 9));
                    float start = lerp(.42, .95, rnd2) - _FxA.y * .10; float wdt = lerp(.05, .42, rnd * rnd) * smoothstep(start, 1.25, r2); float ln = smoothstep(wdt, wdt * .55, abs(f)) * step(.52, rnd) * smoothstep(start, start + .12, r2); col = lerp(col, _FxLine.rgb, ln * _FxA.y * _FxLine.a);
                }
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
