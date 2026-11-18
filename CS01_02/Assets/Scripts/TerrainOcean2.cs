using UnityEngine;
using UnityEngine.Rendering;

public class TerrainOceanTextureFFT : MonoBehaviour
{
    [Header("FFT")]
    public int N = 256;
    [Header("ComputeShader")]
    public ComputeShader phillipsCS;
    public ComputeShader fftCS;
    public Terrain terrain;

    [Header("Ocean Params")]
    public float oceanSize = 256f;
    public float windSpeed = 8f;
    public Vector2 windDir = new Vector2(1, 0);
    public float waveHeightScale = 2f;
    public float seaLevel = 0.5f;

    private RenderTexture h0RT;
    private RenderTexture htFreqRT;
    private RenderTexture fftPing;
    private RenderTexture fftPong;
    private RenderTexture waveSpatialRT;

    private int kernelInitH0;
    private int kernelUpdateHt;
    private int kernelFFTRow;
    private int kernelFFTCol;

    private int stageCount;
    private bool ready;
    private float[,] heights;
    private int terrainRes;
    private bool readbackPending;

    void Start()
    {
        if (!Mathf.IsPowerOfTwo(N))
        {
            Debug.LogError("N必须是2的幂");
            enabled = false;
            return;
        }
        if (terrain == null)
        {
            Debug.LogError("赋值Terrain");
            enabled = false;
            return;
        }
        TerrainData td = terrain.terrainData;
        terrainRes = td.heightmapResolution;
        heights = new float[terrainRes, terrainRes];

        AllocRT();
        FindKernels();
        InitH0();
        stageCount = (int)Mathf.Log(N, 2);
        ready = true;
    }

    void AllocRT()
    {
        h0RT = CreateRT(N);
        htFreqRT = CreateRT(N);
        fftPing = CreateRT(N);
        fftPong = CreateRT(N);
        waveSpatialRT = CreateRT(N);
    }

    RenderTexture CreateRT(int res)
    {
        var rt = new RenderTexture(res, res, 0, RenderTextureFormat.RGFloat, RenderTextureReadWrite.Linear);
        rt.enableRandomWrite = true;
        rt.wrapMode = TextureWrapMode.Repeat;
        rt.filterMode = FilterMode.Point;
        rt.useMipMap = false;
        rt.Create();
        return rt;
    }

    void FindKernels()
    {
        kernelInitH0 = phillipsCS.FindKernel("InitH0");
        kernelUpdateHt = phillipsCS.FindKernel("UpdateHt");
        kernelFFTRow = fftCS.FindKernel("FFTRow");
        kernelFFTCol = fftCS.FindKernel("FFTCol");
    }

    void InitH0()
    {
        phillipsCS.SetInt("N", N);
        phillipsCS.SetFloat("OceanSize", oceanSize);
        phillipsCS.SetFloat("Gravity", 9.81f);
        phillipsCS.SetFloat("WindSpeed", windSpeed);
        phillipsCS.SetVector("WindDir", windDir);
        int group = N / 8;
        phillipsCS.SetTexture(kernelInitH0, "H0Out", h0RT);
        phillipsCS.Dispatch(kernelInitH0, group, group, 1);
    }

    void Update()
    {
        if (!ready || readbackPending) return;
        float t = Time.time;
        int group = N / 8;

        // 1. 更新频域 h(k,t)
        phillipsCS.SetInt("N", N);
        phillipsCS.SetFloat("Gravity", 9.81f);
        phillipsCS.SetFloat("t", t);
        phillipsCS.SetTexture(kernelUpdateHt, "H0In", h0RT);
        phillipsCS.SetTexture(kernelUpdateHt, "HtOut", htFreqRT);
        phillipsCS.Dispatch(kernelUpdateHt, group, group, 1);

        // 2. 2D IFFT PingPong
        RunIFFT(htFreqRT, waveSpatialRT);

        // 3. 异步回读
        readbackPending = true;
        AsyncGPUReadback.Request(waveSpatialRT, 0, TextureFormat.RGFloat, OnReadback);
    }

    void RunIFFT(RenderTexture src, RenderTexture dst)
    {
        RenderTexture inBuf = src;
        RenderTexture outBuf = fftPing;
        fftCS.SetInt("N", N);
        // fftCS.SetInt("Inv", 1); // 删掉！compute里没有Inv参数

        // 行蝶形
        for (int s = 0; s < stageCount; s++)
        {
            fftCS.SetInt("Stage", s);
            fftCS.SetTexture(kernelFFTRow, "In", inBuf);
            fftCS.SetTexture(kernelFFTRow, "Out", outBuf);
            // 修复Dispatch (N/8, N, 1)
            fftCS.Dispatch(kernelFFTRow, N / 8, N, 1);
            Swap(ref inBuf, ref outBuf);
        }
        // 列蝶形
        for (int s = 0; s < stageCount; s++)
        {
            fftCS.SetInt("Stage", s);
            fftCS.SetTexture(kernelFFTCol, "In", inBuf);
            fftCS.SetTexture(kernelFFTCol, "Out", outBuf);
            // 修复Dispatch (N, N/8, 1)
            fftCS.Dispatch(kernelFFTCol, N, N / 8, 1);
            Swap(ref inBuf, ref outBuf);
        }
        Graphics.CopyTexture(inBuf, dst);
    }

    void Swap(ref RenderTexture a, ref RenderTexture b)
    {
        var tmp = a; a = b; b = tmp;
    }

    void OnReadback(AsyncGPUReadbackRequest req)
    {
        readbackPending = false;
        if (req.hasError || !req.done) return;
        var data = req.GetData<float>();
        float invN2 = 1.0f / (N * N);
        TerrainData td = terrain.terrainData;
        float step = (float)(N - 1) / (terrainRes - 1);

        for (int y = 0; y < terrainRes; y++)
        {
            int sy = Mathf.RoundToInt(y * step);
            sy = Mathf.Clamp(sy, 0, N - 1);
            for (int x = 0; x < terrainRes; x++)
            {
                int sx = Mathf.RoundToInt(x * step);
                sx = Mathf.Clamp(sx, 0, N - 1);
                float raw = data[(sy * N + sx) * 2] * invN2;
                float h = seaLevel + raw * waveHeightScale;
                heights[y, x] = Mathf.Clamp01(h);
            }
        }
        td.SetHeights(0, 0, heights);
    }

    void OnDestroy()
    {
        ReleaseRT(h0RT);
        ReleaseRT(htFreqRT);
        ReleaseRT(fftPing);
        ReleaseRT(fftPong);
        ReleaseRT(waveSpatialRT);
    }
    void ReleaseRT(RenderTexture rt)
    {
        if (rt != null) { rt.Release(); Destroy(rt); }
    }
}
