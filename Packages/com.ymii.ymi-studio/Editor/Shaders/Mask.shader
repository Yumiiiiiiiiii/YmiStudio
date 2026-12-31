Shader "Hidden/YmiPhotoStudio/Mask"
{
    Properties { _MainTex ("", 2D) = "white" {} _Cutoff ("", Float) = 0.5 _Mask ("", Float) = 0 _Cull ("", Float) = 2 }
    SubShader
    {
        Pass
        {
            Cull [_Cull] ZWrite On ZTest LEqual
            CGPROGRAM
            #pragma vertex vert_img_mask
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_ST; float _Cutoff, _Mask;
            v2f_img vert_img_mask(appdata_img v)
            {
                v2f_img o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = TRANSFORM_TEX(v.texcoord, _MainTex); return o;
            }
            float4 frag(v2f_img i) : SV_Target
            {
                clip(tex2D(_MainTex, i.uv).a - _Cutoff);
                return float4(_Mask, _Mask, _Mask, 1);
            }
            ENDCG
        }
    }
}
