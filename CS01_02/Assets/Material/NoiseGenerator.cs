using UnityEngine;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class Perlin3DTerrainPlane : MonoBehaviour
{
    [Header("网格设置")]
    public int gridSize = 128;       // 网格顶点数量
    public float tileSize = 1f;      // 每个格子大小
    [Header("噪声参数")]
    public float scale = 20f;        // 噪声缩放，越小地形起伏越平缓
    public float heightMultiplier = 8f; // 最大高度
    public float noiseZOffset = 3.14f; // 3D噪声第三个维度，相当于扰动种子
    [Header("分形噪声（多层叠加）")]
    public int octaves = 4;
    public float persistence = 0.5f;
    public float lacunarity = 2.0f;
    [Header("高度平原波动设置")]
    public float MaxHeight = 20f;
    public float MinHeight = 1f;
    public bool isUseTime = false;
    private Mesh mesh;
    private Vector3[] vertices;

    void Start()
    {
        GenerateMesh();
    }
    private void Update()
    {
        float lastNoise = noiseZOffset;
        if (isUseTime)
        { 
            noiseZOffset = Time.time;
            lastNoise = noiseZOffset;
            GenerateMesh();
        }
        else noiseZOffset = lastNoise ;
       
    }
    void GenerateMesh()
    {
        GetComponent<MeshFilter>().mesh = mesh = new Mesh();
        mesh.name = "PerlinTerrain";

        // 1. 创建顶点数组
        vertices = new Vector3[(gridSize + 1) * (gridSize + 1)];
        int[] triangles = new int[gridSize * gridSize * 6];

        int vertIndex = 0;
        for (int y = 0; y <= gridSize; y++)
        {
            for (int x = 0; x <= gridSize; x++)
            {
                // 世界坐标
                float worldX = x * tileSize;
                float worldY = y * tileSize;

                // =========核心：3D柏林噪声采样=========
                // 3D噪声输入 (x/scale , y/scale , z偏移)
                float noiseValue = FractalPerlin3D(
                    worldX / scale,
                    worldY / scale,
                    noiseZOffset
                );

                // 将噪声 [-1,1] →映射高度
                float height = noiseValue * heightMultiplier;
                if (height < MinHeight)
                {
                    height *= 0.5f;
                    height=Mathf.Max( height, MinHeight );
                }
                vertices[vertIndex] = new Vector3(worldX, height, worldY);
                vertIndex++;
            }
        }

        // 构建三角面
        int triIndex = 0;
        for (int y = 0; y < gridSize; y++)
        {
            for (int x = 0; x < gridSize; x++)
            {
                int v0 = y * (gridSize + 1) + x;
                int v1 = v0 + 1;
                int v2 = v0 + gridSize + 1;
                int v3 = v2 + 1;

                triangles[triIndex++] = v0;
                triangles[triIndex++] = v2;
                triangles[triIndex++] = v1;

                triangles[triIndex++] = v1;
                triangles[triIndex++] = v2;
                triangles[triIndex++] = v3;
            }
        }

        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals(); // 必须，光照、阴影正确
        mesh.RecalculateBounds();
    }

    /// <summary>
    /// 分形3DPerlin噪声，多层叠加
    /// </summary>
    float FractalPerlin3D(float x, float y, float z)
    {
        float total = 0;
        float amplitude = 1;
        float frequency = 1;
        float maxValue = 0;

        for (int o = 0; o < octaves; o++)
        {
            // Unity内置Mathf.PerlinNoise是2D！！
            // 这里调用我们自己实现的3D Perlin
            float n = Perlin3D(x * frequency, y * frequency, z * frequency);
            total += n * amplitude;

            maxValue += amplitude;
            amplitude *= persistence;
            frequency *= lacunarity;
        }
        return total / maxValue;
    }

    //===================== 3D Perlin噪声实现 =====================
    private int[] perm = {
        151,160,137,91,90,15,131,13,201,95,96,53,194,233,7,225,140,36,103,30,69,142,8,99,37,240,21,10,23,
        190, 61,48,174,120,236,169,239,86,148,112,163,17,177,131,178,189,56,115,2,87,26,156,170,137,34,61,
        93,52,217,226,250,124,123,5,202,38,147,118,126,255,82,85,212,209,106,63,44,230,171,8,107,132,
        198,23,187,93,106,152,62,53,211,247,121,234,7,18,187,108,79,183,131,213,119,248,152,2,44,154,163,
        70,221,153,101,155,167,43,172,9,127,133,158,42,22,153,109,33,57,242,211,250,127,238,139,215,
        178,11,139,13,172,62,183,239,49,213,117,17,187,89,153,149,52,152,230,126,219,53,44,174,163,
        8,107,60,61,35,121,52,247,120,134,187,235,249,9,97,211,250,221,113,230,233,178,18,131,247,
        235,89,198,253,147,122,234,5,133,121,170,251,57,120,152,124,108,147,46,177,5,63,51,102,248,
        207,126,255,239,233,230,242,248,134,128,102,38,39,17,188,107,111,41,42,65,64,127,128,122,
        62,83,227,229,153,241,52,107,43,78,23,111,199,106,251,141,70,73,174,233,134,142,193,178,138,
        191,25,237,80,168,108,184,178,116,77,26,243,139,141,165,144,169,112,131,229,97,23,53,102,
        242,193,60,178,63,223,113,121,168,165,104,103,181,227,60,175,212,190,106,197,185,131,
        151,160,137,91,90,15,131,13,201,95,96,53,194,233,7,225,140,36,103,30,69,142,8,99,37,240,21,10,23,
        190, 61,48,174,120,236,169,239,86,148,112,163,17,177,131,178,189,56,115,2,87,26,156,170,137,34,61,
        93,52,217,226,250,124,123,5,202,38,147,118,126,255,82,85,212,209,106,63,44,230,171,8,107,132,
        198,23,187,93,106,152,62,53,211,247,121,234,7,18,187,108,79,183,131,213,119,248,152,2,44,154,163,
        70,221,153,101,155,167,43,172,9,127,133,158,42,22,153,109,33,57,242,211,250,127,238,139,215,
        178,11,139,13,172,62,183,239,49,213,117,17,187,89,153,149,52,152,230,126,219,53,44,174,163,
        8,107,60,61,35,121,52,247,120,134,187,235,249,9,97,211,250,221,113,230,233,178,18,131,247,
        235,89,198,253,147,122,234,5,133,121,170,251,57,120,152,124,108,147,46,177,5,63,51,102,248,
        207,126,255,239,233,230,242,248,134,128,102,38,39,17,188,107,111,41,42,65,64,127,128,122,
        62,83,227,229,153,241,52,107,43,78,23,111,199,106,251,141,70,73,174,233,134,142,193,178,138,
        191,25,237,80,168,108,184,178,116,77,26,243,139,141,165,144,169,112,131,229,97,23,53,102,
        242,193,60,178,63,223,113,121,168,165,104,103,181,227,60,175,212,190,106,197,185,131
    };

    float Fade(float t) => t * t * t * (t * (t * 6 - 15) + 10);

    float Lerp(float a, float b, float t) => a + t * (b - a);

    float Grad(int hash, float x, float y, float z)
    {
        int h = hash & 15;
        float u = h < 8 ? x : y;
        float v = h < 4 ? y : h == 12 || h == 14 ? x : z;
        return ((h & 1) == 0 ? u : -u) + ((h & 2) == 0 ? v : -v);
    }

    /// <summary>标准3D Perlin噪声，返回值范围 [-1 ~ 1]</summary>
    float Perlin3D(float x, float y, float z)
    {
        int X = Mathf.FloorToInt(x) & 255;
        int Y = Mathf.FloorToInt(y) & 255;
        int Z = Mathf.FloorToInt(z) & 255;

        x -= Mathf.Floor(x);
        y -= Mathf.Floor(y);
        z -= Mathf.Floor(z);

        float u = Fade(x);
        float v = Fade(y);
        float w = Fade(z);

        int A = perm[X] + Y;
        int AA = perm[A] + Z;
        int AB = perm[A + 1] + Z;
        int B = perm[X + 1] + Y;
        int BA = perm[B] + Z;
        int BB = perm[B + 1] + Z;

        float x1 = Lerp(Grad(perm[AA], x, y, z), Grad(perm[BA], x - 1, y, z), u);
        float x2 = Lerp(Grad(perm[AB], x, y - 1, z), Grad(perm[BB], x - 1, y - 1, z), u);
        float y1 = Lerp(x1, x2, v);

        float x3 = Lerp(Grad(perm[AA + 1], x, y, z - 1), Grad(perm[BA + 1], x - 1, y, z - 1), u);
        float x4 = Lerp(Grad(perm[AB + 1], x, y - 1, z - 1), Grad(perm[BB + 1], x - 1, y - 1, z - 1), u);
        float y2 = Lerp(x3, x4, v);

        return Lerp(y1, y2, w);
    }
}
