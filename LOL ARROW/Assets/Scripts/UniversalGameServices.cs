using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UniversalFramework
{

    public class UniversalGameServices : MonoBehaviour
    {
        public static UniversalGameServices Instance { get; private set; }

        #region Inspector Configuration

        [Header("=== 1. SAVE SYSTEM SETTINGS ===")]
        [SerializeField] private string saveFileName = "game_save_data.dat";
        [SerializeField] private bool encryptSaveFile = true;
        [SerializeField] private bool autoSaveOnPauseAndQuit = true;
        [SerializeField] private float autoSaveIntervalSeconds = 60f;

        [Header("=== 2. ECONOMY & LIVES SETTINGS ===")]
        [SerializeField] private int startingCoins = 250;
        [SerializeField] private int startingGems = 10;
        [SerializeField] private int maxLives = 5;
        [SerializeField] private int lifeRegenMinutes = 20;

        [Header("=== 3. AUDIO SETTINGS ===")]
        [SerializeField] private int sfxPoolSize = 12;
        [SerializeField] private List<SoundEntry> soundLibrary = new List<SoundEntry>();

        [Header("=== 4. OBJECT POOL SETTINGS ===")]
        [SerializeField] private List<PoolConfig> initialPools = new List<PoolConfig>();

        [Header("=== 5. ACHIEVEMENTS ===")]
        [SerializeField] private List<AchievementDefinition> achievements = new List<AchievementDefinition>();

        [Header("=== 6. DEVELOPER DEBUG CONSOLE ===")]
        [SerializeField] private bool enableDebugOverlay = true;
        [SerializeField] private KeyCode toggleDebugKey = KeyCode.F1;

        #endregion

        #region Public Events

        public event Action<string, int> OnCurrencyChanged;
        public event Action<int, int> OnLivesChanged;
        public event Action<string> OnAchievementUnlocked;
        public event Action OnSaveDataLoaded;
        public event Action OnSettingsChanged;

        #endregion

        #region Internal State & Subsystems

        private UniversalSaveData _saveData;
        private string _saveFilePath;
        private float _autoSaveTimer;

        private AudioSource _bgmSourceA;
        private AudioSource _bgmSourceB;
        private bool _usingBgmA = true;
        private readonly List<AudioSource> _sfxSources = new List<AudioSource>();
        private readonly Dictionary<string, SoundEntry> _soundMap = new Dictionary<string, SoundEntry>();
        private Coroutine _bgmFadeCoroutine;

        private readonly Dictionary<string, Queue<GameObject>> _poolQueues = new Dictionary<string, Queue<GameObject>>();
        private readonly Dictionary<string, GameObject> _poolPrefabs = new Dictionary<string, GameObject>();
        private Transform _poolContainer;

        private Coroutine _shakeCoroutine;
        private Coroutine _hitStopCoroutine;
        private Vector3 _originalCamLocalPos;
        private Camera _cachedMainCam;

        private bool _showDebugWindow;
        private Rect _debugWindowRect = new Rect(20, 20, 340, 480);
        private float _fpsDeltaTime;
        private readonly List<string> _debugLogs = new List<string>();
        private Vector2 _logScrollPos;

        private static readonly byte[] AesKey = Encoding.UTF8.GetBytes("U9v#4mP!2xL8qR@7zK1wN5tB$3yF6jH0");
        private static readonly byte[] AesIV = Encoding.UTF8.GetBytes("A7d#9kM2pQ5sX8vZ");

        #endregion

        #region Unity Lifecycle

        private void Awake()
        {
            maxLives = Mathf.Max(1, maxLives);
            lifeRegenMinutes = Mathf.Max(1, lifeRegenMinutes);

            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            _saveFilePath = Path.Combine(Application.persistentDataPath, saveFileName);

            LoadGame();
            InitializeAudioSystem();
            InitializeObjectPools();
            RecalculateOfflineLives();

            Application.logMessageReceived += HandleUnityLog;
        }

        private void Update()
        {
            float unscaledDt = Time.unscaledDeltaTime;

            if (autoSaveIntervalSeconds > 0f)
            {
                _autoSaveTimer += unscaledDt;
                if (_autoSaveTimer >= autoSaveIntervalSeconds)
                {
                    _autoSaveTimer = 0f;
                    SaveGame();
                }
            }

            UpdateLivesRegeneration();

            _fpsDeltaTime += (unscaledDt - _fpsDeltaTime) * 0.1f;

            HandleDebugToggleInput();
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus)
            {
                if (autoSaveOnPauseAndQuit) SaveGame();
            }
            else
            {
                RecalculateOfflineLives();
            }
        }

        private void OnApplicationQuit()
        {
            if (autoSaveOnPauseAndQuit) SaveGame();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Application.logMessageReceived -= HandleUnityLog;
                Instance = null;
            }
        }

        #endregion

        #region 1. ENCRYPTED SAVE / LOAD SYSTEM

        public void SaveGame()
        {
            try
            {
                _saveData.lastSaveUtcTicks = DateTime.UtcNow.Ticks;
                string json = JsonUtility.ToJson(_saveData, true);

                if (encryptSaveFile)
                {
                    byte[] encryptedBytes = EncryptStringToBytes(json);
                    File.WriteAllBytes(_saveFilePath, encryptedBytes);
                }
                else
                {
                    File.WriteAllText(_saveFilePath, json, Encoding.UTF8);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[UniversalGameServices] Saving failed: {ex.Message}");
            }
        }

        public void LoadGame()
        {
            try
            {
                if (File.Exists(_saveFilePath))
                {
                    string json;
                    if (encryptSaveFile)
                    {
                        byte[] fileBytes = File.ReadAllBytes(_saveFilePath);
                        json = DecryptStringFromBytes(fileBytes);
                    }
                    else
                    {
                        json = File.ReadAllText(_saveFilePath, Encoding.UTF8);
                    }

                    _saveData = JsonUtility.FromJson<UniversalSaveData>(json);
                    EnsureSaveDataCollections();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UniversalGameServices] Save file corrupted or unreadable, creating fresh save. Details: {ex.Message}");
                _saveData = null;
            }

            if (_saveData == null)
            {
                CreateDefaultSaveData();
                SaveGame();
            }

            OnSaveDataLoaded?.Invoke();
        }

        public void ResetAllSaveData()
        {
            if (File.Exists(_saveFilePath))
            {
                File.Delete(_saveFilePath);
            }

            CreateDefaultSaveData();
            SaveGame();
            OnSaveDataLoaded?.Invoke();
            OnSettingsChanged?.Invoke();
            Debug.Log("[UniversalGameServices] All save data wiped and reset to defaults.");
        }

        private void EnsureSaveDataCollections()
        {
            if (_saveData == null) return;
            if (_saveData.currencies == null) _saveData.currencies = new List<IntKeyValue>();
            if (_saveData.customInts == null) _saveData.customInts = new List<IntKeyValue>();
            if (_saveData.customStrings == null) _saveData.customStrings = new List<StringKeyValue>();
            if (_saveData.unlockedItems == null) _saveData.unlockedItems = new List<string>();
            if (_saveData.unlockedAchievements == null) _saveData.unlockedAchievements = new List<string>();
        }

        private void CreateDefaultSaveData()
        {
            _saveData = new UniversalSaveData
            {
                currentLevel = 1,
                highScore = 0,
                currentLives = maxLives,
                nextLifeUtcTicks = 0,
                musicEnabled = true,
                sfxEnabled = true,
                hapticsEnabled = true,
                musicVolume = 0.8f,
                sfxVolume = 1.0f,
                lastSaveUtcTicks = DateTime.UtcNow.Ticks
            };

            SetCurrencyInternal("coins", startingCoins);
            SetCurrencyInternal("gems", startingGems);
        }

        public void SetInt(string key, int value)
        {
            var entry = _saveData.customInts.Find(x => x.key == key);
            if (entry != null) entry.value = value;
            else _saveData.customInts.Add(new IntKeyValue { key = key, value = value });
        }

        public int GetInt(string key, int defaultValue = 0)
        {
            var entry = _saveData.customInts.Find(x => x.key == key);
            return entry != null ? entry.value : defaultValue;
        }

        public void SetString(string key, string value)
        {
            var entry = _saveData.customStrings.Find(x => x.key == key);
            if (entry != null) entry.value = value;
            else _saveData.customStrings.Add(new StringKeyValue { key = key, value = value });
        }
        public string GetString(string key, string defaultValue = "")
        {
            var entry = _saveData.customStrings.Find(x => x.key == key);
            return entry != null ? entry.value : defaultValue;
        }
        public bool IsItemUnlocked(string itemId)
        {
            return _saveData.unlockedItems.Contains(itemId);
        }
        public void UnlockItem(string itemId)
        {
            if (!_saveData.unlockedItems.Contains(itemId))
            {
                _saveData.unlockedItems.Add(itemId);
                SaveGame();
            }
        }
        public int CurrentLevel
        {
            get => _saveData.currentLevel;
            set { _saveData.currentLevel = Mathf.Max(1, value); }
        }
        public int HighScore
        {
            get => _saveData.highScore;
            set
            {
                if (value > _saveData.highScore)
                {
                    _saveData.highScore = value;
                }
            }
        }
        private byte[] EncryptStringToBytes(string plainText)
        {
            using (Aes aes = Aes.Create())
            {
                aes.Key = AesKey;
                aes.IV = AesIV;
                ICryptoTransform encryptor = aes.CreateEncryptor(aes.Key, aes.IV);
                using (MemoryStream ms = new MemoryStream())
                using (CryptoStream cs = new CryptoStream(ms, encryptor, CryptoStreamMode.Write))
                {
                    using (StreamWriter sw = new StreamWriter(cs))
                    {
                        sw.Write(plainText);
                    }
                    return ms.ToArray();
                }
            }
        }
        private string DecryptStringFromBytes(byte[] cipherText)
        {
            using (Aes aes = Aes.Create())
            {
                aes.Key = AesKey;
                aes.IV = AesIV;
                ICryptoTransform decryptor = aes.CreateDecryptor(aes.Key, aes.IV);
                using (MemoryStream ms = new MemoryStream(cipherText))
                using (CryptoStream cs = new CryptoStream(ms, decryptor, CryptoStreamMode.Read))
                using (StreamReader sr = new StreamReader(cs))
                {
                    return sr.ReadToEnd();
                }
            }
        }
        #endregion
        #region 2. ECONOMY, CURRENCY & LIVES REGENERATION
        public int GetCurrency(string currencyId)
        {
            string id = currencyId.ToLowerInvariant();
            var entry = _saveData.currencies.Find(c => c.key == id);
            return entry != null ? entry.value : 0;
        }
        public void AddCurrency(string currencyId, int amount)
        {
            if (amount <= 0) return;
            string id = currencyId.ToLowerInvariant();
            int updated = GetCurrency(id) + amount;
            SetCurrencyInternal(id, updated);
            OnCurrencyChanged?.Invoke(id, updated);
        }
        public bool SpendCurrency(string currencyId, int amount)
        {
            if (amount <= 0) return true;
            string id = currencyId.ToLowerInvariant();
            int current = GetCurrency(id);
            if (current < amount) return false;
            int updated = current - amount;
            SetCurrencyInternal(id, updated);
            OnCurrencyChanged?.Invoke(id, updated);
            return true;
        }
        private void SetCurrencyInternal(string id, int amount)
        {
            var entry = _saveData.currencies.Find(c => c.key == id);
            if (entry != null) entry.value = Mathf.Max(0, amount);
            else _saveData.currencies.Add(new IntKeyValue { key = id, value = Mathf.Max(0, amount) });
        }
        // Convenience properties for Coins & Gems
        public int Coins => GetCurrency("COINS");
        public int Gems => GetCurrency("GEMS");
        public void AddCoins(int amount) => AddCurrency("COINS", amount);
        public bool SpendCoins(int amount) => SpendCurrency("COINS", amount);
        public void AddGems(int amount) => AddCurrency("GEMS", amount);
        public bool SpendGems(int amount) => SpendCurrency("GEMS", amount);
        public int CurrentLives => _saveData.currentLives;
        public int MaxLives => maxLives;
        public bool HasLives => _saveData.currentLives > 0;
        public bool ConsumeLife()
        {
            if (_saveData.currentLives <= 0) return false;
            bool wasFull = _saveData.currentLives >= maxLives;
            _saveData.currentLives--;
            if (wasFull)
            {
                _saveData.nextLifeUtcTicks = DateTime.UtcNow.AddMinutes(lifeRegenMinutes).Ticks;
            }
            OnLivesChanged?.Invoke(_saveData.currentLives, maxLives);
            return true;
        }
        public void AddLives(int amount)
        {
            if (amount <= 0) return;
            _saveData.currentLives = Mathf.Min(maxLives, _saveData.currentLives + amount);
            if (_saveData.currentLives >= maxLives)
            {
                _saveData.nextLifeUtcTicks = 0;
            }
            OnLivesChanged?.Invoke(_saveData.currentLives, maxLives);
        }
        public void RefillAllLives()
        {
            _saveData.currentLives = maxLives;
            _saveData.nextLifeUtcTicks = 0;
            OnLivesChanged?.Invoke(_saveData.currentLives, maxLives);
        }
        public TimeSpan GetTimeUntilNextLife()
        {
            if (_saveData.currentLives >= maxLives || _saveData.nextLifeUtcTicks <= 0)
                return TimeSpan.Zero;
            DateTime target = new DateTime(_saveData.nextLifeUtcTicks, DateTimeKind.Utc);
            TimeSpan remaining = target - DateTime.UtcNow;
            return remaining.TotalSeconds > 0 ? remaining : TimeSpan.Zero;
        }
        private void UpdateLivesRegeneration()
        {
            if (_saveData == null || _saveData.currentLives >= maxLives || _saveData.nextLifeUtcTicks <= 0)
                return;
            if (DateTime.UtcNow.Ticks >= _saveData.nextLifeUtcTicks)
            {
                RecalculateOfflineLives();
            }
        }
        private void RecalculateOfflineLives()
        {
            if (_saveData == null || _saveData.currentLives >= maxLives || _saveData.nextLifeUtcTicks <= 0)
                return;
            DateTime now = DateTime.UtcNow;
            DateTime nextLifeTime = new DateTime(_saveData.nextLifeUtcTicks, DateTimeKind.Utc);
            if (now >= nextLifeTime)
            {
                TimeSpan elapsedSinceFirstDue = now - nextLifeTime;
                int livesGained = 1 + (int)(elapsedSinceFirstDue.TotalMinutes / lifeRegenMinutes);
                _saveData.currentLives = Mathf.Min(maxLives, _saveData.currentLives + livesGained);
                if (_saveData.currentLives >= maxLives)
                {
                    _saveData.nextLifeUtcTicks = 0;
                }
                else
                {
                    double remainderMinutes = elapsedSinceFirstDue.TotalMinutes % lifeRegenMinutes;
                    _saveData.nextLifeUtcTicks = now.AddMinutes(lifeRegenMinutes - remainderMinutes).Ticks;
                }
                OnLivesChanged?.Invoke(_saveData.currentLives, maxLives);
            }
        }
        #endregion
        #region 3. AUDIO MANAGER (BGM CROSSFADE & POOLED SFX)
        private void InitializeAudioSystem()
        {
            _bgmSourceA = gameObject.AddComponent<AudioSource>();
            _bgmSourceB = gameObject.AddComponent<AudioSource>();
            _bgmSourceA.loop = true;
            _bgmSourceB.loop = true;
            _bgmSourceA.playOnAwake = false;
            _bgmSourceB.playOnAwake = false;
            for (int i = 0; i < Mathf.Max(4, sfxPoolSize); i++)
            {
                AudioSource src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                _sfxSources.Add(src);
            }
            _soundMap.Clear();
            foreach (var entry in soundLibrary)
            {
                if (!string.IsNullOrEmpty(entry.id) && entry.clip != null)
                {
                    _soundMap[entry.id] = entry;
                }
            }
            ApplyAudioSettings();
        }
        public void RegisterSound(string id, AudioClip clip, float volume = 1f, float pitchVariance = 0.05f)
        {
            if (string.IsNullOrEmpty(id) || clip == null) return;
            _soundMap[id] = new SoundEntry
            {
                id = id,
                clip = clip,
                volume = volume,
                pitchVariance = pitchVariance
            };
        }
        public void PlaySFX(string soundId, float pitchMultiplier = 1f)
        {
            if (!_saveData.sfxEnabled) return;
            if (!_soundMap.TryGetValue(soundId, out SoundEntry entry) || entry.clip == null) return;
            AudioSource available = GetAvailableSfxSource();
            available.clip = entry.clip;
            available.volume = entry.volume * _saveData.sfxVolume;
            float randomOffset = UnityEngine.Random.Range(-entry.pitchVariance, entry.pitchVariance);
            available.pitch = Mathf.Clamp(pitchMultiplier + randomOffset, 0.5f, 2.5f);
            available.Play();
        }
        public void PlaySFXClip(AudioClip clip, float volume = 1f, float pitch = 1f)
        {
            if (!_saveData.sfxEnabled || clip == null) return;
            AudioSource available = GetAvailableSfxSource();
            available.clip = clip;
            available.volume = volume * _saveData.sfxVolume;
            available.pitch = Mathf.Clamp(pitch, 0.5f, 2.5f);
            available.Play();
        }
        public void PlayMusic(string musicId, float fadeDuration = 1.0f)
        {
            if (!_soundMap.TryGetValue(musicId, out SoundEntry entry) || entry.clip == null) return;
            PlayMusicClip(entry.clip, fadeDuration);
        }
        public void PlayMusicClip(AudioClip clip, float fadeDuration = 1.0f)
        {
            if (clip == null) return;
            AudioSource active = _usingBgmA ? _bgmSourceA : _bgmSourceB;
            if (active.clip == clip && active.isPlaying) return;
            if (_bgmFadeCoroutine != null) StopCoroutine(_bgmFadeCoroutine);
            _bgmFadeCoroutine = StartCoroutine(CrossfadeMusicRoutine(clip, fadeDuration));
        }
        public void StopMusic(float fadeDuration = 0.5f)
        {
            if (_bgmFadeCoroutine != null) StopCoroutine(_bgmFadeCoroutine);
            _bgmFadeCoroutine = StartCoroutine(FadeOutMusicRoutine(fadeDuration));
        }
        private IEnumerator CrossfadeMusicRoutine(AudioClip newClip, float duration)
        {
            AudioSource outgoing = _usingBgmA ? _bgmSourceA : _bgmSourceB;
            AudioSource incoming = _usingBgmA ? _bgmSourceB : _bgmSourceA;
            _usingBgmA = !_usingBgmA;
            incoming.clip = newClip;
            incoming.volume = 0f;
            if (_saveData.musicEnabled) incoming.Play();
            float targetVol = _saveData.musicEnabled ? _saveData.musicVolume : 0f;
            float startOutVol = outgoing.volume;
            float timer = 0f;
            while (timer < duration)
            {
                timer += Time.unscaledDeltaTime;
                float t = duration > 0f ? timer / duration : 1f;
                outgoing.volume = Mathf.Lerp(startOutVol, 0f, t);
                incoming.volume = Mathf.Lerp(0f, targetVol, t);
                yield return null;
            }
            outgoing.Stop();
            outgoing.volume = 0f;
            incoming.volume = targetVol;
        }
        private IEnumerator FadeOutMusicRoutine(float duration)
        {
            AudioSource active = _usingBgmA ? _bgmSourceA : _bgmSourceB;
            float startVol = active.volume;
            float timer = 0f;
            while (timer < duration)
            {
                timer += Time.unscaledDeltaTime;
                float t = duration > 0f ? timer / duration : 1f;
                active.volume = Mathf.Lerp(startVol, 0f, t);
                yield return null;
            }
            active.Stop();
            active.volume = 0f;
        }
        private AudioSource GetAvailableSfxSource()
        {
            for (int i = 0; i < _sfxSources.Count; i++)
            {
                if (!_sfxSources[i].isPlaying)
                    return _sfxSources[i];
            }
            return _sfxSources[0];
        }
        public bool MusicEnabled
        {
            get => _saveData.musicEnabled;
            set
            {
                _saveData.musicEnabled = value;
                ApplyAudioSettings();
                OnSettingsChanged?.Invoke();
            }
        }
        public bool SfxEnabled
        {
            get => _saveData.sfxEnabled;
            set
            {
                _saveData.sfxEnabled = value;
                OnSettingsChanged?.Invoke();
            }
        }
        public float MusicVolume
        {
            get => _saveData.musicVolume;
            set
            {
                _saveData.musicVolume = Mathf.Clamp01(value);
                ApplyAudioSettings();
                OnSettingsChanged?.Invoke();
            }
        }
        public float SfxVolume
        {
            get => _saveData.sfxVolume;
            set
            {
                _saveData.sfxVolume = Mathf.Clamp01(value);
                OnSettingsChanged?.Invoke();
            }
        }
        private void ApplyAudioSettings()
        {
            AudioSource active = _usingBgmA ? _bgmSourceA : _bgmSourceB;
            if (_saveData.musicEnabled)
            {
                active.volume = _saveData.musicVolume;
                if (active.clip != null && !active.isPlaying) active.Play();
            }
            else
            {
                active.volume = 0f;
            }
        }
        #endregion
        #region 4. GAME JUICE: CAMERA SHAKE, HIT-STOP & HAPTICS
        public void ShakeCamera(float duration = 0.2f, float magnitude = 0.15f)
        {
            if (_cachedMainCam == null) _cachedMainCam = Camera.main;
            if (_cachedMainCam == null) return;
            if (_shakeCoroutine != null)
            {
                StopCoroutine(_shakeCoroutine);
                _cachedMainCam.transform.localPosition = _originalCamLocalPos;
            }
            else
            {
                _originalCamLocalPos = _cachedMainCam.transform.localPosition;
            }
            _shakeCoroutine = StartCoroutine(CameraShakeRoutine(duration, magnitude));
        }
        private IEnumerator CameraShakeRoutine(float duration, float magnitude)
        {
            duration = Mathf.Max(0f, duration);
            float elapsed = 0f;
            while (elapsed < duration)
            {
                if (_cachedMainCam == null) yield break;
                float damping = 1f - (elapsed / duration);
                float offsetX = UnityEngine.Random.Range(-1f, 1f) * magnitude * damping;
                float offsetY = UnityEngine.Random.Range(-1f, 1f) * magnitude * damping;
                _cachedMainCam.transform.localPosition = _originalCamLocalPos + new Vector3(offsetX, offsetY, 0f);
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
            if (_cachedMainCam != null)
            {
                _cachedMainCam.transform.localPosition = _originalCamLocalPos;
            }
            _shakeCoroutine = null;
        }

        public void TriggerHitStop(float freezeDuration = 0.06f, float slowMoScale = 0.05f)
        {
            if (_hitStopCoroutine != null) StopCoroutine(_hitStopCoroutine);
            _hitStopCoroutine = StartCoroutine(HitStopRoutine(freezeDuration, slowMoScale));
        }
        private IEnumerator HitStopRoutine(float duration, float timeScale)
        {
            float previousScale = Time.timeScale;
            Time.timeScale = Mathf.Clamp(timeScale, 0f, 1f);
            yield return new WaitForSecondsRealtime(duration);
            Time.timeScale = previousScale > 0f ? previousScale : 1f;
            _hitStopCoroutine = null;
        }
        public bool HapticsEnabled
        {
            get => _saveData.hapticsEnabled;
            set
            {
                _saveData.hapticsEnabled = value;
                OnSettingsChanged?.Invoke();
            }
        }
        public void TriggerHaptic(HapticStrength strength = HapticStrength.Light)
        {
            if (!_saveData.hapticsEnabled) return;
#if UNITY_ANDROID && !UNITY_EDITOR
try
{
long milliseconds;
switch (strength)
{
    case HapticStrength.Light:
        milliseconds = 15;
        break;
    case HapticStrength.Medium:
        milliseconds = 35;
        break;
    case HapticStrength.Heavy:
        milliseconds = 70;
        break;
    default:
        milliseconds = 20;
        break;
}
using (AndroidJavaClass unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
using (AndroidJavaObject currentActivity = unityPlayer.GetStatic("currentActivity"))
using (AndroidJavaObject vibrator = currentActivity.Call("getSystemService", "vibrator"))
{
if (vibrator != null)
{
vibrator.Call("vibrate", milliseconds);
}
}
}
catch
{
Handheld.Vibrate();
}
#elif UNITY_IOS && !UNITY_EDITOR
Handheld.Vibrate();
#endif
        }
        #endregion
        #region 5. GENERIC OBJECT POOLING SYSTEM
        private void InitializeObjectPools()
        {
            GameObject root = new GameObject("[ObjectPools]");
            root.transform.SetParent(transform);
            _poolContainer = root.transform;
            foreach (var config in initialPools)
            {
                if (!string.IsNullOrEmpty(config.poolId) && config.prefab != null)
                {
                    CreatePool(config.poolId, config.prefab, config.prewarmCount);
                }
            }
        }
        public void CreatePool(string poolId, GameObject prefab, int prewarmCount = 5)
        {
            if (string.IsNullOrEmpty(poolId) || prefab == null) return;
            if (_poolQueues.ContainsKey(poolId))
            {
                Debug.LogWarning($"[UniversalGameServices] Pool '{poolId}' already exists. Skipping duplicate creation.");
                return;
            }

            _poolQueues[poolId] = new Queue<GameObject>();
            _poolPrefabs[poolId] = prefab;

            for (int i = 0; i < Mathf.Max(0, prewarmCount); i++)
            {
                GameObject obj = Instantiate(prefab, _poolContainer);
                obj.SetActive(false);
                var pooledTag = obj.GetComponent<PooledObjectTag>() ?? obj.AddComponent<PooledObjectTag>();
                pooledTag.PoolId = poolId;
                _poolQueues[poolId].Enqueue(obj);
            }
        }
        public GameObject SpawnFromPool(string poolId, Vector3 position, Quaternion rotation, Transform parent = null)
        {
            if (!_poolQueues.TryGetValue(poolId, out Queue<GameObject> queue))
            {
                Debug.LogWarning($"[UniversalGameServices] Pool '{poolId}' does not exist.");
                return null;
            }
            GameObject obj = null;
            while (queue.Count > 0 && obj == null)
            {
                obj = queue.Dequeue();
            }
            if (obj == null)
            {
                obj = Instantiate(_poolPrefabs[poolId]);
                var tag = obj.GetComponent<PooledObjectTag>() ?? obj.AddComponent<PooledObjectTag>();
                tag.PoolId = poolId;
            }
            obj.transform.SetParent(parent);
            obj.transform.SetPositionAndRotation(position, rotation);
            obj.SetActive(true);
            return obj;
        }
        public void ReturnToPool(GameObject obj)
        {
            if (obj == null) return;
            var tag = obj.GetComponent<PooledObjectTag>();
            if (tag == null || !_poolQueues.ContainsKey(tag.PoolId))
            {
                Destroy(obj);
                return;
            }
            obj.SetActive(false);
            obj.transform.SetParent(_poolContainer);
            _poolQueues[tag.PoolId].Enqueue(obj);
        }
        public void ReturnToPoolDelayed(GameObject obj, float delaySeconds)
        {
            if (obj != null)
            {
                StartCoroutine(DelayedDespawnRoutine(obj, delaySeconds));
            }
        }
        private IEnumerator DelayedDespawnRoutine(GameObject obj, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (obj != null && obj.activeInHierarchy)
            {
                ReturnToPool(obj);
            }
        }
        #endregion
        #region 6. ACHIEVEMENTS & STAT TRACKING
        public void IncrementStat(string statKey, int amount = 1)
        {
            int newVal = GetInt("stat_" + statKey, 0) + amount;
            SetInt("stat_" + statKey, newVal);
            foreach (var ach in achievements)
            {
                if (ach.statKey == statKey && !IsAchievementUnlocked(ach.id))
                {
                    if (newVal >= ach.targetValue)
                    {
                        UnlockAchievement(ach.id);
                    }
                }
            }
        }
        public int GetStat(string statKey)
        {
            return GetInt("stat_" + statKey, 0);
        }
        public bool IsAchievementUnlocked(string achievementId)
        {
            return _saveData.unlockedAchievements.Contains(achievementId);
        }
        public void UnlockAchievement(string achievementId)
        {
            if (IsAchievementUnlocked(achievementId)) return;
            _saveData.unlockedAchievements.Add(achievementId);
            var def = achievements.Find(a => a.id == achievementId);
            if (def != null && def.coinReward > 0)
            {
                AddCoins(def.coinReward);
            }
            SaveGame();
            OnAchievementUnlocked?.Invoke(achievementId);
            Debug.Log($"[UniversalGameServices] Achievement Unlocked: {achievementId}");
        }
        #endregion
        #region 7. BUILT-IN DEVELOPER DEBUG CONSOLE (ON-GUI)
        private void HandleDebugToggleInput()
        {
            if (!enableDebugOverlay) return;
            if (Input.GetKeyDown(toggleDebugKey))
            {
                _showDebugWindow = !_showDebugWindow;
            }
            if (Input.touchCount == 4 && Input.GetTouch(3).phase == TouchPhase.Began)
            {
                _showDebugWindow = !_showDebugWindow;
            }
        }
        private void HandleUnityLog(string logString, string stackTrace, LogType type)
        {
            if (_debugLogs.Count > 35) _debugLogs.RemoveAt(0);
            _debugLogs.Add($"[{type}] {logString}");
        }
        private void OnGUI()
        {
            if (!enableDebugOverlay || !_showDebugWindow) return;
            _debugWindowRect = GUI.Window(998877, _debugWindowRect, DrawDebugWindow, "Universal Dev Console (F1)");
        }
        private void DrawDebugWindow(int windowId)
        {
            float fps = _fpsDeltaTime > 0f ? 1.0f / _fpsDeltaTime : 0f;
            GUILayout.Label($"FPS: {fps:F1} | Scene: {SceneManager.GetActiveScene().name}");
            GUILayout.Label($"Level: {CurrentLevel} | Coins: {Coins} | Gems: {Gems} | Lives: {CurrentLives}/{MaxLives}");
            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+1,000 Coins")) AddCoins(1000);
            if (GUILayout.Button("+50 Gems")) AddGems(50);
            if (GUILayout.Button("Full Lives")) RefillAllLives();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Next Level")) CurrentLevel++;
            if (GUILayout.Button("Test Shake")) ShakeCamera(0.25f, 0.2f);
            if (GUILayout.Button("Save Now")) SaveGame();
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Reload Scene"))
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            if (GUILayout.Button("Wipe Save Data"))
                ResetAllSaveData();
            GUILayout.EndHorizontal();
            GUILayout.Space(8);
            GUILayout.Label("Recent Console Logs:");
            _logScrollPos = GUILayout.BeginScrollView(_logScrollPos, GUILayout.Height(220));
            for (int i = _debugLogs.Count - 1; i >= 0; i--)
            {
                GUILayout.Label(_debugLogs[i]);
            }
            GUILayout.EndScrollView();
            if (GUILayout.Button("Close Console")) _showDebugWindow = false;
            GUI.DragWindow();
        }
        #endregion
    }
    #region Supporting Data Structures
    public enum HapticStrength
    {
        Light,
        Medium,
        Heavy
    }
    [Serializable]
    public class SoundEntry
    {
        public string id;
        public AudioClip clip;
        [Range(0f, 1f)] public float volume = 1f;
        [Range(0f, 0.5f)] public float pitchVariance = 0.05f;
    }
    [Serializable]
    public class PoolConfig
    {
        public string poolId;
        public GameObject prefab;
        public int prewarmCount = 10;
    }
    [Serializable]
    public class AchievementDefinition
    {
        public string id;
        public string displayName;
        public string statKey;
        public int targetValue = 10;
        public int coinReward = 100;
    }
    [Serializable]
    public class UniversalSaveData
    {
        public int currentLevel = 1;
        public int highScore = 0;
        public int currentLives = 5;
        public long nextLifeUtcTicks = 0;
        public long lastSaveUtcTicks = 0;
        public bool musicEnabled = true;
        public bool sfxEnabled = true;
        public bool hapticsEnabled = true;
        public float musicVolume = 0.8f;
        public float sfxVolume = 1.0f;
        public List<IntKeyValue> currencies = new List<IntKeyValue>();
        public List<IntKeyValue> customInts = new List<IntKeyValue>();
        public List<StringKeyValue> customStrings = new List<StringKeyValue>();
        public List<string> unlockedItems = new List<string>();
        public List<string> unlockedAchievements = new List<string>();
    }
    [Serializable]
    public class IntKeyValue
    {
        public string key;
        public int value;
    }
    [Serializable]
    public class StringKeyValue
    {
        public string key;
        public string value;
    }
    public class PooledObjectTag : MonoBehaviour
    {
        public string PoolId;
    }
    #endregion
}