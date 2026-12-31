Shader "Hidden/YmiPhotoStudio/ShadowCatcher"
{
    SubShader
    {
        Tags { "Queue"="Geometry+10" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"
            float _Strength;
            struct v2f { float4 pos : SV_POSITION; float3 world : TEXCOORD1; SHADOW_COORDS(0) };
            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                TRANSFER_SHADOW(o);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float shadow = 1 - SHADOW_ATTENUATION(i);
                // 足元の簡易接地影
                float contact = exp(-dot(i.world.xz, i.world.xz) * 14) * 0.45;
                return fixed4(0, 0, 0, saturate(max(shadow, contact) * _Strength) * saturate(2.5 - length(i.world.xz)));
            }
            ENDCG
        }
    }
    FallBack "VertexLit"
}
