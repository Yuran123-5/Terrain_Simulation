using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class ShallowWaveGPU : MonoBehaviour
{
    private Terrain terrain;
    private TerrainData terrainData;
    private int heightmapRes;
    [Header("地形尺寸")]
    public int terrainSize = 1024;      // 地形世界大小（宽/深）
    public int terrainHeight = 60;      // 地形最大高度
    [Header("ComputeShader")]
    public ComputeShader waveComputeShader;
    private int kernel_ShallowWave;
    private int kernel_CopyTerrain;
    private int kernel_InjectGaussian;
    [Header("浅水方程参数")]
    public float Damping = 0.98f;
    public float alpha = 0.2f;
    public float beta = 1f;
    [Tooltip("开启后使用粘性浅水公式；关闭时使用原来的弹性波动公式。")]
    public bool useViscosityEquation = false;
    [Tooltip("当 alpha 和 beta 都为 0 时，自动使用 ShallowWave 参考场景的波动参数。")]
    public bool useCpuReferenceDefaults = true;
    [Header("相机配置")]
    public Camera maskCamera;
    private RenderTexture maskRT;
    [Header("固体遮罩")]
    [Tooltip("只有该层上的物体会被遮罩相机识别为固体。")]
    public string solidLayerName = "Solid";
    public LayerMask solidLayers;
    [Header("鼠标交互")]
    public Camera mainCamera;
    [Tooltip("单次高斯扰动的峰值强度。持续按住时会按注入间隔累积。")]
    public float clickIntensity = 0.05f;
    public bool holdToInject = true;
    public float injectInterval = 0.05f;
    [Tooltip("二维高斯分布的标准差（格）。")]
    public float clickRadius = 1.5f;
    [Tooltip("开启后中心隆起与外围负高斯抵消，近似保持水面总体积。")]
    public bool injectionVolumeCompensation = true;
    [Tooltip("外围补偿高斯相对扰动半径的倍数。越大，下凹区域越宽。")]
    [Range(1.2f, 4f)] public float injectionCompensationScale = 2f;
    [Header("CPU 回读")]
    [Tooltip("将 GPU 波面异步回读到 CPU，并写入 TerrainData。")]
    public bool readbackWaveToCpu = true;
    [Min(1)]
    public int readbackIntervalFrames = 1;

    RenderTexture H_cur;
    RenderTexture H_1;
    RenderTexture H_2;

    private RenderTexture TerrainHeightRT;
    private float[,] cpuWaveHeights;
    private float[,] terrainWaveHeights;
    private float nextInjectTime;
    private int readbackFrameCounter;
    private bool readbackPending;

    /// <summary>
    /// 最近一次 GPU 波面回读得到的原始高度数组，索引为 [y, x]。
    /// </summary>
    public float[,] CpuWaveHeights => cpuWaveHeights;
    public bool IsWaveReadbackPending => readbackPending;

    // Start is called before the first frame update
    void Start()
    {
        terrain = GetComponent<Terrain>();
        if (terrain == null)
        {
            Debug.LogError("ShallowWaveGPU 需要挂载在带有 Terrain 组件的物体上。");
            enabled = false;
            return;
        }

        terrainData = terrain.terrainData;
        terrainData.heightmapResolution = 257;
        terrainData.size = new Vector3(terrainSize, terrainHeight, terrainSize);
        heightmapRes = terrainData.heightmapResolution;

        if (waveComputeShader == null)
        {
            Debug.LogError("ShallowWaveGPU 未指定 waveComputeShader。");
            enabled = false;
            return;
        }

        kernel_ShallowWave = waveComputeShader.FindKernel("ShallowWaveFunc");
        kernel_CopyTerrain = waveComputeShader.FindKernel("CopyTerrainHeight");
        kernel_InjectGaussian = waveComputeShader.FindKernel("InjectGaussian");

        if (useCpuReferenceDefaults &&
            Mathf.Approximately(alpha, 0f) &&
            Mathf.Approximately(beta, 0f))
        {
            Damping = 0.98f;
            alpha = 0.2f;
            beta = 1f;
            Debug.Log("ShallowWaveGPU 已启用与 CPU 参考版本一致的波动参数。");
        }
        else if (Mathf.Approximately(alpha, 0f) && Mathf.Approximately(beta, 0f))
        {
            Debug.LogWarning(
                "ShallowWaveGPU 的 alpha 和 beta 都为 0，扰动不会向周围扩散。" +
                "建议先测试 Damping=0.98、alpha=0.2、beta=1。");
        }

        // 2. 创建水波用的乒乓 RT。RFloat 可与 AsyncGPUReadback 直接按 float 回读。
        H_cur = CreateRT(heightmapRes, RenderTextureFormat.RFloat);
        H_1 = CreateRT(heightmapRes, RenderTextureFormat.RFloat);
        H_2 = CreateRT(heightmapRes, RenderTextureFormat.RFloat);

        // 初始化清零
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

        // 3. 创建地形高度图 RT (RFloat 格式，精度更高)
        TerrainHeightRT = CreateRT(heightmapRes, RenderTextureFormat.RFloat);

        // 4. 将 Unity 地形的原生高度图读入我们的 RT
        CopyTerrainHeightmapToRT();
        cpuWaveHeights = new float[heightmapRes, heightmapRes];
        terrainWaveHeights = new float[heightmapRes, heightmapRes];
    }


    // Update is called once per frame
    void Update()
    {
        HandleMouseInput();
        UpdateShallowWave();
    }

    void UpdateShallowWave()
    {
        // 如果连算力都没有，直接返回
        if (H_cur == null || waveComputeShader == null) return;

        // 每帧重新绑定 RT（因为要乒乓交换）
        waveComputeShader.SetTexture(kernel_ShallowWave, "H_Cur", H_cur);
        waveComputeShader.SetTexture(kernel_ShallowWave, "H_1_last", H_1);
        waveComputeShader.SetTexture(kernel_ShallowWave, "H_2_last", H_2);

        // 绑定地形高度图和固体遮罩供 Shader 使用
        waveComputeShader.SetTexture(kernel_ShallowWave, "_TerrainHeightMap", TerrainHeightRT);
        waveComputeShader.SetTexture(kernel_ShallowWave, "_SolidMask", maskRT);

        // 传入参数
        waveComputeShader.SetFloat("Daming", Damping);
        waveComputeShader.SetFloat("alpha", alpha);
        waveComputeShader.SetFloat("beta", beta);
        waveComputeShader.SetBool(
            "_UseViscosityEquation", useViscosityEquation);

        // Dispatch
        int groups = Mathf.CeilToInt(heightmapRes / 8.0f);
        waveComputeShader.Dispatch(kernel_ShallowWave, groups, groups, 1);

        // 乒乓交换
        var temp = H_2;
        H_2 = H_1;
        H_1 = H_cur;
        H_cur = temp;

        // 此时 H_1 中是最新波面，异步回读到 CPU 后再写入 TerrainData。
        RequestWaveReadback();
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

    void CopyTerrainHeightmapToRT()
    {
        // Unity 原生的 heightmapTexture
        Texture sourceHeightmap = terrainData.heightmapTexture;

        // 设置 Shader 参数
        waveComputeShader.SetTexture(kernel_CopyTerrain, "_SourceHeightmap", sourceHeightmap);
        waveComputeShader.SetTexture(kernel_CopyTerrain, "_TargetHeightmap", TerrainHeightRT);

        int groups = Mathf.CeilToInt(heightmapRes / 8.0f);
        waveComputeShader.Dispatch(kernel_CopyTerrain, groups, groups, 1);
    }

    void RequestWaveReadback()
    {
        if (!readbackWaveToCpu || readbackPending || H_1 == null)
            return;

        readbackFrameCounter++;
        if (readbackFrameCounter < Mathf.Max(1, readbackIntervalFrames))
            return;

        readbackFrameCounter = 0;
        readbackPending = true;

        // 波面与回读格式均为 RFloat，回调中可直接按 float 读取。
        AsyncGPUReadback.Request(
            H_1,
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

        // RenderTexture 与 TerrainData 的行方向一致，索引均为 [y, x]。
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

    /// <summary>
    /// 在 GPU 上向当前波面注入二维高斯扰动。
    /// cx、cy 使用地形高度图格坐标，radius 为高斯标准差。
    /// </summary>
    public void InjectGaussianGPU(float cx, float cy, float delta, float radius)
    {
        if (H_1 == null || waveComputeShader == null || Mathf.Approximately(delta, 0f))
            return;

        radius = Mathf.Max(radius, 0f);
        cx = Mathf.Clamp(cx, 0f, heightmapRes - 1);
        cy = Mathf.Clamp(cy, 0f, heightmapRes - 1);

        waveComputeShader.SetTexture(kernel_InjectGaussian, "_InjectionTarget", H_1);
        waveComputeShader.SetTexture(kernel_InjectGaussian, "_SolidMask", maskRT);
        waveComputeShader.SetVector("_InjectionCenter", new Vector4(cx, cy, 0f, 0f));
        waveComputeShader.SetFloat("_InjectionDelta", delta);
        waveComputeShader.SetFloat("_InjectionSigma", radius);
        waveComputeShader.SetBool(
            "_InjectionVolumeCompensation",
            injectionVolumeCompensation);
        waveComputeShader.SetFloat(
            "_InjectionCompensationScale",
            injectionCompensationScale);

        int groups = Mathf.CeilToInt(heightmapRes / 8.0f);
        waveComputeShader.Dispatch(kernel_InjectGaussian, groups, groups, 1);
    }

    void HandleMouseInput()
    {
        bool pressed = Input.GetMouseButtonDown(0);
        bool holding = holdToInject &&
                       Input.GetMouseButton(0) &&
                       Time.time >= nextInjectTime;

        if (!pressed && !holding)
            return;

        Camera configuredCamera = mainCamera != null ? mainCamera : Camera.main;
        if (configuredCamera != null &&
            TryInjectFromCamera(configuredCamera))
        {
            if (holding)
                nextInjectTime = Time.time + injectInterval;
            return;
        }

        // mainCamera 可能绑定到另一个显示相机；未命中时再用 MainCamera 兜底。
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
        if (hits.Length == 0)
            return false;

        // 不要求地形必须是第一个碰撞体，避免范围内其他物体遮挡点击。
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit hit in hits)
        {
            Terrain hitTerrain = hit.collider.GetComponent<Terrain>();
            if (hitTerrain != terrain)
                continue;

            if (!WorldToHeightmap(hit.point, out int hx, out int hy))
                return false;

            InjectGaussianGPU(hx, hy, clickIntensity, clickRadius);
            return true;
        }

        return false;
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

        hx = Mathf.Clamp(Mathf.RoundToInt(u * (heightmapRes - 1)), 0, heightmapRes - 1);
        hy = Mathf.Clamp(Mathf.RoundToInt(v * (heightmapRes - 1)), 0, heightmapRes - 1);
        return true;
    }

    // 辅助：快速创建 Compute Shader 用的 RT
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

    // 辅助：清空 RT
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
        if (TerrainHeightRT != null) TerrainHeightRT.Release();
        if (maskRT != null) maskRT.Release();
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
