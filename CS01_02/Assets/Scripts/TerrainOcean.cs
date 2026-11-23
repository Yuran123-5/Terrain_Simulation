using UnityEngine;

// Ocean surface generated with a Phillips spectrum + IFFT.
// Requires a Terrain component (its heightmap is used to display the waves).
public class TerrainOcean : MonoBehaviour
{
    [Header("FFT / Spectrum")]
    public int fftSize = 256;
    public float domainLength = 500f;
    public float gravity = 9.81f;
    public float waterDepth = 50f;
    public float windSpeed = 8f;
    [Range(-3.14159f, 3.14159f)] public float windDirRad = 0f;
    public float phillipsA = 0.0081f;
    public float shortWaveFade = 1f;

    [Header("Terrain")]
    public Terrain terrain;
    public float heightScale = 10f;
    [Tooltip("Normalized base height of the water surface (0..1)")]
    [Range(0f, 1f)] public float seaLevel = 0.5f;

    [Header("Waves")]
    [Tooltip("Final wave amplitude multiplier. Ignored when autoScale is on.")]
    public float waveAmplitude = 1f;
    [Tooltip("Normalize the wave height to the terrain automatically, so the surface is always visible.")]
    public bool autoScale = true;

    [Header("Compute Shaders")]
    public ComputeShader spectrumCS;
    public ComputeShader fftCS;

    // Frequency domain render textures
    private RenderTexture h0KRT;        // xy = h0(k), zw = conj(h0(-k))
    private RenderTexture wavesDataRT;  // (kx, 1/|k|, kz, omega)
    private RenderTexture htFreqRT;     // h(k, t)

    // Ping-pong buffers for the 2D FFT
    private RenderTexture fftBuffer0;
    private RenderTexture fftBuffer1;
    private RenderTexture fftResult;

    private Texture2D gaussianNoiseTex;
    private Texture2D readbackTex;
    private Color[] readback;

    private int kernelInitSpec;
    private int kernelTimeSpec;
    private int kernelFFTHorizontal;
    private int kernelFFTVertical;

    private float activeHeightScale;   // terrain height actually used (autoScale may raise it)
    private int size;           // actual FFT resolution (power of two)
    private int heightRes;      // terrain heightmap resolution
    private float[,] heights;
    private bool ready;

    // Diagnostics
    private float nextDiagTime;
    private int diagCount;
    private float lastRawMin, lastRawMax;
    private float lastHeightMin, lastHeightMax;
    private int badSamples;
    private float lastHtMax;

    void Start()
    {
        if (terrain == null) terrain = GetComponent<Terrain>();
        if (terrain == null)
        {
            Debug.LogError("[TerrainOcean] No Terrain found. Add a Terrain component or assign one.");
            enabled = false;
            return;
        }
        if (spectrumCS == null || fftCS == null)
        {
            Debug.LogError("[TerrainOcean] Please assign Spectrum.compute and FFT.compute.");
            enabled = false;
            return;
        }

        if (!Mathf.IsPowerOfTwo(fftSize))
        {
            int fixedSize = Mathf.ClosestPowerOfTwo(Mathf.Max(fftSize, 8));
            Debug.LogWarning("[TerrainOcean] fftSize must be a power of two, using " + fixedSize);
            fftSize = fixedSize;
        }
        size = Mathf.Max(fftSize, 8);

        SetupTerrain();
        AllocateTextures();
        SetupKernels();
        GenerateGaussianNoise();
        GenerateH0();

        LogSetup();
        ready = true;
    }

    void SetupTerrain()
    {
        TerrainData td = terrain.terrainData;
        int targetRes = size + 1;

        if (td.heightmapResolution != targetRes)
        {
            // Changing the resolution is editor-only; if it is refused we resample below.
            try
            {
                td.heightmapResolution = targetRes;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[TerrainOcean] Could not set heightmap resolution: " + e.Message);
            }
        }

        activeHeightScale = heightScale;
        if (autoScale)
        {
            // A 500 m wide terrain that is only 2 m tall is visually flat; enforce a
            // sensible aspect so the waves can actually be seen.
            float minHeight = Mathf.Max(domainLength * 0.02f, 1f);
            if (activeHeightScale < minHeight)
            {
                Debug.Log("[TerrainOcean] autoScale: terrain height " + activeHeightScale + " m is too flat for a "
                          + domainLength + " m domain, using " + minHeight + " m.");
                activeHeightScale = minHeight;
            }
        }

        td.size = new Vector3(domainLength, activeHeightScale, domainLength);

        heightRes = td.heightmapResolution;
        heights = td.GetHeights(0, 0, heightRes, heightRes);

        readbackTex = new Texture2D(size, size, TextureFormat.RGBAFloat, false, true);
        readbackTex.filterMode = FilterMode.Point;
        readback = new Color[size * size];
    }

    void AllocateTextures()
    {
        h0KRT = CreateRT(size, RenderTextureFormat.ARGBFloat); h0KRT.name = "h0K";
        wavesDataRT = CreateRT(size, RenderTextureFormat.ARGBFloat); wavesDataRT.name = "waves";
        htFreqRT = CreateRT(size, RenderTextureFormat.ARGBFloat); htFreqRT.name = "ht";
        fftBuffer0 = CreateRT(size, RenderTextureFormat.ARGBFloat); fftBuffer0.name = "fft0";
        fftBuffer1 = CreateRT(size, RenderTextureFormat.ARGBFloat); fftBuffer1.name = "fft1";
    }

    RenderTexture CreateRT(int res, RenderTextureFormat format)
    {
        RenderTexture rt = new RenderTexture(res, res, 0, format, RenderTextureReadWrite.Linear);
        rt.enableRandomWrite = true;
        rt.wrapMode = TextureWrapMode.Repeat;
        rt.filterMode = FilterMode.Point;
        rt.useMipMap = false;
        rt.Create();
        return rt;
    }

    void SetupKernels()
    {
        kernelInitSpec = spectrumCS.FindKernel("CalculateInitialSpectrum");
        kernelTimeSpec = spectrumCS.FindKernel("CalculateTimeSpectrum");
        kernelFFTHorizontal = fftCS.FindKernel("FFTHorizontal");
        kernelFFTVertical = fftCS.FindKernel("FFTVertical");

        if (kernelInitSpec < 0) Debug.LogError("[TerrainOcean] Kernel 'CalculateInitialSpectrum' not found!");
        if (kernelTimeSpec < 0) Debug.LogError("[TerrainOcean] Kernel 'CalculateTimeSpectrum' not found!");
        if (kernelFFTHorizontal < 0) Debug.LogError("[TerrainOcean] Kernel 'FFTHorizontal' not found!");
        if (kernelFFTVertical < 0) Debug.LogError("[TerrainOcean] Kernel 'FFTVertical' not found!");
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
                float u1 = Mathf.Max(Random.value, 1e-6f);
                float u2 = Random.value;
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
        spectrumCS.SetInt("_Size", size);
        spectrumCS.SetFloat("_DomainLength", domainLength);
        spectrumCS.SetFloat("_Gravity", gravity);
        spectrumCS.SetFloat("_Depth", waterDepth);
        spectrumCS.SetFloat("_WindSpeed", windSpeed);
        spectrumCS.SetFloat("_WindDirRad", windDirRad);
        spectrumCS.SetFloat("_PhillipsA", phillipsA);
        spectrumCS.SetFloat("_ShortWaveFade", shortWaveFade);

        spectrumCS.SetTexture(kernelInitSpec, "_GaussianNoiseTex", gaussianNoiseTex);
        spectrumCS.SetTexture(kernelInitSpec, "_H0K", h0KRT);
        spectrumCS.SetTexture(kernelInitSpec, "_WavesData", wavesDataRT);

        int group = size / 8;
        spectrumCS.Dispatch(kernelInitSpec, group, group, 1);
    }

    // One-shot startup diagnostics so problems are visible in the Console.
    void LogSetup()
    {
        float h0Max = SampleTextureMax(h0KRT, 64);
        Debug.Log("[TerrainOcean] h0K " + TexStats(h0KRT) + "  wavesData " + TexStats(wavesDataRT) + "  fftBuf1(unwritten) " + TexStats(fftBuffer1));
        Debug.LogFormat(
            "[TerrainOcean] startup: fft={0} terrainRes={1} terrainSize={2} kernels init/time/h/v = {3}/{4}/{5}/{6} h0Max={7:E2} phillipsA={8} waveAmplitude={9} autoScale={10} heightScale={11}->{12}",
            size, heightRes, terrain.terrainData.size,
            kernelInitSpec, kernelTimeSpec, kernelFFTHorizontal, kernelFFTVertical,
            h0Max, phillipsA, waveAmplitude, autoScale, heightScale, activeHeightScale);

        if (h0Max <= 0f)
            Debug.LogError("[TerrainOcean] Initial spectrum is empty (h0 = 0). The gaussian noise texture or the spectrum kernel is not working.");

        if (waveAmplitude <= 0.0001f)
            Debug.LogWarning("[TerrainOcean] waveAmplitude is 0, the surface will stay flat. Set it to ~1 in the Inspector.");
    }

    // Full-texture statistics: catches NaN holes that a small corner sample misses.
    string TexStats(RenderTexture src)
    {
        Texture2D tmp = new Texture2D(size, size, TextureFormat.RGBAFloat, false, true);
        RenderTexture.active = src;
        tmp.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
        tmp.Apply(false, false);
        RenderTexture.active = null;

        Color[] px = tmp.GetPixels();
        int nan = 0, zero = 0;
        float mn = float.MaxValue, mx = float.MinValue;
        for (int i = 0; i < px.Length; i++)
        {
            float v = px[i].r;
            if (float.IsNaN(v) || float.IsInfinity(v)) { nan++; continue; }
            if (v == 0f) zero++;
            if (v < mn) mn = v;
            if (v > mx) mx = v;
        }
        Color p0 = px[0], p1 = px[size + 1];
        string probe = "p00 r=" + p0.r.ToString("F1") + " g=" + p0.g.ToString("F1") + " z=" + p0.b.ToString("F1") + " w=" + p0.a.ToString("F1")
                     + " | p11 r=" + p1.r.ToString("F1") + " g=" + p1.g.ToString("F1") + " z=" + p1.b.ToString("F1") + " w=" + p1.a.ToString("F1");
        Destroy(tmp);
        return string.Format("[{0:F1},{1:F1}] nan={2} zero={3}/{4} {5}", mn, mx, nan, zero, px.Length, probe);
    }

    float SampleTextureMax(RenderTexture src, int block)
    {
        block = Mathf.Clamp(block, 1, size);
        Texture2D tmp = new Texture2D(block, block, TextureFormat.RGBAFloat, false, true);
        RenderTexture.active = src;
        tmp.ReadPixels(new Rect(0, 0, block, block), 0, 0, false);
        tmp.Apply(false, false);
        RenderTexture.active = null;

        Color[] px = tmp.GetPixels();
        float m = 0f;
        for (int i = 0; i < px.Length; i++)
        {
            float v = Mathf.Abs(px[i].r) + Mathf.Abs(px[i].g) + Mathf.Abs(px[i].b) + Mathf.Abs(px[i].a);
            if (v > m) m = v;
        }
        Destroy(tmp);
        return m;
    }

    void Update()
    {
        if (!ready) return;

        int group = size / 8;
        bool doDiag = (diagCount < 3 && Time.time >= nextDiagTime);

        // 1. Frequency domain height field for the current time.
        spectrumCS.SetInt("_Size", size);
        spectrumCS.SetFloat("_Time", Time.time);
        spectrumCS.SetTexture(kernelTimeSpec, "_H0K", h0KRT);
        spectrumCS.SetTexture(kernelTimeSpec, "_WavesData", wavesDataRT);
        spectrumCS.SetTexture(kernelTimeSpec, "_Ht", htFreqRT);
        spectrumCS.Dispatch(kernelTimeSpec, group, group, 1);

        // Sample the spectrum before the IFFT overwrites that texture.
        if (doDiag) lastHtMax = SampleTextureMax(htFreqRT, 64);

        // 2. IFFT: frequency domain -> spatial domain.
        RunIFFT(htFreqRT);

        // 3. Copy the height field into the terrain.
        WriteHeightsToTerrain(fftResult);

        if (doDiag)
        {
            nextDiagTime = Time.time + 0.5f;
            diagCount++;
            float finalMax64 = SampleTextureMax(fftResult, 64);
            float finalMaxFull = SampleTextureMax(fftResult, size);
            Debug.LogFormat(
                "[TerrainOcean] t={0:F2} htMax={1:E2} final64={2:E2} finalFull={3:E2} rawHeight[m]=[{4:F3}, {5:F3}] terrainHeight=[{6:F3}, {7:F3}] bad={8}/{9}",
                Time.time, lastHtMax, finalMax64, finalMaxFull, lastRawMin, lastRawMax, lastHeightMin, lastHeightMax, badSamples, heightRes * heightRes);
            if (badSamples > 0)
                Debug.LogError("[TerrainOcean] The IFFT output contains NaN/Inf. Check the compute shaders.");
            if (Mathf.Abs(lastRawMax - lastRawMin) < 1e-5f)
                Debug.LogWarning("[TerrainOcean] IFFT output is flat: no wave data reached the terrain (compute chain or amplitude is zero).");
        }
    }

    // Trace the FFT stage by stage on the first frame.
    private bool fftTrace = true;

    void RunIFFT(RenderTexture freqSrc)
    {
        int N = size;
        int stages = Mathf.RoundToInt(Mathf.Log(N, 2f));
        int group = N / 8;

        fftCS.SetInt("_Size", N);
        fftCS.SetInt("_Direction", 0); // inverse transform: e^{+i}

        // No Graphics.CopyTexture here: the first stage reads the time spectrum
        // directly, then the buffers are ping-ponged. (CopyTexture between
        // random-write float RTs silently produced garbage/NaN on some drivers.)
        RenderTexture src = freqSrc;
        RenderTexture dst = fftBuffer0;

        if (fftTrace)
        {
            Debug.Log("[TerrainOcean] IFFT input(" + src.name + ") " + TexStats(src) + "  dst(" + dst.name + ") " + TexStats(dst));
        }

        // Rows, then columns, one butterfly stage per dispatch.
        for (int s = 0; s < stages; s++)
        {
            fftCS.SetInt("_Stage", s);
            fftCS.SetTexture(kernelFFTHorizontal, "_BufferIn", src);
            fftCS.SetTexture(kernelFFTHorizontal, "_BufferOut", dst);
            fftCS.Dispatch(kernelFFTHorizontal, group, 1, N);
            Swap(ref src, ref dst);
            if (fftTrace && s == stages - 1) Debug.Log("[TerrainOcean] after row pass " + TexStats(src));
        }
        for (int s = 0; s < stages; s++)
        {
            fftCS.SetInt("_Stage", s);
            fftCS.SetTexture(kernelFFTVertical, "_BufferIn", src);
            fftCS.SetTexture(kernelFFTVertical, "_BufferOut", dst);
            fftCS.Dispatch(kernelFFTVertical, 1, group, N);
            Swap(ref src, ref dst);
            if (fftTrace) Debug.Log("[TerrainOcean] col stage " + s + " out " + TexStats(src));
        }
        fftTrace = false;

        // 2 * stages swaps (an even number) -> the result is in freqSrc again.
        fftResult = src;
    }

    static void Swap(ref RenderTexture a, ref RenderTexture b)
    {
        RenderTexture t = a;
        a = b;
        b = t;
    }

    void WriteHeightsToTerrain(RenderTexture heightRT)
    {
        RenderTexture.active = heightRT;
        readbackTex.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
        readbackTex.Apply(false, false);
        RenderTexture.active = null;

        readback = readbackTex.GetPixels();

        float invSize = 1f / (size * size);              // IFFT normalization
        float invHeight = 1f / Mathf.Max(activeHeightScale, 1e-4f);
        float step = (heightRes > 1) ? (float)(size - 1) / (heightRes - 1) : 0f;

        // Wave gain (meters per IFFT unit). autoScale keeps the visible height constant.
        float gain = waveAmplitude;
        if (autoScale)
        {
            float sum2 = 0f;
            int n = 0;
            for (int i = 0; i < readback.Length; i++)
            {
                float v = readback[i].r * invSize;
                if (float.IsNaN(v) || float.IsInfinity(v)) continue;
                sum2 += v * v;
                n++;
            }
            float rms = (n > 0) ? Mathf.Sqrt(sum2 / n) : 0f;
            gain = (rms > 1e-5f) ? (activeHeightScale * 0.08f / rms) : 0f;
        }

        lastRawMin = float.MaxValue; lastRawMax = float.MinValue;
        lastHeightMin = float.MaxValue; lastHeightMax = float.MinValue;
        badSamples = 0;

        for (int y = 0; y < heightRes; y++)
        {
            int sy = Mathf.Clamp(Mathf.RoundToInt(y * step), 0, size - 1);
            for (int x = 0; x < heightRes; x++)
            {
                int sx = Mathf.Clamp(Mathf.RoundToInt(x * step), 0, size - 1);
                float hMeters = readback[sy * size + sx].r * invSize;
                if (float.IsNaN(hMeters) || float.IsInfinity(hMeters))
                {
                    hMeters = 0f;
                    badSamples++;
                }
                float h = seaLevel + hMeters * gain * invHeight;
                heights[y, x] = Mathf.Clamp01(h);

                if (hMeters < lastRawMin) lastRawMin = hMeters;
                if (hMeters > lastRawMax) lastRawMax = hMeters;
                if (h < lastHeightMin) lastHeightMin = h;
                if (h > lastHeightMax) lastHeightMax = h;
            }
        }

        terrain.terrainData.SetHeights(0, 0, heights);
    }

    void OnDestroy()
    {
        ReleaseRT(h0KRT);
        ReleaseRT(wavesDataRT);
        ReleaseRT(htFreqRT);
        ReleaseRT(fftBuffer0);
        ReleaseRT(fftBuffer1);

        if (gaussianNoiseTex != null) Destroy(gaussianNoiseTex);
        if (readbackTex != null) Destroy(readbackTex);
    }

    void ReleaseRT(RenderTexture rt)
    {
        if (rt != null)
        {
            rt.Release();
            Destroy(rt);
        }
    }
}
