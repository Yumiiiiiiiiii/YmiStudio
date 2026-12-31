Shader "Hidden/YmiPhotoStudio/Alpha"
{
    Properties { _MainTex ("", 2D) = "black" {} }
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex, _WhiteTex;

    // 黒背景と白背景の差からαを復元する。出力は乗算済みカラー+α。
    float4 fragRecover(v2f_img i) : SV_Target
    {
        float3 b = tex2D(_MainTex, i.uv).rgb;
        float3 w = tex2D(_WhiteTex, i.uv).rgb;
        float a = saturate(1 - dot(w - b, float3(1, 1, 1) / 3));
        return float4(a > 0.002 ? b : 0, a > 0.002 ? a : 0);
    }

    float4 fragUnpremultiply(v2f_img i) : SV_Target
    {
        float4 c = tex2D(_MainTex, i.uv);
        return float4(c.a > 0.002 ? saturate(c.rgb / c.a) : 0, c.a);
    }
    ENDCG
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragRecover
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment fragUnpremultiply
            ENDCG }
    }
}
