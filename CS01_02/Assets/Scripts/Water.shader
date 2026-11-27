Shader "Unlit/Water"
{
    Properties
    {
        [Header(Water Surface)]
        _MainTex("Water Surface Texture", 2D) = "white" {}
        _MainTexStrength("Surface Texture Strength", Range(0, 1)) = 1
        _MainTexSpeed("Surface Flow Speed", Vector) = (0.008, 0.004, 0, 0)
        _MainTexDistortion("Surface Normal Distortion", Range(0, 0.1)) = 0.008

        [Header(Wave Normals)]
        _NormalMap("NormalMap", 2D) = "bump" {}
        _NormalStrength("Normal Strength", Float) = 5.0
        _WorldSize("World Size (XZ)", Vector) = (1024, 1024, 0, 0)
        _TerrainOrigin("Terrain Origin (XYZ)", Vector) = (0, 0, 0, 0)

        [Header(Water Color)]
        _Color("Base Color", Color) = (0.05, 0.2, 0.35, 1)
        _FresnelColor("Fresnel Color", Color) = (0.7, 0.85, 1.0, 1)
        _F0("F0 (Water = 0.02)", Range(0, 0.2)) = 0.02
        _FresnelPower("Fresnel Power", Range(1, 8)) = 5.0

        [Header(Blending Edge)]
        _EdgeTex("Edge Gradient", 2D) = "white" {}
        _WaterOpacity("Water Opacity", Range(0, 1)) = 1.0

        [Header(Foam)]
        _FoamTex("Foam Texture", 2D) = "black" {}
        _FoamColor("Foam Color", Color) = (0.9, 0.97, 1.0, 1)
        _FoamStrength("Foam Opacity", Range(0, 1)) = 0.55
        _FoamTiling("Foam Tiling", Range(0.1, 16)) = 4
        _FoamSpeedA("Foam Flow A", Vector) = (0.018, 0.010, 0, 0)
        _FoamSpeedB("Foam Flow B", Vector) = (-0.012, 0.016, 0, 0)
        _FoamThreshold("Foam Threshold", Range(0, 1)) = 0.52
        _FoamSoftness("Foam Edge Softness", Range(0.001, 0.5)) = 0.16
        _FoamDistortion("Foam Normal Distortion", Range(0, 0.1)) = 0.018
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" }
        LOD 100
        Cull Off

        Pass
        {
            // 与 CS02/Blending 相同的预乘 Alpha 混合。
            ZWrite Off
            Blend One OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            float _MainTexStrength;
            float4 _MainTexSpeed;
            float _MainTexDistortion;

            sampler2D _NormalMap;
            float _NormalStrength;
            float4 _WorldSize;
            float4 _TerrainOrigin;

            float4 _Color;
            float4 _FresnelColor;
            float _F0;
            float _FresnelPower;

            sampler2D _EdgeTex;
            float4 _EdgeTex_ST;
            float _WaterOpacity;

            sampler2D _FoamTex;
            float4 _FoamTex_ST;
            float4 _FoamColor;
            float _FoamStrength;
            float _FoamTiling;
            float4 _FoamSpeedA;
            float4 _FoamSpeedB;
            float _FoamThreshold;
            float _FoamSoftness;
            float _FoamDistortion;

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 worldPos : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // 与 Water.cs 写入的高度图使用同一套世界空间映射。
                float2 worldUV =
                    (i.worldPos.xz - _TerrainOrigin.xz) /
                    max(_WorldSize.xy, float2(0.0001, 0.0001));

                // 解码 FFT 法线；当前水面近似朝上，因此直接在世界空间扰动。
                float3 packedN = tex2D(_NormalMap, worldUV).rgb;
                float3 N = packedN * 2.0 - 1.0;
                N.xz *= _NormalStrength;
                N = normalize(N);

                // 主纹理使用世界空间 UV，不依赖 Terrain 网格 UV。
                // 材质的 Tiling/Offset 仍由 _MainTex_ST 控制。
                float2 surfaceUV =
                    TRANSFORM_TEX(worldUV, _MainTex) +
                    _Time.y * _MainTexSpeed.xy +
                    N.xz * _MainTexDistortion;
                float3 surfaceTex = tex2D(_MainTex, surfaceUV).rgb;

                // 主纹理提供水纹细节，_Color 继续控制整体水色。
                float3 tint = _Color.rgb * 1.5 + 0.25;
                float3 texturedWater = surfaceTex * tint;
                float3 baseWaterColor = lerp(
                    _Color.rgb, texturedWater, _MainTexStrength);

                float3 V = normalize(_WorldSpaceCameraPos - i.worldPos);
                float cosTheta = saturate(dot(N, V));
                float fresnel =
                    _F0 + (1.0 - _F0) *
                    pow(1.0 - cosTheta, _FresnelPower);
                float3 waterColor = lerp(
                    baseWaterColor, _FresnelColor.rgb, fresnel);

                // 两层泡沫以不同速度、方向和尺度滚动，再用相乘制造破碎边缘。
                // 相乘会扩大纹理中的灰色孔隙，泡沫不会变成一整片纯白。
                float2 foamUV =
                    TRANSFORM_TEX(worldUV, _FoamTex) * _FoamTiling +
                    N.xz * _FoamDistortion;
                float foamA =
                    tex2D(_FoamTex, foamUV + _Time.y * _FoamSpeedA.xy).r;
                float foamB =
                    tex2D(_FoamTex, foamUV * 1.37 +
                          _Time.y * _FoamSpeedB.xy).r;
                float foamNoise = foamA * foamB;
                float foamMask = smoothstep(
                    _FoamThreshold - _FoamSoftness,
                    _FoamThreshold + _FoamSoftness,
                    foamNoise);

                // 泡沫位于菲涅尔反射之上，避免它被水面边缘色吃掉。
                float3 finalColor = lerp(
                    waterColor, _FoamColor.rgb,
                    foamMask * _FoamStrength);

                // 与 CS02/Blending 一致：灰度渐变直接作为 Alpha。
                // 最后把 RGB 乘以 Alpha，配合 One OneMinusSrcAlpha 预乘混合。
                float edgeMask =
                    tex2D(
                        _EdgeTex,
                        TRANSFORM_TEX(worldUV, _EdgeTex)).r;
                float alpha =
                    saturate(edgeMask * _WaterOpacity);
                return fixed4(finalColor * alpha, alpha);
            }
            ENDCG
        }
    }
}
