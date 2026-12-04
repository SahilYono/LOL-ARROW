using UnityEngine;
using UnityEngine.EventSystems;

public class InputManager : MonoBehaviour
{
    [Header("Target")]
    public Camera cam;                       // Orthographic camera to move (defaults to Camera.main)

    [Header("Axes")]
    public bool horizontal = true;
    public bool vertical = true;

    [Header("Feel")]
    public float dragThreshold = 10f;        // Pixels before a touch counts as a drag (not a tap)
    public float inertiaDamping = 5f;        // Higher = stops sooner
    public bool useInertia = true;

    [Header("Bounds (camera position limits)")]
    public Vector2 minPos = new Vector2(-5f, -5f);
    public Vector2 maxPos = new Vector2(5f, 5f);

    /// <summary>True while the player is swiping. Check this in your arrow tap code to ignore taps during a swipe.</summary>
    public bool IsDragging { get; private set; }

    private bool pressed;
    private Vector2 startScreen;
    private Vector2 lastScreen;
    private Vector2 velocity; // world units per second

    void Awake()
    {
        if (cam == null) cam = Camera.main;
    }

    void Update()
    {
        if (ReadPointer(out Vector2 pos, out bool down, out bool held, out bool up))
        {
            if (down)
            {
                pressed = !IsOverUI();
                IsDragging = false;
                startScreen = lastScreen = pos;
                velocity = Vector2.zero;
            }
            else if (held && pressed)
            {
                if (!IsDragging && (pos - startScreen).magnitude > dragThreshold)
                    IsDragging = true;

                if (IsDragging)
                {
                    Vector2 worldDelta = ScreenToWorldDelta(pos - lastScreen);
                    Move(-worldDelta); // content follows the finger
                    velocity = (-worldDelta) / Mathf.Max(Time.deltaTime, 0.0001f);
                }
                lastScreen = pos;
            }

            if (up)
            {
                pressed = false;
                // IsDragging stays true for this frame so tap handlers can ignore it,
                // then resets in LateUpdate.
            }
        }
        else if (useInertia && velocity.sqrMagnitude > 0.0001f)
        {
            Move(velocity * Time.deltaTime);
            velocity = Vector2.Lerp(velocity, Vector2.zero, inertiaDamping * Time.deltaTime);
        }
    }

    void LateUpdate()
    {
        if (!pressed) IsDragging = false;
    }

    // ---------------- Helpers ----------------

    private void Move(Vector2 worldDelta)
    {
        if (!horizontal) worldDelta.x = 0f;
        if (!vertical) worldDelta.y = 0f;

        Vector3 p = cam.transform.position + (Vector3)worldDelta;
        p.x = Mathf.Clamp(p.x, minPos.x, maxPos.x);
        p.y = Mathf.Clamp(p.y, minPos.y, maxPos.y);
        cam.transform.position = p;
    }

    private Vector2 ScreenToWorldDelta(Vector2 screenDelta)
    {
        float worldPerPixel = (cam.orthographicSize * 2f) / Screen.height;
        return screenDelta * worldPerPixel;
    }

    private bool IsOverUI()
    {
        if (EventSystem.current == null) return false;
        if (Input.touchCount > 0)
            return EventSystem.current.IsPointerOverGameObject(Input.GetTouch(0).fingerId);
        return EventSystem.current.IsPointerOverGameObject();
    }

    // Unified touch + mouse input
    private bool ReadPointer(out Vector2 pos, out bool down, out bool held, out bool up)
    {
        if (Input.touchCount > 0)
        {
            Touch t = Input.GetTouch(0);
            pos = t.position;
            down = t.phase == TouchPhase.Began;
            held = t.phase == TouchPhase.Moved || t.phase == TouchPhase.Stationary;
            up = t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled;
            return true;
        }

        pos = Input.mousePosition;
        down = Input.GetMouseButtonDown(0);
        held = Input.GetMouseButton(0);
        up = Input.GetMouseButtonUp(0);
        return down || held || up;
    }
}