Shader "Unlit/Mountain"
{
    Properties
    {
        _GrassTex("Grass Texture",2D)="white"{}
        _SnowTex("Snow Texture",2D)="white"{}
    }
    SubShader
    {
        Tags{"RendererType"="Opaque"}
        Pass{
            CGPROGRAM
            #pragma vertex vert
            // #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                };
            struct v2f
            {
                float2 uv : TEXCOORD0;
                float4 pos : SV_POSITION;
                };

            sampler2D _GrassTex;
            sampler2D _SnowTex;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
                }

            // fixed4 frag(v2f i) : SV_TARGET
            // {
            //     }
            ENDCG
            }
    }
}
