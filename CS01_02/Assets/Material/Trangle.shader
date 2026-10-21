Shader "Custom/Trangle"
{
    Properties
    {
        _Color("Color",Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 100

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma geometry geom
            #include "UnityCG.cginc"

            fixed4 _Color;
            struct appdata
            {
                float4 vertex : POSITION;
                };
            struct v2g
            {
                float4 pos : SV_POSITION;
                };
            struct g2f
            {
                float4 pos : SV_POSITION;
                float4 col : COLOR;
                };

            v2g vert(appdata v)
            {
                v2g o;
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
                }

            [maxvertexcount(6)]
            void geom(triangle v2g input[3], inout LineStream<g2f> linestream)
            {
                for(int i=0;i<3;i++)
                {
                    g2f p0,p1;
                    p0.pos = input[i%3].pos;
                    p0.col = _Color;
                    p1.pos = input[(i+1)%3].pos;
                    p1.col = _Color;
                    linestream.Append(p0);
                    linestream.Append(p1);
                    linestream.RestartStrip();
                    }
                }

            fixed4 frag(g2f i) : SV_TARGET
            {
                return i.col;
                }
            ENDCG
        }
    }
}
