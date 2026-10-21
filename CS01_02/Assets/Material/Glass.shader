Shader "Unlit/Glass_Fix"
{
    Properties
    {
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" }
        LOD 100
        ZWrite Off
        Cull Back
        GrabPass{}
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata
            {
                float4 vertex : POSITION;
            };
            struct v2f
            {
                float4 vertex : POSITION;
                float4 uv : TEXCOORD0;
            };
            sampler2D _GrabTexture;
            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = ComputeGrabScreenPos(o.vertex);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 col = tex2Dproj(_GrabTexture, UNITY_PROJ_COORD(i.uv));
                col += fixed4(0.5, 0, 0, 1);
                return col;
            }
            ENDCG
        }
    }
}
