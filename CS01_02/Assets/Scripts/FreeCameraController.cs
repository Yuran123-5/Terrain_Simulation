using UnityEngine;

[AddComponentMenu("Terrain Simulation/Free Camera Controller")]
[RequireComponent(typeof(Camera))]
[DisallowMultipleComponent]
public sealed class FreeCameraController : MonoBehaviour
{
    [Header("移动")]
    [Tooltip("相机的常规移动速度，单位为世界单位/秒。")]
    [Min(0f)] public float moveSpeed = 30f;

    [Tooltip("按住 Shift 时的速度倍率。")]
    [Min(1f)] public float sprintMultiplier = 3f;

    [Tooltip("开启后只在水平面移动，不会因为俯视而向水下移动。")]
    public bool moveOnHorizontalPlane = true;

    [Header("滚轮缩放")]
    [Tooltip("滚轮每格的缩放量。透视相机对应 FOV，正交相机对应 Orthographic Size。")]
    [Min(0.01f)] public float zoomSensitivity = 4f;

    [Tooltip("视角变化的平滑速度，0 表示立即切换。")]
    [Min(0f)] public float zoomSmoothing = 14f;

    [Tooltip("透视相机允许的最小 FOV。")]
    [Range(1f, 179f)] public float minFieldOfView = 10f;

    [Tooltip("透视相机允许的最大 FOV。")]
    [Range(1f, 179f)] public float maxFieldOfView = 90f;

    [Tooltip("正交相机允许的最小视野尺寸。")]
    [Min(0.01f)] public float minOrthographicSize = 0.5f;

    [Tooltip("正交相机允许的最大视野尺寸。")]
    [Min(0.02f)] public float maxOrthographicSize = 500f;

    [Header("右键环视")]
    [Tooltip("鼠标移动量到相机旋转角度的比例。")]
    [Min(0f)] public float lookSensitivity = 2.5f;

    [Tooltip("开启后，向上移动鼠标会抬头；关闭后则反转 Y 轴。")]
    public bool invertY = false;

    [Tooltip("低头和抬头的最大角度。")]
    [Range(-89f, 0f)] public float minPitch = -85f;
    [Range(0f, 89f)] public float maxPitch = 85f;

    [Tooltip("按住右键时是否锁定并隐藏鼠标指针。")]
    public bool lockCursorWhileLooking = true;

    private Camera controlledCamera;
    private float targetFieldOfView;
    private float targetOrthographicSize;
    private float yaw;
    private float pitch;
    private bool isLooking;
    private CursorLockMode previousCursorLockMode;
    private bool previousCursorVisible;

    private void Awake()
    {
        controlledCamera = GetComponent<Camera>();
        SyncRotationFromTransform();
        targetFieldOfView = controlledCamera.fieldOfView;
        targetOrthographicSize = controlledCamera.orthographicSize;
    }

    private void OnEnable()
    {
        if (controlledCamera == null)
            controlledCamera = GetComponent<Camera>();

        SyncRotationFromTransform();
        targetFieldOfView = controlledCamera.fieldOfView;
        targetOrthographicSize = controlledCamera.orthographicSize;
    }

    private void Update()
    {
        HandleZoom();
        HandleLook();
        HandleMovement();
        if(Input.GetKeyDown(KeyCode.Escape))
            Application.Quit();
    }

    private void HandleMovement()
    {
        float horizontal =
            (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1f : 0f) -
            (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f);

        float forward =
            (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1f : 0f) -
            (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1f : 0f);

        if (Mathf.Approximately(horizontal, 0f) &&
            Mathf.Approximately(forward, 0f))
        {
            return;
        }

        Vector3 forwardDirection = transform.forward;
        Vector3 rightDirection = transform.right;

        if (moveOnHorizontalPlane)
        {
            forwardDirection.y = 0f;
            rightDirection.y = 0f;

            if (forwardDirection.sqrMagnitude < 0.0001f)
                forwardDirection = Vector3.forward;
            else
                forwardDirection.Normalize();

            if (rightDirection.sqrMagnitude < 0.0001f)
                rightDirection = Vector3.right;
            else
                rightDirection.Normalize();
        }

        Vector3 moveDirection =
            forwardDirection * forward + rightDirection * horizontal;
        if (moveDirection.sqrMagnitude > 1f)
            moveDirection.Normalize();

        bool isSprinting =
            Input.GetKey(KeyCode.LeftShift) ||
            Input.GetKey(KeyCode.RightShift);
        float speed =
            moveSpeed * (isSprinting ? sprintMultiplier : 1f);

        transform.position +=
            moveDirection * (speed * Time.deltaTime);
    }

    private void HandleLook()
    {
        if (Input.GetMouseButtonDown(1))
            BeginLook();

        if (!Input.GetMouseButton(1))
        {
            if (isLooking)
                EndLook();
            return;
        }

        if (!isLooking)
            BeginLook();

        float mouseX = Input.GetAxisRaw("Mouse X");
        float mouseY = Input.GetAxisRaw("Mouse Y");
        if (Mathf.Approximately(mouseX, 0f) &&
            Mathf.Approximately(mouseY, 0f))
        {
            return;
        }

        yaw += mouseX * lookSensitivity;
        float pitchDelta =
            mouseY * lookSensitivity * (invertY ? 1f : -1f);
        pitch = Mathf.Clamp(pitch + pitchDelta, minPitch, maxPitch);

        transform.rotation =
            Quaternion.Euler(pitch, yaw, 0f);
    }

    private void HandleZoom()
    {
        float scroll = Input.mouseScrollDelta.y;
        if (Mathf.Approximately(scroll, 0f))
            return;

        if (controlledCamera.orthographic)
        {
            targetOrthographicSize = Mathf.Clamp(
                targetOrthographicSize - scroll * zoomSensitivity,
                minOrthographicSize,
                maxOrthographicSize);
        }
        else
        {
            targetFieldOfView = Mathf.Clamp(
                targetFieldOfView - scroll * zoomSensitivity,
                minFieldOfView,
                maxFieldOfView);
        }
    }

    private void LateUpdate()
    {
        // 在 LateUpdate 应用视野，避免当前帧的相机裁剪仍使用旧值。
        if (zoomSmoothing <= 0f)
        {
            controlledCamera.fieldOfView = targetFieldOfView;
            controlledCamera.orthographicSize = targetOrthographicSize;
            return;
        }

        float t = 1f - Mathf.Exp(-zoomSmoothing * Time.deltaTime);
        controlledCamera.fieldOfView = Mathf.Lerp(
            controlledCamera.fieldOfView,
            targetFieldOfView,
            t);
        controlledCamera.orthographicSize = Mathf.Lerp(
            controlledCamera.orthographicSize,
            targetOrthographicSize,
            t);
    }

    private void BeginLook()
    {
        if (isLooking)
            return;

        isLooking = true;
        if (!lockCursorWhileLooking)
            return;

        previousCursorLockMode = Cursor.lockState;
        previousCursorVisible = Cursor.visible;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void EndLook()
    {
        isLooking = false;
        if (!lockCursorWhileLooking)
            return;

        Cursor.lockState = previousCursorLockMode;
        Cursor.visible = previousCursorVisible;
    }

    private void SyncRotationFromTransform()
    {
        Vector3 euler = transform.eulerAngles;
        yaw = euler.y;
        pitch = NormalizeAngle(euler.x);
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
    }

    private static float NormalizeAngle(float angle)
    {
        angle %= 360f;
        if (angle > 180f)
            angle -= 360f;
        return angle;
    }

    private void OnDisable()
    {
        if (isLooking)
            EndLook();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus && isLooking)
            EndLook();
    }

    private void OnValidate()
    {
        moveSpeed = Mathf.Max(0f, moveSpeed);
        sprintMultiplier = Mathf.Max(1f, sprintMultiplier);
        zoomSensitivity = Mathf.Max(0.01f, zoomSensitivity);
        minPitch = Mathf.Clamp(minPitch, -89f, 0f);
        maxPitch = Mathf.Clamp(maxPitch, 0f, 89f);
        minFieldOfView = Mathf.Clamp(minFieldOfView, 1f, 179f);
        maxFieldOfView = Mathf.Clamp(
            maxFieldOfView,
            minFieldOfView,
            179f);
        minOrthographicSize = Mathf.Max(0.01f, minOrthographicSize);
        maxOrthographicSize = Mathf.Max(
            minOrthographicSize,
            maxOrthographicSize);
    }
}
