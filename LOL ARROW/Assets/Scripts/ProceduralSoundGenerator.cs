

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Audio;

[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public class ProceduralSoundGenerator : MonoBehaviour
{
    public enum WaveType { Sine, Square, Saw, Triangle, WhiteNoise, PinkNoise, BrownNoise }
    public enum FilterType { None, LowPass, HighPass }
    public enum Preset { Beep, Laser, Explosion, Coin, Jump, Hit, PowerUp, Click, Siren, Wind, Heal, Engine, Error }

    public class SoundSettings
    {
        [Header("Oscillator")]
        public WaveType wave = WaveType.Sine;
        [Min(1f)] public float frequency = 440f;       // start pitch in Hz
        [Min(1f)] public float endFrequency = 440f;    // end pitch in Hz (pitch slide)
        public bool exponentialSweep = true;           // true = musical slide, false = linear slide
        [Range(0.05f, 0.95f)] public float pulseWidth = 0.5f; // square wave duty cycle

        [Header("Time & Volume")]
        [Min(0.01f)] public float duration = 0.5f;     // seconds (body, without echo tail)
        [Range(0f, 1f)] public float volume = 0.5f;
        [Min(0f)] public float startDelay = 0f;        // used when layers are combined

        [Header("Envelope (ADSR)")]
        [Min(0f)] public float attack = 0.01f;
        [Min(0f)] public float decay = 0.1f;
        [Range(0f, 1f)] public float sustain = 0.7f;
        [Min(0f)] public float release = 0.1f;

        [Header("Modulation")]
        [Min(0f)] public float vibratoRate = 0f;       // Hz
        [Min(0f)] public float vibratoDepth = 0f;      // semitones
        [Min(0f)] public float tremoloRate = 0f;       // Hz
        [Range(0f, 1f)] public float tremoloDepth = 0f;

        [Header("Filter")]
        public FilterType filter = FilterType.None;
        [Range(20f, 20000f)] public float cutoff = 2000f;
        [Range(20f, 20000f)] public float cutoffEnd = 2000f; // cutoff slides to this over time

        [Header("Effects")]
        [Range(0f, 1f)] public float distortion = 0f;
        [Range(0, 16)] public int bitDepth = 0;        // 0 = off, 1..15 = crush
        [Range(1, 32)] public int sampleHold = 1;      // 1 = off, higher = lo-fi
        [Range(0f, 1f)] public float echoDelay = 0f;   // seconds
        [Range(0f, 0.9f)] public float echoFeedback = 0f;

        [Header("Random")]
        public int seed = 1234;                        // noise seed (same seed = same sound)

        public SoundSettings Clone() { return (SoundSettings)MemberwiseClone(); }
    }

    [Header("General")]
    public AudioMixerGroup outputMixerGroup;
    [Range(0f, 1f)] public float masterVolume = 1f;
    [Range(0f, 1f)] public float spatialBlend = 0f;    // 0 = 2D, 1 = 3D
    [Range(1, 64)] public int sfxPoolSize = 16;
    [Range(0f, 0.5f)] public float randomPitchRange = 0f; // random +/- pitch on presets
    public bool cacheGeneratedClips = true;

    [Header("Sound Designer (Inspector Sound)")]
    public SoundSettings inspectorSound = new SoundSettings();
    public bool playInspectorSoundOnStart = false;

    [Header("Test Playback")]
    public Preset testPreset = Preset.Laser;
    [TextArea(2, 4)]
    public string testMelody = "C4:1 E4:1 G4:1 C5:2 R:1 G4:1 C5:3 C4+E4+G4:4";
    public float testMelodyBpm = 140f;

    [Header("Real-Time Synth")]
    public bool enableRealtimeSynth = true;
    public bool enableKeyboard = true;                 // PC keyboard piano (legacy input)
    public WaveType liveWave = WaveType.Saw;
    [Range(0.05f, 0.95f)] public float livePulseWidth = 0.5f;
    [Range(0f, 1f)] public float liveVolume = 0.35f;
    [Min(0f)] public float liveAttack = 0.01f;
    [Min(0f)] public float liveDecay = 0.15f;
    [Range(0f, 1f)] public float liveSustain = 0.6f;
    [Min(0f)] public float liveRelease = 0.25f;
    [Min(0f)] public float liveVibratoRate = 0f;
    [Min(0f)] public float liveVibratoDepth = 0f;      // semitones
    [Range(-100f, 100f)] public float liveDetuneCents = 0f; // thickens sound with 2nd oscillator
    public FilterType liveFilter = FilterType.None;
    [Range(20f, 20000f)] public float liveCutoff = 3000f;
    [Range(1, 32)] public int maxVoices = 16;

    public static ProceduralSoundGenerator Instance { get; private set; }

    public int SampleRate { get { return sampleRate > 0 ? sampleRate : AudioSettings.outputSampleRate; } }

    int sampleRate;
    AudioSource synthSource;
    readonly List<AudioSource> pool = new List<AudioSource>();
    int poolIndex;
    readonly Dictionary<Preset, AudioClip> presetCache = new Dictionary<Preset, AudioClip>();
    readonly List<AudioSource> loopSources = new List<AudioSource>();
    Coroutine melodyRoutine;

    // real-time synth (audio thread) state
    enum Stage { Attack, Decay, Sustain, Release, Done }

    class Voice
    {
        public int id;
        public float freq;
        public double phase;
        public double phase2;
        public float velocity;
        public float env;
        public Stage stage;
        public float attackRate, decayRate, releaseRate, sustainLevel;
        public int samplesLeft = -1; // -1 = held until NoteOff
        public NoiseGen noise;
    }

    readonly List<Voice> voices = new List<Voice>();
    readonly object voiceLock = new object();
    int nextVoiceId = 1;
    double livePhaseVib, livePhaseTrem;
    float liveLp1, liveLp2;
    int cachedLiveSampleRate;

#if ENABLE_LEGACY_INPUT_MANAGER
    static readonly Dictionary<KeyCode, int> keyMap = new Dictionary<KeyCode, int>
    {
        { KeyCode.A, 0 },  { KeyCode.W, 1 },  { KeyCode.S, 2 },  { KeyCode.E, 3 },
        { KeyCode.D, 4 },  { KeyCode.F, 5 },  { KeyCode.T, 6 },  { KeyCode.G, 7 },
        { KeyCode.Y, 8 },  { KeyCode.H, 9 },  { KeyCode.U, 10 }, { KeyCode.J, 11 },
        { KeyCode.K, 12 }
    };
    readonly Dictionary<KeyCode, int> heldKeys = new Dictionary<KeyCode, int>();
    int octaveShift = 0;
#endif

    void Awake()
    {
        if (Instance == null) Instance = this;
        sampleRate = AudioSettings.outputSampleRate;
        cachedLiveSampleRate = sampleRate;

        synthSource = GetComponent<AudioSource>();
        synthSource.playOnAwake = false;
        synthSource.spatialBlend = spatialBlend;
        synthSource.outputAudioMixerGroup = outputMixerGroup;
        AudioClip silent = AudioClip.Create("SynthSilence", sampleRate, 1, sampleRate, false);
        synthSource.clip = silent;
        synthSource.loop = true;
        synthSource.Play();

        BuildPool();
    }

    void Start()
    {
        if (playInspectorSoundOnStart) PlayInspectorSound();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

#if ENABLE_LEGACY_INPUT_MANAGER
    void Update()
    {
        if (!enableKeyboard) return;

        if (Input.GetKeyDown(KeyCode.Space)) PlayInspectorSound();
        if (Input.GetKeyDown(KeyCode.Z)) octaveShift = Mathf.Max(-4, octaveShift - 1);
        if (Input.GetKeyDown(KeyCode.X)) octaveShift = Mathf.Min(4, octaveShift + 1);

        foreach (var kv in keyMap)
        {
            if (Input.GetKeyDown(kv.Key))
            {
                int midi = 60 + octaveShift * 12 + kv.Value;
                heldKeys[kv.Key] = NoteOn(MidiToFrequency(midi));
            }
            if (Input.GetKeyUp(kv.Key))
            {
                int id;
                if (heldKeys.TryGetValue(kv.Key, out id))
                {
                    NoteOff(id);
                    heldKeys.Remove(kv.Key);
                }
            }
        }
    }
#endif

    void BuildPool()
    {
        for (int i = 0; i < sfxPoolSize; i++)
        {
            var go = new GameObject("SFX_" + i);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = spatialBlend;
            src.outputAudioMixerGroup = outputMixerGroup;
            pool.Add(src);
        }
    }

    public AudioClip GenerateClip(SoundSettings settings, string clipName = "ProceduralSound")
    {
        return GenerateClip(new[] { settings }, clipName);
    }

    public AudioClip GenerateClip(SoundSettings[] layers, string clipName = "ProceduralSound")
    {
        float[] samples = ProcAudioUtil.RenderLayers(layers, SampleRate);
        AudioClip clip = AudioClip.Create(clipName, samples.Length, 1, SampleRate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    public AudioClip GetPresetClip(Preset preset)
    {
        AudioClip clip;
        if (cacheGeneratedClips && presetCache.TryGetValue(preset, out clip) && clip != null) return clip;
        clip = GenerateClip(ProcAudioUtil.BuildPreset(preset), preset.ToString());
        if (cacheGeneratedClips) presetCache[preset] = clip;
        return clip;
    }

    public AudioSource PlayClip(AudioClip clip, float volume = 1f, float pitch = 1f, float pan = 0f)
    {
        if (clip == null || pool.Count == 0) return null;

        AudioSource src = null;
        for (int i = 0; i < pool.Count; i++)
        {
            int idx = (poolIndex + i) % pool.Count;
            if (!pool[idx].isPlaying) { src = pool[idx]; poolIndex = (idx + 1) % pool.Count; break; }
        }
        if (src == null) // all busy: steal the next one
        {
            src = pool[poolIndex];
            poolIndex = (poolIndex + 1) % pool.Count;
        }

        src.Stop();
        src.clip = clip;
        src.volume = Mathf.Clamp01(volume * masterVolume);
        src.pitch = Mathf.Clamp(pitch, 0.1f, 4f);
        src.panStereo = Mathf.Clamp(pan, -1f, 1f);
        src.loop = false;
        src.Play();
        return src;
    }

    public AudioSource PlaySettings(SoundSettings settings, float volume = 1f, float pitch = 1f, float pan = 0f)
    {
        return PlayClip(GenerateClip(settings), volume, pitch, pan);
    }

    public AudioSource PlayLayers(SoundSettings[] layers, float volume = 1f, float pitch = 1f, float pan = 0f)
    {
        return PlayClip(GenerateClip(layers), volume, pitch, pan);
    }

    public AudioSource PlayPreset(Preset preset, float pitch = 1f, float volume = 1f, float pan = 0f)
    {
        float p = pitch;
        if (randomPitchRange > 0f) p *= 1f + UnityEngine.Random.Range(-randomPitchRange, randomPitchRange);
        return PlayClip(GetPresetClip(preset), volume, p, pan);
    }

    public void PlayPresetAtPoint(Preset preset, Vector3 position, float volume = 1f)
    {
        AudioSource.PlayClipAtPoint(GetPresetClip(preset), position, Mathf.Clamp01(volume * masterVolume));
    }

    public AudioSource PlayLoop(AudioClip clip, float volume = 1f, float pitch = 1f)
    {
        if (clip == null) return null;
        var go = new GameObject("Loop_" + clip.name);
        go.transform.SetParent(transform, false);
        var src = go.AddComponent<AudioSource>();
        src.clip = clip;
        src.loop = true;
        src.volume = Mathf.Clamp01(volume * masterVolume);
        src.pitch = pitch;
        src.spatialBlend = spatialBlend;
        src.outputAudioMixerGroup = outputMixerGroup;
        src.Play();
        loopSources.Add(src);
        return src;
    }

    public AudioSource PlayPresetLoop(Preset preset, float volume = 1f, float pitch = 1f)
    {
        return PlayLoop(GetPresetClip(preset), volume, pitch);
    }

    public void StopLoop(AudioSource src)
    {
        if (src == null) return;
        loopSources.Remove(src);
        src.Stop();
        Destroy(src.gameObject);
    }

    public void StopAllSounds()
    {
        foreach (var s in pool) s.Stop();
        for (int i = loopSources.Count - 1; i >= 0; i--)
            if (loopSources[i] != null) Destroy(loopSources[i].gameObject);
        loopSources.Clear();
        StopMelody();
        AllNotesOff();
    }

    public int NoteOn(float frequency, float velocity = 1f, float duration = -1f)
    {
        if (!enableRealtimeSynth) return -1;
        int sr = SampleRate;

        var v = new Voice();
        v.freq = Mathf.Max(1f, frequency);
        v.velocity = Mathf.Clamp01(velocity);
        v.stage = Stage.Attack;
        v.env = 0f;
        v.sustainLevel = liveSustain;
        v.attackRate = liveAttack <= 0.0001f ? 1f : 1f / (liveAttack * sr);
        v.decayRate = (1f - liveSustain) / (Mathf.Max(0.0001f, liveDecay) * sr);
        if (liveAttack <= 0.0001f) { v.env = 1f; v.stage = Stage.Decay; }
        v.samplesLeft = duration > 0f ? Mathf.Max(1, Mathf.RoundToInt(duration * sr)) : -1;
        v.noise = new NoiseGen(UnityEngine.Random.Range(1, int.MaxValue));

        lock (voiceLock)
        {
            v.id = nextVoiceId++;
            if (voices.Count >= maxVoices) voices.RemoveAt(0);
            voices.Add(v);
        }
        return v.id;
    }
    public int NoteOn(string noteName, float velocity = 1f, float duration = -1f)
    {
        float f;
        if (!TryParseNote(noteName, out f)) { Debug.LogWarning("ProceduralSoundGenerator: bad note '" + noteName + "'"); return -1; }
        return NoteOn(f, velocity, duration);
    }

    public void NoteOff(int id)
    {
        if (id < 0) return;
        lock (voiceLock)
        {
            for (int i = 0; i < voices.Count; i++)
                if (voices[i].id == id) { voices[i].samplesLeft = 0; break; }
        }
    }

    public void AllNotesOff()
    {
        lock (voiceLock)
        {
            for (int i = 0; i < voices.Count; i++) voices[i].samplesLeft = 0;
        }
    }

    public Coroutine PlayMelody(string melody, float bpm = 120f)
    {
        StopMelody();
        melodyRoutine = StartCoroutine(MelodyRoutine(melody, bpm));
        return melodyRoutine;
    }

    public void StopMelody()
    {
        if (melodyRoutine != null) { StopCoroutine(melodyRoutine); melodyRoutine = null; }
        AllNotesOff();
    }

    IEnumerator MelodyRoutine(string melody, float bpm)
    {
        float beatSeconds = 60f / Mathf.Max(1f, bpm);
        string[] tokens = melody.Split(new[] { ' ', '\n', '\r', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);

        foreach (string tok in tokens)
        {
            string notePart = tok;
            float beats = 1f;
            int colon = tok.IndexOf(':');
            if (colon >= 0)
            {
                notePart = tok.Substring(0, colon);
                if (!float.TryParse(tok.Substring(colon + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out beats) || beats <= 0f)
                    beats = 1f;
            }

            bool isRest = notePart.Length > 0 && (notePart[0] == 'R' || notePart[0] == 'r' || notePart[0] == '-');
            if (!isRest)
            {
                foreach (string n in notePart.Split('+'))
                {
                    float f;
                    if (TryParseNote(n, out f)) NoteOn(f, 1f, beats * beatSeconds * 0.95f);
                }
            }
            yield return new WaitForSeconds(beats * beatSeconds);
        }
        melodyRoutine = null;
    }

    public static float MidiToFrequency(int midiNote)
    {
        return 440f * Mathf.Pow(2f, (midiNote - 69) / 12f);
    }

    public static bool TryParseNote(string name, out float frequency)
    {
        frequency = 0f;
        if (string.IsNullOrEmpty(name)) return false;
        name = name.Trim();

        float raw;
        if (float.TryParse(name, NumberStyles.Float, CultureInfo.InvariantCulture, out raw) && raw > 0f)
        {
            frequency = raw;
            return true;
        }

        int semitone;
        switch (char.ToUpperInvariant(name[0]))
        {
            case 'C': semitone = 0; break;
            case 'D': semitone = 2; break;
            case 'E': semitone = 4; break;
            case 'F': semitone = 5; break;
            case 'G': semitone = 7; break;
            case 'A': semitone = 9; break;
            case 'B': semitone = 11; break;
            default: return false;
        }

        int i = 1;
        if (i < name.Length && name[i] == '#') { semitone++; i++; }
        else if (i < name.Length && name[i] == 'b') { semitone--; i++; }

        int octave = 4;
        if (i < name.Length && !int.TryParse(name.Substring(i), NumberStyles.Integer, CultureInfo.InvariantCulture, out octave))
            return false;

        int midi = (octave + 1) * 12 + semitone;
        frequency = MidiToFrequency(midi);
        return true;
    }

    // =================================================================================
    //  PUBLIC API : SAVING WAV
    // =================================================================================
    public string SaveSettingsToWav(SoundSettings settings, string fileName)
    {
        return SaveLayersToWav(new[] { settings }, fileName);
    }

    public string SaveLayersToWav(SoundSettings[] layers, string fileName)
    {
        float[] samples = ProcAudioUtil.RenderLayers(layers, SampleRate);
        if (!fileName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) fileName += ".wav";
        string path = Path.Combine(Application.persistentDataPath, fileName);
        ProcAudioUtil.SaveWav(path, samples, SampleRate, 1);
        Debug.Log("ProceduralSoundGenerator: saved WAV to " + path);
        return path;
    }
    [ContextMenu("Play Inspector Sound")]
    public void PlayInspectorSound() { PlaySettings(inspectorSound); }

    [ContextMenu("Play Test Preset")]
    public void PlayTestPreset() { PlayPreset(testPreset); }

    [ContextMenu("Play Test Melody")]
    public void PlayTestMelody() { PlayMelody(testMelody, testMelodyBpm); }

    [ContextMenu("Stop All Sounds")]
    public void StopAllSoundsMenu() { StopAllSounds(); }

    [ContextMenu("Save Inspector Sound To WAV")]
    public void SaveInspectorSoundToWav() { SaveSettingsToWav(inspectorSound, "InspectorSound"); }

    [ContextMenu("Save Test Preset To WAV")]
    public void SaveTestPresetToWav() { SaveLayersToWav(ProcAudioUtil.BuildPreset(testPreset), testPreset.ToString()); }

    [ContextMenu("Save ALL Presets To WAV")]
    public void SaveAllPresetsToWav()
    {
        foreach (Preset p in Enum.GetValues(typeof(Preset)))
            SaveLayersToWav(ProcAudioUtil.BuildPreset(p), p.ToString());
    }

    void OnAudioFilterRead(float[] data, int channels)
    {
        if (!enableRealtimeSynth || cachedLiveSampleRate <= 0 || channels <= 0) return;

        int sr = cachedLiveSampleRate;
        int frames = data.Length / channels;
        double invSr = 1.0 / sr;

        // read live parameters once per buffer
        WaveType wave = liveWave;
        float pulse = livePulseWidth;
        float vol = liveVolume * masterVolume;
        float vibRate = liveVibratoRate;
        float vibDepth = liveVibratoDepth;
        float detuneMul = (float)Math.Pow(2.0, liveDetuneCents / 1200.0);
        bool detune = Math.Abs(liveDetuneCents) > 0.01f;
        FilterType ft = liveFilter;
        float alpha = 1f - (float)Math.Exp(-2.0 * Math.PI * Math.Min(liveCutoff, sr * 0.45f) / sr);
        float relTime = Math.Max(0.001f, liveRelease);
        float sus = liveSustain;

        lock (voiceLock)
        {
            if (voices.Count == 0 && ft == FilterType.None) return;

            for (int f = 0; f < frames; f++)
            {
                // vibrato multiplier (shared by all voices)
                float vibMul = 1f;
                if (vibRate > 0f && vibDepth > 0f)
                {
                    livePhaseVib += vibRate * invSr;
                    livePhaseVib -= Math.Floor(livePhaseVib);
                    vibMul = (float)Math.Pow(2.0, Math.Sin(livePhaseVib * 2.0 * Math.PI) * vibDepth / 12.0);
                }

                float mix = 0f;

                for (int vi = voices.Count - 1; vi >= 0; vi--)
                {
                    Voice v = voices[vi];

                    // auto release / note off
                    if (v.stage != Stage.Release && v.samplesLeft >= 0)
                    {
                        if (v.samplesLeft == 0)
                        {
                            v.stage = Stage.Release;
                            v.releaseRate = Math.Max(v.env, 0.0001f) / (relTime * sr);
                        }
                        else v.samplesLeft--;
                    }

                    // envelope
                    switch (v.stage)
                    {
                        case Stage.Attack:
                            v.env += v.attackRate;
                            if (v.env >= 1f) { v.env = 1f; v.stage = Stage.Decay; }
                            break;
                        case Stage.Decay:
                            v.env -= v.decayRate;
                            if (v.env <= sus) { v.env = sus; v.stage = Stage.Sustain; }
                            break;
                        case Stage.Sustain:
                            v.env = sus;
                            break;
                        case Stage.Release:
                            v.env -= v.releaseRate;
                            if (v.env <= 0f) { v.env = 0f; v.stage = Stage.Done; }
                            break;
                    }

                    if (v.stage == Stage.Done) { voices.RemoveAt(vi); continue; }

                    // oscillator
                    v.phase += v.freq * vibMul * invSr;
                    v.phase -= Math.Floor(v.phase);
                    float s = ProcAudioUtil.Osc(wave, (float)v.phase, pulse, v.noise);

                    if (detune)
                    {
                        v.phase2 += v.freq * vibMul * detuneMul * invSr;
                        v.phase2 -= Math.Floor(v.phase2);
                        s = 0.5f * (s + ProcAudioUtil.Osc(wave, (float)v.phase2, pulse, v.noise));
                    }

                    mix += s * v.env * v.velocity;
                }

                mix *= vol;

                // global filter on the mix
                if (ft != FilterType.None)
                {
                    liveLp1 += alpha * (mix - liveLp1);
                    liveLp2 += alpha * (liveLp1 - liveLp2);
                    mix = ft == FilterType.LowPass ? liveLp2 : mix - liveLp2;
                }

                // soft limiter
                mix = (float)Math.Tanh(mix);

                int baseIndex = f * channels;
                for (int c = 0; c < channels; c++) data[baseIndex + c] += mix;
            }
        }
    }
}

// =====================================================================================
//  NOISE GENERATOR (white / pink / brown) - safe to use on any thread
// =====================================================================================
public class NoiseGen
{
    readonly System.Random rng;
    float b0, b1, b2, b3, b4, b5, b6, brown;

    public NoiseGen(int seed) { rng = new System.Random(seed); }

    public float White() { return (float)(rng.NextDouble() * 2.0 - 1.0); }

    public float Pink()
    {
        float w = White();
        b0 = 0.99886f * b0 + w * 0.0555179f;
        b1 = 0.99332f * b1 + w * 0.0750759f;
        b2 = 0.96900f * b2 + w * 0.1538520f;
        b3 = 0.86650f * b3 + w * 0.3104856f;
        b4 = 0.55000f * b4 + w * 0.5329522f;
        b5 = -0.7616f * b5 - w * 0.0168980f;
        float p = b0 + b1 + b2 + b3 + b4 + b5 + b6 + w * 0.5362f;
        b6 = w * 0.115926f;
        return p * 0.11f;
    }

    public float Brown()
    {
        float w = White();
        brown = (brown + 0.02f * w) / 1.02f;
        return brown * 3.5f;
    }
}

public static class ProcAudioUtil
{
    const double TwoPi = Math.PI * 2.0;

    public static float Osc(ProceduralSoundGenerator.WaveType wave, float p, float pulse, NoiseGen noise)
    {
        switch (wave)
        {
            case ProceduralSoundGenerator.WaveType.Sine:
                return (float)Math.Sin(p * TwoPi);
            case ProceduralSoundGenerator.WaveType.Square:
                return p < pulse ? 1f : -1f;
            case ProceduralSoundGenerator.WaveType.Saw:
                return 2f * p - 1f;
            case ProceduralSoundGenerator.WaveType.Triangle:
                return 4f * Math.Abs(p - 0.5f) - 1f;
            case ProceduralSoundGenerator.WaveType.WhiteNoise:
                return noise.White();
            case ProceduralSoundGenerator.WaveType.PinkNoise:
                return noise.Pink();
            case ProceduralSoundGenerator.WaveType.BrownNoise:
                return noise.Brown();
        }
        return 0f;
    }

    public static float Envelope(float t, float dur, float a, float d, float sus, float r)
    {
        float level;
        if (a > 0f && t < a) level = t / a;
        else if (d > 0f && t < a + d) level = 1f + (sus - 1f) * ((t - a) / d);
        else level = sus;

        r = Math.Min(r, dur);
        if (r > 0f)
        {
            float relStart = dur - r;
            if (t > relStart) level *= Math.Max(0f, 1f - (t - relStart) / r);
        }
        return level;
    }

    public static float[] Render(ProceduralSoundGenerator.SoundSettings s, int sr)
    {
        float dur = Math.Max(0.01f, s.duration);
        int bodyLen = Math.Max(1, (int)Math.Ceiling(dur * sr));
        bool hasEcho = s.echoDelay > 0.001f && s.echoFeedback > 0.001f;
        int echoSamples = hasEcho ? Math.Max(1, (int)(s.echoDelay * sr)) : 0;
        int tailLen = hasEcho ? echoSamples * 6 : 0;
        int total = bodyLen + tailLen;
        float[] buf = new float[total];

        NoiseGen noise = new NoiseGen(s.seed);
        double phase = 0, vibPhase = 0, tremPhase = 0;
        float lp1 = 0f, lp2 = 0f;
        float held = 0f;
        float startF = Math.Max(1f, s.frequency);
        float endF = Math.Max(1f, s.endFrequency);
        double invSr = 1.0 / sr;
        bool filterOn = s.filter != ProceduralSoundGenerator.FilterType.None;
        int hold = Math.Max(1, s.sampleHold);
        float crushLevels = (s.bitDepth > 0 && s.bitDepth < 16) ? (float)Math.Pow(2.0, s.bitDepth - 1) : 0f;

        for (int i = 0; i < bodyLen; i++)
        {
            float t = (float)(i * invSr);
            float n = bodyLen > 1 ? i / (float)(bodyLen - 1) : 0f;

            // frequency (slide + vibrato)
            float f = s.exponentialSweep
                ? startF * (float)Math.Pow(endF / startF, n)
                : startF + (endF - startF) * n;

            if (s.vibratoRate > 0f && s.vibratoDepth > 0f)
            {
                vibPhase += s.vibratoRate * invSr;
                f *= (float)Math.Pow(2.0, Math.Sin(vibPhase * TwoPi) * s.vibratoDepth / 12.0);
            }

            phase += f * invSr;
            phase -= Math.Floor(phase);

            float x = Osc(s.wave, (float)phase, s.pulseWidth, noise);

            // filter (2 pole)
            if (filterOn)
            {
                float fc = s.cutoff + (s.cutoffEnd - s.cutoff) * n;
                fc = Math.Max(20f, Math.Min(fc, sr * 0.45f));
                float alpha = 1f - (float)Math.Exp(-TwoPi * fc / sr);
                lp1 += alpha * (x - lp1);
                lp2 += alpha * (lp1 - lp2);
                x = s.filter == ProceduralSoundGenerator.FilterType.LowPass ? lp2 : x - lp2;
            }

            // distortion
            if (s.distortion > 0f)
                x = (float)Math.Tanh(x * (1f + s.distortion * 20f));

            // lo-fi
            if (hold > 1)
            {
                if (i % hold == 0) held = x;
                x = held;
            }
            if (crushLevels > 0f)
                x = (float)Math.Round(x * crushLevels) / crushLevels;

            // tremolo
            float amp = 1f;
            if (s.tremoloRate > 0f && s.tremoloDepth > 0f)
            {
                tremPhase += s.tremoloRate * invSr;
                amp = 1f - s.tremoloDepth * 0.5f * (1f + (float)Math.Sin(tremPhase * TwoPi));
            }

            float env = Envelope(t, dur, s.attack, s.decay, s.sustain, s.release);
            buf[i] = x * env * amp * s.volume;
        }

        // echo (recursive comb)
        if (hasEcho)
        {
            for (int i = echoSamples; i < total; i++)
                buf[i] += buf[i - echoSamples] * s.echoFeedback;
        }

        // tiny fade at the very end to avoid clicks
        int fade = Math.Min(64, total);
        for (int i = 0; i < fade; i++)
            buf[total - 1 - i] *= i / (float)fade;

        return buf;
    }

    public static float[] RenderLayers(ProceduralSoundGenerator.SoundSettings[] layers, int sr)
    {
        if (layers == null || layers.Length == 0) return new float[1];

        var rendered = new float[layers.Length][];
        var offsets = new int[layers.Length];
        int total = 1;
        for (int i = 0; i < layers.Length; i++)
        {
            rendered[i] = Render(layers[i], sr);
            offsets[i] = Math.Max(0, (int)(layers[i].startDelay * sr));
            total = Math.Max(total, offsets[i] + rendered[i].Length);
        }

        float[] mix = new float[total];
        for (int l = 0; l < rendered.Length; l++)
        {
            float[] src = rendered[l];
            int off = offsets[l];
            for (int i = 0; i < src.Length; i++) mix[off + i] += src[i];
        }

        // keep it from clipping: scale down only if too loud
        float peak = 0f;
        for (int i = 0; i < total; i++) { float a = Math.Abs(mix[i]); if (a > peak) peak = a; }
        if (peak > 1f)
        {
            float g = 1f / peak;
            for (int i = 0; i < total; i++) mix[i] *= g;
        }
        return mix;
    }

    public static void SaveWav(string path, float[] samples, int sampleRate, int channels)
    {
        string dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

        int dataLen = samples.Length * 2;
        using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
        using (var bw = new BinaryWriter(fs))
        {
            bw.Write(Encoding.ASCII.GetBytes("RIFF"));
            bw.Write(36 + dataLen);
            bw.Write(Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(Encoding.ASCII.GetBytes("fmt "));
            bw.Write(16);
            bw.Write((short)1);
            bw.Write((short)channels);
            bw.Write(sampleRate);
            bw.Write(sampleRate * channels * 2);
            bw.Write((short)(channels * 2));
            bw.Write((short)16);
            bw.Write(Encoding.ASCII.GetBytes("data"));
            bw.Write(dataLen);
            for (int i = 0; i < samples.Length; i++)
            {
                float v = Math.Max(-1f, Math.Min(1f, samples[i]));
                bw.Write((short)(v * 32767f));
            }
        }
    }

    static ProceduralSoundGenerator.SoundSettings S(
        ProceduralSoundGenerator.WaveType w, float f0, float f1, float dur,
        float a, float d, float sus, float r, float vol)
    {
        return new ProceduralSoundGenerator.SoundSettings
        {
            wave = w,
            frequency = f0,
            endFrequency = f1,
            duration = dur,
            attack = a,
            decay = d,
            sustain = sus,
            release = r,
            volume = vol
        };
    }

    public static ProceduralSoundGenerator.SoundSettings[] BuildPreset(ProceduralSoundGenerator.Preset preset)
    {
        var Sine = ProceduralSoundGenerator.WaveType.Sine;
        var Square = ProceduralSoundGenerator.WaveType.Square;
        var Saw = ProceduralSoundGenerator.WaveType.Saw;
        var Tri = ProceduralSoundGenerator.WaveType.Triangle;
        var White = ProceduralSoundGenerator.WaveType.WhiteNoise;
        var Pink = ProceduralSoundGenerator.WaveType.PinkNoise;
        var Brown = ProceduralSoundGenerator.WaveType.BrownNoise;
        var LP = ProceduralSoundGenerator.FilterType.LowPass;
        var HP = ProceduralSoundGenerator.FilterType.HighPass;

        switch (preset)
        {
            case ProceduralSoundGenerator.Preset.Beep:
                return new[] { S(Sine, 880f, 880f, 0.2f, 0.005f, 0.05f, 0.7f, 0.08f, 0.5f) };

            case ProceduralSoundGenerator.Preset.Laser:
                {
                    var s = S(Square, 1800f, 150f, 0.3f, 0f, 0.28f, 0f, 0.02f, 0.35f);
                    s.pulseWidth = 0.3f;
                    return new[] { s };
                }

            case ProceduralSoundGenerator.Preset.Explosion:
                {
                    var boom = S(Brown, 440f, 440f, 1.4f, 0.005f, 1.0f, 0.15f, 0.4f, 0.9f);
                    boom.filter = LP; boom.cutoff = 4000f; boom.cutoffEnd = 150f; boom.distortion = 0.35f;
                    var crack = S(White, 440f, 440f, 0.15f, 0f, 0.12f, 0f, 0.02f, 0.5f);
                    crack.filter = LP; crack.cutoff = 6000f; crack.cutoffEnd = 1000f;
                    var thump = S(Sine, 90f, 30f, 0.5f, 0f, 0.45f, 0f, 0.05f, 0.8f);
                    return new[] { boom, crack, thump };
                }

            case ProceduralSoundGenerator.Preset.Coin:
                {
                    var a = S(Square, 988f, 988f, 0.08f, 0.001f, 0.02f, 0.8f, 0.03f, 0.3f);
                    var b = S(Square, 1319f, 1319f, 0.35f, 0.001f, 0.25f, 0.2f, 0.1f, 0.3f);
                    b.startDelay = 0.08f;
                    return new[] { a, b };
                }

            case ProceduralSoundGenerator.Preset.Jump:
                return new[] { S(Square, 220f, 660f, 0.22f, 0.005f, 0.18f, 0f, 0.03f, 0.35f) };

            case ProceduralSoundGenerator.Preset.Hit:
                {
                    var noise = S(White, 440f, 440f, 0.12f, 0f, 0.1f, 0f, 0.02f, 0.6f);
                    noise.filter = LP; noise.cutoff = 3500f; noise.cutoffEnd = 500f;
                    var body = S(Tri, 220f, 60f, 0.15f, 0f, 0.14f, 0f, 0.01f, 0.7f);
                    return new[] { noise, body };
                }

            case ProceduralSoundGenerator.Preset.PowerUp:
                {
                    float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f, 1318.5f };
                    var list = new ProceduralSoundGenerator.SoundSettings[notes.Length];
                    for (int i = 0; i < notes.Length; i++)
                    {
                        bool last = i == notes.Length - 1;
                        list[i] = S(Square, notes[i], notes[i], last ? 0.35f : 0.1f, 0.002f, 0.05f, 0.6f, last ? 0.2f : 0.03f, 0.25f);
                        list[i].startDelay = i * 0.07f;
                    }
                    return list;
                }

            case ProceduralSoundGenerator.Preset.Click:
                {
                    var s = S(White, 440f, 440f, 0.03f, 0f, 0.02f, 0f, 0.01f, 0.5f);
                    s.filter = HP; s.cutoff = 1500f; s.cutoffEnd = 1500f;
                    return new[] { s };
                }

            case ProceduralSoundGenerator.Preset.Siren:
                {
                    var s = S(Saw, 700f, 700f, 2f, 0.05f, 0f, 1f, 0.1f, 0.3f);
                    s.vibratoRate = 0.8f; s.vibratoDepth = 5f;
                    s.filter = LP; s.cutoff = 3000f; s.cutoffEnd = 3000f;
                    return new[] { s };
                }

            case ProceduralSoundGenerator.Preset.Wind:
                {
                    var s = S(Pink, 440f, 440f, 3f, 1f, 0.5f, 1f, 1f, 0.6f);
                    s.filter = LP; s.cutoff = 300f; s.cutoffEnd = 1500f;
                    s.tremoloRate = 0.4f; s.tremoloDepth = 0.35f;
                    return new[] { s };
                }

            case ProceduralSoundGenerator.Preset.Heal:
                {
                    float[] notes = { 784f, 988f, 1175f, 1568f };
                    var list = new ProceduralSoundGenerator.SoundSettings[notes.Length];
                    for (int i = 0; i < notes.Length; i++)
                    {
                        list[i] = S(Sine, notes[i], notes[i], 0.5f, 0.005f, 0.2f, 0.3f, 0.2f, 0.25f);
                        list[i].startDelay = i * 0.09f;
                        list[i].vibratoRate = 6f; list[i].vibratoDepth = 0.15f;
                        list[i].echoDelay = 0.18f; list[i].echoFeedback = 0.35f;
                    }
                    return list;
                }

            case ProceduralSoundGenerator.Preset.Engine:
                {
                    var s = S(Saw, 55f, 55f, 1.5f, 0.05f, 0f, 1f, 0.1f, 0.5f);
                    s.vibratoRate = 22f; s.vibratoDepth = 0.4f;
                    s.tremoloRate = 30f; s.tremoloDepth = 0.3f;
                    s.filter = LP; s.cutoff = 500f; s.cutoffEnd = 500f;
                    s.distortion = 0.25f;
                    return new[] { s };
                }

            case ProceduralSoundGenerator.Preset.Error:
                {
                    var a = S(Square, 180f, 180f, 0.15f, 0.002f, 0.03f, 0.8f, 0.05f, 0.3f);
                    var b = S(Square, 180f, 180f, 0.15f, 0.002f, 0.03f, 0.8f, 0.05f, 0.3f);
                    b.startDelay = 0.18f;
                    return new[] { a, b };
                }
        }
        return new[] { S(Sine, 440f, 440f, 0.3f, 0.01f, 0.05f, 0.7f, 0.1f, 0.5f) };
    }
}