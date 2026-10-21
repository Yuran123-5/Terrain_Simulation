Shader "Custom/NoiseShader"
{
    Properties
    {
        _Scale      ("Scale", Float) = 50.0      // 越大越细碎(注意和 CPU 版含义相反)
        _Offset     ("Offset", Vector) = (0,0,0,0)
        _UsePerlin  ("Use Perlin (1) / Value (0)", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float  _Scale;
            float4 _Offset;
            float  _UsePerlin;

            // ---------- 哈希 ----------
            // 二维整数哈希 -> [0,1)
            float hash21(float2 p)
            {
                // 用 frac(sin(dot)) 是一种经典但精度较差的哈希
                // 这里用更稳的整数式(在 shader 里也能跑)
                uint h = (uint)(p.x * 73856093.0) ^ (uint)(p.y * 19349663.0);
                h = (h ^ 61u) ^ (h >> 16);
                h *= 9u;
                h = h ^ (h >> 4);
                h *= 0x27d4eb2du;
                h = h ^ (h >> 15);
                return float(h) / 4294967295.0;
            }

            // 二维哈希 -> 单位圆上的梯度向量
            float2 hash22(float2 p)
            {
                float h = hash21(p);
                float a = h * 6.2831853;      // 2π
                return float2(cos(a), sin(a));
            }

            // ---------- 缓和函数 ----------
            float fade(float t)
            {
                return t * t * t * (t * (t * 6.0 - 15.0) + 10.0);
            }

            // ---------- 双线性插值 ----------
            float lerpf(float a, float b, float t)
            {
                return a + t * (b - a);
            }

            // ---------- Value 噪声 ----------
            float valueNoise(float2 p)
            {
                float2 pi = floor(p);
                float2 pf = p - pi;

                float v00 = hash21(pi + float2(0,0));
                float v10 = hash21(pi + float2(1,0));
                float v01 = hash21(pi + float2(0,1));
                float v11 = hash21(pi + float2(1,1));

                float ux = fade(pf.x);
                float uy = fade(pf.y);

                float down = lerpf(v00, v10, ux);
                float up   = lerpf(v01, v11, ux);
                return lerpf(down, up, uy);
            }

            // ---------- Perlin 噪声 ----------
            float perlinNoise(float2 p)
            {
                float2 pi = floor(p);
                float2 pf = p - pi;

                float2 g00 = hash22(pi + float2(0,0));
                float2 g10 = hash22(pi + float2(1,0));
                float2 g01 = hash22(pi + float2(0,1));
                float2 g11 = hash22(pi + float2(1,1));

                float d00 = dot(g00, pf - float2(0,0));
                float d10 = dot(g10, pf - float2(1,0));
                float d01 = dot(g01, pf - float2(0,1));
                float d11 = dot(g11, pf - float2(1,1));

                float ux = fade(pf.x);
                float uy = fade(pf.y);

                float down = lerpf(d00, d10, ux);
                float up   = lerpf(d01, d11, ux);
                return lerpf(down, up, uy);
            }

            // ---------- 顶点着色器 ----------
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f    { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            // ---------- 片元着色器 ----------
            fixed4 frag(v2f i) : SV_Target
            {
                // uv 在 [0,1],乘 _Scale 控制频率
                // 注意:Shader 里 uv 是 0~1,和 CPU 版按像素索引不同
                float2 p = i.uv * _Scale + _Offset.xy;

                float n = _UsePerlin > 0.5 ? perlinNoise(p) : valueNoise(p);

                // 映射到 [0,1]
                float g = _UsePerlin > 0.5 ? saturate(n * 0.7 + 0.5) : n;

                return fixed4(g, g, g, 1);
            }
            ENDCG
        }
    }
}