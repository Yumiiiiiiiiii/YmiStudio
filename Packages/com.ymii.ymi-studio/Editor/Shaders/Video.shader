Shader "Hidden/YmiPhotoStudio/Video"
{
    Properties { _MainTex ("", 2D) = "black" {} }
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex, _Other;
    float _Letterbox, _FadeBlack, _FadeWhite, _Flash, _Leak, _Flare, _T, _Mode, _Time2, _Aspect, _Weight;
    struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
    v2f vert(appdata_img v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord; return o; }

    float4 screen(v2f i) : SV_Target
    {
        float4 c = tex2D(_MainTex, i.uv);
        float2 p = (i.uv - 0.5) * float2(_Aspect, 1);
        if (_Leak > 0)
        {
            float2 at = float2(-0.45 * _Aspect + sin(_Time2 * 0.7) * 0.15, 0.3 + cos(_Time2 * 0.5) * 0.1);
            float glow = pow(saturate(1 - length(p - at) * 0.9), 2);
            c.rgb += float3(1.0, 0.45, 0.15) * glow * _Leak * 0.6;
        }
        if (_Flare > 0)
        {
            float2 sun = float2(0.32 * _Aspect, 0.32);
            float f = pow(saturate(1 - length(p - sun) * 4), 3) * 1.2;
            f += pow(saturate(1 - abs(p.y - sun.y) * 60), 2) * saturate(1 - abs(p.x - sun.x) * 1.2) * 0.5;
            for (int k = 1; k <= 3; k++)
            {
                float2 q = sun * (1 - k * 0.55);
                f += smoothstep(0.02, 0.0, abs(length(p - q) - 0.03 * k)) * 0.18;
            }
            c.rgb += float3(1.0, 0.85, 0.65) * f * _Flare;
        }
        c.rgb = lerp(c.rgb, 1, saturate(_Flash));
        c.rgb = lerp(c.rgb, 1, saturate(_FadeWhite));
        c.rgb *= 1 - saturate(_FadeBlack);
        // 2.39:1 の黒帯。縦長では上下10%まで
        float target = min(_Aspect / 2.39, 1);
        float bar = max((1 - target) * 0.5, 0);
        if (_Aspect < 1) bar = 0.1;
        bar *= _Letterbox;
        if (i.uv.y < bar || i.uv.y > 1 - bar) c = float4(0, 0, 0, 1);
        return c;
    }

    float4 blurred(sampler2D t, float2 uv, float amount)
    {
        float4 sum = 0;
        for (int x = -3; x <= 3; x++)
            for (int y = -3; y <= 3; y++)
                sum += tex2D(t, uv + float2(x / _Aspect, y) * amount * 0.012);
        return sum / 49;
    }

    // _MainTex = 次のカメラ、_Other = 前のカメラ、_T = 0→1
    float4 transition(v2f i) : SV_Target
    {
        float4 next = tex2D(_MainTex, i.uv), prev = tex2D(_Other, i.uv);
        int mode = (int)(_Mode + 0.5);
        if (mode == 2) return _T < 0.5 ? float4(prev.rgb * (1 - _T * 2), prev.a) : float4(next.rgb * (_T * 2 - 1), next.a);
        if (mode == 3) return _T < 0.5 ? float4(lerp(prev.rgb, 1, _T * 2), prev.a) : float4(lerp(1, next.rgb, _T * 2 - 1), next.a);
        if (mode == 4) return lerp(prev, next, smoothstep(-0.02, 0.02, _T * 1.04 - 0.02 - i.uv.x));
        if (mode == 5)
        {
            float2 a = (i.uv - 0.5) / (1 + _T) + 0.5;
            float2 b = (i.uv - 0.5) / (2 - _T) + 0.5;
            return lerp(tex2D(_Other, a), tex2D(_MainTex, b), smoothstep(0.2, 0.8, _T));
        }
        if (mode == 6)
        {
            float k = sin(_T * 3.14159);
            return lerp(blurred(_Other, i.uv, k), blurred(_MainTex, i.uv, k), smoothstep(0.3, 0.7, _T));
        }
        return lerp(prev, next, _T);
    }

    float4 accumulate(v2f i) : SV_Target { return lerp(tex2D(_Other, i.uv), tex2D(_MainTex, i.uv), _Weight); }
    ENDCG
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment screen
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment transition
            #pragma target 3.0
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment accumulate
            ENDCG }
    }
}
