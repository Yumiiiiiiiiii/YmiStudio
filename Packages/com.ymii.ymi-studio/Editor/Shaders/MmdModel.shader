// PMX の直接表示用。MMD と同じくガンマ空間の値のまま陰影と合成を行うので、
// テクスチャは linear で読み、描画先も linear の RenderTexture にする。MMD本体の見た目の近似。
Shader "Hidden/YmiPhotoStudio/MmdModel"
{
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex, _SphereTex, _ToonTex;
    float4 _Diffuse, _Specular, _Ambient;
    float4 _TexFactor, _SphereFactor, _ToonFactor;
    float _Power, _SphereMode;
    float4 _MmdLightColor, _MmdLightDir;   // 方向は光が進む向き

    struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
    struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 normal : TEXCOORD1; float3 view : TEXCOORD2; };

    v2f vert(appdata v)
    {
        v2f o;
        o.pos = UnityObjectToClipPos(v.vertex);
        o.uv = v.uv;
        o.normal = UnityObjectToWorldNormal(v.normal);
        o.view = _WorldSpaceCameraPos - mul(unity_ObjectToWorld, v.vertex).xyz;
        return o;
    }

    float4 frag(v2f i) : SV_Target
    {
        float3 n = normalize(i.normal);
        float3 light = -normalize(_MmdLightDir.xyz);
        float4 color = float4(saturate(_Ambient.rgb + _Diffuse.rgb * _MmdLightColor.rgb), _Diffuse.a);
        color *= tex2D(_MainTex, i.uv) * _TexFactor;
        if (_SphereMode > 0.5)
        {
            float3 viewNormal = normalize(mul((float3x3)UNITY_MATRIX_V, n));
            float3 sphere = tex2D(_SphereTex, viewNormal.xy * 0.5 + 0.5).rgb * _SphereFactor.rgb;
            if (_SphereMode < 1.5) color.rgb *= sphere; else color.rgb += sphere;
        }
        color.rgb *= tex2D(_ToonTex, float2(0.5, clamp(0.5 + 0.5 * dot(n, light), 0.01, 0.99))).rgb * _ToonFactor.rgb;
        if (_Power > 0)
            color.rgb += pow(saturate(dot(n, normalize(normalize(i.view) + light))), _Power) * _Specular.rgb * _MmdLightColor.rgb;
        clip(color.a - 0.004);
        return saturate(color);
    }
    ENDCG

    SubShader
    {
        Pass
        {
            Cull [_Cull]
            ZWrite On ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            ENDCG
        }
    }
}
