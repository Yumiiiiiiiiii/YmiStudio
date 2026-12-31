Shader "Hidden/YmiPhotoStudio/Set"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Color2 ("Color2", Color) = (0.8,0.8,0.8,1)
        _Emission ("_Emission", Vector) = (0,0,0,0)
        _FadeColor ("_FadeColor", Vector) = (0,0,0,0)
        _Pattern ("_Pattern", Float) = 0
        _Scale ("_Scale", Float) = 0
        _Smooth ("_Smooth", Float) = 0
        _Metal ("_Metal", Float) = 0
        _FadeStart ("_FadeStart", Float) = 0
        _FadeEnd ("_FadeEnd", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.5

        // _Pattern 0:無地 1:板張り 2:市松 3:コンクリート 4:タイル 5:芝 6:雪 7:砂 8:水面 9:レンガ 10:布
        float4 _Color, _Color2, _Emission, _FadeColor;
        float _Pattern, _Scale, _Smooth, _Metal, _FadeStart, _FadeEnd;

        struct Input { float3 worldPos; float3 worldNormal; };

        float hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
        float noise(float2 p)
        {
            float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
            return lerp(lerp(hash(i), hash(i + float2(1,0)), f.x), lerp(hash(i + float2(0,1)), hash(i + 1), f.x), f.y);
        }
        float fbm(float2 p) { float v = 0, a = 0.5; for (int i = 0; i < 4; i++) { v += a * noise(p); p = p * 2.1 + 5.3; a *= 0.5; } return v; }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 n = abs(IN.worldNormal);
            float2 uv = n.y > 0.5 ? IN.worldPos.xz : (n.x > n.z ? IN.worldPos.zy : IN.worldPos.xy);
            uv *= max(_Scale, 0.01);
            float3 col = _Color.rgb;
            float smooth = _Smooth;

            if (_Pattern == 1)
            {
                float row = floor(uv.x * 6);
                float len = uv.y * 1.3 + hash(float2(row, 1)) * 3;
                float plank = hash(float2(row, floor(len)));
                float grain = fbm(float2(uv.x * 45, uv.y * 3 + plank * 20));
                col = lerp(_Color.rgb, _Color2.rgb, plank * 0.55 + grain * 0.6 - 0.15);
                float gap = step(0.97, frac(uv.x * 6)) + step(0.99, frac(len));
                col *= 1 - saturate(gap) * 0.35;
            }
            else if (_Pattern == 2)
            {
                float2 c = floor(uv * 3);
                col = fmod(abs(c.x + c.y), 2) < 0.5 ? _Color.rgb : _Color2.rgb;
            }
            else if (_Pattern == 3)
            {
                col = lerp(_Color.rgb, _Color2.rgb, saturate(fbm(uv * 2.2) * 1.4 - 0.2));
                col *= 0.94 + 0.12 * noise(uv * 60);
                float2 g = abs(frac(uv * 0.8) - 0.5);
                col *= 1 - step(0.497, max(g.x, g.y)) * 0.25;
            }
            else if (_Pattern == 4)
            {
                float2 g = abs(frac(uv * 3) - 0.5);
                col = max(g.x, g.y) > 0.48 ? _Color2.rgb : _Color.rgb * (0.96 + 0.08 * hash(floor(uv * 3)));
            }
            else if (_Pattern == 5)
            {
                col = lerp(_Color.rgb, _Color2.rgb, saturate(fbm(uv * 4) * 1.6 - 0.3) * 0.7 + noise(uv * 90) * 0.4);
                smooth = 0;
            }
            else if (_Pattern == 6)
            {
                col = lerp(_Color.rgb, _Color2.rgb, fbm(uv * 1.5));
                col += step(0.985, hash(floor(uv * 160))) * 0.35;
            }
            else if (_Pattern == 7)
            {
                col = lerp(_Color.rgb, _Color2.rgb, fbm(uv * 3) * 0.6 + noise(uv * 120) * 0.45);
                col *= 0.97 + 0.03 * sin(uv.y * 18 + fbm(uv * 2) * 6);
                smooth = 0.02;
            }
            else if (_Pattern == 8)
            {
                float w = fbm(float2(uv.x * 1.2, uv.y * 5));
                col = lerp(_Color.rgb, _Color2.rgb, smoothstep(0.45, 0.75, w));
                col += step(0.975, noise(float2(uv.x * 25, uv.y * 70))) * 0.5;
            }
            else if (_Pattern == 9)
            {
                float2 b = uv * float2(4, 9);
                b.x += step(1, fmod(abs(floor(b.y)), 2)) * 0.5;
                float mortar = max(step(0.95, frac(b.x)), step(0.9, frac(b.y)));
                col = lerp(_Color.rgb * (0.8 + 0.4 * hash(floor(b))), _Color2.rgb, mortar);
            }
            else if (_Pattern == 10)
            {
                col = _Color.rgb * (0.93 + 0.1 * noise(uv * 180) + 0.05 * fbm(uv * 8));
                smooth = 0;
            }

            // 遠景を背景色へなじませる
            float fade = _FadeEnd > _FadeStart ? smoothstep(_FadeStart, _FadeEnd, length(IN.worldPos.xz)) : 0;
            o.Albedo = col * (1 - fade);
            o.Metallic = _Metal * (1 - fade);
            o.Smoothness = smooth * (1 - fade);
            o.Emission = _Emission.rgb * (1 - fade) + _FadeColor.rgb * fade;
            o.Occlusion = 1 - fade;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
