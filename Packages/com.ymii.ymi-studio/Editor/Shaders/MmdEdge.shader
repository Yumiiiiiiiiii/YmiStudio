// PMX の輪郭線。本体(MmdModel)とは別の描画にして、全材質の後に描く。
Shader "Hidden/YmiPhotoStudio/MmdEdge"
{
    SubShader
    {
        Pass
        {
            Cull Front
            ZWrite On ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _Diffuse, _EdgeColor;
            float _EdgeSize;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; float2 edge : TEXCOORD1; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            // 裏面を画面上の法線方向へ画素数ぶん広げる(MMDの太さの近似)
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                float2 direction = mul((float3x3)UNITY_MATRIX_VP, UnityObjectToWorldNormal(v.normal)).xy * _ScreenParams.xy;
                direction = dot(direction, direction) > 1e-8 ? normalize(direction) : 0;
                o.pos.xy += direction * (_EdgeSize * v.edge.x) * 2.0 / _ScreenParams.xy * o.pos.w;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float alpha = _EdgeColor.a * tex2D(_MainTex, i.uv).a * step(0.004, _Diffuse.a);
                clip(alpha - 0.004);
                return float4(_EdgeColor.rgb, alpha);
            }
            ENDCG
        }
    }
}
