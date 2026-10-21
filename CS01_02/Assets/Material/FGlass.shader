Shader "16.5/Glass"
{
	Properties
	{
		//_MainTex ("MainTex", 2D) = "white" {}					//玻璃默认贴图
		_BumpMap("NormalMap", 2D) = "bump" {}					//玻璃的法线贴图
		_Cubemap("Environment Cubemap",Cube) = "_Skybox" {}		//环境反射纹理
		_Distortion("Distortion",Range(0,2)) = 1				//控制折射时图像的扭曲程度
		_RefractAmount("RefractAmount", Range(0.0,1.0)) = 1.0	//反射和折射的平衡值
	}
	SubShader
	{
		Tags { "RenderType" = "Opaque" "Queue" = "Transparent"}
		GrabPass{"_RefractionTex"}		//通过GrabPass定义一个屏幕抓取的图像

		LOD 100

		Pass
		{
			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			// make fog work
			#pragma multi_compile_fog

			#include "UnityCG.cginc"

			sampler2D _RefractionTex;
			sampler2D _BumpMap;
			samplerCUBE _Cubemap;
			float _Distortion;
			float _RefractAmount;


            struct VertexInput
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
				float3 normal : NORMAL;
				float4 tangent : TANGENT;
            };

            struct VertexOutput
            {
                float2 uv : TEXCOORD0;
                float4 pos : SV_POSITION;
				float4 posWS :TEXCOOND5;
				float4 scrPos: TEXCOORD1;

				float3 nDirWS :TEXCOORD2;	//输出世界法线结构
				float3 tDirWS :TEXCOORD3;	//输出世界切线结构
				float3 bDirWS :TEXCOORD4;	//输出世界副切线结构
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
			half4 _Color;

			VertexOutput vert (VertexInput v)
            {
				VertexOutput o = (VertexOutput)0;
                o.pos = UnityObjectToClipPos(v.vertex);
				o.posWS = mul(unity_ObjectToWorld, v.normal);
				o.scrPos = ComputeGrabScreenPos(o.pos);
				o.nDirWS = UnityObjectToWorldNormal(v.normal);	//变换法线信息，将模型法线信息转化为世界法线信息
				o.tDirWS = normalize(mul(unity_ObjectToWorld, float4(v.tangent.xyz, 0.0)).xyz);    // 世界空间切线信息
				o.bDirWS = normalize(cross(o.nDirWS, o.tDirWS) * v.tangent.w);   // 世界空间切线信息
                o.uv = v.uv;
                return o;
            }

            fixed4 frag (VertexOutput i) : SV_Target
            {
				float3 nDirTS = UnpackNormal(tex2D(_BumpMap,i.uv));//切线空间下的normal贴图
				float3x3 TBN = float3x3(i.tDirWS, i.bDirWS, i.nDirWS);
				float3 nDirWS = normalize(mul(nDirTS, TBN));
				float2 offset = nDirTS.xy*_Distortion;
				i.scrPos.xy += offset;
				fixed4 RefractionCol = tex2D(_RefractionTex, i.scrPos.xy / i.scrPos.w);

				float3 vDirWS = normalize(_WorldSpaceCameraPos.xyz - i.posWS);
				float3 vrDirWS = -reflect(-vDirWS, nDirWS);
				float3 CubemapCol = texCUBE(_Cubemap, vrDirWS);

				float3 finalCol = lerp(RefractionCol, CubemapCol, _RefractAmount);
                return fixed4(finalCol,1.0);
            }
            ENDCG
        }
    }
}