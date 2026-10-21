using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.GlobalIllumination;

public class sortArr : MonoBehaviour
{
    public int count;
    public List<GameObject> lights = new List<GameObject>();
    public GameObject prefab;
    public GameObject mainP;
    public int edge;
    public int size;

    Vector3 center;
    void Start()
    {
        for (int i = 0; i < count; i++)
        {   
            GameObject obj=Instantiate(prefab,center, Quaternion.identity);
            lights.Add(obj);
            Light lg = obj.GetComponent<Light>();
            Vector3 rgb = Random.insideUnitSphere;
            lg.color = new Color(rgb.x, rgb.y, rgb.z, 1);
        }
        center = mainP.transform.localPosition;
        int cnt = 1;
        while (Mathf.Pow(2 * cnt + 1, 3)-1 < lights.Count)
        {
            cnt++;
        }
        edge = cnt;
    }

    // Update is called once per frame
    void Update()
    {
        int index = 0;
        for (int i = edge; i >= -edge; i--)
        {
            for (int j = edge; j >= -edge; j--)
            {
                for (int k = edge; k >= -edge; k--)
                {
                    if (i == 0 && j == 0 && k == 0)
                        continue;
                    else if (index < lights.Count)
                    {
                        size = size < 1 ? 1 : size;
                        lights[index].transform.position = center + new Vector3(i * size, j * size, k * size);
                        index++;
                    }
                }
            }
        }
    }
}
