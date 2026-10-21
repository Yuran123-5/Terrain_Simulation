using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TerrainUtils;

[RequireComponent(typeof(Terrain))]
public class PerlinTerrainGenerator : MonoBehaviour
{
    [SerializeField]
    public struct Water
    {
        public Water(float x, float y, float speed, float size, float sediment)
        {
            this.x = x;
            this.y = y;
            this.speed = speed;
            this.size = size;
            this.sediment = sediment;
        }
        public float x;
        public float y;
        public float speed;
        public float size;
        public float sediment;
    }
    [Header("地形尺寸")]
    public int terrainSize = 1024;      // 地形世界大小（宽/深）
    public int terrainHeight = 60;      // 地形最大高度（对应heightMultiplier）

    [Header("噪声参数")]
    public float scale = 120f;          // 噪声缩放，越大越平缓
    public float noiseZOffset = 3.14f;  // 3D噪声第三维偏移

    [Header("分形噪声（多层叠加）")]
    public int octaves = 4;
    public float persistence = 0.5f;
    public float lacunarity = 2.0f;

    [Header("模式选择")]
    public int mode = 0;
    public int heightMode = 0;

    [Header("实时动画")]
    public bool isUseTime = false;
    
    private Terrain terrain;
    private TerrainData terrainData;
    private int heightmapRes;

    [Header("水流侵蚀")]
    public int count = 1000;
    //public int dropCount = 100;
    public bool isUseErosion = false;
    public float k_capacity= 0.008f;
    public float k_erosion= 0.015f;
    public float gravity= 9.8f;
    public float k_friction= 0.85f;
    public float k_evap= 0.015f;
    public int maxStep = 32;

    [Header("材质")]
    public Material terrainMat;
    private Texture2D heightMapTex;

    private List<Water> waters=new List<Water>();

    private bool lastErosionState = false;
    private float[,] originalHeightMap; // 缓存未侵蚀的原始高度图
    private float[,] erosionHeightMap;
    void Start()
    {
        terrain = GetComponent<Terrain>();
        terrainData = terrain.terrainData;

        // 设置地形物理尺寸
        terrainData.heightmapResolution = 257; // 必须是2^n+1，如129/257/513
        terrainData.size = new Vector3(terrainSize, terrainHeight, terrainSize);

        heightmapRes = terrainData.heightmapResolution;

        GenerateNoiseTerrain();

        // 记录初始状态
        lastErosionState = isUseErosion;

        // 如果一开始就勾选了侵蚀，执行一次
        if (isUseErosion)
            ApplyErosionOnce();
    }

    void Update()
    {
        if (isUseTime)
        {
            noiseZOffset = Time.time;
            GenerateNoiseTerrain(); // 重新生成原始地形
            if (isUseErosion)
                ApplyErosionOnce();
        }

        if (isUseErosion != lastErosionState)
        {
            if (isUseErosion)
            {
                if (erosionHeightMap != null)
                {
                    terrainData.SetHeights(0, 0, erosionHeightMap);
                }
                else
                {
                    ApplyErosionOnce();
                }
            }
            else
            {
                RestoreOriginalTerrain();
            }
            lastErosionState = isUseErosion;
        }
        float[,] currentHeightMap = isUseErosion? erosionHeightMap : originalHeightMap;
        UpdateHeightTextureFromArray(currentHeightMap);
    }

    void GenerateNoiseTerrain()
    {
        waters.Clear();
        // 1. 创建高度图数组 [y, x] 对应 [行, 列]
        float[,] heightMap = new float[heightmapRes, heightmapRes];
        //float[,] heightRealMap = new float[heightmapRes, heightmapRes];
        // 2. 遍历每个高度图像素，计算柏林噪声
        for (int y = 0; y < heightmapRes; y++)
        {
            for (int x = 0; x < heightmapRes; x++)
            {
                // 把高度图坐标映射到世界坐标，再缩放
                float worldX = (float)x / heightmapRes * terrainSize;
                float worldZ = (float)y / heightmapRes * terrainSize;

                // 计算分形3D柏林噪声，输出 [-1, 1]
                float noiseValue = FractalPerlin3D(
                    worldX / scale,
                    worldZ / scale,
                    noiseZOffset
                );

                float height01;
                // 【关键】把 [-1, 1] 归一化到 Terrain 需要的 [0, 1]
                if (heightMode==0)
                    height01 = (noiseValue + 1f) * 0.5f;
                else 
                    height01 = noiseValue;

                    Water water = new Water(x, y, 1, 1, 0);
                waters.Add(water);
                // 写入高度图
                heightMap[y, x] = height01;
                //heightRealMap[y,x]=height01*terrainHeight;
            }
        }
        terrainData.SetHeights(0, 0, heightMap);
        originalHeightMap = (float[,])heightMap.Clone(); // 缓存原始地形
    }

    void ApplyErosionOnce()
    {
        // 获取当前地形高度图
        float[,] heightMap = terrainData.GetHeights(0, 0, heightmapRes, heightmapRes);

        // 每个格子一个水滴
        List<Water> waters = new List<Water>();
        for (int y = 0; y < heightmapRes; y++)
            for (int x = 0; x < heightmapRes; x++)
                waters.Add(new Water(x, y, 1, 1, 0));

        // 执行侵蚀迭代
        for (int i = 0; i < count; i++)
        {
            waters = erosion_terrain(waters, heightMap);
        }

        terrainData.SetHeights(0, 0, heightMap);
        erosionHeightMap = (float[,])heightMap.Clone(); // 缓存侵蚀后的地形
    }

    void RestoreOriginalTerrain()
    {
        if (originalHeightMap != null)
            terrainData.SetHeights(0, 0, originalHeightMap);
        else
            GenerateNoiseTerrain();
    }
    float FractalPerlin3D(float x, float y, float z)
    {
        float total = 0;
        float amplitude = 1;
        float frequency = 1;
        float maxValue = 0;

        for (int o = 0; o < octaves; o++)
        {
            float n = Perlin3D(x * frequency, y * frequency, z * frequency);
            if(mode==0)
                total += (1 - Mathf.Abs(n)) * amplitude;
            else if (mode==1)
                total += Mathf.Abs(n) * amplitude;
            else total += n * amplitude;
            maxValue += amplitude;
            amplitude *= persistence;
            frequency *= lacunarity;
        }
        return total / maxValue;
    }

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

    Vector2 gradOfHeight(float x, float y, float[,] heightmap)
    {
        Vector2 grad = new Vector2();
        int resY = heightmap.GetLength(0);
        int resX = heightmap.GetLength(1);
        int i = Mathf.FloorToInt(x);
        int j = Mathf.FloorToInt(y);
        i = Mathf.Clamp(i, 0, resX - 2);
        j = Mathf.Clamp(j, 0, resY - 2);
        float u = x - i;
        float v = y - j;

        float h00 = heightmap[j, i];
        float h10 = heightmap[j, i + 1];
        float h01 = heightmap[j + 1, i];
        float h11 = heightmap[j + 1, i + 1];

        grad.x = (1 - v) * (h10 - h00) + v*(h11 - h01);
        grad.y = ((1 - u) * (h01 - h00) + u * (h11 - h10));
        return grad;
    }

    float HeightAt(float x, float y, float[,] heightmap)
    {
        int resY = heightmap.GetLength(0);
        int resX = heightmap.GetLength(1);
        int i = Mathf.FloorToInt(x);
        int j = Mathf.FloorToInt(y);
        i = Mathf.Clamp(i, 0, resX - 2);
        j = Mathf.Clamp(j, 0, resY - 2);

        float u = x - i;
        float v = y - j;
        float h00 = heightmap[j, i];
        float h10 = heightmap[j, i + 1];
        float h01 = heightmap[j + 1, i];
        float h11 = heightmap[j + 1, i + 1];
        float h0=h00*(1-u)+h10*u;
        float h1=h01*(1-u)+h11*u;
        return h0*(1-v)+h1*v;
    }

    void heightChange(float x, float y, float[,] heightmap, float delta)
    {
        int resY = heightmap.GetLength(0);
        int resX = heightmap.GetLength(1);
        int i = Mathf.FloorToInt(x);
        int j = Mathf.FloorToInt(y);
        i = Mathf.Clamp(i, 0, resX - 2);
        j = Mathf.Clamp(j, 0, resY - 2);
        float u = x - i;
        float v = y - j;
        heightmap[j, i] += delta * (1 - u) * (1 - v);
        heightmap[j, i + 1] += delta * u * (1 - v);
        heightmap[j + 1, i] += delta * (1 - u) * v;
        heightmap[j + 1, i + 1] += delta * u * v;
    }

    Water Erosion(Water w, float[,] heightmap)
    {
        //for (int step = 0; step < maxStep; step++)
        //{
            float x = w.x;
            float y = w.y;
            Vector2 dir = -gradOfHeight(x, y, heightmap);
            float h_old = HeightAt(x, y, heightmap);
            if (dir.sqrMagnitude < 1e-12f)
            {
                w.size = 0;
                //break;
            }
            dir = dir.normalized;
            float nx = x + dir.x;
            float ny = y + dir.y;
            if (nx < 0 || nx >= heightmapRes - 1 || ny < 0 || ny >= heightmapRes - 1)
            {
                w.size = 0;
                //break;
            }
            float h_new = HeightAt(nx, ny, heightmap);
            float delta_h = (h_old - h_new) * terrainHeight;
            float speed = w.speed;
            float sediment = w.sediment;
            float size = w.size;
            float capacity = Mathf.Max(delta_h, 0) * k_capacity * speed * size;
            if (sediment < capacity)
            {
                float erosion_amount = k_erosion * (capacity - sediment);
                erosion_amount = Mathf.Min(erosion_amount, 1.2f);
                float sub_height = -erosion_amount / terrainHeight;
                heightChange(x, y, heightmap, sub_height);
                sediment += erosion_amount;
            }
            else
            {
                float deposit_amount = sediment - capacity;
                deposit_amount = Mathf.Min(deposit_amount, 1.2f);
                float add_height = deposit_amount / terrainHeight;
                heightChange(x, y, heightmap, add_height);
                sediment -= deposit_amount;
            }
            if (speed * speed + delta_h * 2 * gravity >= 0)
            {
                speed = Mathf.Sqrt(speed * speed + delta_h * 2 * gravity);
            }
            speed *= k_friction;
            size = size * (1 - k_evap);

            w.x = nx;
            w.y = ny;
            w.size = size;
            w.speed = speed;
            w.sediment = sediment;

            if (w.size < 1e-6f)
            {
                w.size = 0;
            //break;
        }
        //}
        return w;
    }

    List<Water> erosion_terrain(List<Water> ws, float[,] heightmap)
    {
        List<Water> buskets= new List<Water>();
        List<Water>[,] w_group = new List<Water>[heightmapRes, heightmapRes];
        for (int j = 0; j < heightmapRes; j++)
        {
            for (int i = 0; i < heightmapRes; i++)
            {
                w_group[j, i] = new List<Water>();
            }
        }
        for (int i = 0; i < ws.Count; i++)
        {
            Water w = ws[i];
            Water nw=Erosion(w,heightmap);
            if (nw.size < 1e-6f)
                continue;
            int iCell = Mathf.FloorToInt(nw.x);
            int jCell = Mathf.FloorToInt(nw.y);
            iCell = Mathf.Clamp(iCell, 0, heightmapRes-1);
            jCell = Mathf.Clamp(jCell, 0, heightmapRes-1);
            w_group[jCell, iCell].Add(nw);
        }
        for (int j = 0; j < heightmapRes; j++)
        {
            for (int i = 0; i < heightmapRes; i++)
            {
                w_group[j, i].Add(new Water(i, j, 1, 1, 0));
            }
        }
        for (int y = 0; y < heightmapRes; y++)
        {
            for (int x = 0; x < heightmapRes; x++)
            {
                List<Water> water_busket = w_group[y, x];
                if (water_busket.Count != 0)
                {
                    Water water=new Water(0,0,0,0,0);
                    foreach (var w in water_busket)
                    {
                        water.size += w.size;
                        water.sediment += w.sediment;
                        water.x += w.size * w.x;
                        water.y += w.size * w.y;
                        water.speed+= w.speed*w.size;
                    }
                    water.x /= water.size;
                    water.y /= water.size;
                    water.speed /= water.size;
                    buskets.Add(water);
                }
            }
        }
        //if (buskets.Count < ws.Count)
        //{
            //for (int i = 0; i < ws.Count - buskets.Count; i++)
            //{
            //    float x = Random.Range(0, heightmapRes - 1);
            //    float y = Random.Range(0, heightmapRes - 1);
            //    buskets.Add(new Water(x, y, 1, 1, 0));
            //}
        //}
        return buskets;
    }

    void UpdateHeightTextureFromArray(float[,] hMap)
    {
        int res = hMap.GetLength(0);
        // 创建浮点单通道纹理，高精度，适合高度图
        if (heightMapTex == null || heightMapTex.width != res)
        {
            heightMapTex = new Texture2D(res, res, TextureFormat.RFloat, false);
            heightMapTex.wrapMode = TextureWrapMode.Clamp;
            heightMapTex.filterMode = FilterMode.Bilinear; //双线性，和代码里双线性插值匹配
        }

        Color[] pix = new Color[res * res];
        int idx = 0;
        for (int y = 0; y < res; y++)
        {
            for (int x = 0; x < res; x++)
            {
                float h = hMap[y, x];
                pix[idx++] = new Color(h, 0, 0, 1);
            }
        }
        heightMapTex.SetPixels(pix);
        heightMapTex.Apply();
        if (terrainMat != null)
        {
            terrainMat.SetTexture("_HeightMap", heightMapTex);
            terrainMat.SetFloat("_HeightMapScale", terrainHeight);
        }
    }
}
