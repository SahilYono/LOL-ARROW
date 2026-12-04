using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
#endif

/// <summary>
/// Standalone Apple Intelligence-style glowing bezel effect for Unity.
/// - Zero external shaders or textures required (works in Built-in, URP, and HDRP).
/// - Automatically adapts to any resolution, aspect ratio, and orientation.
/// - Responds to multi-touch and mouse input with traveling waves and luminous swells.
/// - Never blocks game UI or touch input.
/// </summary>
public class IntelligenceBezel : MonoBehaviour
{
    [Header("Bezel Geometry")]
    [Tooltip("Base thickness of the glow as a percentage of the shortest screen side.")]
    [Range(0.01f, 0.15f)]
    public float baseThicknessPercent = 0.045f;

    [Tooltip("Corner radius as a percentage of the shortest screen side (matches modern phone screens).")]
    [Range(0.0f, 0.2f)]
    public float cornerRadiusPercent = 0.085f;

    [Tooltip("Number of segments around the screen perimeter. Higher = smoother waves and corners.")]
    [Range(80, 320)]
    public int perimeterSegments = 200;

    [Tooltip("Overall opacity of the bezel effect.")]
    [Range(0f, 1f)]
    public float masterOpacity = 0.95f;

    [Header("Apple-Style Color Palette")]
    [Tooltip("Colors that smoothly flow around the bezel.")]
    public Color[] palette = new Color[]
    {
        new Color(0.05f, 0.78f, 1.00f, 1f), // Electric Cyan
        new Color(0.28f, 0.42f, 1.00f, 1f), // Royal Blue
        new Color(0.68f, 0.25f, 1.00f, 1f), // Vivid Purple
        new Color(1.00f, 0.22f, 0.65f, 1f), // Hot Magenta
        new Color(1.00f, 0.48f, 0.25f, 1f), // Warm Coral
        new Color(0.98f, 0.35f, 0.82f, 1f)  // Neon Pink
    };

    [Tooltip("Speed at which the gradient flows around the screen.")]
    public float colorFlowSpeed = 0.28f;

    [Tooltip("Subtle ambient breathing amplitude when idle.")]
    [Range(0f, 0.5f)]
    public float idleBreathingAmount = 0.18f;

    [Tooltip("Speed of the idle breathing animation.")]
    public float idleBreathingSpeed = 2.2f;

    [Header("Touch Wave & Wobble Physics")]
    [Tooltip("How much the bezel expands inward when touched.")]
    [Range(0.2f, 3.0f)]
    public float touchWaveAmplitude = 1.35f;

    [Tooltip("Speed of waves traveling around the bezel perimeter (laps per second).")]
    [Range(0.1f, 2.5f)]
    public float waveTravelSpeed = 0.65f;

    [Tooltip("How quickly touch waves fade out.")]
    [Range(0.5f, 5.0f)]
    public float waveDecayRate = 1.6f;

    [Tooltip("Width of each traveling wave along the perimeter.")]
    [Range(0.02f, 0.25f)]
    public float waveWidth = 0.085f;

    [Tooltip("Local magnetic swell strength while holding a finger on screen.")]
    [Range(0f, 2.5f)]
    public float holdSwellStrength = 1.15f;

    [Header("Canvas Settings")]
    [Tooltip("Sorting order of the overlay Canvas (keep high to stay above game UI).")]
    public int canvasSortingOrder = 9999;

    // Internal runtime objects
    private Canvas _overlayCanvas;
    private BezelMeshGraphic _bezelGraphic;

    // Active wave pulses traveling around the perimeter
    private struct WavePulse
    {
        public float originT;      // Normalized perimeter position [0..1)
        public float age;          // Seconds since spawn
        public float intensity;    // Initial strength
        public float direction;    // +1 clockwise, -1 counter-clockwise
        public float frequency;    // Wobble ripple frequency
    }

    private struct ActiveTouchPoint
    {
        public float perimeterT;
        public float proximity;    // 1 = right on edge, 0.3 = center of screen
        public float strength;
    }

    private readonly List<WavePulse> _waves = new List<WavePulse>(32);
    private readonly List<ActiveTouchPoint> _activeTouches = new List<ActiveTouchPoint>(10);
    private readonly Dictionary<int, float> _lastTouchSpawnTime = new Dictionary<int, float>();

    private float _globalTime;
    private float _targetOpacityMultiplier = 1f;
    private float _currentOpacityMultiplier = 1f;
    private Vector2 _lastScreenSize;

    // =========================================================================
    // UNITY LIFECYCLE
    // =========================================================================

    private void Awake()
    {
        SetupOverlayCanvas();
        _lastScreenSize = new Vector2(Screen.width, Screen.height);
    }

    private void OnEnable()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        EnhancedTouchSupport.Enable();
#endif
    }

    private void OnDisable()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        EnhancedTouchSupport.Disable();
#endif
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        _globalTime += dt;

        // Smoothly fade in/out if toggled via SetBezelActive()
        _currentOpacityMultiplier = Mathf.MoveTowards(
            _currentOpacityMultiplier,
            _targetOpacityMultiplier,
            dt * 3.5f
        );

        // Detect resolution or orientation changes
        if (!Mathf.Approximately(_lastScreenSize.x, Screen.width) ||
            !Mathf.Approximately(_lastScreenSize.y, Screen.height))
        {
            _lastScreenSize = new Vector2(Screen.width, Screen.height);
            if (_bezelGraphic != null)
            {
                _bezelGraphic.MarkGeometryDirty();
            }
        }

        // Process touch / mouse input
        ProcessInput();

        // Update traveling waves
        UpdateWaves(dt);

        // Redraw procedural bezel mesh
        if (_bezelGraphic != null)
        {
            _bezelGraphic.UpdateBezel(
                _globalTime,
                _currentOpacityMultiplier * masterOpacity,
                _waves,
                _activeTouches
            );
        }
    }

    // =========================================================================
    // PUBLIC API (Call from your game scripts anytime)
    // =========================================================================

    /// <summary>
    /// Manually triggers a colorful wave around the bezel from any screen position.
    /// </summary>
    public void TriggerWaveAtScreenPosition(Vector2 screenPos, float intensity = 1.0f)
    {
        float t = ScreenPositionToPerimeterT(screenPos, out _);
        SpawnBidirectionalWave(t, intensity);
    }

    /// <summary>
    /// Smoothly fades the bezel in or out.
    /// </summary>
    public void SetBezelActive(bool active)
    {
        _targetOpacityMultiplier = active ? 1f : 0f;
    }

    // =========================================================================
    // CANVAS & GRAPHIC AUTO-SETUP
    // =========================================================================

    private void SetupOverlayCanvas()
    {
        GameObject canvasObj = new GameObject("AppleBezel_OverlayCanvas");
        canvasObj.transform.SetParent(transform, false);

        _overlayCanvas = canvasObj.AddComponent<Canvas>();
        _overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _overlayCanvas.sortingOrder = canvasSortingOrder;
        _overlayCanvas.pixelPerfect = false;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.scaleFactor = 1f;

        // Intentionally NO GraphicRaycaster so touches pass straight through to your game

        GameObject bezelObj = new GameObject("BezelMeshGraphic");
        bezelObj.transform.SetParent(canvasObj.transform, false);

        RectTransform rect = bezelObj.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        bezelObj.AddComponent<CanvasRenderer>();
        _bezelGraphic = bezelObj.AddComponent<BezelMeshGraphic>();
        _bezelGraphic.raycastTarget = false;
        _bezelGraphic.Initialize(this);
    }

    // =========================================================================
    // INPUT HANDLING (Supports both Legacy Input & New Input System)
    // =========================================================================

    private void ProcessInput()
    {
        _activeTouches.Clear();

#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        // New Input System: Multi-touch
        var touches = Touch.activeTouches;
        for (int i = 0; i < touches.Count; i++)
        {
            var touch = touches[i];
            HandlePointer(
                touch.touchId,
                touch.screenPosition,
                touch.phase == UnityEngine.InputSystem.TouchPhase.Began,
                touch.phase == UnityEngine.InputSystem.TouchPhase.Moved ||
                touch.phase == UnityEngine.InputSystem.TouchPhase.Stationary
            );
        }

        // New Input System: Mouse (for Editor / Desktop testing)
        if (Mouse.current != null && touches.Count == 0)
        {
            bool down = Mouse.current.leftButton.wasPressedThisFrame;
            bool held = Mouse.current.leftButton.isPressed;
            if (down || held)
            {
                HandlePointer(-1, Mouse.current.position.ReadValue(), down, held);
            }
        }
#else
        // Legacy Input Manager: Multi-touch
        if (Input.touchCount > 0)
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                UnityEngine.Touch t = Input.GetTouch(i);
                HandlePointer(
                    t.fingerId,
                    t.position,
                    t.phase == TouchPhase.Began,
                    t.phase == TouchPhase.Moved || t.phase == TouchPhase.Stationary
                );
            }
        }
        // Legacy Input Manager: Mouse (for Editor / Desktop testing)
        else if (Input.GetMouseButtonDown(0) || Input.GetMouseButton(0))
        {
            HandlePointer(-1, Input.mousePosition, Input.GetMouseButtonDown(0), Input.GetMouseButton(0));
        }
#endif
    }

    private void HandlePointer(int pointerId, Vector2 screenPos, bool isDown, bool isHeld)
    {
        float t = ScreenPositionToPerimeterT(screenPos, out float proximity);

        if (isDown)
        {
            SpawnBidirectionalWave(t, 1.0f);
            _lastTouchSpawnTime[pointerId] = _globalTime;
        }
        else if (isHeld)
        {
            // Spawn subtle trailing ripples while dragging
            if (!_lastTouchSpawnTime.TryGetValue(pointerId, out float lastTime) ||
                _globalTime - lastTime > 0.16f)
            {
                SpawnBidirectionalWave(t, 0.45f);
                _lastTouchSpawnTime[pointerId] = _globalTime;
            }
        }

        if (isDown || isHeld)
        {
            _activeTouches.Add(new ActiveTouchPoint
            {
                perimeterT = t,
                proximity = proximity,
                strength = 1f
            });
        }
    }

    private void SpawnBidirectionalWave(float originT, float intensity)
    {
        // Cap max active waves for consistent mobile performance
        if (_waves.Count >= 28)
        {
            _waves.RemoveRange(0, 2);
        }

        _waves.Add(new WavePulse
        {
            originT = originT,
            age = 0f,
            intensity = intensity,
            direction = 1f,
            frequency = 14f
        });

        _waves.Add(new WavePulse
        {
            originT = originT,
            age = 0f,
            intensity = intensity,
            direction = -1f,
            frequency = 14f
        });
    }

    private void UpdateWaves(float dt)
    {
        for (int i = _waves.Count - 1; i >= 0; i--)
        {
            WavePulse w = _waves[i];
            w.age += dt;
            if (w.age > 3.5f / Mathf.Max(0.2f, waveDecayRate))
            {
                _waves.RemoveAt(i);
            }
            else
            {
                _waves[i] = w;
            }
        }
    }

    /// <summary>
    /// Maps any screen pixel coordinate to the nearest normalized position [0..1)
    /// along the screen's perimeter, plus a proximity factor (1 at edge, 0.35 at center).
    /// </summary>
    private float ScreenPositionToPerimeterT(Vector2 screenPos, out float proximity)
    {
        float w = Mathf.Max(1f, Screen.width);
        float h = Mathf.Max(1f, Screen.height);

        // Normalize to [-1..1] centered on screen
        float nx = (screenPos.x / w) * 2f - 1f;
        float ny = (screenPos.y / h) * 2f - 1f;

        // Distance from center to edge (0 at center, 1 at border)
        float edgeDist = Mathf.Max(Mathf.Abs(nx), Mathf.Abs(ny));
        proximity = Mathf.Lerp(0.35f, 1.0f, Mathf.Clamp01(edgeDist));

        // Project onto perimeter angle [0..1)
        float angle = Mathf.Atan2(ny, nx); // -PI..PI
        float t = (angle + Mathf.PI) / (2f * Mathf.PI);
        return Mathf.Repeat(t, 1f);
    }

    // =========================================================================
    // PROCEDURAL MULTI-RING GLOWING BEZEL GRAPHIC
    // =========================================================================

    private class BezelMeshGraphic : MaskableGraphic
    {
        private IntelligenceBezel _controller;
        private float _time;
        private float _opacity;
        private List<WavePulse> _waves;
        private List<ActiveTouchPoint> _touches;

        // 5 concentric rings from outer screen edge inward for silky-smooth bloom falloff
        private static readonly float[] RingOffsets = { 0.0f, 0.16f, 0.42f, 0.72f, 1.0f };
        private static readonly float[] RingAlphas = { 1.0f, 0.88f, 0.42f, 0.14f, 0.0f };

        private Vector2[] _cachedOuterPoints;
        private Vector2[] _cachedInwardNormals;
        private int _cachedSegments = -1;
        private Vector2 _cachedRectSize = Vector2.zero;
        private float _cachedCornerRadius = -1f;

        public void Initialize(IntelligenceBezel controller)
        {
            _controller = controller;
        }

        public void MarkGeometryDirty()
        {
            _cachedSegments = -1;
        }

        public void UpdateBezel(
            float time,
            float opacity,
            List<WavePulse> waves,
            List<ActiveTouchPoint> touches)
        {
            _time = time;
            _opacity = opacity;
            _waves = waves;
            _touches = touches;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();

            if (_controller == null || _opacity <= 0.001f)
                return;

            Rect r = GetPixelAdjustedRect();
            if (r.width <= 1f || r.height <= 1f)
                return;

            int segments = Mathf.Clamp(_controller.perimeterSegments, 40, 400);
            float minDim = Mathf.Min(r.width, r.height);
            float cornerRadius = Mathf.Clamp(minDim * _controller.cornerRadiusPercent, 0f, minDim * 0.48f);
            float baseThickness = Mathf.Max(4f, minDim * _controller.baseThicknessPercent);

            // Rebuild base rounded-rectangle perimeter only when resolution or settings change
            if (_cachedSegments != segments ||
                _cachedRectSize != r.size ||
                !Mathf.Approximately(_cachedCornerRadius, cornerRadius))
            {
                BuildRoundedRectPerimeter(r, cornerRadius, segments);
                _cachedSegments = segments;
                _cachedRectSize = r.size;
                _cachedCornerRadius = cornerRadius;
            }

            int ringCount = RingOffsets.Length;
            UIVertex vert = UIVertex.simpleVert;

            // Generate vertices for all rings around the perimeter
            for (int i = 0; i < segments; i++)
            {
                float t = (float)i / segments;

                // 1. Idle organic breathing
                float breath =
                    Mathf.Sin(_time * _controller.idleBreathingSpeed + t * Mathf.PI * 4f) * 0.5f +
                    Mathf.Sin(_time * _controller.idleBreathingSpeed * 0.63f - t * Mathf.PI * 6f) * 0.5f;
                float thicknessMult = 1f + breath * _controller.idleBreathingAmount;

                // 2. Touch wave & wobble displacement
                float waveBoost = EvaluateWavesAt(t);
                float touchSwell = EvaluateActiveTouchesAt(t);

                float totalThickness = baseThickness * (thicknessMult + waveBoost + touchSwell);

                // 3. Flowing Apple Intelligence color
                Color baseColor = EvaluateFlowingColor(t, waveBoost + touchSwell);

                Vector2 outerPos = _cachedOuterPoints[i];
                Vector2 inwardNormal = _cachedInwardNormals[i];

                for (int ring = 0; ring < ringCount; ring++)
                {
                    float offset = RingOffsets[ring] * totalThickness;
                    Vector2 pos = outerPos + inwardNormal * offset;

                    // Brighten the inner core slightly when waves pass through
                    float coreEnergy = (ring <= 1) ? Mathf.Clamp01((waveBoost + touchSwell) * 0.35f) : 0f;
                    Color c = Color.Lerp(baseColor, Color.white, coreEnergy * 0.45f);
                    c.a = RingAlphas[ring] * _opacity;

                    vert.position = new Vector3(pos.x, pos.y, 0f);
                    vert.color = c;
                    vh.AddVert(vert);
                }
            }

            // Stitch triangles between adjacent perimeter segments
            for (int i = 0; i < segments; i++)
            {
                int nextI = (i + 1) % segments;
                int baseIdx = i * ringCount;
                int nextBaseIdx = nextI * ringCount;

                for (int ring = 0; ring < ringCount - 1; ring++)
                {
                    int v0 = baseIdx + ring;
                    int v1 = baseIdx + ring + 1;
                    int v2 = nextBaseIdx + ring + 1;
                    int v3 = nextBaseIdx + ring;

                    vh.AddTriangle(v0, v1, v2);
                    vh.AddTriangle(v0, v2, v3);
                }
            }
        }

        private float EvaluateWavesAt(float t)
        {
            if (_waves == null || _waves.Count == 0)
                return 0f;

            float total = 0f;
            float speed = _controller.waveTravelSpeed;
            float decay = _controller.waveDecayRate;
            float width = Mathf.Max(0.01f, _controller.waveWidth);
            float amp = _controller.touchWaveAmplitude;

            for (int i = 0; i < _waves.Count; i++)
            {
                WavePulse w = _waves[i];
                float wavePos = Mathf.Repeat(w.originT + w.direction * w.age * speed, 1f);

                // Shortest wrap-around distance on [0..1)
                float dist = Mathf.Abs(t - wavePos);
                if (dist > 0.5f) dist = 1f - dist;

                if (dist < width * 3.0f)
                {
                    float envelope = Mathf.Exp(-(dist * dist) / (2f * width * width));
                    float fade = Mathf.Exp(-w.age * decay);
                    // Subtle harmonic wobble inside the wave crest
                    float wobble = 0.75f + 0.25f * Mathf.Cos(dist * w.frequency * Mathf.PI);
                    total += envelope * fade * wobble * w.intensity * amp;
                }
            }

            return Mathf.Clamp(total, 0f, 3.2f);
        }

        private float EvaluateActiveTouchesAt(float t)
        {
            if (_touches == null || _touches.Count == 0)
                return 0f;

            float total = 0f;
            float swellStrength = _controller.holdSwellStrength;
            float spread = 0.09f;

            for (int i = 0; i < _touches.Count; i++)
            {
                ActiveTouchPoint tp = _touches[i];
                float dist = Mathf.Abs(t - tp.perimeterT);
                if (dist > 0.5f) dist = 1f - dist;

                if (dist < spread * 3.0f)
                {
                    float bell = Mathf.Exp(-(dist * dist) / (2f * spread * spread));
                    total += bell * tp.proximity * tp.strength * swellStrength;
                }
            }

            return Mathf.Clamp(total, 0f, 2.5f);
        }

        private Color EvaluateFlowingColor(float t, float energyBoost)
        {
            Color[] pal = _controller.palette;
            if (pal == null || pal.Length == 0)
                return Color.cyan;
            if (pal.Length == 1)
                return pal[0];

            // Dual-harmonic flow so colors drift organically like liquid light
            float flow = _time * _controller.colorFlowSpeed;
            float organicWarp = Mathf.Sin(t * Mathf.PI * 4f - flow * 1.7f) * 0.06f;
            float energyShift = energyBoost * 0.08f;

            float sampleT = Mathf.Repeat(t + flow + organicWarp + energyShift, 1f);
            float scaled = sampleT * pal.Length;
            int idxA = Mathf.FloorToInt(scaled) % pal.Length;
            int idxB = (idxA + 1) % pal.Length;
            float frac = scaled - Mathf.Floor(scaled);

            // Smoothstep interpolation for richer mid-tones
            frac = frac * frac * (3f - 2f * frac);
            return Color.Lerp(pal[idxA], pal[idxB], frac);
        }

        /// <summary>
        /// Precomputes evenly-spaced points and smooth inward normals around a rounded rectangle.
        /// </summary>
        private void BuildRoundedRectPerimeter(Rect r, float radius, int segments)
        {
            _cachedOuterPoints = new Vector2[segments];
            _cachedInwardNormals = new Vector2[segments];

            float halfW = r.width * 0.5f;
            float halfH = r.height * 0.5f;
            Vector2 center = r.center;

            float straightW = Mathf.Max(0f, r.width - 2f * radius);
            float straightH = Mathf.Max(0f, r.height - 2f * radius);
            float arcLen = 0.5f * Mathf.PI * radius;
            float totalPerimeter = 2f * (straightW + straightH) + 4f * arcLen;

            // Inner rectangle corners for the 4 quarter-circle arcs
            float ix = halfW - radius;
            float iy = halfH - radius;

            for (int i = 0; i < segments; i++)
            {
                // Start from left-middle and go counter-clockwise to match Atan2(ny, nx)
                float d = ((float)i / segments) * totalPerimeter;
                Vector2 pt;
                Vector2 normal;

                // 1. Left edge (going down from middle? Let's align cleanly with angle [-PI..PI])
                // We map perimeter starting at (-halfW, 0) going counter-clockwise:
                // Left-bottom half -> Bottom-left arc -> Bottom edge -> Bottom-right arc ->
                // Right edge -> Top-right arc -> Top edge -> Top-left arc -> Left-top half
                float halfLeft = straightH * 0.5f;

                if (d < halfLeft)
                {
                    pt = new Vector2(-halfW, -d);
                    normal = Vector2.right;
                }
                else if ((d -= halfLeft) < arcLen)
                {
                    float a = Mathf.PI + (d / Mathf.Max(0.0001f, arcLen)) * (Mathf.PI * 0.5f);
                    Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    pt = new Vector2(-ix, -iy) + dir * radius;
                    normal = -dir;
                }
                else if ((d -= arcLen) < straightW)
                {
                    pt = new Vector2(-ix + d, -halfH);
                    normal = Vector2.up;
                }
                else if ((d -= straightW) < arcLen)
                {
                    float a = 1.5f * Mathf.PI + (d / Mathf.Max(0.0001f, arcLen)) * (Mathf.PI * 0.5f);
                    Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    pt = new Vector2(ix, -iy) + dir * radius;
                    normal = -dir;
                }
                else if ((d -= arcLen) < straightH)
                {
                    pt = new Vector2(halfW, -iy + d);
                    normal = Vector2.left;
                }
                else if ((d -= straightH) < arcLen)
                {
                    float a = (d / Mathf.Max(0.0001f, arcLen)) * (Mathf.PI * 0.5f);
                    Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    pt = new Vector2(ix, iy) + dir * radius;
                    normal = -dir;
                }
                else if ((d -= arcLen) < straightW)
                {
                    pt = new Vector2(ix - d, halfH);
                    normal = Vector2.down;
                }
                else if ((d -= straightW) < arcLen)
                {
                    float a = 0.5f * Mathf.PI + (d / Mathf.Max(0.0001f, arcLen)) * (Mathf.PI * 0.5f);
                    Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    pt = new Vector2(-ix, iy) + dir * radius;
                    normal = -dir;
                }
                else
                {
                    d -= arcLen;
                    pt = new Vector2(-halfW, iy - d);
                    normal = Vector2.right;
                }

                _cachedOuterPoints[i] = center + pt;
                _cachedInwardNormals[i] = normal.normalized;
            }
        }
    }
}