Shader "Custom/PostProcessOutline_Builtin"
{
    Properties
    {
        _MainTex ("_MainTex", 2D) = "white"{}
        _OutlineColor("_OutlineColor", Color) = (0,0,0,1)
        _EdgeThreshDepth("_EdgeThreshDepth", Range(0,0.1)) = 0.02
        _EdgeThreshNormal("_EdgeThreshNormal", Range(0,1)) = 0.4
        _SampleDist("_SampleDist", Range(0.001,0.01)) = 0.002
    }
    SubShader
    {
        Tags {"RenderType"="Opaque"}
        Pass
        {
            ZTest Always Cull Off ZWrite Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 pos : POSITION;
                float2 uv : TEXCOORD0;
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            sampler2D _CameraDepthTexture;
            sampler2D _CameraNormalTexture;

            float4 _OutlineColor;
            float _EdgeThreshDepth;
            float _EdgeThreshNormal;
            float _SampleDist;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.pos);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            // ±ßÔµ¼ì²âº¯Êý£º4ÁÚÓò²ÉÑù
            fixed4 frag(v2f i):SV_Target
            {
                float2 offset[4] = {
                    float2(_SampleDist,0),
                    float2(-_SampleDist,0),
                    float2(0,_SampleDist),
                    float2(0,-_SampleDist)
                };

                float centerDepth = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture,i.uv);
                float3 centerNormal = tex2D(_CameraNormalTexture,i.uv).xyz;

                float isEdge = 0;
                for(int j=0;j<4;j++)
                {
                    float2 uvNeighbor = i.uv + offset[j];
                    float neighborDepth = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, uvNeighbor);
                    float3 neighborNormal = tex2D(_CameraNormalTexture, uvNeighbor).xyz;

                    // Éî¶È²îÖµÅÐ¶Ï
                    float depthDelta = abs(LinearEyeDepth(centerDepth) - LinearEyeDepth(neighborDepth));
                    // ·¨Ïß¼Ð½ÇÅÐ¶Ï
                    float normalDot = dot(centerNormal, neighborNormal);
                    float normalDelta = 1 - normalDot;

                    if(depthDelta > _EdgeThreshDepth || normalDelta > _EdgeThreshNormal)
                    {
                        isEdge = 1;
                    }
                }
                fixed4 sceneCol = tex2D(_MainTex,i.uv);
                fixed4 finalCol = lerp(sceneCol, _OutlineColor, isEdge);
                return finalCol;
            }
            ENDCG
        }
    }
    FallBack Off
}
