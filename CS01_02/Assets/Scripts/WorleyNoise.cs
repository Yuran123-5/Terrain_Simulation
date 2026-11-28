using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class WorleyNoise : MonoBehaviour
{
    [Header("纹理设置")]
    public int size = 256;       // 纹理分辨率
    public int GridSize = 32;    // 每个格子像素宽度
    public int mood= 0;
    struct Point
    {
        public float x, y;
    }

    private List<List<Point>> points = new List<List<Point>>();
    private int cellCount;       // 横向纵向总格子数
    private int[] dx = { 0, -1, 1, 0, 0, -1, -1, 1, 1 };
    private int[] dy = { 0, 0, 0, -1, 1, -1, 1, -1, 1 };
    private float[,] num_arr;
    public Texture2D noiseTexture;

    void Start()
    {
        cellCount = size / GridSize;
        num_arr = new float[size, size];

        GeneratePointInGrid();  // 先生成每个格子里的特征点
        CalcWorley();           // 计算距离填充num_arr
        CreateTexture();        // 生成Texture2D
    }

    // 给每个格子生成一个随机特征点（像素空间坐标）
    void GeneratePointInGrid()
    {
        points.Clear();
        for (int i = 0; i < cellCount; i++)
        {
            points.Add(new List<Point>());
            for (int j = 0; j < cellCount; j++)
            {
                Point p = new Point();
                // 在这个格子内部随机，像素坐标
                p.x = i * GridSize + Random.Range(0f, GridSize);
                p.y = j * GridSize + Random.Range(0f, GridSize);
                points[i].Add(p);
            }
        }
    }

    void CalcWorley()
    {
        // 遍历每一个像素(i,j)
        for (int i = 0; i < size; i++)
        {
            for (int j = 0; j < size; j++)
            {
                int cellX = i / GridSize;
                int cellY = j / GridSize;

                List<float> disList = new List<float>();

                for (int dir = 0; dir < 9; dir++)
                {
                    int nx = cellX + dx[dir];
                    int ny = cellY + dy[dir];
                    int wrapX = 0;
                    int wrapY = 0;

                    if (nx < 0)
                    {
                        nx += cellCount;
                        wrapX = -cellCount * GridSize;
                    }
                    else if (nx >= cellCount)
                    {
                        nx -= cellCount;
                        wrapX = cellCount * GridSize;
                    }

                    if (ny < 0)
                    {
                        ny += cellCount;
                        wrapY = -cellCount * GridSize;
                    }
                    else if (ny >= cellCount)
                    {
                        ny -= cellCount;
                        wrapY = cellCount * GridSize;
                    }

                    Point p = points[nx][ny];
                    float dxPixel = (p.x + wrapX) - i;
                    float dyPixel = (p.y + wrapY) - j;
                    float dist = Mathf.Sqrt(dxPixel * dxPixel + dyPixel * dyPixel);
                    disList.Add(dist);
                }
                disList.Sort();
                float F1=disList[0];
                float F2=disList[1];
                if (mood == 0)
                    num_arr[i, j] = F1;
                else
                    num_arr[i, j] = F2 - F1;

            }
        }
    }

    void CreateTexture()
    {
        noiseTexture = new Texture2D(size, size);
        Color[] pixels = new Color[size * size];

        float maxDist = GridSize;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float val = num_arr[x, y];
                float gray = Mathf.Clamp01(val / maxDist);
                pixels[y * size + x] = new Color(gray, gray, gray);
            }
        }
        noiseTexture.SetPixels(pixels);
        noiseTexture.Apply();
        noiseTexture.wrapMode = TextureWrapMode.Clamp;

#if UNITY_EDITOR
        string path = "Assets/Textures/WorleyAuto.png";
        string folder = System.IO.Path.GetDirectoryName(path);
        if (!System.IO.Directory.Exists(folder))
            System.IO.Directory.CreateDirectory(folder);
        byte[] png = noiseTexture.EncodeToPNG();
        System.IO.File.WriteAllBytes(path, png);
        UnityEditor.AssetDatabase.Refresh();
#endif
    }
}
