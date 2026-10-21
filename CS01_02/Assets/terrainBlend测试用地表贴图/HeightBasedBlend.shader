Shader "Unlit/NewUnlitShader"
{
    Properties
    {
        _SplatControlTex ("_SplatControlTex", 2D) = "white" {}

        _SandTex("_SandTex", 2D) = "white" {}

        _StoneTex("_StoneTex", 2D) = "white" {}
        _StoneNormal("_StoneNormal", 2D) = "bump" {}

        _SoilTex("_SoilTex", 2D) = "white" {}

        _BricTex("_BricTex", 2D) = "white" {}
        _BricNormal("_BricNormal", 2D) = "bump" {}

        _BlendWeight ("_BlendWeight", Range(0.001, 1.0)) = 0.3
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
            CGPROGRAM
            #pragma surface surf Standard fullforwardshadows
            #pragma target 3.0

            sampler2D _SplatControlTex;
            sampler2D _SandTex;
            sampler2D _StoneTex;
            sampler2D _StoneNormal;
            sampler2D _SoilTex;
            sampler2D _BricTex;
            sampler2D _BricNormal;

            half _BlendWeight;

            struct Input
            {
                float2 uv_SplatControlTex;
                float2 uv_SandTex;
                float2 uv_StoneTex;
                float2 uv_SoilTex;
                float2 uv_BricTex;
            };
            inline half4 blendTexWeight(half texA1,half texA2,half texA3,half texA4,half4 SplatControl)
            {
                half4 blend = half4(texA1,texA2,texA3,texA4)*SplatControl;
                half ma = max(blend.r,max(blend.g,max(blend.b,blend.a)));
                blend = max(blend-ma+_BlendWeight,0)*SplatControl;
                 half totalWeight = blend.r + blend.g + blend.b + blend.a;
                return blend / max(totalWeight, 0.0001); 
            } 
            void surf(Input IN, inout SurfaceOutputStandard o)
            {
                float4 control = tex2D(_SplatControlTex, IN.uv_SplatControlTex);

                float4 sandTex = tex2D(_SandTex, IN.uv_SandTex);
                half3 sandNormal = half3(0, 0, 1);

                float4 stoneTex = tex2D(_StoneTex, IN.uv_StoneTex);
                half3 stoneNormal = UnpackNormal(tex2D(_StoneNormal, IN.uv_StoneTex));

                float4 soilTex = tex2D(_SoilTex, IN.uv_SoilTex);
                half3 soilNormal = half3(0, 0, 1); 

                float4 bricTex = tex2D(_BricTex, IN.uv_BricTex);
                half3 bricNormal = UnpackNormal(tex2D(_BricNormal, IN.uv_BricTex));

                half4 blend = blendTexWeight(sandTex.a,stoneTex.a,soilTex.a,bricTex.a,control);
                o.Albedo = sandTex.rgb * blend.r +
                           stoneTex.rgb * blend.g +
                           soilTex.rgb * blend.a +
                           bricTex.rgb * blend.b;

                half3 finalNormal = sandNormal * blend.r +
                                    stoneNormal * blend.g +
                                    soilNormal * blend.a +
                                    bricNormal * blend.b;
                o.Normal = normalize(finalNormal);

                half sandSmooth = 0.1;
                half stoneSmooth = 0.8;
                half soilSmooth = 0.2;
                half bricSmooth = 0.6;
                
                o.Smoothness = sandSmooth * blend.r + 
                               stoneSmooth * blend.g + 
                               soilSmooth * blend.b + 
                               bricSmooth * blend.a;
                               
                o.Metallic = 0; 
                o.Alpha = 1;
            }
            ENDCG
    }
}
