Shader "Hidden/YmiPhotoStudio/Backdrop"
{
    Properties
    {
        _MainTex ("Image", 2D) = "black" {}
        _Color1 ("_Color1", Vector) = (0,0,0,0)
        _Color2 ("_Color2", Vector) = (0,0,0,0)
        _Color3 ("_Color3", Vector) = (0,0,0,0)
        _Accent ("_Accent", Vector) = (0,0,0,0)
        _ImageOffset ("_ImageOffset", Vector) = (0,0,0,0)
        _Mode ("_Mode", Float) = 0
        _Brightness ("_Brightness", Float) = 0
        _Yaw ("_Yaw", Float) = 0
        _Amount ("_Amount", Float) = 0
        _ImageZoom ("_ImageZoom", Float) = 0
        _ImageAspect ("_ImageAspect", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" }
        Cull Front ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"

            // _Mode 0:グラデ 1:空と雲 2:星空 3:玉ボケ 4:水玉 5:斜めストライプ 6:オーロラ 7:画像 8:放射グラデ 9:ハート柄 10:格子
            float _Mode, _Brightness, _Yaw, _Amount, _ImageZoom, _ImageAspect;
            float4 _Color1, _Color2, _Color3, _Accent, _ImageOffset;
            sampler2D _MainTex;

            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; float4 screen : TEXCOORD1; };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = mul(unity_ObjectToWorld, v.vertex).xyz - _WorldSpaceCameraPos;
                o.screen = ComputeScreenPos(o.pos);
                return o;
            }

            float hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float noise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1,0)), f.x), lerp(hash(i + float2(0,1)), hash(i + 1), f.x), f.y);
            }
            float fbm(float2 p) { float v = 0, a = 0.5; for (int i = 0; i < 5; i++) { v += a * noise(p); p = p * 2.03 + 7.1; a *= 0.5; } return v; }

            float3 stars(float2 uv, float density, float size)
            {
                float2 c = floor(uv), f = frac(uv) - 0.5;
                float r = hash(c);
                if (r < 1 - density) return 0;
                float2 off = float2(hash(c + 3.1), hash(c + 7.7)) - 0.5;
                float d = length(f - off * 0.7);
                return smoothstep(size, 0, d) * (0.4 + 1.6 * hash(c + 11.3));
            }

            float heart(float2 p)
            {
                p.y -= 0.25; p.x = abs(p.x);
                p.y -= sqrt(p.x) * 0.55;
                return length(p * float2(1, 1.15)) - 0.55;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float yaw = atan2(d.x, -d.z) + _Yaw;
                float2 pan = float2(yaw, asin(clamp(d.y, -1, 1)));   // ラジアン
                float2 screen = i.screen.xy / i.screen.w;
                float aspect = _ScreenParams.x / _ScreenParams.y;
                float2 sp = float2((screen.x - 0.5) * aspect, screen.y - 0.5);

                // 画面の縦位置を基準にすると、どの構図でもグラデーションが見える
                float t = saturate(screen.y * 0.8 + d.y * 0.6 + 0.1);
                float3 grad = t < 0.5 ? lerp(_Color1.rgb, _Color2.rgb, t * 2) : lerp(_Color2.rgb, _Color3.rgb, t * 2 - 1);
                float3 col = grad;

                if (_Mode == 1)
                {
                    float2 uv = float2(pan.x * 2.2, pan.y * 4.5);
                    float c = smoothstep(0.48, 0.80, fbm(uv + fbm(uv * 1.7) * 0.8));
                    col = lerp(col, _Accent.rgb, c * _Amount);
                }
                else if (_Mode == 2)
                {
                    float neb = fbm(pan * 3.0 + 4.0);
                    col += _Accent.rgb * pow(neb, 3) * 0.9 * _Amount;
                    col += stars(pan * 38, 0.20, 0.10) + stars(pan * 17 + 31, 0.06, 0.11) * float3(1, 0.95, 0.85) * 1.6;
                }
                else if (_Mode == 3)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        float scale = 4.5 + k * 3.0;
                        float2 uv = sp * scale + k * 13.7 + _Yaw * 2;
                        float2 c = floor(uv);
                        for (int x = -1; x <= 1; x++)
                        for (int y = -1; y <= 1; y++)
                        {
                            float2 cell = c + float2(x, y);
                            if (hash(cell + k) < 0.55) continue;
                            float2 center = cell + float2(hash(cell + 1.3), hash(cell + 2.9));
                            float r = 0.15 + 0.3 * hash(cell + 5.1);
                            float dist = length(uv - center);
                            float disc = smoothstep(r, r * 0.82, dist) * (0.65 + 0.35 * smoothstep(r * 0.4, r, dist));
                            float3 tint = lerp(_Accent.rgb, _Color3.rgb, hash(cell + 8.8));
                            col += tint * disc * (0.12 + 0.5 * pow(hash(cell + 4.2), 3)) * _Amount;
                        }
                    }
                }
                else if (_Mode == 4)
                {
                    float2 uv = sp * 9;
                    uv.x += step(1, fmod(abs(floor(uv.y)), 2)) * 0.5;
                    float dd = length(frac(uv) - 0.5);
                    col = lerp(col, _Accent.rgb, smoothstep(0.17, 0.15, dd) * _Amount);
                }
                else if (_Mode == 5)
                {
                    float s = frac((sp.x + sp.y) * 7);
                    col = lerp(col, _Accent.rgb, smoothstep(0.48, 0.5, s) * smoothstep(1.0, 0.98, s) * _Amount);
                }
                else if (_Mode == 6)
                {
                    col += stars(pan * 34, 0.12, 0.09);
                    for (int k = 0; k < 3; k++)
                    {
                        float wave = sin(pan.x * (2.0 + k) + fbm(float2(pan.x * 3 + k * 5, k)) * 4) * 0.08 + 0.02 + k * 0.09;
                        float h = pan.y - wave;
                        float band = smoothstep(-0.02, 0.01, h) * exp(-max(h, 0) * 11);
                        float ray = 0.5 + 0.8 * noise(float2(pan.x * 40 + k * 3, 0));
                        col += lerp(_Accent.rgb, _Color3.rgb, k * 0.45) * band * ray * _Amount * 0.8;
                    }
                }
                else if (_Mode == 7)
                {
                    float2 uv = screen;
                    float r = aspect / _ImageAspect;
                    float2 size = r > 1 ? float2(1, 1 / r) : float2(r, 1);
                    uv = (uv - 0.5) * size / max(0.05, _ImageZoom) + 0.5 + _ImageOffset.xy;
                    col = tex2Dlod(_MainTex, float4(uv, 0, _Amount * 7)).rgb;
                }
                else if (_Mode == 8)
                {
                    float r = length(sp - float2(0, 0.08));
                    col = lerp(_Color1.rgb, _Color2.rgb, smoothstep(0.0, 0.75, r));
                }
                else if (_Mode == 9)
                {
                    float2 uv = sp * 6;
                    uv.x += step(1, fmod(abs(floor(uv.y)), 2)) * 0.5;
                    float2 c = floor(uv);
                    float2 f = (frac(uv) - 0.5) * (3.2 + hash(c) * 1.6);
                    col = lerp(col, _Accent.rgb, smoothstep(0.04, -0.02, heart(f)) * _Amount * (0.5 + 0.5 * hash(c + 2)));
                }
                else if (_Mode == 10)
                {
                    float2 uv = sp * 11;
                    float2 g = abs(frac(uv) - 0.5);
                    float l = smoothstep(0.47, 0.49, max(g.x, g.y));
                    col = lerp(col, _Accent.rgb, l * _Amount);
                }

                col *= _Brightness;
                col += (hash(screen * _ScreenParams.xy) - 0.5) / 255.0; // バンディング防止
                return fixed4(col, 1);
            }
            ENDCG
        }
    }
}
