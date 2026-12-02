using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Drop into Assets/. Auto-bootstraps; no scene setup needed.
namespace GameKit
{
    // ---------- Singleton base (persists across scenes) ----------
    public abstract class Singleton<T> : MonoBehaviour where T : MonoBehaviour
    {
        public static T I { get; private set; }
        protected virtual void Awake()
        {
            if (I != null && I != this) { Destroy(gameObject); return; }
            I = (T)(object)this;
            DontDestroyOnLoad(gameObject);
        }
    }

    // ---------- Typed event bus: Events.On<Foo>(h); Events.Emit(new Foo()); ----------
    public static class Events
    {
        static readonly Dictionary<Type, Delegate> map = new();
        public static void On<T>(Action<T> h) =>
            map[typeof(T)] = map.TryGetValue(typeof(T), out var d) ? Delegate.Combine(d, h) : h;
        public static void Off<T>(Action<T> h)
        {
            if (map.TryGetValue(typeof(T), out var d)) map[typeof(T)] = Delegate.Remove(d, h);
        }
        public static void Emit<T>(T e)
        {
            if (map.TryGetValue(typeof(T), out var d)) ((Action<T>)d)?.Invoke(e);
        }
    }

    // ---------- Save: any JsonUtility-serializable type ----------
    public static class Save
    {
        [Serializable] class Box<T> { public T v; }
        public static void Set<T>(string key, T value)
        {
            PlayerPrefs.SetString(key, JsonUtility.ToJson(new Box<T> { v = value }));
            PlayerPrefs.Save();
        }
        public static T Get<T>(string key, T def = default)
        {
            var s = PlayerPrefs.GetString(key, "");
            return string.IsNullOrEmpty(s) ? def : JsonUtility.FromJson<Box<T>>(s).v;
        }
    }

    // ---------- Object pool: Pool.Spawn(prefab, pos); Pool.Despawn(go) ----------
    public static class Pool
    {
        static readonly Dictionary<GameObject, Stack<GameObject>> free = new();
        static readonly Dictionary<GameObject, GameObject> owner = new();

        public static GameObject Spawn(GameObject prefab, Vector3 pos = default, Quaternion rot = default)
        {
            if (rot == default) rot = Quaternion.identity;
            if (!free.TryGetValue(prefab, out var st)) free[prefab] = st = new Stack<GameObject>();
            GameObject go = null;
            while (st.Count > 0 && go == null) go = st.Pop();   // skip destroyed entries
            if (go == null) { go = UnityEngine.Object.Instantiate(prefab); owner[go] = prefab; }
            go.transform.SetPositionAndRotation(pos, rot);
            go.SetActive(true);
            return go;
        }

        public static void Despawn(GameObject go)
        {
            if (!owner.TryGetValue(go, out var prefab)) { UnityEngine.Object.Destroy(go); return; }
            go.SetActive(false);
            free[prefab].Push(go);
        }
    }

    // ---------- Audio: music + pooled SFX + persisted mute ----------
    public class Audio : Singleton<Audio>
    {
        AudioSource music;
        readonly List<AudioSource> sfx = new();

        public bool Muted
        {
            get => Save.Get("gk_mute", false);
            set { Save.Set("gk_mute", value); AudioListener.volume = value ? 0 : 1; }
        }

        protected override void Awake()
        {
            base.Awake();
            music = gameObject.AddComponent<AudioSource>();
            music.loop = true;
            AudioListener.volume = Muted ? 0 : 1;
        }

        public void PlayMusic(AudioClip c, float vol = 1)
        {
            if (music.clip == c && music.isPlaying) return;
            music.clip = c; music.volume = vol; music.Play();
        }

        public void PlaySfx(AudioClip c, float vol = 1)
        {
            var src = sfx.Find(s => !s.isPlaying);
            if (src == null) sfx.Add(src = gameObject.AddComponent<AudioSource>());
            src.PlayOneShot(c, vol);
        }
    }

    // ---------- Misc helpers ----------
    public static class Game
    {
        public static bool Paused
        {
            get => Time.timeScale == 0;
            set => Time.timeScale = value ? 0 : 1;
        }
        public static void Load(string scene) { Time.timeScale = 1; SceneManager.LoadSceneAsync(scene); }
        public static void Reload() => Load(SceneManager.GetActiveScene().name);
        public static void Vibrate()
        {
#if UNITY_ANDROID || UNITY_IOS
            Handheld.Vibrate();
#endif
        }
    }

    // ---------- FPS overlay (toggle with Game bootstrap in dev builds only) ----------
    public class FpsCounter : MonoBehaviour
    {
        float dt;
        void Update() => dt += (Time.unscaledDeltaTime - dt) * 0.1f;
        void OnGUI() => GUI.Label(new Rect(10, 10, 200, 30), $"{1f / dt:0} FPS");
    }

    // ---------- Auto-bootstrap ----------
    static class Bootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            var go = new GameObject("[GameKit]");
            go.AddComponent<Audio>();
            if (Debug.isDebugBuild) go.AddComponent<FpsCounter>();
            UnityEngine.Object.DontDestroyOnLoad(go);
        }
    }
}