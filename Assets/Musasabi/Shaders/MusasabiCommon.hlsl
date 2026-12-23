#ifndef MUSASABI_COMMON_INCLUDED
#define MUSASABI_COMMON_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

// ---- SkyDirector が毎フレーム書き込む全体設定
float4 _MsFogColor;      // rgb=霞の色 a=最大の濃さ
float4 _MsFogSun;        // rgb=太陽側の霞の色 a=にじみの強さ
float4 _MsFogParams;     // x=密度 y=高さの減衰 z=開始距離 w=地表霧の基準高さ
float4 _MsShadowTint;    // rgb=影の色
float4 _MsSkyAmb, _MsEquAmb, _MsGndAmb;
float4 _MsWind;          // xyz=向き w=強さ
float _MsWet, _MsNight, _MsTime;
float4 _MsPush[4];       // xyz=ムササビの位置 w=押しのける半径

float MsHash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
float MsNoise(float2 p)
{
    float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
    return lerp(lerp(MsHash(i), MsHash(i + float2(1, 0)), f.x), lerp(MsHash(i + float2(0, 1)), MsHash(i + 1), f.x), f.y);
}
float MsFbm(float2 p) { return MsNoise(p) * .5 + MsNoise(p * 2.03 + 7.1) * .25 + MsNoise(p * 4.1 + 3.7) * .125 + .0625; }

half3 MsAmbient(half3 n)
{
    half3 c = lerp(_MsEquAmb.rgb, _MsSkyAmb.rgb, saturate(n.y));
    return lerp(c, _MsGndAmb.rgb, saturate(-n.y));
}

// 距離と高さで効く霞。太陽の方向だけ暖かくにじむ
half3 MsApplyFog(half3 col, float3 wp)
{
    float3 v = wp - _WorldSpaceCameraPos; float d = length(v); v /= max(d, .001);
    float h = saturate(exp(-max(0, wp.y - _MsFogParams.w) * _MsFogParams.y));
    float amt = 1 - exp(-pow(max(0, d - _MsFogParams.z) * _MsFogParams.x, 1.25) * lerp(.55, 1.55, h));
    float sun = pow(saturate(dot(v, _MainLightPosition.xyz)), 7) * _MsFogSun.a;
    half3 fog = lerp(_MsFogColor.rgb, _MsFogSun.rgb, saturate(sun));
    return lerp(col, fog, min(amt, _MsFogColor.a));
}

float3 MsWindOffset(float3 wp, float weight, float phase)
{
    float t = _MsTime; float s = _MsWind.w;
    float gust = MsNoise(wp.xz * .021 - _MsWind.xz * t * (.55 + s * .5)) * 2 - .55;       // 森を渡っていく突風の波
    float sway = sin(t * (1.1 + s) + dot(wp.xz, float2(.13, .17))) * .22;
    float flut = sin(t * (5.5 + s * 5) + phase * 6.283 + wp.x * 1.7) * .10 + sin(t * (8.3 + s * 6) + phase * 17 + wp.z * 2.1) * .06;
    float3 o = _MsWind.xyz * (max(0, gust) * .85 + sway) * s; o.y -= dot(o.xz, o.xz) * .18;
    return (o + float3(flut, flut * .6, -flut) * (.35 + s * .75)) * weight;
}

struct MsSurface { half3 albedo; half3 normal; half metallic, smooth, ao, trans; half3 emission; half soft; };

float MsShadow(float3 wp)
{
    float4 sc = TransformWorldToShadowCoord(wp); Light l = GetMainLight(sc); return l.shadowAttenuation;
}

// 段階光。中間の諧調にも質感が残るよう、2段の柔らかい階調+色付きの影で塗る
half3 MsShade(MsSurface s, float3 wp, float2 screenUV)
{
    half3 v = normalize(_WorldSpaceCameraPos - wp); Light l = GetMainLight(TransformWorldToShadowCoord(wp));
    half wet = _MsWet * saturate(s.normal.y * .7 + .45);
    s.smooth = lerp(s.smooth, max(s.smooth, .78), wet); s.albedo *= lerp(1, .68, wet * (1 - s.metallic));
    half ao = s.ao;
    #if defined(_SCREEN_SPACE_OCCLUSION)
    AmbientOcclusionFactor f = GetScreenSpaceAmbientOcclusion(screenUV); ao = min(ao, f.indirectAmbientOcclusion);
    #endif
    half ndl = dot(s.normal, l.direction); half wrap = ndl * .5 + .5;
    half e = s.soft; half b1 = smoothstep(.46 - e, .46 + e, wrap); half b2 = smoothstep(.74 - e, .74 + e, wrap);
    half shadow = smoothstep(.12, .72, l.shadowAttenuation);
    half lit = (b1 * .74 + b2 * .26) * shadow;
    half3 amb = MsAmbient(s.normal); half3 shade = _MsShadowTint.rgb * lerp(.55, 1, ao);
    half3 diff = s.albedo * (1 - s.metallic * .85);
    half3 col = diff * (amb * ao + shade * (1 - lit) * .42 * amb + l.color * lit * lerp(.72, 1, ao));
    // 逆光で透ける葉
    half back = pow(saturate(dot(v, -l.direction) * .5 + .5), 3) * saturate(.35 - ndl * .8 + .3);
    col += diff * half3(1.05, 1.18, .55) * l.color * (back * s.trans * lerp(.35, 1, shadow));
    // 反射: 縁をやや立てて絵の具のハイライトに寄せる
    half3 h = normalize(l.direction + v); half ndh = saturate(dot(s.normal, h)); half r = 1 - s.smooth; r = max(r * r, .02); half a2 = r * r;
    half dg = ndh * ndh * (a2 - 1) + 1.0001; half spec = a2 / (dg * dg) * .22 * s.smooth; spec = min(spec, 6); spec = lerp(spec, smoothstep(.25, .75, spec) * 1.6, .45);
    half3 f0 = lerp(half3(.04, .04, .04), s.albedo, s.metallic); half fr = pow(1 - saturate(dot(s.normal, v)), 4);
    col += (f0 * 6 * spec) * l.color * lit * ao;
    col += lerp(f0, max(f0, .55), fr) * lerp(_MsEquAmb.rgb, _MsSkyAmb.rgb, saturate(reflect(-v, s.normal).y * .5 + .5)) * (s.smooth * s.smooth) * ao * (1.1 + s.metallic * 2);
    // 空に縁取られるリムライト
    col += _MsSkyAmb.rgb * diff * fr * .55 * ao;
    return col + s.emission;
}

half3 MsUnpackN(half4 t, half scale) { half3 n; n.xy = (t.xy * 2 - 1) * scale; n.z = sqrt(saturate(1 - dot(n.xy, n.xy))); return n; }
#endif
