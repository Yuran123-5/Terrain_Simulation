using UnityEngine;

public static class Noise
{
    // 缓和函数(五次)
    public static float Fade(float t)
    {
        return t * t * t * (t * (t * 6f - 15f) + 10f);
    }

    // 线性插值
    public static float Lerp(float a, float b, float t)
    {
        return a + t * (b - a);
    }

    // 二维哈希:坐标 -> [0,1) 的随机标量(用于 Value 噪声)
    public static float Hash21(Vector2 p)
    {
        // 简单的整数哈希 + 归一化
        uint h = Hash2Int(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y));
        return h / 4294967295f; // 归一化到 [0,1]
    }

    // 二维哈希:坐标 -> 单位圆上的随机梯度向量(用于 Perlin)
    public static Vector2 Hash22(Vector2 p)
    {
        uint h = Hash2Int(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y));
        float angle = h / 4294967295f * Mathf.PI * 2f;
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
    }

    // 整数哈希(前面讨论过的 hash11 思路)
    static uint Hash2Int(int x, int y)
    {
        const uint BIT_NOISE1 = 0x85297A4D;
        const uint BIT_NOISE2 = 0x68E31DA4;
        const uint BIT_NOISE3 = 0x1B56C4E9;

        uint mangled = (uint)(x * 73856093 ^ y * 19349663); // 坐标先解相关
        mangled *= BIT_NOISE1;
        mangled ^= mangled >> 8;
        mangled += BIT_NOISE2;
        mangled ^= mangled << 8;
        mangled *= BIT_NOISE3;
        mangled ^= mangled >> 8;
        return mangled;
    }

    // 点乘
    static float Dot(Vector2 a, Vector2 b)
    {
        return a.x * b.x + a.y * b.y;
    }

    // 梯度点乘:顶点梯度 · 顶点到 p 的距离向量
    static float Grad(Vector2 vertex, Vector2 p)
    {
        Vector2 dist = p - vertex;
        return Dot(Hash22(vertex), dist);
    }

    // 双线性插值
    static float Interpolation(float ux, float uy, float[] v)
    {
        float down = Lerp(v[0], v[1], ux); // 下边 A->B
        float up = Lerp(v[2], v[3], ux); // 上边 C->D
        return Lerp(down, up, uy);
    }

    // 二维 Perlin 噪声,返回大约 [-1, 1]
    public static float PerlinNoise(Vector2 p)
    {
        Vector2 pi = new Vector2(Mathf.Floor(p.x), Mathf.Floor(p.y));

        Vector2[] vertex = {
            new Vector2(pi.x,     pi.y    ), // 左下
            new Vector2(pi.x + 1, pi.y    ), // 右下
            new Vector2(pi.x,     pi.y + 1), // 左上
            new Vector2(pi.x + 1, pi.y + 1)  // 右上
        };

        float[] v = {
            Grad(vertex[0], p),
            Grad(vertex[1], p),
            Grad(vertex[2], p),
            Grad(vertex[3], p)
        };

        float wx = Fade(p.x - pi.x);
        float wy = Fade(p.y - pi.y);

        return Interpolation(wx, wy, v); // 大致 [-0.7, 0.7],需要时再归一化
    }

    // 二维 Value 噪声,返回 [0, 1]
    public static float ValueNoise(Vector2 p)
    {
        Vector2 pi = new Vector2(Mathf.Floor(p.x), Mathf.Floor(p.y));

        Vector2[] vertex = {
            new Vector2(pi.x,     pi.y    ),
            new Vector2(pi.x + 1, pi.y    ),
            new Vector2(pi.x,     pi.y + 1),
            new Vector2(pi.x + 1, pi.y + 1)
        };

        float[] v = {
            Hash21(vertex[0]),
            Hash21(vertex[1]),
            Hash21(vertex[2]),
            Hash21(vertex[3])
        };

        float wx = Fade(p.x - pi.x);
        float wy = Fade(p.y - pi.y);

        return Interpolation(wx, wy, v);
    }
}