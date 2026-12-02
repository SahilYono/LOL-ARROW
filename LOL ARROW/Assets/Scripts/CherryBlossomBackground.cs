using UnityEngine;

/// Turns a Plane/Quad into a procedural red cherry-blossom background. No textures or prefabs needed.
/// Add to an upright Plane/Quad that faces the camera.
[RequireComponent(typeof(MeshRenderer))]
public class CherryBlossomBackground : MonoBehaviour
{
    [Header("Background")]
    public Color top = new(0.30f, 0.01f, 0.07f);
    public Color bottom = new(0.80f, 0.12f, 0.22f);
    public int seed = 7;

    [Header("Petals")]
    public Color petalA = new(0.75f, 0.05f, 0.15f);   // deep red
    public Color petalB = new(1f, 0.40f, 0.50f);      // blush
    public int petals = 120;                          // alive at once
    public float fallSpeed = 0.5f;                    // world units / sec
    public float wind = 0.35f;
    public float depth = 2f;                          // how far in front of the plane petals spawn

    ParticleSystem ps;

    void Start()
    {
        var shader = Shader.Find("Sprites/Default"); // Built-in + URP
        var mr = GetComponent<MeshRenderer>();
        mr.material = new Material(shader) { mainTexture = Background() };
        BuildPetals(shader, mr.bounds);
    }

    void OnDestroy() { if (ps) Destroy(ps.gameObject); }

    // Gradient + soft pink bokeh glows + vignette, all generated in code.
    Texture2D Background()
    {
        const int W = 128, H = 256;
        var rnd = new System.Random(seed);
        float R() => (float)rnd.NextDouble();

        var blobs = new Vector4[20];
        for (int i = 0; i < blobs.Length; i++)
            blobs[i] = new Vector4(R(), R(), 0.08f + R() * 0.17f, 0.1f + R() * 0.2f);

        var px = new Color[W * H];
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            var uv = new Vector2(x / (float)W, y / (float)H);
            var c = Color.Lerp(bottom, top, uv.y);
            foreach (var b in blobs)
            {
                float d = Vector2.Distance(new Vector2(uv.x * .5f, uv.y), new Vector2(b.x * .5f, b.y));
                float k = Mathf.Clamp01(1 - d / b.z);
                c += new Color(1f, .45f, .55f) * (k * k * b.w);
            }
            c *= 1f - 0.6f * Vector2.Distance(uv, new Vector2(.5f, .5f));
            c.a = 1;
            px[y * W + x] = c;
        }

        var t = new Texture2D(W, H) { wrapMode = TextureWrapMode.Clamp };
        t.SetPixels(px);
        t.Apply();
        return t;
    }

    // Notched petal shape drawn per pixel.
    static Texture2D Petal()
    {
        const int N = 32;
        var t = new Texture2D(N, N) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < N; y++)
        for (int x = 0; x < N; x++)
        {
            float u = x / (N - 1f) * 2 - 1, v = y / (N - 1f) * 2 - 1;
            float inside = 1 - Mathf.Sqrt(u * u / .36f + v * v / .81f);                     // > 0 inside ellipse
            float notch = Vector2.Distance(new Vector2(u, v), new Vector2(0, .95f)) - .3f;  // < 0 inside tip notch
            float a = Mathf.Clamp01(Mathf.Min(inside * 6f, notch * 8f));
            float s = (v + 1) / 2;
            t.SetPixel(x, y, new Color(1, Mathf.Lerp(.8f, 1f, s), Mathf.Lerp(.85f, 1f, s), a));
        }
        t.Apply();
        return t;
    }

    void BuildPetals(Shader shader, Bounds b)
    {
        var cam = Camera.main;
        Vector3 toCam = cam ? cam.transform.position - b.center : -Vector3.forward;
        toCam.y = 0;
        toCam = toCam.sqrMagnitude > 0 ? toCam.normalized : -Vector3.forward;

        var go = new GameObject("Petals");
        go.transform.SetPositionAndRotation(
            b.center + Vector3.up * b.extents.y + toCam * depth * .5f,
            Quaternion.LookRotation(toCam));

        ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        float life = b.size.y / (fallSpeed * 1.3f);

        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.startLifetime = life;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(b.size.y * .03f, b.size.y * .07f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
        main.startColor = new ParticleSystem.MinMaxGradient(petalA, petalB);

        var em = ps.emission;
        em.rateOverTime = petals / life;

        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = new Vector3(Mathf.Max(b.size.x, b.size.z), .1f, depth);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(wind * .5f, wind * 1.5f);
        vel.y = new ParticleSystem.MinMaxCurve(-fallSpeed * 1.3f, -fallSpeed * .7f);
        vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = b.size.y * .03f;
        noise.frequency = .4f;
        noise.scrollSpeed = .3f;
        noise.damping = true;

        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .1f), new GradientAlphaKey(1, .8f), new GradientAlphaKey(0, 1) });
        col.color = g;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.material = new Material(shader) { mainTexture = Petal() };
        r.sortingOrder = 1;

        ps.Play();
    }
}
