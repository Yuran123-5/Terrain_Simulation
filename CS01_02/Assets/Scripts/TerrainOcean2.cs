using UnityEngine;

public class TerrainOcean2 : MonoBehaviour
{
    public Terrain terrain;

    [Header("ComputeShader")]
    public ComputeShader IFFTCS;
    public ComputeShader PHILLIPSCS;
    public ComputeShader TTOBCS;

    [Header("FFT 分辨率（必须是2的幂，256/512）")]
    public int N = 256;

    [Header("海洋物理参数")]
    public float oceanSize = 256f;
    public float windSpeed = 8f;
    public Vector2 windDir = new Vector2(1, 0);
    public float waveHeightScale = 2f;  // 海浪振幅缩放，控制浪高低
    public float waveBaseOffset = 1f;   // 偏移，把负数高度抬到0以上，适配terrain[0,1]

    // 资源
    private RenderTexture resultRT;
    private RenderTexture terrainHeightRT;
    private ComputeBuffer fftBuf;
    private RenderTexture h0RT;

    // Phillips kernel
    private int kPhillipsStart;
    private int kPhillips;
    private int kShiftPhase;

    // Texture <-> Buffer
    private int kTexToBuf;
    private int kBufToTex;

    // IFFT kernel
    private int kBitRevRow;
    private int kButterflyRow;
    private int kBitRevCol;
    private int kButterflyCol;
    private int kNormalize;

    void Start()
    {
        // 1. 创建RenderTexture
        resultRT = new RenderTexture(N, N, 0, RenderTextureFormat.RGFloat);
        resultRT.enableRandomWrite = true;
        resultRT.Create();

        terrainHeightRT = new RenderTexture(N, N, 0, RenderTextureFormat.RGFloat);
        terrainHeightRT.enableRandomWrite = true;
        terrainHeightRT.Create();

        h0RT = new RenderTexture(N, N, 0, RenderTextureFormat.RGFloat);
        h0RT.enableRandomWrite = true;
        h0RT.Create();

        // 2. FFT buffer float2 (8字节)
        fftBuf = new ComputeBuffer(N * N, 8);

        // ========= 取kernel索引 =========
        kPhillipsStart = PHILLIPSCS.FindKernel("Phillips_Start");
        kPhillips = PHILLIPSCS.FindKernel("Phillips");
        kShiftPhase = PHILLIPSCS.FindKernel("ShiftPhase");

        kTexToBuf = TTOBCS.FindKernel("TextureToBuffer");
        kBufToTex = TTOBCS.FindKernel("BufferToTexture");

        kBitRevRow = IFFTCS.FindKernel("BitReverse_Row");
        kButterflyRow = IFFTCS.FindKernel("Butterfly_Row");
        kBitRevCol = IFFTCS.FindKernel("BitReverse_Col");
        kButterflyCol = IFFTCS.FindKernel("Butterfly_Col");
        kNormalize = IFFTCS.FindKernel("Normalize2D");

        // 只初始化一次H0频谱
        DispatchPhillipsStart();
    }

    void Update()
    {
        float t = Time.time;

        // 1. 更新频域 h(k,t)
        DispatchPhillips(t);
        // 2. fftshift相位转换
        DispatchShiftPhase();
        // 3. 纹理拷贝进buffer
        DispatchTexToBuf();
        // 4. 执行二维逆FFT
        Run2DIFFT();
        // 5. buffer拷回纹理（里面就是空域海面高度）
        DispatchBufToTex();

        // 6. 把RT高度数据写入Terrain
        UploadToTerrain();
    }

    void DispatchPhillipsStart()
    {
        PHILLIPSCS.SetInt("N", N);
        PHILLIPSCS.SetFloat("OceanSize", oceanSize);
        PHILLIPSCS.SetFloat("WindSpeed", windSpeed);
        PHILLIPSCS.SetVector("WindDir", windDir);

        PHILLIPSCS.SetTexture(kPhillipsStart, "H_0_Tex", h0RT);
        PHILLIPSCS.SetTexture(kPhillipsStart, "Result", resultRT);

        int group = Mathf.CeilToInt(N / 8f);
        PHILLIPSCS.Dispatch(kPhillipsStart, group, group, 1);
    }

    void DispatchPhillips(float t)
    {
        PHILLIPSCS.SetInt("N", N);
        PHILLIPSCS.SetFloat("OceanSize", oceanSize);
        PHILLIPSCS.SetFloat("Gravity", 9.81f);
        PHILLIPSCS.SetFloat("t", t);

        PHILLIPSCS.SetTexture(kPhillips, "H_0_Tex", h0RT);
        PHILLIPSCS.SetTexture(kPhillips, "Result", resultRT);

        int group = Mathf.CeilToInt(N / 8f);
        PHILLIPSCS.Dispatch(kPhillips, group, group, 1);
    }

    void DispatchShiftPhase()
    {
        PHILLIPSCS.SetInt("N", N);
        PHILLIPSCS.SetTexture(kShiftPhase, "Result", resultRT);
        int group = Mathf.CeilToInt(N / 8f);
        PHILLIPSCS.Dispatch(kShiftPhase, group, group, 1);
    }

    void DispatchTexToBuf()
    {
        TTOBCS.SetInt("N", N);
        TTOBCS.SetTexture(kTexToBuf, "res", resultRT);
        TTOBCS.SetBuffer(kTexToBuf, "buf", fftBuf);
        int group = Mathf.CeilToInt(N / 8f);
        TTOBCS.Dispatch(kTexToBuf, group, group, 1);
    }

    void DispatchBufToTex()
    {
        TTOBCS.SetInt("N", N);
        TTOBCS.SetBuffer(kBufToTex, "buf", fftBuf);
        TTOBCS.SetTexture(kBufToTex, "res", terrainHeightRT);
        int group = Mathf.CeilToInt(N / 8f);
        TTOBCS.Dispatch(kBufToTex, group, group, 1);
    }

    void Run2DIFFT()
    {
        float inv = -1f;
        IFFTCS.SetInt("N", N);
        IFFTCS.SetFloat("inv", inv);
        IFFTCS.SetBuffer(kBitRevRow, "buf", fftBuf);

        // 行BitReverse
        IFFTCS.Dispatch(kBitRevRow, Mathf.CeilToInt(N * N / 256f), 1, 1);
        // 行蝶形
        for (int s = 2; s <= N; s <<= 1)
        {
            IFFTCS.SetInt("s", s);
            IFFTCS.SetBuffer(kButterflyRow, "buf", fftBuf);
            IFFTCS.Dispatch(kButterflyRow, Mathf.CeilToInt(N * N / 256f), 1, 1);
        }

        // 列BitReverse
        IFFTCS.SetBuffer(kBitRevCol, "buf", fftBuf);
        IFFTCS.Dispatch(kBitRevCol, Mathf.CeilToInt(N * N / 256f), 1, 1);
        // 列蝶形
        for (int s = 2; s <= N; s <<= 1)
        {
            IFFTCS.SetInt("s", s);
            IFFTCS.SetBuffer(kButterflyCol, "buf", fftBuf);
            IFFTCS.Dispatch(kButterflyCol, Mathf.CeilToInt(N * N / 256f), 1, 1);
        }

        // 归一化
        IFFTCS.SetBuffer(kNormalize, "buf", fftBuf);
        IFFTCS.Dispatch(kNormalize, Mathf.CeilToInt(N * N / 256f), 1, 1);
    }

    void UploadToTerrain()
    {
        // 从RT读取像素
        RenderTexture.active = terrainHeightRT;
        Texture2D readTex = new Texture2D(N, N, TextureFormat.RGFloat, false);
        readTex.ReadPixels(new Rect(0, 0, N, N), 0, 0);
        readTex.Apply();
        RenderTexture.active = null;

        // 拿到terrain高度数组
        TerrainData td = terrain.terrainData;
        int terrainRes = td.heightmapResolution;
        float[,] heights = new float[terrainRes, terrainRes];

        // 采样：把IFFT输出的高度映射到 0~1
        for (int y = 0; y < terrainRes; y++)
        {
            for (int x = 0; x < terrainRes; x++)
            {
                // 把terrain坐标映射到N分辨率的uv
                float u = (float)x / (terrainRes - 1);
                float v = (float)y / (terrainRes - 1);
                Color c = readTex.GetPixelBilinear(u, v);
                float waveH = c.r; // 实部是高度

                // 核心映射：waveH是正负海浪值 → [0,1]
                float mapped = (waveH + waveBaseOffset) / (2f * waveBaseOffset);
                mapped *= waveHeightScale;

                mapped = Mathf.Clamp01(mapped);
                heights[y, x] = mapped;
            }
        }
        td.SetHeights(0, 0, heights);
        Destroy(readTex);
    }

    void OnDestroy()
    {
        if (fftBuf != null) fftBuf.Release();
        Destroy(resultRT);
        Destroy(terrainHeightRT);
        Destroy(h0RT);
    }
}
