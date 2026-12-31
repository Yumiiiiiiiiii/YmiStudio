// 被写界深度などに使う距離を、アバターの分だけ描き足す。近い方を残す(BlendOp Min)。
// カメラの深度テクスチャに描かれないシェーダー(lilToon等)でも、背景扱いになってぼけないようにする。
Shader "Hidden/YmiPhotoStudio/ActorDepth"
{
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            BlendOp Min
            Blend One One

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _YpsDepthTex;
            float4 _YpsDepthST;
            float _YpsDepthCutoff, _YpsDepthAlpha;

            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float depth : TEXCOORD1; };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy * _YpsDepthST.xy + _YpsDepthST.zw;
                o.depth = -UnityObjectToViewPos(v.vertex).z;
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                clip(tex2D(_YpsDepthTex, i.uv).a * _YpsDepthAlpha - _YpsDepthCutoff);
                return i.depth;
            }
            ENDCG
        }
    }
}
