

using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

#region Public types

public enum HapticType
{
    Selection = 0,   // softest possible tick
    Light = 1,       // very short light tap (default for buttons)
    Medium = 2,
    Heavy = 3,
    Soft = 4,        // soft, rounded bump
    Rigid = 5,       // sharp, very short
    Tick = 6,
    Click = 7,
    DoubleClick = 8,
    HeavyClick = 9,
    Success = 10,
    Warning = 11,
    Failure = 12,
}

public static class AndroidHapticIds
{
    public const int None = -1;

    public const int EffectClick = 0;
    public const int EffectDoubleClick = 1;
    public const int EffectTick = 2;
    public const int EffectHeavyClick = 5;

    public const int PrimitiveClick = 1;
    public const int PrimitiveThud = 2;
    public const int PrimitiveSpin = 3;
    public const int PrimitiveQuickRise = 4;
    public const int PrimitiveSlowRise = 5;
    public const int PrimitiveQuickFall = 6;
    public const int PrimitiveTick = 7;
    public const int PrimitiveLowTick = 8;
}

[Serializable]
public class HapticPreset
{
    [Tooltip("Which haptic this preset controls.")]
    public HapticType type;

    [Header("Basic one-shot (works on every Android)")]
    [Tooltip("Length of the vibration in milliseconds. Keep it 8-20 ms for a light tap.")]
    [Range(1, 300)] public int durationMs = 12;

    [Tooltip("Strength 1..255. Ignored on phones without amplitude control.")]
    [Range(1, 255)] public int amplitude = 80;

    [Header("Modern Android (crisper feel)")]
    [Tooltip("VibrationEffect.EFFECT_* id used on Android 10+. -1 = don't use.")]
    public int predefinedEffect = AndroidHapticIds.None;

    [Tooltip("VibrationEffect.Composition.PRIMITIVE_* id used on Android 11+. -1 = don't use.")]
    public int compositionPrimitive = AndroidHapticIds.None;

    [Tooltip("Strength 0..1 for Android 11+ primitives AND iOS impact intensity.")]
    [Range(0f, 1f)] public float strength = 0.7f;

    [Header("Pattern (optional fallback when modern effects are not available)")]
    [Tooltip("Durations in ms. Each entry is paired with the amplitude at the same index (0 = pause).")]
    public long[] patternTimings = new long[0];

    [Tooltip("Amplitude per timing entry (0 = pause, 1..255 = vibrate).")]
    public int[] patternAmplitudes = new int[0];

    public bool HasPattern =>
        patternTimings != null && patternTimings.Length > 0 &&
        patternAmplitudes != null && patternAmplitudes.Length == patternTimings.Length;

    public HapticPreset() { }

    public HapticPreset(HapticType type, int durationMs, int amplitude, int predefinedEffect,
                        int compositionPrimitive, float strength)
    {
        this.type = type;
        this.durationMs = durationMs;
        this.amplitude = amplitude;
        this.predefinedEffect = predefinedEffect;
        this.compositionPrimitive = compositionPrimitive;
        this.strength = strength;
    }

    public HapticPreset WithPattern(long[] timings, int[] amplitudes)
    {
        patternTimings = timings ?? new long[0];
        patternAmplitudes = amplitudes ?? new int[0];
        return this;
    }

    public HapticPreset Clone()
    {
        var copy = (HapticPreset)MemberwiseClone();
        copy.patternTimings = patternTimings != null ? (long[])patternTimings.Clone() : new long[0];
        copy.patternAmplitudes = patternAmplitudes != null ? (int[])patternAmplitudes.Clone() : new int[0];
        return copy;
    }
}

public static class HapticDefaults
{
    public static List<HapticPreset> Create()
    {
        return new List<HapticPreset>
        {
            new HapticPreset(HapticType.Selection,   8,  45, AndroidHapticIds.EffectTick,      AndroidHapticIds.PrimitiveTick,    0.35f),
            new HapticPreset(HapticType.Light,      12,  70, AndroidHapticIds.EffectTick,      AndroidHapticIds.PrimitiveTick,    0.70f),
            new HapticPreset(HapticType.Medium,     20, 140, AndroidHapticIds.EffectClick,     AndroidHapticIds.PrimitiveClick,   0.70f),
            new HapticPreset(HapticType.Heavy,      35, 255, AndroidHapticIds.EffectHeavyClick,AndroidHapticIds.PrimitiveThud,    1.00f),
            new HapticPreset(HapticType.Soft,       18,  90, AndroidHapticIds.None,            AndroidHapticIds.PrimitiveLowTick, 0.80f),
            new HapticPreset(HapticType.Rigid,      10, 220, AndroidHapticIds.EffectClick,     AndroidHapticIds.PrimitiveClick,   1.00f),
            new HapticPreset(HapticType.Tick,        8,  55, AndroidHapticIds.EffectTick,      AndroidHapticIds.PrimitiveTick,    0.50f),
            new HapticPreset(HapticType.Click,      15, 150, AndroidHapticIds.EffectClick,     AndroidHapticIds.PrimitiveClick,   0.80f),

            new HapticPreset(HapticType.DoubleClick,15, 150, AndroidHapticIds.EffectDoubleClick, AndroidHapticIds.None,          0.80f)
                .WithPattern(new long[] { 0, 15, 60, 15 }, new[] { 0, 150, 0, 150 }),

            new HapticPreset(HapticType.HeavyClick, 30, 255, AndroidHapticIds.EffectHeavyClick,AndroidHapticIds.PrimitiveClick,   1.00f),

            new HapticPreset(HapticType.Success,    15, 120, AndroidHapticIds.None,            AndroidHapticIds.None,             0.80f)
                .WithPattern(new long[] { 0, 15, 70, 25 }, new[] { 0, 120, 0, 200 }),

            new HapticPreset(HapticType.Warning,    25, 180, AndroidHapticIds.None,            AndroidHapticIds.None,             0.90f)
                .WithPattern(new long[] { 0, 25, 90, 25 }, new[] { 0, 180, 0, 180 }),

            new HapticPreset(HapticType.Failure,    20, 200, AndroidHapticIds.None,            AndroidHapticIds.None,             1.00f)
                .WithPattern(new long[] { 0, 20, 60, 20, 60, 40 }, new[] { 0, 200, 0, 200, 0, 255 }),
        };
    }

    public static HapticPreset Get(HapticType type)
    {
        foreach (var p in Create())
            if (p.type == type) return p;
        return new HapticPreset(type, 12, 70, AndroidHapticIds.EffectTick, AndroidHapticIds.PrimitiveTick, 0.7f);
    }
}

#endregion

#region HapticManager

[DisallowMultipleComponent]
[DefaultExecutionOrder(-1000)]
public class HapticManager : MonoBehaviour
{
    public const string HapticPrefKey = "HapticOff";


    [Header("General")]
    [Tooltip("Keep this manager alive between scenes.")]
    [SerializeField] private bool dontDestroyOnLoad = true;

    [Tooltip("Global strength multiplier for every haptic (1 = full preset strength).")]
    [SerializeField, Range(0f, 1f)] private float globalIntensity = 1f;

    [Tooltip("Minimum seconds between two haptics. Stops buzz-spam when many events fire in one frame.")]
    [SerializeField, Range(0f, 0.5f)] private float minInterval = 0.04f;

    [Header("Android")]
    [Tooltip("Use Android 11+ Composition primitives (best, crispest feel).")]
    [SerializeField] private bool useCompositionPrimitives = true;

    [Tooltip("Use Android 10+ predefined effects (EFFECT_TICK, EFFECT_CLICK...).")]
    [SerializeField] private bool usePredefinedEffects = true;

    [Tooltip("Phones WITHOUT amplitude control can't make weak vibrations, and very short ones are not felt. " +
             "This is the minimum duration used on those phones.")]
    [SerializeField, Range(5, 60)] private int legacyMinDurationMs = 20;

    [Header("Debug")]
    [Tooltip("Print a Console line in the Editor every time a haptic would play.")]
    [SerializeField] private bool logInEditor = true;

    [Tooltip("Print detailed logs on device (backend info, fallbacks, errors).")]
    [SerializeField] private bool verboseLogs = false;

    [Header("Presets (one per HapticType)")]
    [SerializeField] private List<HapticPreset> presets = HapticDefaults.Create();


    private static HapticManager _instance;
    private static bool _enabledLoaded;
    private static bool _enabled = true;
    private static bool _applicationQuitting;

    public static event Action<bool> OnHapticToggled;

    public static event Action<HapticType> OnHapticPlayed;


    private IHapticBackend _backend;
    private Dictionary<HapticType, HapticPreset> _lookup;
    private float _lastPlayTime = -999f;
    private Coroutine _patternRoutine;


    internal bool UseCompositionPrimitives => useCompositionPrimitives;
    internal bool UsePredefinedEffects => usePredefinedEffects;
    internal int LegacyMinDurationMs => legacyMinDurationMs;
    internal bool LogInEditor => logInEditor;
    internal bool VerboseLogs => verboseLogs;

    public static HapticManager Instance
    {
        get
        {
            EnsureInstance();
            return _instance;
        }
    }

    public static bool IsEnabled
    {
        get
        {
            LoadEnabledState();
            return _enabled;
        }
    }

    public static bool IsSupported
    {
        get
        {
            EnsureInstance();
            return _instance != null && _instance._backend != null && _instance._backend.IsSupported;
        }
    }

    public static float GlobalIntensity
    {
        get { EnsureInstance(); return _instance != null ? _instance.globalIntensity : 1f; }
        set { EnsureInstance(); if (_instance != null) _instance.globalIntensity = Mathf.Clamp01(value); }
    }

    public static void SetEnabled(bool enabled)
    {
        LoadEnabledState();
        bool changed = _enabled != enabled;

        _enabled = enabled;
        PlayerPrefs.SetInt(HapticPrefKey, enabled ? 0 : 1);
        PlayerPrefs.Save();

        if (!enabled && _instance != null)
            _instance.StopInternal();

        if (changed)
        {
            Log("Haptics " + (enabled ? "ENABLED" : "DISABLED"));
            OnHapticToggled?.Invoke(enabled);
        }
    }

    public static bool Toggle()
    {
        SetEnabled(!IsEnabled);
        return IsEnabled;
    }

    public static void Light() => Play(HapticType.Light);

    public static void Selection() => Play(HapticType.Selection);

    public static void Medium() => Play(HapticType.Medium);
    public static void Heavy() => Play(HapticType.Heavy);
    public static void Soft() => Play(HapticType.Soft);
    public static void Rigid() => Play(HapticType.Rigid);
    public static void Tick() => Play(HapticType.Tick);
    public static void Click() => Play(HapticType.Click);
    public static void DoubleClick() => Play(HapticType.DoubleClick);
    public static void HeavyClick() => Play(HapticType.HeavyClick);
    public static void Success() => Play(HapticType.Success);
    public static void Warning() => Play(HapticType.Warning);
    public static void Failure() => Play(HapticType.Failure);

    public static void Play(HapticType type) => PlayStatic(type, false);

    public static void PlayIgnoringCooldown(HapticType type) => PlayStatic(type, true);

    public static void PlayByIndex(int typeIndex)
    {
        if (Enum.IsDefined(typeof(HapticType), typeIndex))
            Play((HapticType)typeIndex);
        else
            LogWarning("PlayByIndex: unknown HapticType index " + typeIndex);
    }

    public static void Vibrate(int durationMs, int amplitude = 80)
    {
        if (!CanPlayNow()) return;
        EnsureInstance();
        if (_instance == null) return;
        _instance.VibrateInternal(durationMs, amplitude);
    }
    public static void PlayPattern(long[] timings, int[] amplitudes)
    {
        if (!CanPlayNow()) return;
        if (timings == null || amplitudes == null || timings.Length == 0 || timings.Length != amplitudes.Length)
        {
            LogWarning("PlayPattern: timings and amplitudes must be non-empty and the same length.");
            return;
        }
        EnsureInstance();
        if (_instance == null) return;
        _instance.PlayPatternInternal(timings, amplitudes);
    }

    public static void Stop()
    {
        if (_instance != null) _instance.StopInternal();
    }

    public static void Prepare()
    {
        EnsureInstance();
        if (_instance != null && _instance._backend != null)
        {
            try { _instance._backend.Prepare(); }
            catch (Exception e) { LogWarning("Prepare failed: " + e.Message); }
        }
    }

    public static string GetDebugInfo()
    {
        EnsureInstance();
        if (_instance == null || _instance._backend == null) return "HapticManager: not initialised";
        return string.Format(
            "Backend: {0}\nSupported: {1}\nEnabled: {2}\nIntensity: {3:0.00}\nCooldown: {4:0.000}s\nPlatform: {5}",
            _instance._backend.Name,
            _instance._backend.IsSupported,
            IsEnabled,
            _instance.globalIntensity,
            _instance.minInterval,
            Application.platform);
    }

    public static void SetPreset(HapticPreset preset)
    {
        if (preset == null) return;
        EnsureInstance();
        if (_instance == null) return;

        int index = _instance.presets.FindIndex(p => p != null && p.type == preset.type);
        if (index >= 0) _instance.presets[index] = preset.Clone();
        else _instance.presets.Add(preset.Clone());
        _instance.BuildLookup();
    }

    public static HapticPreset GetPresetCopy(HapticType type)
    {
        EnsureInstance();
        return _instance != null ? _instance.GetPreset(type).Clone() : HapticDefaults.Get(type);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _instance = null;
        _enabledLoaded = false;
        _enabled = true;
        _applicationQuitting = false;
        OnHapticToggled = null;
        OnHapticPlayed = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreate()
    {
        EnsureInstance();
    }

    private static void EnsureInstance()
    {
        if (_instance != null || _applicationQuitting) return;

        _instance = FindObjectOfType<HapticManager>();
        if (_instance != null) return;

        var go = new GameObject("[HapticManager]");
        go.AddComponent<HapticManager>(); // Awake assigns _instance
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            if (GetComponents<Component>().Length > 2) Destroy(this);
            else Destroy(gameObject);
            return;
        }

        _instance = this;

        if (dontDestroyOnLoad && Application.isPlaying)
        {
            transform.SetParent(null);
            DontDestroyOnLoad(gameObject);
        }

        EnsureAllPresets();
        BuildLookup();
        LoadEnabledState();

        _backend = CreateBackend();

        try { _backend.Prepare(); }
        catch (Exception e) { LogWarning("Backend prepare failed: " + e.Message); }

        Log("Initialised. " + GetDebugInfoNoEnsure());
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) StopInternal();
        else if (_backend != null)
        {
            try { _backend.Prepare(); } catch { /* ignore */ }
        }
    }

    private void OnApplicationQuit()
    {
        _applicationQuitting = true;
        StopInternal();
    }

    private void OnDestroy()
    {
        if (_instance != this) return;

        StopInternal();
        if (_backend != null)
        {
            try { _backend.Dispose(); } catch { /* ignore */ }
            _backend = null;
        }
        _instance = null;
    }

    private void OnValidate()
    {
        globalIntensity = Mathf.Clamp01(globalIntensity);
        minInterval = Mathf.Max(0f, minInterval);
        EnsureAllPresets();
        if (Application.isPlaying) BuildLookup();
    }


    private static bool CanPlayNow()
    {
        if (_applicationQuitting) return false;
        return IsEnabled;
    }

    private static void LoadEnabledState()
    {
        if (_enabledLoaded) return;
        _enabled = PlayerPrefs.GetInt(HapticPrefKey, 0) == 0;
        _enabledLoaded = true;
    }

    private static void PlayStatic(HapticType type, bool ignoreCooldown)
    {
        if (!CanPlayNow()) return;
        EnsureInstance();
        if (_instance == null) return;
        _instance.PlayInternal(type, ignoreCooldown);
    }

    private IHapticBackend CreateBackend()
    {
#if UNITY_EDITOR
        return new EditorHapticBackend(this);
#elif UNITY_ANDROID
        return new AndroidHapticBackend(this);
#elif UNITY_IOS
        return new IOSHapticBackend();
#elif UNITY_WEBGL
        return new WebGLHapticBackend();
#else
        return new NullHapticBackend();
#endif
    }

    private void EnsureAllPresets()
    {
        if (presets == null) presets = new List<HapticPreset>();
        var defaults = HapticDefaults.Create();

        foreach (HapticType t in Enum.GetValues(typeof(HapticType)))
        {
            bool exists = presets.Exists(p => p != null && p.type == t);
            if (!exists)
            {
                var d = defaults.Find(x => x.type == t);
                presets.Add(d ?? HapticDefaults.Get(t));
            }
        }
    }

    private void BuildLookup()
    {
        _lookup = new Dictionary<HapticType, HapticPreset>();
        if (presets == null) return;

        foreach (var p in presets)
        {
            if (p == null) continue;
            if (!_lookup.ContainsKey(p.type)) _lookup.Add(p.type, p);
        }
    }

    private HapticPreset GetPreset(HapticType type)
    {
        if (_lookup == null) BuildLookup();
        HapticPreset preset;
        if (_lookup != null && _lookup.TryGetValue(type, out preset) && preset != null) return preset;
        return HapticDefaults.Get(type);
    }

    private bool PassesCooldown()
    {
        float now = Time.unscaledTime;
        if (now - _lastPlayTime < minInterval) return false;
        _lastPlayTime = now;
        return true;
    }

    private void PlayInternal(HapticType type, bool ignoreCooldown)
    {
        if (_backend == null || !_backend.IsSupported) return;
        if (globalIntensity <= 0f) return;
        if (!ignoreCooldown && !PassesCooldown()) return;

        var preset = GetPreset(type);

        try
        {
            bool handled = _backend.Play(type, preset, globalIntensity);

            if (!handled)
            {
                // Backend has no native version of this type: use the preset's pattern or one-shot.
                if (preset.HasPattern)
                    PlayPatternInternal(preset.patternTimings,
                        HapticUtils.ScaleAmplitudes(preset.patternAmplitudes, globalIntensity));
                else
                    _backend.PlayCustom(preset.durationMs, HapticUtils.ScaleAmplitude(preset.amplitude, globalIntensity));
            }

            OnHapticPlayed?.Invoke(type);
        }
        catch (Exception e)
        {
            LogWarning("Play(" + type + ") failed: " + e.Message);
        }
    }

    private void VibrateInternal(int durationMs, int amplitude)
    {
        if (_backend == null || !_backend.IsSupported) return;
        if (!PassesCooldown()) return;

        durationMs = Mathf.Clamp(durationMs, 1, 1000);
        amplitude = HapticUtils.ScaleAmplitude(Mathf.Clamp(amplitude, 1, 255), globalIntensity);

        try { _backend.PlayCustom(durationMs, amplitude); }
        catch (Exception e) { LogWarning("Vibrate failed: " + e.Message); }
    }

    private void PlayPatternInternal(long[] timings, int[] amplitudes)
    {
        if (_backend == null || !_backend.IsSupported) return;

        if (_backend.SupportsNativePatterns)
        {
            try { _backend.PlayPattern(timings, amplitudes); }
            catch (Exception e) { LogWarning("PlayPattern failed: " + e.Message); }
            return;
        }

        // iOS and others: emulate the pattern with timed taps.
        if (_patternRoutine != null) StopCoroutine(_patternRoutine);
        _patternRoutine = StartCoroutine(PatternRoutine(
            (long[])timings.Clone(), (int[])amplitudes.Clone()));
    }

    private IEnumerator PatternRoutine(long[] timings, int[] amplitudes)
    {
        for (int i = 0; i < timings.Length; i++)
        {
            if (!IsEnabled) break;

            if (amplitudes[i] > 0)
            {
                try { _backend.PlayCustom((int)timings[i], amplitudes[i]); }
                catch (Exception e) { LogWarning("Pattern step failed: " + e.Message); break; }
            }

            if (timings[i] > 0)
                yield return new WaitForSecondsRealtime(timings[i] / 1000f);
        }
        _patternRoutine = null;
    }

    private void StopInternal()
    {
        if (_patternRoutine != null)
        {
            StopCoroutine(_patternRoutine);
            _patternRoutine = null;
        }

        if (_backend != null)
        {
            try { _backend.Stop(); } catch { /* ignore */ }
        }
    }

    private string GetDebugInfoNoEnsure()
    {
        return _backend == null
            ? "Backend: none"
            : "Backend: " + _backend.Name + " | Supported: " + _backend.IsSupported + " | Enabled: " + IsEnabled;
    }


    internal static void Log(string msg)
    {
        if (_instance != null && !_instance.verboseLogs && !Application.isEditor) return;
        if (_instance != null && Application.isEditor && !_instance.logInEditor) return;
        Debug.Log("[Haptics] " + msg);
    }

    internal static void LogWarning(string msg)
    {
        Debug.LogWarning("[Haptics] " + msg);
    }

#if UNITY_ANDROID
    [UnityEngine.Scripting.Preserve]
    private static void ForceVibratePermissionInManifest()
    {
        Handheld.Vibrate();
    }
#endif

    // ------------------------------------------------------------------ Inspector test buttons

    [ContextMenu("Test/Light")] private void TestLight() => PlayInternal(HapticType.Light, true);
    [ContextMenu("Test/Selection")] private void TestSelection() => PlayInternal(HapticType.Selection, true);
    [ContextMenu("Test/Medium")] private void TestMedium() => PlayInternal(HapticType.Medium, true);
    [ContextMenu("Test/Heavy")] private void TestHeavy() => PlayInternal(HapticType.Heavy, true);
    [ContextMenu("Test/Success")] private void TestSuccess() => PlayInternal(HapticType.Success, true);
    [ContextMenu("Test/Failure")] private void TestFailure() => PlayInternal(HapticType.Failure, true);

    [ContextMenu("Reset Presets To Defaults")]
    private void ResetPresetsToDefaults()
    {
        presets = HapticDefaults.Create();
        BuildLookup();
    }

    [ContextMenu("Clear Saved Haptic Setting")]
    private void ClearSavedSetting()
    {
        PlayerPrefs.DeleteKey(HapticPrefKey);
        _enabledLoaded = false;
        LoadEnabledState();
    }
}

#endregion

#region Utilities

internal static class HapticUtils
{
    public static int ScaleAmplitude(int amplitude, float intensity)
    {
        if (amplitude <= 0) return 0;
        return Mathf.Clamp(Mathf.RoundToInt(amplitude * Mathf.Clamp01(intensity)), 1, 255);
    }

    public static int[] ScaleAmplitudes(int[] amplitudes, float intensity)
    {
        var result = new int[amplitudes.Length];
        for (int i = 0; i < amplitudes.Length; i++)
            result[i] = ScaleAmplitude(amplitudes[i], intensity);
        return result;
    }

    public static long[] ToOnOffTimings(long[] timings, int[] amplitudes)
    {
        var result = new List<long>();
        bool currentOn = false;
        long accumulated = 0;

        for (int i = 0; i < timings.Length; i++)
        {
            bool on = amplitudes[i] > 0;
            if (on == currentOn)
            {
                accumulated += timings[i];
            }
            else
            {
                result.Add(accumulated);
                accumulated = timings[i];
                currentOn = on;
            }
        }
        result.Add(accumulated);
        return result.ToArray();
    }

    public static int AmplitudeToImpactStyle(int amplitude)
    {
        if (amplitude <= 100) return 0;
        if (amplitude <= 190) return 1;
        return 2;
    }
}

#endregion

#region Backends

internal interface IHapticBackend : IDisposable
{
    string Name { get; }
    bool IsSupported { get; }
    bool SupportsNativePatterns { get; }
    void Prepare();

    bool Play(HapticType type, HapticPreset preset, float intensity);

    void PlayCustom(int durationMs, int amplitude);
    void PlayPattern(long[] timings, int[] amplitudes);
    void Stop();
}

internal sealed class NullHapticBackend : IHapticBackend
{
    public string Name => "None (" + Application.platform + ")";
    public bool IsSupported => false;
    public bool SupportsNativePatterns => true;
    public void Prepare() { }
    public bool Play(HapticType type, HapticPreset preset, float intensity) => true;
    public void PlayCustom(int durationMs, int amplitude) { }
    public void PlayPattern(long[] timings, int[] amplitudes) { }
    public void Stop() { }
    public void Dispose() { }
}

#if UNITY_EDITOR
internal sealed class EditorHapticBackend : IHapticBackend
{
    private readonly HapticManager _owner;

    public EditorHapticBackend(HapticManager owner) { _owner = owner; }

    public string Name => "Editor (log only)";
    public bool IsSupported => true;
    public bool SupportsNativePatterns => true;
    public void Prepare() { }

    public bool Play(HapticType type, HapticPreset preset, float intensity)
    {
        if (_owner != null && _owner.LogInEditor)
            Debug.Log(string.Format("[Haptics] {0}  ({1} ms, amp {2}, strength {3:0.00}, x{4:0.00})",
                type, preset.durationMs, preset.amplitude, preset.strength, intensity));
        return true;
    }

    public void PlayCustom(int durationMs, int amplitude)
    {
        if (_owner != null && _owner.LogInEditor)
            Debug.Log("[Haptics] Custom " + durationMs + " ms, amp " + amplitude);
    }

    public void PlayPattern(long[] timings, int[] amplitudes)
    {
        if (_owner != null && _owner.LogInEditor)
            Debug.Log("[Haptics] Pattern [" + string.Join(",", timings) + "] amps [" + string.Join(",", amplitudes) + "]");
    }

    public void Stop() { }
    public void Dispose() { }
}
#endif

#if UNITY_ANDROID && !UNITY_EDITOR
internal sealed class AndroidHapticBackend : IHapticBackend
{
    private const int DefaultAmplitude = -1; // VibrationEffect.DEFAULT_AMPLITUDE

    private readonly HapticManager _owner;
    private AndroidJavaObject _vibrator;
    private AndroidJavaClass _effectClass;
    private int _sdk;
    private bool _hasVibrator;
    private bool _hasAmplitudeControl;
    private bool _compositionBroken;
    private bool _predefinedBroken;
    private readonly Dictionary<int, bool> _primitiveSupport = new Dictionary<int, bool>();

    public AndroidHapticBackend(HapticManager owner)
    {
        _owner = owner;
        Init();
    }

    public string Name => "Android API " + _sdk + (_hasAmplitudeControl ? " (amplitude control)" : " (no amplitude control)");
    public bool IsSupported => _hasVibrator;
    public bool SupportsNativePatterns => true;

    private void Init()
    {
        try
        {
            using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                _sdk = version.GetStatic<int>("SDK_INT");

            using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
            {
                // Android 12+: VibratorManager is the new way, the old service still works as fallback.
                if (_sdk >= 31)
                {
                    try
                    {
                        using (var manager = activity.Call<AndroidJavaObject>("getSystemService", "vibrator_manager"))
                        {
                            if (manager != null)
                                _vibrator = manager.Call<AndroidJavaObject>("getDefaultVibrator");
                        }
                    }
                    catch (Exception e)
                    {
                        HapticManager.Log("VibratorManager unavailable, using legacy service: " + e.Message);
                    }
                }

                if (_vibrator == null)
                    _vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
            }

            _hasVibrator = _vibrator != null && _vibrator.Call<bool>("hasVibrator");

            if (_sdk >= 26 && _vibrator != null)
            {
                _effectClass = new AndroidJavaClass("android.os.VibrationEffect");
                _hasAmplitudeControl = _vibrator.Call<bool>("hasAmplitudeControl");
            }

            HapticManager.Log("Android backend ready: " + Name + ", hasVibrator=" + _hasVibrator);
        }
        catch (Exception e)
        {
            _hasVibrator = false;
            HapticManager.LogWarning("Android haptics init failed: " + e.Message);
        }
    }

    public void Prepare() { /* nothing to warm up on Android */ }

    public bool Play(HapticType type, HapticPreset preset, float intensity)
    {
        if (!_hasVibrator) return true;

        // 1) Android 11+: crisp composition primitives
        if (TryComposition(preset, intensity)) return true;

        // 2) Android 10+: predefined system effects
        if (TryPredefined(preset, intensity)) return true;

        // 3) Pattern (Success / Warning / Failure / DoubleClick fallback)
        if (preset.HasPattern)
        {
            PlayPattern(preset.patternTimings, HapticUtils.ScaleAmplitudes(preset.patternAmplitudes, intensity));
            return true;
        }

        // 4) Plain short one-shot
        PlayCustom(preset.durationMs, HapticUtils.ScaleAmplitude(preset.amplitude, intensity));
        return true;
    }

    private bool TryComposition(HapticPreset preset, float intensity)
    {
        if (!_owner.UseCompositionPrimitives || _compositionBroken) return false;
        if (_sdk < 30 || preset.compositionPrimitive < 0 || _effectClass == null) return false;
        if (!IsPrimitiveSupported(preset.compositionPrimitive)) return false;

        try
        {
            float scale = Mathf.Clamp01(preset.strength * intensity);
            if (scale <= 0f) return true;

            using (var composition = _effectClass.CallStatic<AndroidJavaObject>("startComposition"))
            {
                using (composition.Call<AndroidJavaObject>("addPrimitive", preset.compositionPrimitive, scale)) { }
                using (var effect = composition.Call<AndroidJavaObject>("compose"))
                {
                    _vibrator.Call("vibrate", effect);
                }
            }
            return true;
        }
        catch (Exception e)
        {
            _compositionBroken = true; // don't keep trying on a device where it fails
            HapticManager.LogWarning("Composition failed, falling back: " + e.Message);
            return false;
        }
    }

    private bool IsPrimitiveSupported(int primitiveId)
    {
        bool supported;
        if (_primitiveSupport.TryGetValue(primitiveId, out supported)) return supported;

        try
        {
            supported = _vibrator.Call<bool>("areAllPrimitivesSupported", new int[] { primitiveId });
        }
        catch (Exception e)
        {
            supported = false;
            HapticManager.Log("areAllPrimitivesSupported failed: " + e.Message);
        }

        _primitiveSupport[primitiveId] = supported;
        return supported;
    }

    private bool TryPredefined(HapticPreset preset, float intensity)
    {
        if (!_owner.UsePredefinedEffects || _predefinedBroken) return false;
        if (_sdk < 29 || preset.predefinedEffect < 0 || _effectClass == null) return false;

        // Predefined effects have a fixed strength, so skip them if the player lowered intensity.
        if (intensity < 0.99f) return false;

        try
        {
            using (var effect = _effectClass.CallStatic<AndroidJavaObject>("createPredefined", preset.predefinedEffect))
            {
                _vibrator.Call("vibrate", effect);
            }
            return true;
        }
        catch (Exception e)
        {
            _predefinedBroken = true;
            HapticManager.LogWarning("Predefined effect failed, falling back: " + e.Message);
            return false;
        }
    }

    public void PlayCustom(int durationMs, int amplitude)
    {
        if (!_hasVibrator) return;

        durationMs = Mathf.Max(1, durationMs);
        amplitude = Mathf.Clamp(amplitude, 1, 255);

        try
        {
            if (_sdk >= 26 && _effectClass != null)
            {
                long duration = _hasAmplitudeControl ? durationMs : Mathf.Max(durationMs, _owner.LegacyMinDurationMs);
                int amp = _hasAmplitudeControl ? amplitude : DefaultAmplitude;

                using (var effect = _effectClass.CallStatic<AndroidJavaObject>("createOneShot", duration, amp))
                {
                    _vibrator.Call("vibrate", effect);
                }
            }
            else
            {
                long duration = Mathf.Max(durationMs, _owner.LegacyMinDurationMs);
                _vibrator.Call("vibrate", duration);
            }
        }
        catch (Exception e)
        {
            HapticManager.LogWarning("One-shot vibration failed: " + e.Message);
        }
    }

    public void PlayPattern(long[] timings, int[] amplitudes)
    {
        if (!_hasVibrator) return;

        try
        {
            if (_sdk >= 26 && _effectClass != null)
            {
                if (_hasAmplitudeControl)
                {
                    using (var effect = _effectClass.CallStatic<AndroidJavaObject>("createWaveform", timings, amplitudes, -1))
                        _vibrator.Call("vibrate", effect);
                }
                else
                {
                    long[] onOff = HapticUtils.ToOnOffTimings(timings, amplitudes);
                    using (var effect = _effectClass.CallStatic<AndroidJavaObject>("createWaveform", onOff, -1))
                        _vibrator.Call("vibrate", effect);
                }
            }
            else
            {
                long[] onOff = HapticUtils.ToOnOffTimings(timings, amplitudes);
                _vibrator.Call("vibrate", onOff, -1);
            }
        }
        catch (Exception e)
        {
            HapticManager.LogWarning("Pattern vibration failed: " + e.Message);
        }
    }

    public void Stop()
    {
        if (_vibrator == null) return;
        try { _vibrator.Call("cancel"); }
        catch (Exception e) { HapticManager.Log("cancel failed: " + e.Message); }
    }

    public void Dispose()
    {
        if (_vibrator != null) { _vibrator.Dispose(); _vibrator = null; }
        if (_effectClass != null) { _effectClass.Dispose(); _effectClass = null; }
        _hasVibrator = false;
    }
}
#endif

#if UNITY_IOS && !UNITY_EDITOR
internal sealed class IOSHapticBackend : IHapticBackend
{
    // Implemented in Assets/Plugins/iOS/HapticFeedback.mm
    [DllImport("__Internal")] private static extern int _HapticIsSupported();
    [DllImport("__Internal")] private static extern void _HapticPrepare();
    [DllImport("__Internal")] private static extern void _HapticImpact(int style, float intensity);
    [DllImport("__Internal")] private static extern void _HapticNotification(int type);
    [DllImport("__Internal")] private static extern void _HapticSelection();
    [DllImport("__Internal")] private static extern void _HapticRelease();

    private const int StyleLight = 0, StyleMedium = 1, StyleHeavy = 2, StyleSoft = 3, StyleRigid = 4;
    private const int NotifySuccess = 0, NotifyWarning = 1, NotifyError = 2;

    private readonly bool _supported;

    public IOSHapticBackend()
    {
        try { _supported = _HapticIsSupported() != 0; }
        catch (Exception e)
        {
            _supported = false;
            HapticManager.LogWarning("iOS haptic plugin missing? " + e.Message);
        }
    }

    public string Name => "iOS Taptic Engine";
    public bool IsSupported => _supported;
    public bool SupportsNativePatterns => false; // manager emulates patterns with a coroutine

    public void Prepare()
    {
        if (_supported) _HapticPrepare();
    }

    public bool Play(HapticType type, HapticPreset preset, float intensity)
    {
        if (!_supported) return true;
        float s = Mathf.Clamp01(preset.strength * intensity);

        switch (type)
        {
            case HapticType.Selection:  _HapticSelection(); return true;
            case HapticType.Light:      _HapticImpact(StyleLight, s); return true;
            case HapticType.Tick:       _HapticImpact(StyleLight, s); return true;
            case HapticType.Medium:     _HapticImpact(StyleMedium, s); return true;
            case HapticType.Click:      _HapticImpact(StyleMedium, s); return true;
            case HapticType.Heavy:      _HapticImpact(StyleHeavy, s); return true;
            case HapticType.HeavyClick: _HapticImpact(StyleHeavy, s); return true;
            case HapticType.Soft:       _HapticImpact(StyleSoft, s); return true;
            case HapticType.Rigid:      _HapticImpact(StyleRigid, s); return true;
            case HapticType.Success:    _HapticNotification(NotifySuccess); return true;
            case HapticType.Warning:    _HapticNotification(NotifyWarning); return true;
            case HapticType.Failure:    _HapticNotification(NotifyError); return true;
            default:                    return false; // DoubleClick -> pattern fallback
        }
    }

    public void PlayCustom(int durationMs, int amplitude)
    {
        if (!_supported) return;
        // iOS taps are transient: duration can't be set, so map strength to style + intensity.
        _HapticImpact(HapticUtils.AmplitudeToImpactStyle(amplitude), Mathf.Clamp01(amplitude / 255f));
    }

    public void PlayPattern(long[] timings, int[] amplitudes)
    {
        // Not used: SupportsNativePatterns is false, HapticManager runs a coroutine instead.
    }

    public void Stop() { /* iOS haptics are instant; nothing to cancel */ }

    public void Dispose()
    {
        try { _HapticRelease(); } catch { /* ignore */ }
    }
}
#endif

#if UNITY_WEBGL && !UNITY_EDITOR
internal sealed class WebGLHapticBackend : IHapticBackend
{
    // Implemented in Assets/Plugins/WebGL/HapticFeedback.jslib
    [DllImport("__Internal")] private static extern int HapticWebIsSupported();
    [DllImport("__Internal")] private static extern void HapticWebVibrate(int ms);
    [DllImport("__Internal")] private static extern void HapticWebVibratePattern(int[] pattern, int length);
    [DllImport("__Internal")] private static extern void HapticWebStop();

    private readonly bool _supported;

    public WebGLHapticBackend()
    {
        try { _supported = HapticWebIsSupported() != 0; }
        catch { _supported = false; }
    }

    public string Name => "WebGL navigator.vibrate";
    public bool IsSupported => _supported;
    public bool SupportsNativePatterns => true;
    public void Prepare() { }

    public bool Play(HapticType type, HapticPreset preset, float intensity)
    {
        if (!_supported) return true;
        if (preset.HasPattern && (type == HapticType.Success || type == HapticType.Warning ||
                                  type == HapticType.Failure || type == HapticType.DoubleClick))
        {
            PlayPattern(preset.patternTimings, preset.patternAmplitudes);
            return true;
        }
        // Browsers have no strength control, so lighter = shorter.
        int ms = Mathf.Max(5, Mathf.RoundToInt(preset.durationMs * Mathf.Lerp(0.5f, 1f, intensity)));
        HapticWebVibrate(ms);
        return true;
    }

    public void PlayCustom(int durationMs, int amplitude)
    {
        if (_supported) HapticWebVibrate(Mathf.Max(1, durationMs));
    }

    public void PlayPattern(long[] timings, int[] amplitudes)
    {
        if (!_supported) return;
        long[] onOff = HapticUtils.ToOnOffTimings(timings, amplitudes); // [off, on, off, ...]
        // navigator.vibrate expects [vibrate, pause, vibrate, ...] so start with a 0 ms vibrate.
        var web = new int[onOff.Length + 1];
        web[0] = 0;
        for (int i = 0; i < onOff.Length; i++) web[i + 1] = (int)onOff[i];
        HapticWebVibratePattern(web, web.Length);
    }

    public void Stop()
    {
        if (_supported) HapticWebStop();
    }

    public void Dispose() { }
}
#endif

#endregion