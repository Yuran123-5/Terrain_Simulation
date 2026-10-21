Shader "Custom/CelShading_StylizedSpecular"
{
    Properties
    {
        _BaseColor ("基础色", Color) = (0.8,0.8,0.8,1)
        _ShadowColor ("阴影色", Color) = (0.3,0.3,0.35,1)
        _ShadowThreshold ("明暗阈值", Range(0,1)) = 0.45

        _MySpecColor ("高光颜色", Color) = (1,1,1,1)
        _SpecPower ("高光光泽幂次", Range(1,128)) = 32
        _SpecThresh ("高光阈值", Range(0,1)) = 0.7
        _SpecSmooth ("高光边界软化", Range(0,0.2)) = 0.02
    }
    SubShader
    {
        Tags
        {
            "RenderType"="Opaque"
            "Queue"="Geometry"
            "LightMode"="ForwardBase"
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
                float3 posWS : TEXCOORD1;
            };

            float4 _BaseColor;
            float4 _ShadowColor;
            float _ShadowThreshold;
            float4 _MySpecColor;
            float _SpecPower;
            float _SpecThresh;
            float _SpecSmooth;

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.pos);
                o.posWS = mul(unity_ObjectToWorld, v.pos).xyz;
                o.normalWS = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 N = normalize(i.normalWS);
                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float3 V = normalize(_WorldSpaceCameraPos - i.posWS);
                float3 H = normalize(L + V); //半角向量

                //===== Cel漫反射（无高光时的着色）=====
                float NdotL = saturate(dot(N, L));
                float isLit = step(_ShadowThreshold, NdotL);
                float3 diffuse = lerp(_ShadowColor.rgb, _BaseColor.rgb, isLit);
                diffuse *= _LightColor0.rgb;

                //===== 风格化高光核心 =====
                float specRaw = pow(saturate(dot(N, H)), _SpecPower);
                //smoothstep 带软化边缘的风格化高光
                float specMask = smoothstep(_SpecThresh - _SpecSmooth, _SpecThresh, specRaw);
                float3 specular = _SpecColor.rgb * specMask * _LightColor0.rgb;

                //叠加高光
                float3 finalCol = diffuse + specular;
                return fixed4(finalCol,1);
            }
            ENDCG
        }
    }
    FallBack "Diffuse"
}
