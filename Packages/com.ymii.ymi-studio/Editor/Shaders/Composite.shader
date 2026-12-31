Shader "Hidden/YmiPhotoStudio/Composite"
{
    Properties { _MainTex ("", 2D) = "black" {} }
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex, _Other, _Mask, _Depth;
    float _Weight, _Aspect, _Brightness, _Temperature, _Fill, _AO, _AORadius, _Contact;
    float4 _Spot[6]; float _SpotGain[6];   // xy:中心UV zw:半径UV
    float4 _FillDir, _FaceCenter, _LightDir;

    // 0: マスクの内側だけ別の描画に置き換える
    float4 fragReplace(v2f_img i) : SV_Target
    {
        return lerp(tex2D(_MainTex, i.uv), tex2D(_Other, i.uv), saturate(tex2D(_Mask, i.uv).r) * _Weight);
    }

    // 1: 顔の範囲だけの明るさと色
    float4 fragFace(v2f_img i) : SV_Target
    {
        float4 c = tex2D(_MainTex, i.uv);
        float m = saturate(tex2D(_Mask, i.uv).r);
        if (m <= 0) return c;
        float gain = _Brightness;
        for (int k = 0; k < 6; k++)
        {
            float2 d = (i.uv - _Spot[k].xy) / max(_Spot[k].zw, 1e-4);
            gain += _SpotGain[k] * exp(-dot(d, d) * 2);
        }
        float2 f = (i.uv - _FaceCenter.xy) / max(_FaceCenter.zw, 1e-4);
        gain += _Fill * saturate(0.5 + 0.7 * dot(f, _FillDir.xy));
        // 明るくするときは白に近い画素ほど控えめにして白飛びを防ぐ
        gain *= m;
        float3 col = gain > 0 ? c.rgb + c.rgb * gain * 1.3 * saturate(1.15 - c.rgb) : c.rgb * max(0, 1 + gain * 0.6);
        col *= lerp(1, float3(1 + 0.12 * _Temperature, 1, 1 - 0.12 * _Temperature), m);
        return float4(col, c.a);
    }

    // 2: 深度を使った遮蔽と接触影
    float4 fragOcclusion(v2f_img i) : SV_Target
    {
        float4 c = tex2D(_MainTex, i.uv);
        float d = tex2D(_Depth, i.uv).r;
        if (d > 50 || tex2D(_Mask, i.uv).r < 0.5) return c;
        float occ = 0;
        float2 r = float2(1 / _Aspect, 1) * _AORadius;
        for (int k = 0; k < 24; k++)
        {
            float a = k * 2.39996323, q = sqrt((k + 0.5) / 24.0);
            float n = tex2Dlod(_Depth, float4(i.uv + float2(cos(a), sin(a)) * q * r, 0, 0)).r;
            float diff = d - n;
            occ += smoothstep(0.004, 0.012, diff) * saturate(1 - diff / 0.06);
        }
        float shade = _AO * saturate(occ / 24.0 * 1.6);
        if (_Contact > 0)
        {
            float2 dir = _LightDir.xy * float2(1 / _Aspect, 1) * 0.0012;
            float hit = 0;
            for (int k = 3; k < 27; k++)
            {
                float diff = d - tex2Dlod(_Depth, float4(i.uv + dir * k, 0, 0)).r;
                hit = max(hit, smoothstep(0.012, 0.025, diff) * (1 - smoothstep(0.035, 0.06, diff)) * (1 - k / 30.0));
            }
            shade = saturate(shade + _Contact * hit);
        }
        return float4(c.rgb * (1 - shade * 0.7), c.a);
    }
    // 3: 明るくした黒背景版から白背景版を作り直し、透過の被り具合(白-黒)を保つ
    float4 fragKeepAlpha(v2f_img i) : SV_Target
    {
        return tex2D(_MainTex, i.uv) + (tex2D(_Depth, i.uv) - tex2D(_Other, i.uv));
    }
    ENDCG

    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragReplace
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragFace
            #pragma target 3.5
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragOcclusion
            #pragma target 3.5
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragKeepAlpha
            ENDCG }
    }
}
