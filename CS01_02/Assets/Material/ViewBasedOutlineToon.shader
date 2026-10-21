Shader "Custom/ViewBasedOutlineToon_Builtin"
	{
	    Properties
	    {
	        _BaseColor("基础颜色", Color) = (0.8,0.8,0.8,1)
	        _OutlineColor("描边颜色", Color) = (0,0,0,1)
	        _EdgePower("边缘锐度K", Range(1, 100)) = 20
	    }
	    SubShader
	    {
	        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
	        Pass
	        {
	            CGPROGRAM
	            #pragma vertex vert
	            #pragma fragment frag
	            #include "UnityCG.cginc"
	            struct appdata
	            {
	                float4 posOS : POSITION;
	                float3 normalOS : NORMAL;
	            };
	            struct v2f
	            {
	                float4 posHCS : SV_POSITION;
	                float3 normalWS : TEXCOORD0;
	                float3 viewDirWS : TEXCOORD1;
	            };
	            float4 _BaseColor;
	            float4 _OutlineColor;
	            float _EdgePower;
	            v2f vert(appdata i)
	            {
	                v2f o;
	                //将模型空间顶点坐标 → 裁剪空间（GPU最终用来屏幕定位的坐标）
	                o.posHCS = UnityObjectToClipPos(i.posOS);
	                //把顶点位置：模型空间 → 世界空间
	                float3 posWS = mul(unity_ObjectToWorld, i.posOS).xyz;
	                //模型法线：模型空间法线 → 世界空间法线
	                o.normalWS = UnityObjectToWorldNormal(i.normalOS);
	                //计算【世界空间视线方向】：从当前顶点指向相机
	                o.viewDirWS = normalize(UnityWorldSpaceViewDir(posWS));
	                return o;
	            }
	            fixed4 frag(v2f i):SV_Target
	            {
			        //对插值后的法线、视线向量再次归一化   
	                float3 normalWS = normalize(i.normalWS);
	                float3 viewDirWS = normalize(i.viewDirWS);
	                //法线和视线方向点积 NdotV
	                float NdotV = dot(normalWS, viewDirWS);
	                float edgeFactor = pow(NdotV, _EdgePower);
	                //根据edgeFactor混合描边色和物体基础色
	                fixed3 finalColor = lerp(_OutlineColor.rgb, _BaseColor.rgb, 
	                edgeFactor);
	                return fixed4(finalColor, 1);
	            }
	            ENDCG
	        }
	    }
	    FallBack "Diffuse"
	}