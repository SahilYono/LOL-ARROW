using UnityEngine;

public class ProceduralPeachBlossomBackdrop : MonoBehaviour
{
    [Header("Camera & Framing")]
    [SerializeField] private Camera targetCamera;
    [SerializeField] private float distanceFromCamera = 10f;

    [Header("White & Peach Background Gradient")]
    [SerializeField] private Color topWhiteColor = new Color(0.995f, 0.985f, 0.975f, 1f);
    [SerializeField] private Color upperIvoryColor = new Color(0.995f, 0.945f, 0.895f, 1f);
    [SerializeField] private Color lowerPeachColor = new Color(0.990f, 0.855f, 0.765f, 1f);
    [SerializeField] private Color bottomBlushPeachColor = new Color(0.970f, 0.765f, 0.675f, 1f);

    [Header("Cherry Blossom Population")]
    [SerializeField] [Range(20, 1000)] private int blossomCount = 180;
    [SerializeField] [Range(0f, 1f)] private float fullFlowerRatio = 0.55f;
    [SerializeField] private Color softBlushTint = new Color(1.00f, 0.92f, 0.95f, 1f);
    [SerializeField] private Color sakuraPinkTint = new Color(1.00f, 0.76f, 0.85f, 1f);
    [SerializeField] private Color deepCoralRoseTint = new Color(0.98f, 0.62f, 0.74f, 1f);

    [Header("Fall & Flutter Animation")]
    [SerializeField] private float minFallSpeed = 0.42f;
    [SerializeField] private float maxFallSpeed = 1.40f;
    [SerializeField] private float swayAmplitude = 0.60f;
    [SerializeField] private float swayFrequency = 0.95f;
    [SerializeField] private float breezeWindSpeed = -0.20f;
    [SerializeField] private float minSpinSpeed = 25f;
    [SerializeField] private float maxSpinSpeed = 90f;
    [SerializeField] private float flutterSpeed = 2.1f;

    [Header("Blossom Size")]
    [SerializeField] private float minBlossomSize = 0.34f;
    [SerializeField] private float maxBlossomSize = 0.78f;

    private struct BlossomParticle
    {
        public Vector2 Position;
        public float DepthLayer;
        public float FallSpeed;
        public float BaseSize;
        public float SwayPhase;
        public float SwayFreqScale;
        public float SpinAngleDeg;
        public float SpinSpeedDeg;
        public float FlutterPhase;
        public float FlutterFreqScale;
        public float BaseAlpha;
        public bool IsFullFlower;
        public Color32 Tint;
    }

    private BlossomParticle[] _particles;
    private Mesh _blossomMesh;
    private Vector3[] _vertices;
    private Vector2[] _uvs;
    private Color32[] _colors;
    private int[] _triangles;

    private GameObject _backgroundObject;
    private GameObject _blossomLayerObject;
    private Texture2D _gradientTexture;
    private Texture2D _blossomAtlasTexture;
    private Material _backgroundMaterial;
    private Material _blossomMaterial;

    private float _viewWidth;
    private float _viewHeight;
    private float _lastAspect;
    private float _lastOrthoSize;
    private float _lastFov;

    private void Awake()
    {
        HideHostPlaneRendererIfPresent();
        ResolveCamera();
        CreateProceduralAssets();
        CreateBackgroundLayer();
        CreateBlossomLayer();
        UpdateViewportBounds(true);
        AlignLayersToCamera();
        InitializeBlossoms();
        UpdateBlossomMesh(0f);
    }

    private void HideHostPlaneRendererIfPresent()
    {
        MeshRenderer hostRenderer = GetComponent<MeshRenderer>();
        if (hostRenderer != null)
        {
            hostRenderer.enabled = false;
        }
    }

    private void ResolveCamera()
    {
        if (targetCamera != null) return;
        targetCamera = GetComponent<Camera>();
        if (targetCamera == null) targetCamera = Camera.main;
        if (targetCamera == null && Camera.allCamerasCount > 0)
        {
            targetCamera = Camera.allCameras[0];
        }
    }

    private void LateUpdate()
    {
        if (targetCamera == null)
        {
            ResolveCamera();
            if (targetCamera == null) return;
        }

        UpdateViewportBounds(false);
        AlignLayersToCamera();

        float dt = Time.deltaTime;
        if (dt > 0.1f) dt = 0.1f;

        AnimateBlossoms(dt, Time.time);
        UpdateBlossomMesh(Time.time);
    }

    private void CreateProceduralAssets()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("UI/Default");
        if (shader == null) shader = Shader.Find("Unlit/Transparent");

        _gradientTexture = GenerateWhitePeachGradientTexture(
            topWhiteColor,
            upperIvoryColor,
            lowerPeachColor,
            bottomBlushPeachColor,
            256
        );
        _backgroundMaterial = new Material(shader);
        _backgroundMaterial.mainTexture = _gradientTexture;
        _backgroundMaterial.renderQueue = 2990;

        _blossomAtlasTexture = GenerateCherryBlossomAtlas(128);
        _blossomMaterial = new Material(shader);
        _blossomMaterial.mainTexture = _blossomAtlasTexture;
        _blossomMaterial.renderQueue = 3010;
    }

    private void CreateBackgroundLayer()
    {
        _backgroundObject = new GameObject("WhitePeachGradientBackground");
        _backgroundObject.transform.SetParent(transform, false);

        MeshFilter filter = _backgroundObject.AddComponent<MeshFilter>();
        MeshRenderer renderer = _backgroundObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = _backgroundMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.sortingOrder = -50;

        Mesh quad = new Mesh { name = "WhitePeachBackdropQuad" };
        quad.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3( 0.5f, -0.5f, 0f),
            new Vector3( 0.5f,  0.5f, 0f),
            new Vector3(-0.5f,  0.5f, 0f)
        };
        quad.uv = new[]
        {
            new Vector2(0f, 0f),
            new Vector2(1f, 0f),
            new Vector2(1f, 1f),
            new Vector2(0f, 1f)
        };
        quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        quad.RecalculateBounds();
        filter.sharedMesh = quad;
    }

    private void CreateBlossomLayer()
    {
        _blossomLayerObject = new GameObject("ProceduralCherryBlossoms");
        _blossomLayerObject.transform.SetParent(transform, false);

        MeshFilter filter = _blossomLayerObject.AddComponent<MeshFilter>();
        MeshRenderer renderer = _blossomLayerObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = _blossomMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.sortingOrder = -40;

        _blossomMesh = new Mesh { name = "DynamicCherryBlossomMesh" };

        int vertexCount = blossomCount * 4;
        int triangleCount = blossomCount * 6;

        _vertices = new Vector3[vertexCount];
        _uvs = new Vector2[vertexCount];
        _colors = new Color32[vertexCount];
        _triangles = new int[triangleCount];

        for (int i = 0; i < blossomCount; i++)
        {
            int t = i * 6;
            int v = i * 4;
            _triangles[t] = v;
            _triangles[t + 1] = v + 2;
            _triangles[t + 2] = v + 1;
            _triangles[t + 3] = v;
            _triangles[t + 4] = v + 3;
            _triangles[t + 5] = v + 2;
        }

        _blossomMesh.vertices = _vertices;
        _blossomMesh.uv = _uvs;
        _blossomMesh.colors32 = _colors;
        _blossomMesh.triangles = _triangles;

        filter.sharedMesh = _blossomMesh;
    }

    private void InitializeBlossoms()
    {
        _particles = new BlossomParticle[blossomCount];
        float halfW = Mathf.Max(2f, _viewWidth * 0.56f);
        float halfH = Mathf.Max(2f, _viewHeight * 0.56f);

        for (int i = 0; i < blossomCount; i++)
        {
            float depth = Mathf.Pow(Random.value, 1.15f);
            BlossomParticle p = SpawnBlossom(depth, Random.Range(-halfW, halfW), Random.Range(-halfH, halfH));
            _particles[i] = p;

            float uMin = p.IsFullFlower ? 0.004f : 0.504f;
            float uMax = p.IsFullFlower ? 0.496f : 0.996f;

            int v = i * 4;
            _uvs[v] = new Vector2(uMin, 0.004f);
            _uvs[v + 1] = new Vector2(uMax, 0.004f);
            _uvs[v + 2] = new Vector2(uMax, 0.996f);
            _uvs[v + 3] = new Vector2(uMin, 0.996f);
        }

        _blossomMesh.uv = _uvs;
    }

    private BlossomParticle SpawnBlossom(float depthLayer, float x, float y)
    {
        bool isFlower = Random.value < fullFlowerRatio;
        float typeScale = isFlower ? 1.15f : 0.85f;
        float size = Mathf.Lerp(minBlossomSize, maxBlossomSize, depthLayer) * typeScale * Random.Range(0.85f, 1.18f);
        float speed = Mathf.Lerp(minFallSpeed, maxFallSpeed, depthLayer) * Random.Range(0.85f, 1.15f);

        float paletteRoll = Random.value;
        Color tint;
        if (paletteRoll < 0.34f)
        {
            tint = softBlushTint;
        }
        else if (paletteRoll < 0.72f)
        {
            tint = sakuraPinkTint;
        }
        else
        {
            tint = deepCoralRoseTint;
        }

        float alpha = Mathf.Lerp(0.82f, 1.0f, depthLayer);
        float spinDir = Random.value < 0.5f ? -1f : 1f;

        return new BlossomParticle
        {
            Position = new Vector2(x, y),
            DepthLayer = depthLayer,
            FallSpeed = speed,
            BaseSize = size,
            SwayPhase = Random.Range(0f, Mathf.PI * 2f),
            SwayFreqScale = Random.Range(0.75f, 1.30f),
            SpinAngleDeg = Random.Range(0f, 360f),
            SpinSpeedDeg = Random.Range(minSpinSpeed, maxSpinSpeed) * spinDir,
            FlutterPhase = Random.Range(0f, Mathf.PI * 2f),
            FlutterFreqScale = Random.Range(0.75f, 1.35f),
            BaseAlpha = alpha,
            IsFullFlower = isFlower,
            Tint = tint
        };
    }

    private void AnimateBlossoms(float dt, float elapsedTime)
    {
        float halfW = Mathf.Max(2f, _viewWidth * 0.58f);
        float halfH = Mathf.Max(2f, _viewHeight * 0.58f);
        float gentleGust = Mathf.Sin(elapsedTime * 0.42f) * 0.16f + Mathf.Cos(elapsedTime * 0.19f) * 0.08f;

        for (int i = 0; i < blossomCount; i++)
        {
            BlossomParticle p = _particles[i];

            float swayVelocity = Mathf.Cos(elapsedTime * swayFrequency * p.SwayFreqScale + p.SwayPhase)
                                 * swayAmplitude * (0.4f + p.DepthLayer * 0.6f);

            float windDrift = (breezeWindSpeed + gentleGust) * (0.45f + p.DepthLayer * 0.55f);
            float verticalFlutter = Mathf.Sin(elapsedTime * flutterSpeed * 0.7f + p.FlutterPhase) * 0.07f * p.DepthLayer;

            p.Position.x += (swayVelocity + windDrift) * dt;
            p.Position.y -= Mathf.Max(0.05f, p.FallSpeed + verticalFlutter) * dt;
            p.SpinAngleDeg = Mathf.Repeat(p.SpinAngleDeg + p.SpinSpeedDeg * dt, 360f);

            if (p.Position.y < -halfH)
            {
                p.Position.y = halfH;
                p.Position.x = Random.Range(-halfW, halfW);
            }
            else if (p.Position.y > halfH)
            {
                p.Position.y = -halfH;
            }

            if (p.Position.x < -halfW)
            {
                p.Position.x += halfW * 2f;
            }
            else if (p.Position.x > halfW)
            {
                p.Position.x -= halfW * 2f;
            }

            _particles[i] = p;
        }
    }

    private void UpdateBlossomMesh(float elapsedTime)
    {
        float halfH = Mathf.Max(0.01f, _viewHeight * 0.56f);

        for (int i = 0; i < blossomCount; i++)
        {
            BlossomParticle p = _particles[i];

            float normalizedY = Mathf.Abs(p.Position.y) / halfH;
            float edgeFade = 1f - Mathf.SmoothStep(0.80f, 1.0f, normalizedY);

            float flutterWave = Mathf.Sin(elapsedTime * flutterSpeed * p.FlutterFreqScale + p.FlutterPhase);
            float minFold = p.IsFullFlower ? 0.78f : 0.62f;
            float foldScaleX = Mathf.Lerp(minFold, 1.0f, Mathf.Abs(flutterWave));
            float foldScaleY = Mathf.Lerp(0.90f, 1.04f, 1f - Mathf.Abs(flutterWave));

            float halfWidth = p.BaseSize * 0.5f * foldScaleX;
            float halfHeight = p.BaseSize * 0.5f * foldScaleY;

            float rad = p.SpinAngleDeg * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);

            Vector2 right = new Vector2(cos * halfWidth, sin * halfWidth);
            Vector2 up = new Vector2(-sin * halfHeight, cos * halfHeight);

            float zOffset = -0.1f - p.DepthLayer * 0.4f;
            Vector3 center = new Vector3(p.Position.x, p.Position.y, zOffset);

            int v = i * 4;
            _vertices[v] = center - (Vector3)right - (Vector3)up;
            _vertices[v + 1] = center + (Vector3)right - (Vector3)up;
            _vertices[v + 2] = center + (Vector3)right + (Vector3)up;
            _vertices[v + 3] = center - (Vector3)right + (Vector3)up;

            byte alpha = (byte)Mathf.Clamp(Mathf.RoundToInt(p.BaseAlpha * edgeFade * 255f), 0, 255);
            Color32 vertexColor = new Color32(p.Tint.r, p.Tint.g, p.Tint.b, alpha);

            _colors[v] = vertexColor;
            _colors[v + 1] = vertexColor;
            _colors[v + 2] = vertexColor;
            _colors[v + 3] = vertexColor;
        }

        _blossomMesh.vertices = _vertices;
        _blossomMesh.colors32 = _colors;
        _blossomMesh.RecalculateBounds();
    }

    private void UpdateViewportBounds(bool force)
    {
        if (targetCamera == null) return;

        bool changed = force
            || !Mathf.Approximately(_lastAspect, targetCamera.aspect)
            || !Mathf.Approximately(_lastOrthoSize, targetCamera.orthographicSize)
            || !Mathf.Approximately(_lastFov, targetCamera.fieldOfView);

        if (!changed) return;

        _lastAspect = targetCamera.aspect;
        _lastOrthoSize = targetCamera.orthographicSize;
        _lastFov = targetCamera.fieldOfView;

        if (targetCamera.orthographic)
        {
            _viewHeight = targetCamera.orthographicSize * 2f;
            _viewWidth = _viewHeight * targetCamera.aspect;
        }
        else
        {
            float dist = Mathf.Clamp(distanceFromCamera, targetCamera.nearClipPlane + 0.5f, targetCamera.farClipPlane - 2.0f);
            _viewHeight = 2f * dist * Mathf.Tan(targetCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            _viewWidth = _viewHeight * targetCamera.aspect;
        }

        if (_backgroundObject != null)
        {
            _backgroundObject.transform.localScale = new Vector3(_viewWidth * 1.06f, _viewHeight * 1.06f, 1f);
        }
    }

    private void AlignLayersToCamera()
    {
        Transform camTr = targetCamera.transform;
        float dist = Mathf.Clamp(distanceFromCamera, targetCamera.nearClipPlane + 0.5f, targetCamera.farClipPlane - 2.0f);

        Vector3 blossomOrigin = camTr.position + camTr.forward * dist;
        Vector3 bgOrigin = camTr.position + camTr.forward * (dist + 0.8f);

        _blossomLayerObject.transform.SetPositionAndRotation(blossomOrigin, camTr.rotation);
        _backgroundObject.transform.SetPositionAndRotation(bgOrigin, camTr.rotation);
    }

    private static Texture2D GenerateWhitePeachGradientTexture(Color top, Color upperMid, Color lowerMid, Color bottom, int height)
    {
        Texture2D tex = new Texture2D(1, height, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        Color[] pixels = new Color[height];
        for (int y = 0; y < height; y++)
        {
            float t = (float)y / (height - 1);
            if (t < 0.35f)
            {
                pixels[y] = Color.Lerp(bottom, lowerMid, t / 0.35f);
            }
            else if (t < 0.70f)
            {
                pixels[y] = Color.Lerp(lowerMid, upperMid, (t - 0.35f) / 0.35f);
            }
            else
            {
                pixels[y] = Color.Lerp(upperMid, top, (t - 0.70f) / 0.30f);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply(false, false);
        return tex;
    }

    private static Texture2D GenerateCherryBlossomAtlas(int cellSize)
    {
        int width = cellSize * 2;
        int height = cellSize;

        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        Color32[] pixels = new Color32[width * height];
        float inv = 1f / (cellSize - 1);

        Color petalOuterLight = new Color(1.00f, 0.86f, 0.91f, 1f);
        Color petalMidPink = new Color(1.00f, 0.56f, 0.72f, 1f);
        Color petalDeepRose = new Color(0.86f, 0.18f, 0.42f, 1f);
        Color rimRoseOutline = new Color(0.84f, 0.34f, 0.52f, 1f);
        Color stamenGold = new Color(1.00f, 0.85f, 0.28f, 1f);

        for (int y = 0; y < height; y++)
        {
            float ny = y * inv * 2f - 1f;

            for (int x = 0; x < cellSize; x++)
            {
                float nx = x * inv * 2f - 1f;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                float angle = Mathf.Atan2(ny, nx);

                float sector = (Mathf.PI * 2f) / 5f;
                float localAngle = Mathf.Repeat(angle + Mathf.PI, sector) - (sector * 0.5f);

                float cleft = 0.085f * Mathf.Exp(-(localAngle * localAngle) / 0.015f);
                float lobeRadius = 0.36f + 0.55f * Mathf.Cos(localAngle * 2.35f) - cleft;

                float bodyAlpha = 1f - Mathf.SmoothStep(lobeRadius - 0.06f, lobeRadius + 0.02f, r);
                if (bodyAlpha <= 0.001f)
                {
                    pixels[y * width + x] = new Color32(255, 255, 255, 0);
                    continue;
                }

                float radialT = Mathf.Clamp01(r / Mathf.Max(0.05f, lobeRadius));
                Color col = Color.Lerp(petalDeepRose, petalMidPink, Mathf.SmoothStep(0.08f, 0.52f, radialT));
                col = Color.Lerp(col, petalOuterLight, Mathf.SmoothStep(0.48f, 0.90f, radialT));

                float rimMask = Mathf.SmoothStep(0.76f, 0.98f, radialT);
                col = Color.Lerp(col, rimRoseOutline, rimMask * 0.55f);

                float stamenRing = Mathf.Exp(-Mathf.Pow((r - 0.15f) / 0.045f, 2f));
                float stamenDots = 0.5f + 0.5f * Mathf.Cos(angle * 10f);
                float stamenMask = Mathf.Clamp01(stamenRing * stamenDots * 1.25f);
                col = Color.Lerp(col, stamenGold, stamenMask);

                Color32 c32 = col;
                c32.a = (byte)Mathf.Clamp(Mathf.RoundToInt(bodyAlpha * 255f), 0, 255);
                pixels[y * width + x] = c32;
            }

            float t = (ny + 0.88f) / 1.76f;
            for (int x = 0; x < cellSize; x++)
            {
                int atlasX = cellSize + x;
                float nx = x * inv * 2f - 1f;
                float absX = Mathf.Abs(nx);

                if (t <= 0f || t >= 1f)
                {
                    pixels[y * width + atlasX] = new Color32(255, 255, 255, 0);
                    continue;
                }

                float widthCurve = Mathf.Sin(Mathf.Pow(t, 0.62f) * Mathf.PI);
                float maxHalfWidth = 0.05f + 0.74f * widthCurve;
                float notchIndent = 0.20f * Mathf.Exp(-(nx * nx) / 0.018f);
                float effectiveTop = 1.0f - notchIndent;

                float radialNorm = absX / Mathf.Max(0.001f, maxHalfWidth);
                float topNorm = t / Mathf.Max(0.001f, effectiveTop);

                float edgeX = 1f - Mathf.SmoothStep(0.85f, 1.0f, radialNorm);
                float edgeTop = 1f - Mathf.SmoothStep(0.89f, 1.0f, topNorm);
                float edgeBase = Mathf.SmoothStep(0.0f, 0.06f, t);

                float alpha = edgeX * edgeTop * edgeBase;
                if (alpha <= 0.001f)
                {
                    pixels[y * width + atlasX] = new Color32(255, 255, 255, 0);
                    continue;
                }

                Color col = Color.Lerp(petalDeepRose, petalMidPink, Mathf.SmoothStep(0.0f, 0.45f, t));
                col = Color.Lerp(col, petalOuterLight, Mathf.SmoothStep(0.40f, 0.92f, t));

                float rimMask = Mathf.SmoothStep(0.72f, 0.96f, Mathf.Max(radialNorm, topNorm));
                col = Color.Lerp(col, rimRoseOutline, rimMask * 0.55f);

                Color32 c32 = col;
                c32.a = (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255);
                pixels[y * width + atlasX] = c32;
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, false);
        return tex;
    }

    private void OnDestroy()
    {
        if (_blossomMesh != null) Destroy(_blossomMesh);
        if (_gradientTexture != null) Destroy(_gradientTexture);
        if (_blossomAtlasTexture != null) Destroy(_blossomAtlasTexture);
        if (_backgroundMaterial != null) Destroy(_backgroundMaterial);
        if (_blossomMaterial != null) Destroy(_blossomMaterial);

        if (_backgroundObject != null)
        {
            MeshFilter bf = _backgroundObject.GetComponent<MeshFilter>();
            if (bf != null && bf.sharedMesh != null) Destroy(bf.sharedMesh);
        }
    }
}