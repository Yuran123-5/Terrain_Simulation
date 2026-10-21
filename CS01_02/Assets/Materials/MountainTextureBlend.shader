Shader "Custom/MountainTextureBlend"
{
    Properties
    {
	    //地形纹理贴图
        [Header(Terrain Textures)]
        _GrassTex ("_GrassTex", 2D) = "white" {}
        _CliffTex ("_CliffTex", 2D) = "gray" {}
        _SnowTex  ("_SnowTex", 2D) = "white" {}
		//纹理偏移
        _GrassTiling ("_GrassTiling", Float) = 0.05
        _CliffTiling ("_CliffTiling", Float) = 0.08
        _SnowTiling  ("_SnowTiling", Float) = 0.03
		//纹理颜色
        _GrassColor ("_GrassColor", Color) = (0.55, 0.68, 0.35, 1)
        _CliffColor ("_CliffColor", Color) = (0.50, 0.48, 0.45, 1)
        _SnowColor  ("_SnowColor", Color) = (0.95, 0.96, 1.00, 1)
		//高度控制
        [Header(Height Bands)]
        _GrassMaxH   ("grassMaxH", Float) = 40
        _CliffStartH ("cliffStartH", Float) = 30
        _CliffMaxH   ("cliffMaxH", Float) = 60
        _SnowStartH  ("snowStartH", Float) = 50
		//是否使用高度图
        [Header(Heightmap From CSharp)]
        _HeightMap      ("_HeightMap", 2D) = "black" {}
        _HeightMapScale ("_HeightMapScale", Float) = 60
        _UseHeightMap   ("_UseHeightMap", Float) = 0

        [Header(Blend Noise)]
        _BlendNoiseTex      ("_BlendNoiseTex", 2D) = "gray" {}
        _BlendNoiseScale    ("_BlendNoiseScale", Float) = 0.02
        _BlendNoiseStrength ("_BlendNoiseStrength", Float) = 0
		//光线
        [Header(Lighting)]
        //金属度
        _Metallic   ("_Metallic", Range(0,1)) = 0
        //光滑度
        _Glossiness ("_Glossiness", Range(0,1)) = 0.1
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0
        #include "UnityStandardUtils.cginc"

        sampler2D _GrassTex, _CliffTex, _SnowTex;
        sampler2D _HeightMap, _BlendNoiseTex;

        float _GrassTiling, _CliffTiling, _SnowTiling;
        fixed4 _GrassColor, _CliffColor, _SnowColor;

        float _GrassMaxH, _CliffStartH, _CliffMaxH, _SnowStartH;

        float _HeightMapScale, _UseHeightMap;

        float _BlendNoiseScale, _BlendNoiseStrength;

        half _Metallic, _Glossiness;

        struct Input
        {
            float2 uv_HeightMap;
            float2 uv_BlendNoiseTex;
            float3 worldPos;
        };

        // ---------- PDF 中的 smoothstep ----------
        // t = saturate((x - minEdge) / (maxEdge - minEdge));
        // return t*t*(3 - 2*t);
        float SmoothStep01(float minEdge, float maxEdge, float x)
        {
            float t = saturate((x - minEdge) / max(maxEdge - minEdge, 1e-6));
            return t * t * (3.0 - 2.0 * t);
        }
        // ---------- PDF 的三段式权重 ----------
        float3 ComputeWeights(float terrainH)
        {
            // 参数填反也安全
            float gMin = min(_CliffStartH, _GrassMaxH);
            float gMax = max(_CliffStartH, _GrassMaxH);
            float cMin = min(_CliffStartH, _CliffMaxH);
            float cMax = max(_CliffStartH, _CliffMaxH);
            float sMin = min(_SnowStartH, _CliffMaxH);
            float sMax = max(_SnowStartH, _CliffMaxH);

            // 草地：低海拔为主，越过区间后平滑消失
            float w_grass = 1.0 - SmoothStep01(gMin, gMax, terrainH);

            // 岩石：cliffStartH 出现，到 cliffMaxH 被雪压下去
            float w_cliff = SmoothStep01(cMin, cMax, terrainH)
                          * (1.0 - SmoothStep01(sMin, sMax, terrainH));

            // 积雪：snowStartH 开始出现，cliffMaxH 满覆盖
            float w_snow  = SmoothStep01(sMin, sMax, terrainH);

            // 归一化，防止三权重和不为 1 导致亮度变化
            float totalW = max(w_grass + w_cliff + w_snow, 0.0001);
            return float3(w_grass, w_cliff, w_snow) / totalW;
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            // ---- 1. 地形高度 ----
            //    默认用世界坐标 Y；也可切到 C# 传进来的高度图
            //hTex是使用高度图传进来的值
            float hTex = tex2D(_HeightMap, IN.uv_HeightMap).r * _HeightMapScale;
            //_UseHeightMap=1,terrainH=hTex
            //_UseHeightMap=0,terrainH=IN.worldPos.y
            float terrainH = lerp(IN.worldPos.y, hTex, saturate(_UseHeightMap));

            // ---- 2. 用噪声打散水平过渡带 ----
            float n = tex2D(_BlendNoiseTex, IN.worldPos.xz * _BlendNoiseScale).r - 0.5;
            terrainH += n * _BlendNoiseStrength;

            // ---- 3. 三段权重 ----
            float3 w = ComputeWeights(terrainH);

            // ---- 4. 世界 XZ 采样三张地表贴图 ----
            float3 cGrass = tex2D(_GrassTex, IN.worldPos.xz * _GrassTiling).rgb * _GrassColor.rgb;
            float3 cCliff = tex2D(_CliffTex, IN.worldPos.xz * _CliffTiling).rgb * _CliffColor.rgb;
            float3 cSnow  = tex2D(_SnowTex,  IN.worldPos.xz * _SnowTiling ).rgb * _SnowColor.rgb;
            //加权混合
            float3 albedo = w.x * cGrass + w.y * cCliff + w.z * cSnow;
            
            o.Albedo     = albedo;
            o.Metallic   = _Metallic;
            o.Smoothness = _Glossiness * (1.0 - 0.6 * w.z);  // 积雪稍微哑光一点
            o.Alpha      = 1;
        }
        ENDCG
    }

    FallBack "Diffuse"
}