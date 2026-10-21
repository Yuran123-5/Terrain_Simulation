Shader "Custom/CelShading_OnlyShading"
{
    Properties
    {
        _BaseColor ("基础色", Color) = (0.8, 0.8, 0.8, 1)
        _ShadowColor ("阴影色", Color) = (0.3, 0.3, 0.35, 1)
        _ShadowThreshold ("阴影阈值", Range(0, 1)) = 0.45

        _UseRamp ("使用Ramp贴图", Range(0, 1)) = 0
        _RampTex ("Ramp贴图", 2D) = "white" {}
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "LightMode" = "ForwardBase"
        }

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            struct appdata
            {
                float4 pos : POSITION;
                float3 normal : NORMAL;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            float4 _BaseColor;
            float4 _ShadowColor;
            float _ShadowThreshold;
            float _UseRamp;
            sampler2D _RampTex;

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.pos);
                o.normalWS = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 N = normalize(i.normalWS);
                //_WorldSpaceLightPos0:内置主光源在世界的位置的变量
                //当世界为平行光时，存的就是平行光方向的向量
                float3 L = normalize(_WorldSpaceLightPos0.xyz);

                // 光照强度
                float NdotL = saturate(dot(N, L));

                // 只做着色：没有高光，没有描边
                float3 litColor;

                if (_UseRamp < 0.5)
                {
                    // 方案1：硬分段
                    float isLit = step(_ShadowThreshold, NdotL);
                    litColor = lerp(_ShadowColor.rgb, _BaseColor.rgb, isLit);
                }
                else
                {
                    // 方案2：Ramp贴图
                    float3 ramp = tex2D(_RampTex, float2(NdotL, 0.5)).rgb;
                    litColor = _BaseColor.rgb * ramp;
                }

                // 叠加光源颜色
                litColor *= _LightColor0.rgb;

                return fixed4(litColor, 1);
            }
            ENDCG
        }
    }

    FallBack "Diffuse"
}