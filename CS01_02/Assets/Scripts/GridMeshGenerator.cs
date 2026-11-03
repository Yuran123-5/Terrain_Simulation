using UnityEngine;

[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class GridMeshGenerator : MonoBehaviour
{
    [Header("网格参数")]
    [Tooltip("格子数量 N，N x N 的网格")]
    public int gridN = 10;
    [Tooltip("每个格子的尺寸")]
    public float cellSize = 1f;

    private Mesh _gridMesh;

    void Start()
    {
        GenerateGridMesh();
    }

    [ContextMenu("重新生成网格")]
    public void GenerateGridMesh()
    {
        if (gridN < 1) gridN = 1;

        _gridMesh = new Mesh();
        _gridMesh.name = $"Grid_{gridN}x{gridN}";

        int vertexCount = (gridN + 1) * (gridN + 1);
        Vector3[] vertices = new Vector3[vertexCount];
        Vector2[] uvs = new Vector2[vertexCount];

        // 顶点 + UV
        for (int y = 0; y <= gridN; y++)
        {
            for (int x = 0; x <= gridN; x++)
            {
                int idx = y * (gridN + 1) + x;
                vertices[idx] = new Vector3(x * cellSize, 0, y * cellSize);
                uvs[idx] = new Vector2((float)x / gridN, (float)y / gridN);
            }
        }

        // 三角形：每个格子 2 个三角，6 个索引
        int[] triangles = new int[gridN * gridN * 6];
        int triIndex = 0;
        for (int y = 0; y < gridN; y++)
        {
            for (int x = 0; x < gridN; x++)
            {
                int v0 = y * (gridN + 1) + x;
                int v1 = v0 + 1;
                int v2 = (y + 1) * (gridN + 1) + x;
                int v3 = v2 + 1;

                // 三角 1: v0, v2, v1
                triangles[triIndex++] = v0;
                triangles[triIndex++] = v2;
                triangles[triIndex++] = v1;
                // 三角 2: v1, v2, v3
                triangles[triIndex++] = v1;
                triangles[triIndex++] = v2;
                triangles[triIndex++] = v3;
            }
        }

        _gridMesh.vertices = vertices;
        _gridMesh.uv = uvs;
        _gridMesh.triangles = triangles;
        _gridMesh.RecalculateNormals();
        _gridMesh.RecalculateBounds();

        GetComponent<MeshFilter>().mesh = _gridMesh;
    }
}