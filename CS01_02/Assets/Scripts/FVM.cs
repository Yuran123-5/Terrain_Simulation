using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public class FVM : MonoBehaviour
{
    private Terrain terrain;
    private TerrainData terrainData;
    private int heightmapRes;

    [Header("地形数据")]
    public int terrainSize = 1024;
    public int terrainHeight = 60;
    public float heightScale = 10f;

    public float g = 9.8f;
    float[,] h, u, v, U1, U2, U3, F1, F2, F3, G1, G2, G3, z;
    float[] f1, f2, f3, g1, g2, g3;
    float dx, dy, dt, cfl = 0.8f;
    void Start()
    {
        terrain = GetComponent<Terrain>();
        terrainData = terrain.terrainData;
        terrainData.heightmapResolution = 257;
        terrainData.size = new Vector3(terrainSize, terrainHeight, terrainSize);
        heightmapRes = terrainData.heightmapResolution;

        CreateArr(ref h, heightmapRes, heightmapRes);
        CreateArr(ref u, heightmapRes, heightmapRes);
        CreateArr(ref v, heightmapRes, heightmapRes);
        CreateArr(ref U1, heightmapRes, heightmapRes);
        CreateArr(ref U2, heightmapRes, heightmapRes);
        CreateArr(ref U3, heightmapRes, heightmapRes);
        CreateArr(ref F1, heightmapRes, heightmapRes);
        CreateArr(ref G1, heightmapRes, heightmapRes);
        CreateArr(ref F2, heightmapRes, heightmapRes);
        CreateArr(ref G2, heightmapRes, heightmapRes);
        CreateArr(ref F3, heightmapRes, heightmapRes);
        CreateArr(ref G3, heightmapRes, heightmapRes);
        f1 = new float[(heightmapRes - 1) * heightmapRes];
        f2 = new float[(heightmapRes - 1) * heightmapRes];
        f3 = new float[(heightmapRes - 1) * heightmapRes];
        g1 = new float[(heightmapRes - 1) * heightmapRes];
        g2 = new float[(heightmapRes - 1) * heightmapRes];
        g3 = new float[(heightmapRes - 1) * heightmapRes];
        CreateArr(ref z, heightmapRes + 1, heightmapRes + 1);

        dx = 10.0f / heightmapRes;
        dy = 10.0f / heightmapRes;

        for (int i = 0; i < heightmapRes+1; i++)
        {
            for (int j = 0; j < heightmapRes+1; j++)
            {
                z[i, j] = 0;
            }
        }
        for (int i = 0; i < heightmapRes; i++)
        {
            for (int j = 0; j < heightmapRes; j++)
            {
                h[i, j] = 2;
                u[i, j] = 0;
                v[i, j] = 0;
                U1[i, j] = h[i, j];
                U2[i, j] = h[i, j] * u[i, j];
                U3[i, j] = h[i, j] * v[i, j];
                F1[i, j] = h[i, j] * u[i, j];
                F2[i, j] = h[i, j] * u[i, j] * u[i, j] + 0.5f * g * h[i, j] * h[i, j];
                F3[i, j] = h[i, j] * u[i, j] * v[i, j];
                G1[i, j] = h[i, j] * v[i, j];
                G2[i, j] = h[i, j] * u[i, j] * v[i, j];
                G3[i, j] = h[i, j] * v[i, j] * v[i, j] + 0.5f * g * h[i, j] * h[i, j];
            }
        }
    }
    void CreateArr(ref float[,] arr,int length,int width)
    {
        arr=new float[length,width];
    }
    // Update is called once per frame
    void Update()
    {
        
    }
    void FVMShallowWave()
    {
        for (int i = 0; i < heightmapRes; i++)
        {
            for (int j = 0; j < heightmapRes; j++)
            {
                var lamdaX = Mathf.Abs(u[i, j]) + Mathf.Sqrt(g * h[i, j]);
                var lamdaY = Mathf.Abs(v[i, j]) + Mathf.Sqrt(g * h[i, j]);
                dt = 0.5f * cfl * Mathf.Min(dx / lamdaX, dy / lamdaY);
                if (i != 0)
                {
                    var x = i - 1;
                    var y = j;
                    if (y != heightmapRes-1)
                    {
                        
                    }
                }
            } 
        }
    }
}
