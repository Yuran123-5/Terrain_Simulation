using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class ShallowWave : MonoBehaviour
{
    private Terrain terrain;
    private TerrainData terrainData;
    private int heightmapRes;
    private int count=1;
    [Range(0,1)]
    public float Intensity = 1f;
    [Header("地形尺寸")]
    public int terrainSize = 1024;      // 地形世界大小（宽/深）
    public int terrainHeight = 60;      // 地形最大高度
    [Header("浅水方程参数")]
    public float Damping = 0.8f;
    public float alpha;
    public float beta;
    [Header("相机配置")]
    public Camera maskCamera;
    private RenderTexture maskRT;
    private Texture2D maskTex;
    [Header("固体遮罩")]
    [Tooltip("只有该层上的物体会被遮罩相机识别为固体。")]
    public string solidLayerName = "Solid";
    public LayerMask solidLayers;
    [Range(0f, 1f)]
    public float solidGrayThreshold = 0.5f;
    [Tooltip("勾选后在 Game 视图左上角显示最终的二值固体遮罩。")]
    public bool showSolidMaskOverlay = false;
    private Texture2D solidMaskDebugTex;
    [Header("鼠标交互")]
    public Camera mainCamera;            
    public float clickIntensity = 0.05f; 
    public bool holdToInject = true;      
    public float injectInterval = 0.05f;  
    public float clickRadius = 1.5f;
    [Header("人物交互")]
    public GameObject player;
    public float moveSpeed = 20f;
    [Header("玩家尾迹扰动")]
    [Tooltip("单次注入强度，持续注入会累积，务必很小。")]
    public float playerWakeIntensity = 0.008f;
    [Tooltip("圆形扰动半径（格）。")]
    public float playerWakeRadius = 2f;
    [Tooltip("注入间隔（秒），避免每帧叠加。")]
    public float playerWakeInterval = 0.04f;
    [Tooltip("静止时是否也在脚下生成扰动。")]
    public bool wakeWhenIdle = false;

    private float nextPlayerWakeTime = 0f;

    private float nextInjectTime = 0f;
    public List<Vector2> solidMask_vec=new List<Vector2>();
    private float[,] solidMask;
    private float[,] h0;
    private float[,] h1;
    private float[,] h2;
    // Start is called before the first frame update
    void Start()
    {
        terrain = GetComponent<Terrain>();
        terrainData = terrain.terrainData;
        terrainData.heightmapResolution = 257;
        terrainData.size = new Vector3(terrainSize, terrainHeight, terrainSize);
        heightmapRes = terrainData.heightmapResolution;

        h0 = new float[heightmapRes, heightmapRes];
        InitFloat2(ref h0);
        h1 = new float[heightmapRes, heightmapRes];
        InitFloat2(ref h1);
        h2 = new float[heightmapRes, heightmapRes];
        InitFloat2(ref h2);
        solidMask = new float[heightmapRes, heightmapRes];
        InitFloat2(ref solidMask);

        InitMaskCamera(ref maskCamera);
        ReadMaskFromCamera_Sync();
        RebuildSolidMaskList();
        LogSolidMaskStats();
    }

    void RebuildSolidMaskList()
    {
        solidMask_vec.Clear();
        for (int y = 0; y < heightmapRes; y++)
        {
            for (int x = 0; x < heightmapRes; x++)
            {
                if (solidMask[y, x] > 0.5f)
                {
                    solidMask_vec.Add(new Vector2(x, y));
                }
            }
        }
    }

    // Update is called once per frame
    void Update()
    {
        if(Input.GetKeyDown(KeyCode.Space))
        {
            for (int i = 0; i < count; i++)
            {
                float x, y;
                do
                {
                    x = Random.Range(0, heightmapRes);
                    y = Random.Range(0, heightmapRes);
                } while (solidMask[(int)y,(int)x]>0.5f);
                InjectDisturbance(x, y, Intensity);
            }
            count++;
            count= Mathf.Clamp(count, 1, 128);
        }
        HandleMouseInput();
        ShallowWaveFunction();
        PlayerMove();
    }
   void PlayerMove()
{
    if (player == null) return;

    float x = Input.GetAxisRaw("Horizontal");
    float z = Input.GetAxisRaw("Vertical");
    Vector3 dir = new Vector3(x, 0, z);
    bool moving = dir.sqrMagnitude > 0.001f;

    // 1) 移动：必须乘 deltaTime
    if (moving)
    {
        dir = dir.normalized;
        player.transform.position += dir * moveSpeed * Time.deltaTime;
    }

    // 2) 脚下持续生成圆形扰动（按间隔节流）
    if ((moving || wakeWhenIdle) && Time.time >= nextPlayerWakeTime)
    {
        if (WorldToHeightmap(player.transform.position+Vector3.forward*5, out int hx, out int hy))
        {
            InjectGaussian(hx, hy, playerWakeIntensity, playerWakeRadius);
            nextPlayerWakeTime = Time.time + playerWakeInterval;
        }
    }
}

    void InitFloat2(ref float[,] h)
    {
        for(int x=0;x<heightmapRes;x++)
        {
            for(int y=0;y<heightmapRes;y++)
            {
                h[x,y] = 0;
            }
        }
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
    void ShallowWaveFunction()
    {
        for (int y = 0; y < heightmapRes; y++)
        {
            for (int x = 0; x < heightmapRes; x++)
            {
                // 固体内部不参与波动，防止水波穿入障碍物。
                if (solidMask[y, x] > 0.5f)
                {
                    h0[y, x] = h1[y, x];
                    continue;
                }

                float h_t1 = h1[y, x];
                float h_t2 = h2[y, x];
                float h4n = 0;
                // 固体格的“虚拟邻格值”使用当前格水位。
                // 这相当于边界两侧水位相同，即零法向梯度，波遇到固体会反射回来。
                h4n += GetGridValue(x - 1, y, h1, h_t1);
                h4n += GetGridValue(x + 1, y, h1, h_t1);
                h4n += GetGridValue(x, y - 1, h1, h_t1);
                h4n += GetGridValue(x, y + 1, h1, h_t1);

                float newH = Damping * (h_t1 + beta * (h_t1 - h_t2) + alpha * (h4n - 4f * h_t1));
                h0[y, x] = newH;
            }
        }
        var temp = h2;
        h2 = h1;
        h1 = h0;
        h0 = temp;
        terrainData.SetHeights(0, 0, h1);
    }

    float GetGridValue(int x, int y, float[,] map, float boundaryHeight)
    {
        // 地形外部继续使用镜像边界。
        if (x < 0 || x > heightmapRes - 1 || y < 0 || y > heightmapRes - 1)
        {
            int mx = x < 0 ? -x : x > heightmapRes - 1 ? 2 * heightmapRes - 2 - x : x;
            int my = y < 0 ? -y : y > heightmapRes - 1 ? 2 * heightmapRes - 2 - y : y;

            // 镜像位置恰好落在固体上时，也按反射边界处理。
            if (IsSolid(mx, my))
                return boundaryHeight;

            return map[my, mx];
        }

        // 原来的 return 0f 等价于吸能边界；返回当前水位才会形成反射。
        if (IsSolid(x, y))
            return boundaryHeight;

        return map[y, x];
    }

    public void InjectDisturbance(float x, float y, float delta)
    {
        int resY = h1.GetLength(0);
        int resX = h1.GetLength(1);
        int i = Mathf.FloorToInt(x);
        int j = Mathf.FloorToInt(y);
        i = Mathf.Clamp(i, 0, resX - 2);
        j = Mathf.Clamp(j, 0, resY - 2);
        float u = x - i;
        float v = y - j;
        if (!IsSolid(i, j))
            h1[j, i] += delta * (1 - u) * (1 - v);
        if (!IsSolid(i + 1, j))
            h1[j, i + 1] += delta * u * (1 - v);
        if (!IsSolid(i, j + 1))
            h1[j + 1, i] += delta * (1 - u) * v;
        if (!IsSolid(i + 1, j + 1))
            h1[j + 1, i + 1] += delta * u * v;
    }
    public void InjectGaussian(float cx, float cy, float delta, float radius)
    {
        int r = Mathf.CeilToInt(radius);
        int ix = Mathf.RoundToInt(cx);
        int iy = Mathf.RoundToInt(cy);
        float twoSigma2 = 2f * radius * radius;

        for (int dy = -r; dy <= r; dy++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                int x = ix + dx;
                int y = iy + dy;
                if (x < 0 || x >= heightmapRes || y < 0 || y >= heightmapRes) continue;
                if (solidMask[y, x] > 0.5f) continue;   // 不往固体里灌

                float w = Mathf.Exp(-(dx * dx + dy * dy) / twoSigma2);
                h1[y, x] += delta * w;
            }
        }
    }
    bool IsSolid(int x, int y)
    {
        return solidMask[y, x] > 0.5f;
    }
    void ReadMaskFromCamera_Sync()
    {
        int res = heightmapRes;

        // 1. 相机渲染到 RT（只渲染一次）
        if (maskRT == null)
        {
            maskRT = new RenderTexture(res, res, 0, RenderTextureFormat.R8);
            maskRT.Create();
            maskCamera.targetTexture = maskRT;
        }
        maskCamera.Render();

        // 2. RT → Texture2D（同步回读）
        RenderTexture previousActive = RenderTexture.active;
        RenderTexture.active = maskRT;
        if (maskTex == null)
        {
            maskTex = new Texture2D(res, res, TextureFormat.R8, false);
            maskTex.filterMode = FilterMode.Point;
            maskTex.wrapMode = TextureWrapMode.Clamp;
        }
        maskTex.ReadPixels(new Rect(0, 0, res, res), 0, 0);
        maskTex.Apply();
        RenderTexture.active = previousActive;

        // 3. 每个格点只读取对应的那个像素，不能使用双线性插值。
        Color32[] pixels = maskTex.GetPixels32();
        Color32[] debugPixels = new Color32[res * res];
        int solidThreshold = Mathf.RoundToInt(solidGrayThreshold * 255f);

        for (int y = 0; y < res; y++)
        {
            for (int x = 0; x < res; x++)
            {
                int index = y * res + x;
                bool isSolid = pixels[index].r > solidThreshold;
                solidMask[y, x] = isSolid ? 1f : 0f;
                debugPixels[index] = isSolid
                    ? new Color32(255, 255, 255, 255)
                    : new Color32(0, 0, 0, 255);
            }
        }

        // 这张纹理是最终判定结果，不是相机原始画面，可用于明确检查固体格。
        if (solidMaskDebugTex == null)
        {
            solidMaskDebugTex = new Texture2D(res, res, TextureFormat.RGBA32, false);
            solidMaskDebugTex.filterMode = FilterMode.Point;
            solidMaskDebugTex.wrapMode = TextureWrapMode.Clamp;
        }
        solidMaskDebugTex.SetPixels32(debugPixels);
        solidMaskDebugTex.Apply();
    }

    [ContextMenu("重新读取固体遮罩")]
    public void RefreshSolidMask()
    {
        if (maskCamera == null || terrain == null) return;

        ReadMaskFromCamera_Sync();
        RebuildSolidMaskList();
        LogSolidMaskStats();
    }

    [ContextMenu("输出固体遮罩统计")]
    public void LogSolidMaskStats()
    {
        int total = heightmapRes * heightmapRes;
        float percent = total > 0 ? solidMask_vec.Count * 100f / total : 0f;
        Debug.Log(
            $"固体遮罩：{solidMask_vec.Count:N0} / {total:N0} 格 " +
            $"({percent:F2}%)，Layer = {solidLayers.value}（{solidLayerName}）");
    }

    void OnGUI()
    {
        if (!showSolidMaskOverlay || solidMaskDebugTex == null) return;

        GUI.DrawTexture(new Rect(10f, 10f, 257f, 257f), solidMaskDebugTex, ScaleMode.ScaleToFit, false);
        GUI.Label(
            new Rect(10f, 270f, 400f, 24f),
            $"白色=固体  固体格：{solidMask_vec.Count:N0}");
    }

    void OnDestroy()
    {
        if (maskRT != null)
            maskRT.Release();
    }

    void HandleMouseInput()
    {
        bool pressed = Input.GetMouseButtonDown(0);
        bool holding = holdToInject && Input.GetMouseButton(0) && Time.time >= nextInjectTime;

        if (!pressed && !holding) return;

        Camera cam = mainCamera != null ? mainCamera : Camera.main;
        if (cam == null) return;

        Ray ray = cam.ScreenPointToRay(Input.mousePosition);

        // 用 TerrainCollider 求交，能正确命中起伏地形表面
        if (!Physics.Raycast(ray, out RaycastHit hit, 5000f)) return;
        if (hit.collider.GetComponent<Terrain>() != terrain) return;  // 只接受地形

        if (!WorldToHeightmap(hit.point, out int hx, out int hy)) return;

        // 注入
        if (clickRadius > 0f)
            InjectGaussian(hx, hy, clickIntensity, clickRadius);
        else
            InjectDisturbance(hx, hy, clickIntensity);

        if (holding) nextInjectTime = Time.time + injectInterval;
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
        float h0 = h00 * (1 - u) + h10 * u;
        float h1 = h01 * (1 - u) + h11 * u;
        return h0 * (1 - v) + h1 * v;
    }
    bool WorldToHeightmap(Vector3 worldPos, out int hx, out int hy)
    {
        Vector3 size = terrain.terrainData.size;

        // 用 InverseTransformPoint 兼容地形旋转；Terrain 的 pivot 在左下角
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

}
