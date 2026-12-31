Shader "Hidden/YmiPhotoStudio/Post"
{
    Properties { _MainTex ("", 2D) = "black" {} }
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex; float4 _MainTex_TexelSize;
    sampler2D _CameraDepthTexture, _BloomTex, _DofDepth;
    float _Focus, _DofAmount, _Threshold;
    float _Exposure, _Contrast, _Saturation, _Temperature, _Tint, _Bloom, _Vignette, _Grain, _Chromatic,
          _Sharpen, _Tonemap, _Fade, _Softness, _Distortion, _Fog, _Seed, _Aspect;
    float4 _Lift, _Gain, _FogColor;

    float Luma(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }

    // コピー用: カメラ深度を線形距離にする
    float4 fragDepth(v2f_img i) : SV_Target
    {
        return LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, i.uv));
    }

    float CoC(float depth)
    {
        // ピント面より手前は控えめに、奥は距離に応じてぼかす
        float c = (depth - _Focus) / max(depth, 0.01);
        float dead = 0.1 / max(_Focus, 0.3);
        c = sign(c) * max(abs(c) - dead, 0) * (c < 0 ? 0.6 : 1.0);
        return saturate(abs(c) * 1.5);
    }

    float4 fragDof(v2f_img i) : SV_Target
    {
        float4 center = tex2D(_MainTex, i.uv);
        float centerDepth = tex2D(_DofDepth, i.uv).r;
        float radius = _DofAmount * 0.022;
        float coc = CoC(centerDepth);
        float4 sum = center; float total = 1;
        const float golden = 2.39996323;
        for (int k = 1; k < 80; k++)
        {
            float r = sqrt(k / 80.0);
            float a = k * golden;
            float2 off = float2(cos(a) / _Aspect, sin(a)) * r * radius;
            float2 uv = i.uv + off;
            float d = tex2Dlod(_DofDepth, float4(uv, 0, 0)).r;
            float sc = CoC(d);
            // ピントの合った前景が背景へにじまないようにする
            float limit = d > centerDepth ? min(sc, coc) : sc;
            float w = smoothstep(r - 0.12, r + 0.02, limit);
            sum += tex2Dlod(_MainTex, float4(uv, 0, 0)) * w;
            total += w;
        }
        return sum / total;
    }

    float4 fragPrefilter(v2f_img i) : SV_Target
    {
        float3 c = 0;
        float2 t = _MainTex_TexelSize.xy;
        c += tex2D(_MainTex, i.uv + t * float2(-1, -1)).rgb;
        c += tex2D(_MainTex, i.uv + t * float2( 1, -1)).rgb;
        c += tex2D(_MainTex, i.uv + t * float2(-1,  1)).rgb;
        c += tex2D(_MainTex, i.uv + t * float2( 1,  1)).rgb;
        c *= 0.25;
        float b = max(c.r, max(c.g, c.b));
        return float4(c * max(b - _Threshold, 0) / max(b, 0.001), 1);
    }

    float4 fragDown(v2f_img i) : SV_Target
    {
        float2 t = _MainTex_TexelSize.xy;
        float3 c = tex2D(_MainTex, i.uv).rgb * 4;
        c += tex2D(_MainTex, i.uv - t).rgb + tex2D(_MainTex, i.uv + t).rgb;
        c += tex2D(_MainTex, i.uv + float2(t.x, -t.y)).rgb + tex2D(_MainTex, i.uv - float2(t.x, -t.y)).rgb;
        return float4(c / 8, 1);
    }

    float4 fragUp(v2f_img i) : SV_Target
    {
        float2 t = _MainTex_TexelSize.xy;
        float3 c = 0;
        for (int x = -1; x <= 1; x++)
        for (int y = -1; y <= 1; y++)
            c += tex2D(_MainTex, i.uv + t * float2(x, y)).rgb * (2 - abs(x)) * (2 - abs(y));
        return float4(c / 16, 1);
    }

    float3 ACES(float3 x) { return saturate((x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14)); }

    float4 fragFinal(v2f_img i) : SV_Target
    {
        float2 p = i.uv - 0.5;
        float2 uv = 0.5 + p * (1 + _Distortion * (dot(p, p) - 0.25));
        float4 src = tex2D(_MainTex, uv);
        float3 col = src.rgb;

        if (_Chromatic > 0)
        {
            float2 off = p * dot(p, p) * _Chromatic * 0.03;
            col.r = tex2D(_MainTex, uv + off).r;
            col.b = tex2D(_MainTex, uv - off).b;
        }
        // 半径は画面高さ基準なのでプレビューと書き出しで見た目が変わらない
        float2 step_ = float2(1 / _Aspect, 1) / 1100.0;
        if (_Sharpen > 0 || _Softness > 0)
        {
            float3 blur = 0;
            blur += tex2D(_MainTex, uv + float2(step_.x, 0)).rgb + tex2D(_MainTex, uv - float2(step_.x, 0)).rgb;
            blur += tex2D(_MainTex, uv + float2(0, step_.y)).rgb + tex2D(_MainTex, uv - float2(0, step_.y)).rgb;
            blur *= 0.25;
            col = max(col + (col - blur) * _Sharpen, 0);
        }
        if (_Softness > 0)
        {
            float3 soft = 0;
            for (int k = 0; k < 24; k++)
            {
                float a = k * 2.39996323, r = sqrt((k + 0.5) / 24.0) * 9;
                soft += tex2Dlod(_MainTex, float4(uv + float2(cos(a), sin(a)) * r * step_, 0, 0)).rgb;
            }
            soft /= 24;
            col = lerp(col, 1 - (1 - saturate(col)) * (1 - saturate(soft) * 0.6), _Softness * 0.6);
        }
        col += tex2D(_BloomTex, uv).rgb * _Bloom;
        if (_Fog > 0)
        {
            float d = tex2D(_DofDepth, uv).r;
            col = lerp(col, _FogColor.rgb, saturate((d - _Focus - 0.4) * 0.12) * _Fog);
        }

        col *= pow(2, _Exposure);
        // 色温度と色かぶり
        col *= float3(1 + 0.18 * _Temperature + 0.06 * _Tint, 1 - 0.10 * _Tint, 1 - 0.18 * _Temperature + 0.06 * _Tint);
        col *= _Gain.rgb;
        col = lerp(col, ACES(col), _Tonemap);
        if (_Tonemap < 1)
        {
            // 1.0超えだけを滑らかに圧縮して白飛びを抑える
            float3 over = max(col - 0.85, 0);
            col = lerp(min(col, 0.85) + 0.15 * (1 - exp(-over / 0.15)), col, _Tonemap);
        }

        // コントラストと彩度は知覚的な空間で行う
        float3 g = LinearToGammaSpace(saturate(col));
        g = (g - 0.5) * _Contrast + 0.5;
        g = lerp(Luma(g).xxx, g, _Saturation);
        g += _Lift.rgb * (1 - saturate(Luma(g)));
        g = lerp(g, g * 0.88 + 0.09, _Fade);
        float v = smoothstep(0.25, 0.9, length(p * float2(min(_Aspect, 1.3), 1)));
        g *= 1 - v * _Vignette;
        if (_Grain > 0)
        {
            float n = frac(sin(dot(floor(i.uv * float2(_Aspect, 1) * 900) + _Seed, float2(12.9898, 78.233))) * 43758.5453) - 0.5;
            g += n * _Grain * 0.14 * (1 - Luma(g) * 0.5);
        }
        return float4(GammaToLinearSpace(saturate(g)), src.a);
    }
    ENDCG

    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragDepth
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragDof
            #pragma target 3.5
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragPrefilter
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragDown
            ENDCG }
        Pass { Blend One One
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragUp
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragFinal
            #pragma target 3.5
            ENDCG }
    }
}
