Shader "Custom/TriangleStream"
{
    Properties
    {
        _LineLength("LineLength",Float) = 1.0
        _ModeB("ModeB", Float) = 0.0
        _DistFalloff("DistFalloff", Float) = 0.2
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
            float _ModeB;
            float _DistFalloff;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
            };

            struct v2g
            {
                float4 pos : SV_POSITION;
                float3 normal : NORMAL;
                float3 worldPos : TEXCOORD0;
            };

            struct g2f
            {
                float4 pos : SV_POSITION;
                float4 color : COLOR;
            };

            v2g vert(appdata v)
            {
                v2g o;
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.normal = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            [maxvertexcount(6)]
            void geom(triangle v2g input[3], inout LineStream<g2f> lineStream)
            {
                if(_ModeB < 0.5)
                {
                    for(int i=0; i<3; i++)
                    {
                        v2g v = input[i];
                        float dist = length(_WorldSpaceCameraPos - v.worldPos);
                        float scale = 1.0 / (1.0 + dist * _DistFalloff);
                        float len = _LineLength * scale;

                        float3 endWorld = v.worldPos + normalize(v.normal) * len;

                        g2f p0, p1;
                        p0.pos = mul(UNITY_MATRIX_VP, float4(v.worldPos, 1.0));
                        p1.pos = mul(UNITY_MATRIX_VP, float4(endWorld, 1.0));

                        float3 normalAbs = abs(normalize(v.normal));
                        p0.color = float4(normalAbs.r, normalAbs.g, normalAbs.b, 1.0);
                        p1.color = float4(normalAbs.r, normalAbs.g, normalAbs.b, 1.0);

                        lineStream.Append(p0);
                        lineStream.Append(p1);
                        lineStream.RestartStrip();
                    }
                }
                else
                {

                    float3 centerWorld = (input[0].worldPos + input[1].worldPos + input[2].worldPos) / 3.0;

                    float3 edge1 = input[1].worldPos - input[0].worldPos;
                    float3 edge2 = input[2].worldPos - input[0].worldPos;
                    float3 faceNormal = normalize(cross(edge1, edge2));

                    float dist = length(_WorldSpaceCameraPos - centerWorld);
                    float scale = 1.0 / (1.0 + dist * _DistFalloff);
                    float len = _LineLength * scale;

                    float3 endWorld = centerWorld + faceNormal * len;

                    g2f p0, p1;
                    p0.pos = mul(UNITY_MATRIX_VP, float4(centerWorld, 1.0));
                    p1.pos = mul(UNITY_MATRIX_VP, float4(endWorld, 1.0));

                    float3 normalAbs = abs(faceNormal);
                    p0.color = float4(normalAbs.r, normalAbs.g, normalAbs.b, 1.0);
                    p1.color = float4(normalAbs.r, normalAbs.g, normalAbs.b, 1.0);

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
