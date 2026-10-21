using UnityEngine;
[RequireComponent(typeof(Camera))]
public class PostOutline : MonoBehaviour
{
    public Material outlineMat;
    void Start()
    {
        // 开启相机深度纹理 + 法线纹理
        GetComponent<Camera>().depthTextureMode |= DepthTextureMode.DepthNormals;
    }
    void OnRenderImage(RenderTexture src, RenderTexture dest)
    {
        if (outlineMat != null)
        {
            Graphics.Blit(src, dest, outlineMat);
        }
        else
        {
            Graphics.Blit(src, dest);
        }
    }
}
