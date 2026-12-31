Shader "Hidden/YmiPhotoStudio/Particle"
{
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct app { float4 vertex : POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; float2 shape : TEXCOORD1; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; float2 shape : TEXCOORD1; };
            v2f vert(app v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.color = v.color; o.uv = v.uv * 2 - 1; o.shape = v.shape; return o; }
            fixed4 frag(v2f i) : SV_Target
            {
                float2 p = i.uv;
                float r = length(p);
                float a;
                int s = (int)(i.shape.x + 0.5);
                if (s == 0) a = smoothstep(1.0, 0.6, r);                                        // 粒
                else if (s == 1) { float2 q = float2(p.x * 1.6, p.y); a = smoothstep(1.0, 0.8, length(q)) * step(0.12, length(p - float2(0, 1))); } // 花びら
                else if (s == 2) a = smoothstep(1.0, 0.2, abs(p.x)) * smoothstep(1.0, 0.3, abs(p.y));   // 雨
                else if (s == 3) a = smoothstep(0.35, 0.0, abs(p.x * p.y) * 4 + r * 0.25) + smoothstep(0.35, 0.0, r);   // 星
                else if (s == 4) a = smoothstep(0.14, 0.0, abs(r - 0.85)) + smoothstep(0.25, 0.0, length(p - float2(-0.35, 0.4)));  // 泡
                else a = pow(saturate(1 - r), 2);                                               // ぼんやりした光
                return fixed4(i.color.rgb, i.color.a * saturate(a));
            }
            ENDCG
        }
    }
}
