using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class Water : MonoBehaviour
{
    private Terrain terrain;
    private TerrainData terrainData;
    private int heightmapRes;

    [Header("地形数据")]
    public int terrainSize = 1024;
    public int terrainHeight = 60;
    public float heightScale = 10f;
    [Tooltip("Normalized base height of the water surface (0..1)")]
    [Range(0f, 1f)] public float seaLevel = 0.5f;
    [Header("Waves")]
    [Tooltip("Final wave amplitude multiplier. Ignored when autoScale is on.")]
    public float waveAmplitude = 1f;
    [Tooltip("Normalize the wave height to the terrain automatically, so the surface is always visible.")]
    public bool autoScale = true;

    [Header("FFT / 浅水融合")]
    [Tooltip("浅水波纹理的叠加倍率。浅水波纹理保存的是归一化 Terrain 高度偏移。")]
    public float shallowWaveScale = 1f;
    [Tooltip("自动缩放时，FFT 水面高度的 RMS 占 Terrain 总高度比例。")]
    [Range(0.01f, 0.2f)] public float autoScaleRmsFraction = 0.08f;
    [Tooltip("重新计算 FFT RMS 增益的间隔。只在 autoScale 开启时生效。")]
    [Min(0.05f)] public float autoScaleRefreshSeconds = 0.5f;

    [Header("浅水方程参数")]
    public float Damping = 0.98f;
    public float alpha = 0.2f;
    public float beta = 1f;
    [Tooltip("开启后使用第二个粘性浅水公式；关闭时使用原来的阻尼弹性波动公式。")]
    public bool useViscosityEquation = false;

    [Header("鼠标交互")]
    public Camera mainCamera;
    [Tooltip("单次高斯扰动的峰值，使用归一化 Terrain 高度。")]
    public float clickIntensity = 0.05f;
    public bool holdToInject = true;
    [Tooltip("按住鼠标时的最小注入间隔，避免每帧重复叠加。")]
    [Min(0.01f)] public float injectInterval = 0.05f;
    [Tooltip("二维高斯分布的标准差，单位为高度图格。")]
    [Min(0f)] public float clickRadius = 1.5f;
    [Tooltip("开启后中心隆起与外围负高斯抵消，近似保持水面总体积。")]
    public bool injectionVolumeCompensation = true;
    [Tooltip("外围补偿高斯相对扰动半径的倍数。越大，下凹区域越宽。")]
    [Range(1.2f, 4f)] public float injectionCompensationScale = 2f;

    [Header("FFT / Spectrum")]
    public int fftSize = 256;
    public float domainLength = 500f;
    public float gravity = 9.81f;
    public float waterDepth = 50f;
    public float windSpeed = 8f;
    [Range(-3.14159f, 3.14159f)] public float windDirRad = 0f;
    public float phillipsA = 0.0081f;
    public float shortWaveFade = 1f;

    [Header("ComputeShader")]
    public ComputeShader waveComputeShader;
    private int kernel_ShallowWave;
    //private int kernel_CopyTerrain;
    private int kernel_InjectGaussian;
    public ComputeShader FFT;
    private int kernel_FFTHorizontal;
    private int kernel_FFTVertical;
    public ComputeShader Spectrum;
    private int kernel_CalcultaeInitialSpectrum;
    private int kernel_CalcultaeTimeSpectrum;
    public ComputeShader AddCS;
    private int kernel_AddCS;
    public ComputeShader Normal;
    private int kernel_CalculateNormal;
    [Header("相机配置")]
    public Camera maskCamera;
    private RenderTexture maskRT;

    [Header("固体遮罩")]
    [Tooltip("只有该层上的物体会被遮罩相机识别为固体。")]
    public string solidLayerName = "Solid";
    public LayerMask solidLayers;

    [Header("CPU 回读")]
    [Tooltip("将 GPU 波面异步回读到 CPU，并写入 TerrainData。")]
    public bool readbackWaveToCpu = true;
    [Min(1)]
    public int readbackIntervalFrames = 1;

    [Header("材质")]
    public Material waterMat;
    public float normalStrength;
    public float F0 = 0.02f;
    public float FresnelStrength = 5f;

    private RenderTexture H_cur;
    private RenderTexture H_1;
    private RenderTexture H_2;
    private float[,] cpuWaveHeights;
    private float[,] terrainWaveHeights;
    private int readbackFrameCounter;
    private bool readbackPending;
    public float[,] CpuWaveHeights => cpuWaveHeights;
    public bool IsWaveReadbackPending => readbackPending;

    private RenderTexture h0KRT;        // xy = h0(k), zw = conj(h0(-k))
    private RenderTexture wavesDataRT;  // (kx, 1/|k|, kz, omega)
    private RenderTexture htFreqRT;     // h(k, t)
    private RenderTexture fftBuffer0;
    private RenderTexture fftBuffer1;
    private RenderTexture fftResult;
    private Texture2D gaussianNoiseTex;
    private RenderTexture NormalMap;

    private RenderTexture addTex;
    private Texture2D fftScaleReadbackTex;
    private Color[] fftScaleReadback;
    private float currentFFTScale;
    private float fftAutoGainMeters;
    private float nextFFTAutoScaleTime;
    private bool fftAutoScaleReady;
    private float nextInjectTime;
    private int size;
    public RenderTexture CombinedHeightTexture => addTex;
     // Start is called before the first frame update
    void Start()
    {
        terrain = GetComponent<Terrain>();
        if (terrain == null)
        {
            Debug.LogError("[Water] 需要在带有 Terrain 组件的物体上运行。");
            enabled = false;
            return;
        }

        terrainData = terrain.terrainData;
        terrainData.heightmapResolution = 257;
        terrainData.size = new Vector3(terrainSize, terrainHeight, terrainSize);
        heightmapRes = terrainData.heightmapResolution;

        if (waveComputeShader == null || FFT == null || Spectrum == null || AddCS == null)
        {
            Debug.LogError("[Water] 需要绑定 ShallowWave_cs、FFT、Spectrum 和 FFTAddShallowWave 四个 Compute Shader。");
            enabled = false;
            return;
        }

        if (!Mathf.IsPowerOfTwo(fftSize))
        {
            fftSize = Mathf.ClosestPowerOfTwo(Mathf.Max(fftSize, 8));
            Debug.LogWarning("[Water] fftSize 必须是 2 的幂，已改为 " + fftSize);
        }
        size = Mathf.Max(fftSize, 8);

        kernel_ShallowWave = waveComputeShader.FindKernel("ShallowWaveFunc");
        //kernel_CopyTerrain = waveComputeShader.FindKernel("CopyTerrainHeight");
        kernel_InjectGaussian = waveComputeShader.FindKernel("InjectGaussian");

        H_cur = CreateRT(heightmapRes, RenderTextureFormat.RFloat);
        H_1 = CreateRT(heightmapRes, RenderTextureFormat.RFloat);
        H_2 = CreateRT(heightmapRes, RenderTextureFormat.RFloat);

        ClearRT(H_cur);
        ClearRT(H_1);
        ClearRT(H_2);

        InitMaskCamera(ref maskCamera);
        maskRT = new RenderTexture(heightmapRes, heightmapRes, 0, RenderTextureFormat.R8);
        maskRT.enableRandomWrite = true;
        maskRT.filterMode = FilterMode.Point;
        maskRT.Create();
        maskCamera.targetTexture = maskRT;
        RenderSolidMask();

        kernel_CalcultaeInitialSpectrum = Spectrum.FindKernel("CalculateInitialSpectrum");
        kernel_CalcultaeTimeSpectrum = Spectrum.FindKernel("CalculateTimeSpectrum");
        kernel_FFTHorizontal = FFT.FindKernel("FFTHorizontal");
        kernel_FFTVertical = FFT.FindKernel("FFTVertical");
        if (kernel_ShallowWave < 0 ||
            kernel_InjectGaussian < 0 ||
            kernel_CalcultaeInitialSpectrum < 0 ||
            kernel_CalcultaeTimeSpectrum < 0 ||
            kernel_FFTHorizontal < 0 ||
            kernel_FFTVertical < 0)
        {
            Debug.LogError("[Water] 有一个或多个 Compute Shader kernel 名称不匹配。");
            enabled = false;
            return;
        }

        h0KRT = CreateRT(size, RenderTextureFormat.ARGBFloat);
        wavesDataRT = CreateRT(size, RenderTextureFormat.ARGBFloat);
        htFreqRT = CreateRT(size, RenderTextureFormat.ARGBFloat);
        fftBuffer0 = CreateRT(size, RenderTextureFormat.ARGBFloat);
        fftBuffer1 = CreateRT(size, RenderTextureFormat.ARGBFloat);

        GenerateGaussianNoise();
        GenerateH0();

        addTex = CreateRT(heightmapRes, RenderTextureFormat.RFloat);

        kernel_AddCS = AddCS.FindKernel("TexAdd");
        if (kernel_AddCS < 0)
        {
            Debug.LogError("[Water] FFTAddShallowWave.compute 中找不到 TexAdd kernel。");
            enabled = false;
            return;
        }

        fftScaleReadbackTex = new Texture2D(
            size, size, TextureFormat.RGBAFloat, false, true);
        fftScaleReadbackTex.filterMode = FilterMode.Point;
        fftScaleReadback = new Color[size * size];
        cpuWaveHeights = new float[heightmapRes, heightmapRes];
        terrainWaveHeights = new float[heightmapRes, heightmapRes];

        NormalMap = CreateRT(heightmapRes, RenderTextureFormat.ARGBFloat);
        ClearRT(NormalMap);

        kernel_CalculateNormal = Normal.FindKernel("CalculateNormal");
    }

    // Update is called once per frame
    void Update()
    {
        UpdateHeightFFT();
        UpdateFFTScale();
        HandleMouseInput();
        UpdateShallowWave();
        UpdateCombinedTexture();
        {
            Normal.SetInt("Resolution", heightmapRes);
            Normal.SetFloat("spacingX", terrainData.size.x / (heightmapRes - 1));
            Normal.SetFloat("spacingY", terrainData.size.z / (heightmapRes - 1));
            Normal.SetFloat("normalStrength", normalStrength);
            Normal.SetTexture(kernel_CalculateNormal, "HeightMap", addTex);
            Normal.SetFloat("WorldHeight", terrainHeight);
            Normal.SetTexture(kernel_CalculateNormal,"NormalMap", NormalMap);

            int groups = Mathf.CeilToInt(heightmapRes / 8.0f);
            Normal.Dispatch(kernel_CalculateNormal, groups, groups, 1);
        }
        RequestWaveReadback();
        UpdateMaterial();
    }
    void UpdateMaterial()
    {
        waterMat.SetTexture("_NormalMap", NormalMap);  

        waterMat.SetVector("_WorldSize",
            new Vector4(terrainData.size.x, terrainData.size.z, 0, 0));
        waterMat.SetVector("_TerrainOrigin",
            terrain.transform.position);

        waterMat.SetFloat("_NormalStrength", normalStrength);
        waterMat.SetFloat("_F0",F0);
        waterMat.SetFloat("_FresnelPower", FresnelStrength);
    }
    void UpdateShallowWave()
    {
        waveComputeShader.SetTexture(kernel_ShallowWave, "H_Cur", H_cur);
        waveComputeShader.SetTexture(kernel_ShallowWave, "H_1_last", H_1);
        waveComputeShader.SetTexture(kernel_ShallowWave, "H_2_last", H_2);
        waveComputeShader.SetTexture(kernel_ShallowWave, "_SolidMask", maskRT);
        waveComputeShader.SetFloat("Daming", Damping);
        waveComputeShader.SetFloat("alpha", alpha);
        waveComputeShader.SetFloat("beta", beta);
        waveComputeShader.SetBool(
            "_UseViscosityEquation", useViscosityEquation);
        int groups = Mathf.CeilToInt(heightmapRes / 8.0f);
        waveComputeShader.Dispatch(kernel_ShallowWave, groups, groups, 1);
        var temp = H_2;
        H_2 = H_1;
        H_1 = H_cur;
        H_cur = temp;
    }

    void UpdateFFTScale()
    {
        if (fftResult == null)
            return;

        float terrainWorldHeight = Mathf.Max(terrainData.size.y, 1e-4f);
        float inverseFFTSize = 1f / (size * size);

        if (!autoScale)
        {
            currentFFTScale =
                waveAmplitude * inverseFFTSize / terrainWorldHeight;
            return;
        }

        if (!fftAutoScaleReady || Time.time >= nextFFTAutoScaleTime)
        {
            RefreshFFTAutoGain(terrainWorldHeight);
        }

        currentFFTScale =
            fftAutoGainMeters * inverseFFTSize / terrainWorldHeight;
    }

    void RefreshFFTAutoGain(float terrainWorldHeight)
    {
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = fftResult;
        fftScaleReadbackTex.ReadPixels(
            new Rect(0, 0, size, size), 0, 0, false);
        fftScaleReadbackTex.Apply(false, false);
        RenderTexture.active = previous;
        fftScaleReadback = fftScaleReadbackTex.GetPixels();

        float inverseFFTSize = 1f / (size * size);
        double sumSquared = 0.0;
        int validSamples = 0;
        for (int i = 0; i < fftScaleReadback.Length; i++)
        {
            float heightMeters = fftScaleReadback[i].r * inverseFFTSize;
            if (float.IsNaN(heightMeters) ||
                float.IsInfinity(heightMeters))
            {
                continue;
            }

            sumSquared += heightMeters * heightMeters;
            validSamples++;
        }

        float rms = validSamples > 0
            ? Mathf.Sqrt((float)(sumSquared / validSamples))
            : 0f;
        fftAutoGainMeters = rms > 1e-5f
            ? terrainWorldHeight * autoScaleRmsFraction / rms
            : 0f;

        fftAutoScaleReady = true;
        nextFFTAutoScaleTime =
            Time.time + Mathf.Max(0.05f, autoScaleRefreshSeconds);
    }

    void UpdateCombinedTexture()
    {
        if (fftResult == null || H_1 == null || addTex == null ||
            kernel_AddCS < 0)
        {
            return;
        }

        AddCS.SetTexture(kernel_AddCS, "FFTHeightMap", fftResult);
        AddCS.SetTexture(kernel_AddCS, "ShallowWaveMap", H_1);
        AddCS.SetTexture(kernel_AddCS, "WaterHeightMap", addTex);
        AddCS.SetFloat("_FFTScale", currentFFTScale);
        AddCS.SetFloat("_ShallowScale", shallowWaveScale);
        AddCS.SetFloat("_SeaLevel", seaLevel);

        int groups = Mathf.CeilToInt(heightmapRes / 8.0f);
        AddCS.Dispatch(kernel_AddCS, groups, groups, 1);
    }

    void RequestWaveReadback()
    {
        if (!readbackWaveToCpu || readbackPending || addTex == null)
            return;

        readbackFrameCounter++;
        if (readbackFrameCounter < Mathf.Max(1, readbackIntervalFrames))
            return;

        readbackFrameCounter = 0;
        readbackPending = true;

        // addTex 已是最终归一化 Terrain 高度，RFloat 可直接按 float 回读。
        AsyncGPUReadback.Request(
            addTex,
            0,
            TextureFormat.RFloat,
            OnWaveReadback);
    }
    void OnWaveReadback(AsyncGPUReadbackRequest request)
    {
        readbackPending = false;

        if (request.hasError || !request.done)
        {
            Debug.LogWarning("GPU 波面回读失败，将在后续帧重试。");
            return;
        }

        var data = request.GetData<float>();
        int requiredLength = heightmapRes * heightmapRes;
        if (data.Length < requiredLength)
        {
            Debug.LogWarning($"GPU 波面回读长度不足：{data.Length} < {requiredLength}。");
            return;
        }

        if (cpuWaveHeights == null ||
            cpuWaveHeights.GetLength(0) != heightmapRes ||
            cpuWaveHeights.GetLength(1) != heightmapRes)
        {
            cpuWaveHeights = new float[heightmapRes, heightmapRes];
        }
        if (terrainWaveHeights == null ||
            terrainWaveHeights.GetLength(0) != heightmapRes ||
            terrainWaveHeights.GetLength(1) != heightmapRes)
        {
            terrainWaveHeights = new float[heightmapRes, heightmapRes];
        }

        // addTex 与 TerrainData 的行方向一致，索引均为 [y, x]。
        for (int y = 0; y < heightmapRes; y++)
        {
            int rowOffset = y * heightmapRes;
            for (int x = 0; x < heightmapRes; x++)
            {
                float height = data[rowOffset + x];
                cpuWaveHeights[y, x] = height;

                // TerrainData 只接受 0..1 的高度，负波谷会被截断到 0。
                terrainWaveHeights[y, x] = Mathf.Clamp01(height);
            }
        }
        if (terrainData != null)
            terrainData.SetHeights(0, 0, terrainWaveHeights);
    }

    void HandleMouseInput()
    {
        bool pressed = Input.GetMouseButtonDown(0);
        bool holding = holdToInject &&
                       Input.GetMouseButton(0) &&
                       Time.time >= nextInjectTime;

        if (!pressed && !holding)
            return;

        Camera configuredCamera = mainCamera != null
            ? mainCamera
            : Camera.main;
        if (configuredCamera != null &&
            TryInjectFromCamera(configuredCamera))
        {
            if (holding)
                nextInjectTime = Time.time + injectInterval;
            return;
        }

        // mainCamera 可能绑定了其他显示相机，未命中时再用 MainCamera 兜底。
        Camera fallbackCamera = Camera.main;
        if (fallbackCamera != null &&
            fallbackCamera != configuredCamera &&
            TryInjectFromCamera(fallbackCamera))
        {
            if (holding)
                nextInjectTime = Time.time + injectInterval;
        }
    }

    bool TryInjectFromCamera(Camera cam)
    {
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        RaycastHit[] hits = Physics.RaycastAll(ray, 5000f);

        System.Array.Sort(
            hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            Terrain hitTerrain =
                hit.collider.GetComponentInParent<Terrain>();
            if (hitTerrain != terrain)
                continue;

            if (!WorldToHeightmap(
                    hit.point, out int hx, out int hy))
            {
                return false;
            }

            InjectGaussianGPU(hx, hy, clickIntensity, clickRadius);
            return true;
        }

        // TerrainCollider 可能是关闭的。此时物理射线不会命中地形，
        // 退回到静水面平面求交，仍可把点击映射到高度图。
        float waterPlaneY =
            terrain.transform.position.y +
            terrainData.size.y * seaLevel;
        if (Mathf.Abs(ray.direction.y) < 0.000001f)
            return false;

        float distance =
            (waterPlaneY - ray.origin.y) / ray.direction.y;
        if (distance <= 0f)
            return false;

        Vector3 waterPoint =
            ray.origin + ray.direction * distance;
        if (!WorldToHeightmap(
                waterPoint, out int planeX, out int planeY))
        {
            return false;
        }

        InjectGaussianGPU(
            planeX, planeY, clickIntensity, clickRadius);
        return true;
    }

    bool WorldToHeightmap(Vector3 worldPos, out int hx, out int hy)
    {
        Vector3 size = terrain.terrainData.size;
        Vector3 local = terrain.transform.InverseTransformPoint(worldPos);

        float u = local.x / size.x;
        float v = local.z / size.z;
        if (u < 0f || u > 1f || v < 0f || v > 1f)
        {
            hx = hy = 0;
            return false;
        }

        hx = Mathf.Clamp(
            Mathf.RoundToInt(u * (heightmapRes - 1)),
            0, heightmapRes - 1);
        hy = Mathf.Clamp(
            Mathf.RoundToInt(v * (heightmapRes - 1)),
            0, heightmapRes - 1);
        return true;
    }

    public void InjectGaussianGPU(
        float cx, float cy, float delta, float radius)
    {
        if (H_1 == null ||
            kernel_InjectGaussian < 0 ||
            Mathf.Approximately(delta, 0f))
        {
            return;
        }

        cx = Mathf.Clamp(cx, 0f, heightmapRes - 1);
        cy = Mathf.Clamp(cy, 0f, heightmapRes - 1);
        radius = Mathf.Max(radius, 0f);

        waveComputeShader.SetTexture(
            kernel_InjectGaussian, "_InjectionTarget", H_1);
        waveComputeShader.SetTexture(
            kernel_InjectGaussian, "_SolidMask", maskRT);
        waveComputeShader.SetVector(
            "_InjectionCenter", new Vector4(cx, cy, 0f, 0f));
        waveComputeShader.SetFloat("_InjectionDelta", delta);
        waveComputeShader.SetFloat("_InjectionSigma", radius);
        waveComputeShader.SetBool(
            "_InjectionVolumeCompensation",
            injectionVolumeCompensation);
        waveComputeShader.SetFloat(
            "_InjectionCompensationScale",
            injectionCompensationScale);

        int groups = Mathf.CeilToInt(heightmapRes / 8.0f);
        waveComputeShader.Dispatch(
            kernel_InjectGaussian, groups, groups, 1);
    }

    void RenderSolidMask()
    {
        if (maskCamera == null || maskRT == null || terrain == null)
            return;

        maskCamera.targetTexture = maskRT;

        // 只关闭地形本身的绘制，避免同层障碍物也被 CullingMask 一起排除。
        bool drawHeightmap = terrain.drawHeightmap;
        bool drawTreesAndFoliage = terrain.drawTreesAndFoliage;
        terrain.drawHeightmap = false;
        terrain.drawTreesAndFoliage = false;

        try
        {
            maskCamera.Render();
        }
        finally
        {
            terrain.drawHeightmap = drawHeightmap;
            terrain.drawTreesAndFoliage = drawTreesAndFoliage;
        }
    }
    void GenerateGaussianNoise()
    {
        gaussianNoiseTex = new Texture2D(size, size, TextureFormat.RGBAFloat, false, true);
        gaussianNoiseTex.wrapMode = TextureWrapMode.Repeat;
        gaussianNoiseTex.filterMode = FilterMode.Point;

        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u1 = Mathf.Max(UnityEngine.Random.value, 1e-6f);
                float u2 = UnityEngine.Random.value;
                float r = Mathf.Sqrt(-2f * Mathf.Log(u1));
                float xi1 = r * Mathf.Cos(2f * Mathf.PI * u2);
                float xi2 = r * Mathf.Sin(2f * Mathf.PI * u2);
                pixels[y * size + x] = new Color(xi1, xi2, 0f, 0f);
            }
        }

        gaussianNoiseTex.SetPixels(pixels);
        gaussianNoiseTex.Apply(false, false);
    }
    void GenerateH0()
    {
        Spectrum.SetInt("_Size", size);
        Spectrum.SetFloat("_DomainLength", domainLength);
        Spectrum.SetFloat("_Gravity", gravity);
        Spectrum.SetFloat("_Depth", waterDepth);
        Spectrum.SetFloat("_WindSpeed", windSpeed);
        Spectrum.SetFloat("_WindDirRad", windDirRad);
        Spectrum.SetFloat("_PhillipsA", phillipsA);
        Spectrum.SetFloat("_ShortWaveFade", shortWaveFade);

        Spectrum.SetTexture(kernel_CalcultaeInitialSpectrum, "_GaussianNoiseTex", gaussianNoiseTex);
        Spectrum.SetTexture(kernel_CalcultaeInitialSpectrum, "_H0K", h0KRT);
        Spectrum.SetTexture(kernel_CalcultaeInitialSpectrum, "_WavesData", wavesDataRT);

        int group = size / 8;
        Spectrum.Dispatch(kernel_CalcultaeInitialSpectrum, group, group, 1);
    }
    void UpdateHeightFFT()
    {
        int group = size / 8;
        Spectrum.SetInt("_Size", size);
        Spectrum.SetFloat("_Time", Time.time);
        Spectrum.SetTexture(kernel_CalcultaeTimeSpectrum, "_H0K", h0KRT);
        Spectrum.SetTexture(kernel_CalcultaeTimeSpectrum, "_WavesData", wavesDataRT);
        Spectrum.SetTexture(kernel_CalcultaeTimeSpectrum, "_Ht", htFreqRT);
        Spectrum.Dispatch(kernel_CalcultaeTimeSpectrum, group, group, 1);

        RunIFFT(htFreqRT);
    }
    void RunIFFT(RenderTexture freqSrc)
    {
        int N = size;
        int stages = Mathf.RoundToInt(Mathf.Log(N, 2f));
        int group = N / 8;

        FFT.SetInt("_Size", N);
        FFT.SetInt("_Direction", 0); // inverse transform: e^{+i}
        RenderTexture src = freqSrc;
        RenderTexture dst = fftBuffer0;
        // Rows, then columns, one butterfly stage per dispatch.
        for (int s = 0; s < stages; s++)
        {
            FFT.SetInt("_Stage", s);
            FFT.SetTexture(kernel_FFTHorizontal, "_BufferIn", src);
            FFT.SetTexture(kernel_FFTHorizontal, "_BufferOut", dst);
            FFT.Dispatch(kernel_FFTHorizontal, group, 1, N);
            Swap(ref src, ref dst);
        }
        for (int s = 0; s < stages; s++)
        {
            FFT.SetInt("_Stage", s);
            FFT.SetTexture(kernel_FFTVertical, "_BufferIn", src);
            FFT.SetTexture(kernel_FFTVertical, "_BufferOut", dst);
            FFT.Dispatch(kernel_FFTVertical, 1, group, N);
            Swap(ref dst, ref src);
        }
        // 2 * stages swaps (an even number) -> the result is in freqSrc again.
        fftResult = src;
    }
    static void Swap(ref RenderTexture a, ref RenderTexture b)
    {
        RenderTexture t = a;
        a = b;
        b = t;
    }
    RenderTexture CreateRT(int res, RenderTextureFormat format)
    {
        RenderTextureDescriptor desc = new RenderTextureDescriptor(res, res, format, 0);
        desc.enableRandomWrite = true;
        desc.useMipMap = false;
        desc.msaaSamples = 1;
        RenderTexture rt = new RenderTexture(desc);
        rt.Create();
        return rt;
    }
    void ClearRT(RenderTexture rt)
    {
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        GL.Clear(false, true, Color.clear);
        RenderTexture.active = prev;
    }
    void OnDestroy()
    {
        if (H_cur != null) H_cur.Release();
        if (H_1 != null) H_1.Release();
        if (H_2 != null) H_2.Release();
        if (maskRT != null) maskRT.Release();
        if (h0KRT != null) h0KRT.Release();
        if (wavesDataRT != null) wavesDataRT.Release();
        if (htFreqRT != null) htFreqRT.Release();
        if (fftBuffer0 != null) fftBuffer0.Release();
        if (fftBuffer1 != null) fftBuffer1.Release();
        if (addTex != null) addTex.Release();

        if (gaussianNoiseTex != null)
            Destroy(gaussianNoiseTex);
        if (fftScaleReadbackTex != null)
            Destroy(fftScaleReadbackTex);
    }
    void InitMaskCamera(ref Camera camera)
    {
        TerrainData data = terrain.terrainData;

        if (camera == null || camera == Camera.main)
        {
            GameObject cameraObject = new GameObject("Solid Mask Camera");
            camera = cameraObject.AddComponent<Camera>();
            maskCamera = camera;
        }

        int solidLayer = LayerMask.NameToLayer(solidLayerName);
        if (solidLayers.value == 0 && solidLayer >= 0)
            solidLayers = 1 << solidLayer;

        if (solidLayer < 0)
            Debug.LogError($"找不到固体遮罩层“{solidLayerName}”，请在 Tags and Layers 中添加该层。");
        if (solidLayers.value == 0)
            Debug.LogError("固体遮罩层为空，遮罩相机会把所有格子都识别为水域。");

        // 1. 位置：Terrain 中心正上方
        Vector3 center = terrain.transform.position + new Vector3(
            data.size.x / 2f, 0, data.size.z / 2f);
        camera.transform.position = center + Vector3.up * 100f; // 高度任取，正交相机无所谓

        // 2. 旋转：垂直向下看
        camera.transform.eulerAngles = new Vector3(90f, 0f, 0f);

        // 3. 正交参数：精确覆盖 Terrain
        camera.orthographic = true;
        camera.orthographicSize = data.size.z / 2f;
        camera.aspect = data.size.x / data.size.z;
        camera.cullingMask = solidLayers.value;

        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        camera.allowHDR = false;
        camera.allowMSAA = false;

        Shader solidMaskShader = Shader.Find("TerrainSimulation/SolidMask");
        if (solidMaskShader != null)
            camera.SetReplacementShader(solidMaskShader, string.Empty);
        else
            Debug.LogError("找不到 TerrainSimulation/SolidMask 着色器，固体颜色将受灯光和材质影响。");
    }

}
