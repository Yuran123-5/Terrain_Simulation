using UnityEngine;

[RequireComponent(typeof(MeshRenderer))]
public class FragmentationController : MonoBehaviour
{
    [Header("∆∆ÀÈ…Ë÷√")]
    public KeyCode triggerKey = KeyCode.Space;
    public Vector3 explosionCenter;
    public float gravity = 9.8f;
    public float explosionForce = 8f;
    public float lifeTime = 2.5f;
    public float rotationSpeed = 2f;
    public float scaleDecay = 0.5f;

    private Material matInstance;
    private bool isBreak = false;
    private float breakTime;

    void Start()
    {
        matInstance = GetComponent<MeshRenderer>().material;
    }

    void Update()
    {
        if (Input.GetKeyDown(triggerKey) && !isBreak)
        {
            TriggerBreak();
        }

        if (isBreak)
        {
            float t = Time.time - breakTime;
            matInstance.SetFloat("_BreakTime", breakTime);
            matInstance.SetVector("_ExplosionCenter", explosionCenter);
            matInstance.SetFloat("_Gravity", gravity);
            matInstance.SetFloat("_ExplosionForce", explosionForce);
            matInstance.SetFloat("_LifeTime", lifeTime);
            matInstance.SetFloat("_RotationSpeed", rotationSpeed);
            matInstance.SetFloat("_ScaleDecay", scaleDecay);
        }
    }

    void TriggerBreak()
    {
        isBreak = true;
        breakTime = Time.time;
    }
    private void OnCollisionEnter(Collision collision)
    {
        if (!isBreak)
        {
            TriggerBreak();
        }
    }
}
