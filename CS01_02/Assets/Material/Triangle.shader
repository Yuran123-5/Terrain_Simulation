Shader "Custom/TriangleStream"
{
    Properties
    {
        _LineLength("LineLength",Float) = 1.0
        _LineWidth("LineWidth",Float) = 1.0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 100
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma geometry geom
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _LineLength;
            float _LineWidth;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
            };

            struct v2g
            {
                float4 pos : SV_POSITION;
                float3 normal : NORMAL;
            };

            struct g2f
            {
                float4 pos : SV_POSITION;
                float4 color : COLOR;
            };

            v2g vert(appdata v)
            {
                v2g o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            [maxvertexcount(6)]
            void geom(triangle v2g input[3], inout LineStream<g2f> lineStream)
            {
                for(int i=0; i<3; i++)
                {
                    g2f p0, p1;
                    p0.pos = input[i].pos;

                    float3 worldPos = mul(unity_ObjectToWorld, float4(input[i].pos.xyz,1.0)).xyz;
                    float3 endWorldPos = worldPos + normalize(input[i].normal) * _LineLength;
                    p1.pos = mul(UNITY_MATRIX_VP, float4(endWorldPos, 1.0));

                    float3 normalAbs = abs(normalize(input[i].normal));
                    float3 rgb = normalAbs * _LineLength;
                    p0.color = float4(rgb.r, rgb.g, rgb.b, 1.0);
                    p1.color = float4(rgb.r, rgb.g, rgb.b, 1.0);

                    lineStream.Append(p0);
                    lineStream.Append(p1);
                    lineStream.RestartStrip();
                }
            }

            fixed4 frag (g2f i) : SV_Target
            {
                return i.color;
            }
            ENDCG
        }
    }
}
