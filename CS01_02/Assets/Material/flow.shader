Shader "Unlit/flow"
{
    Properties
    {
        _MainTex ("Base (RGB)", 2D) = "white" {}
        _MainTint("Diffuse Tint",Color)=(1,1,1,1)
        _ScrollXSpeed("X Scroll Speed",Range(0,10))=2
        _ScrollYSpeed("Y Scroll Speed",Range(0,10))=2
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
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float2 uv : TEXCOORD0;
                UNITY_FOG_COORDS(1)
                float4 vertex : SV_POSITION;
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _MainTint;
            fixed _ScrollXSpeed;
            fixed _ScrollYSpeed;

            v2f vert (appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                UNITY_TRANSFER_FOG(o,o.vertex);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed xScrollValue = _ScrollXSpeed * _Time.y;
                fixed yScrollValue = _ScrollYSpeed * _Time.y;
                fixed2 scrolledUV = i.uv + fixed2(xScrollValue, yScrollValue);

                fixed4 col = tex2D(_MainTex, scrolledUV) * _MainTint;
                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }
    }
    FallBack "Unlit"
}
