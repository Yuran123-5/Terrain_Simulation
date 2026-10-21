Shader "Custom/ZBiasOutline_Builtin"
{
    Properties
    {
        _MainTex ("贴图", 2D) = "white" {}
        _BaseColor("基础颜色", Color) = (1,1,1,1)
        _OutlineColor("描边颜色", Color) = (0,0,0,1)
        _BiasUnits("深度偏移Units", Range(-10,0)) = -2
        _BiasFactor("深度偏移Factor", Range(-2,2)) = -1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry"}

        // Pass1：渲染物体本体，正常绘制正面
        Pass
        {
            Cull Back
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
            float4 _BaseColor;

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.pos);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                // 直接输出贴图原色，无额外BaseColor
                // return tex2D(_MainTex, i.uv);
                return _BaseColor;
            }
            ENDCG
        }

        // Pass2：Z-Bias描边通道，顶点不膨胀！只修改深度偏移
        Pass
        {
            Cull Front          // 剔除正面，只渲染背面
            Offset [_BiasFactor], [_BiasUnits] // 核心：深度偏移指令
            CGPROGRAM
            #pragma vertex vertOutline
            #pragma fragment fragOutline
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 pos : POSITION;
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
            };

            float4 _OutlineColor;

            v2f vertOutline(appdata v)
            {
                v2f o;
                // ========= 重点：顶点完全不做任何膨胀位移！=========
                o.pos = UnityObjectToClipPos(v.pos);
                return o;
            }
            fixed4 fragOutline(v2f i) : SV_Target
            {
                return _OutlineColor;
            }
            ENDCG
        }
    }
    FallBack "Diffuse"
}