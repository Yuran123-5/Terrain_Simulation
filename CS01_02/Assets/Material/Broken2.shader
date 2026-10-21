Shader "Unlit/Broken2"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _BreakTime("BreakTime", Float) = 0
        _ExplosionCenter("ExplosionCenter", Vector) = (0,0,0,0)
        _Gravity("Gravity", Float) = 9.8
        _ExplosionForce("ExplosionForce", Float) = 8
        _LifeTime("LifeTime", Float) = 2.5
        _RotationSpeed("RotationSpeed", Float) = 2
        _ScaleDecay("ScaleDecay", Float) = 0.5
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
            #pragma geometry geom
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2g
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct g2f
            {
                float2 uv : TEXCOORD0;
                float4 pos : SV_POSITION;
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;

            float _BreakTime;
            float3 _ExplosionCenter;
            float _Gravity;
            float _ExplosionForce;
            float _LifeTime;
            float _RotationSpeed;
            float _ScaleDecay;

            v2g vert(appdata v)
            {
                v2g o;
                o.vertex = v.vertex;
                o.uv = TRANSFORM_TEX(v.uv , _MainTex);
                return o;
            }

            // 旋转函数：绕法线旋转顶点
            float3 RotateAroundNormal(float3 pos, float3 normal, float rad)
            {
                float3 binormal = normalize(cross(normal, float3(1,0,0)));
                float3 tangent = cross(binormal, normal);
                float c = cos(rad);
                float s = sin(rad);
                float3x3 rotMat = float3x3(
                    c + (1-c)*normal.x*normal.x,
                    (1-c)*normal.x*normal.y - s*normal.z,
                    (1-c)*normal.x*normal.z + s*normal.y,

                    (1-c)*normal.y*normal.x + s*normal.z,
                    c + (1-c)*normal.y*normal.y,
                    (1-c)*normal.y*normal.z - s*normal.x,

                    (1-c)*normal.z*normal.x - s*normal.y,
                    (1-c)*normal.z*normal.y + s*normal.x,
                    c + (1-c)*normal.z*normal.z
                );
                return mul(rotMat, pos);
            }

            [maxvertexcount(3)]
            void geom(triangle v2g IN[3], inout TriangleStream<g2f> triStream)
            {
                // 面片中心
                float3 v0 = IN[0].vertex.xyz;
                float3 v1 = IN[1].vertex.xyz;
                float3 v2 = IN[2].vertex.xyz;
                float3 faceCenter = (v0 + v1 + v2)/3.0;

                // 面片法线
                float3 edge1 = v1 - v0;
                float3 edge2 = v2 - v0;
                float3 normal = normalize(cross(edge1, edge2));

                float timePass = _BreakTime > 0 ? (_Time.y - _BreakTime) : 0;
                // 超过生命周期直接不输出面片
                if(timePass > _LifeTime) return;

                // 碎片初速度：从爆炸中心指向面片中心
                float3 dir = normalize(faceCenter - _ExplosionCenter);
                float3 velocity = dir * _ExplosionForce;
                // 重力 Y向下
                velocity.y -= _Gravity * timePass;

                float3 offset = velocity * timePass;
                float rotRad = _RotationSpeed * timePass;
                float scale = 1.0 - _ScaleDecay * timePass / _LifeTime;
                scale = max(scale, 0);

                g2f o;
                // 遍历三角3个顶点，分别变换
                for(int i=0; i<3; i++)
                {
                    float3 localPos = IN[i].vertex.xyz - faceCenter;
                    localPos = RotateAroundNormal(localPos, normal, rotRad);
                    localPos *= scale;
                    float3 newPos = faceCenter + localPos + offset;

                    o.pos = UnityObjectToClipPos(float4(newPos,1));
                    o.uv = IN[i].uv;
                    triStream.Append(o);
                }
                triStream.RestartStrip();
            }

            fixed4 frag (g2f i) : SV_Target
            {
                fixed4 col = tex2D(_MainTex, i.uv);
                return col;
            }
            ENDCG
        }
    }
}
