Shader "Custom/ShellOutline_Builtin"
{
    Properties
    {
	    _MainTex("物体贴图",2D)="white"{} 
        _BaseColor("物体基础色",Color)=(0.9,0.9,0.9,1)
        _OutlineColor("描边颜色",Color)=(0,0,0,1)
        _OutlineWidth("描边宽度",Range(0,0.02))=0.005
    }
    SubShader
    {
        Tags{"RenderType"="Opaque" "Queue"="Geometry"}

        // ========= Pass0：正常绘制物体本体 =========
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 posOS:POSITION;
                float2 uv : TEXCOORD0;
            };
            struct v2f
            {
                float4 posHCS:SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            float4 _BaseColor;
			sampler2D _MainTex;
			float4 _MainTex_ST;
			
            v2f vert(appdata i)
            {
                v2f o;
                o.posHCS=UnityObjectToClipPos(i.posOS);
                o.uv = TRANSFORM_TEX(i.uv, _MainTex);
                return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
	            // return tex2D(_MainTex,i.uv)
                return _BaseColor;//(如果直接返回颜色)
            }
            ENDCG
        }

        // ========= Pass1 Shell Method描边Pass：只渲染膨胀后的背面 Cull Front =========
        Pass
        {
            Cull Front       //剔除正面，只绘制背面三角面
            ZWrite Off       //关闭深度写入，避免深度冲突
            CGPROGRAM
            #pragma vertex vertOutline
            #pragma fragment fragOutline
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 posOS:POSITION;
                float3 normalOS:NORMAL;
            };
            struct v2fOutline
            {
                float4 posHCS:SV_POSITION;
            };

            float4 _OutlineColor;
            float _OutlineWidth;

            v2fOutline vertOutline(appdata i)
            {
                v2fOutline o;
                //【Shell Method核心：模型空间顶点沿法线向外膨胀】
                float3 expandedPosOS = i.posOS.xyz + normalize(i.normalOS)*_OutlineWidth;
                o.posHCS = UnityObjectToClipPos(float4(expandedPosOS,1.0));
                return o;
            }

            fixed4 fragOutline(v2fOutline i):SV_Target
            {
                return _OutlineColor; //描边纯色输出
            }
            ENDCG
        }
    }
    FallBack "Diffuse"
}