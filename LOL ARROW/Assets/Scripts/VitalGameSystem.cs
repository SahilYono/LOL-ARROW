using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

public class VitalGameSystem : MonoBehaviour
{
    public static VitalGameSystem Instance { get; private set; }
    [SerializeField] private bool persistBetweenScenes;
    [SerializeField] private bool pauseOnFocusLost;
    [SerializeField] private float autosaveInterval = 30f;
    [SerializeField] private UnityEvent onInitialized = new UnityEvent();
    [SerializeField] private UnityEvent onGamePaused = new UnityEvent();
    [SerializeField] private UnityEvent onGameResumed = new UnityEvent();
    [SerializeField] private UnityEvent onSceneChanged = new UnityEvent();
    private readonly Dictionary<string, float> floatValues = new Dictionary<string, float>();
    private readonly Dictionary<string, int> intValues = new Dictionary<string, int>();
    private readonly Dictionary<string, bool> boolValues = new Dictionary<string, bool>();
    private readonly Dictionary<string, string> stringValues = new Dictionary<string, string>();
    private readonly Dictionary<string, Vector3> vectorValues = new Dictionary<string, Vector3>();
    private readonly Dictionary<string, float> cooldowns = new Dictionary<string, float>();
    private readonly Dictionary<string, GameObject> registeredObjects = new Dictionary<string, GameObject>();
    private readonly Dictionary<string, Action> actions = new Dictionary<string, Action>();
    private readonly Dictionary<string, List<Action>> actionListeners = new Dictionary<string, List<Action>>();
    private readonly Dictionary<string, Queue<GameObject>> objectPools = new Dictionary<string, Queue<GameObject>>();
    private readonly List<Coroutine> runningRoutines = new List<Coroutine>();
    private float autosaveTimer;
    private bool initialized;
    private bool paused;
    private int currentSceneHandle;

    public bool IsInitialized => initialized;
    public bool IsPaused => paused;
    public int CurrentSceneHandle => currentSceneHandle;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        if (persistBetweenScenes)
            DontDestroyOnLoad(gameObject);
        currentSceneHandle = SceneManager.GetActiveScene().handle;
        SceneManager.activeSceneChanged += HandleSceneChanged;
        InitializeDefaults();
        initialized = true;
        onInitialized.Invoke();
    }

    private void Update()
    {
        if (!initialized)
            return;
        TickCooldowns(Time.unscaledDeltaTime);
        if (!paused)
            //AddGameTime(Time.deltaTime);
        UpdateAutosave(Time.unscaledDeltaTime);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
        SceneManager.activeSceneChanged -= HandleSceneChanged;
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (pauseOnFocusLost && !hasFocus)
            PauseGame();
    }

    private void OnApplicationQuit()
    {
        SaveAllValues();
    }

    private void InitializeDefaults()
    {
        floatValues["Health"] = 0f;
        floatValues["Stamina"] = 0f;
        floatValues["Mana"] = 0f;
        floatValues["Energy"] = 0f;
        floatValues["Experience"] = 0f;
        intValues["Score"] = 0;
        intValues["Coins"] = 0;
        intValues["Gems"] = 0;
        intValues["Lives"] = 3;
        intValues["Ammo"] = 0;
        intValues["Level"] = 1;
        intValues["Combo"] = 0;
        floatValues["Multiplier"] = 1f;
        floatValues["MovementSpeed"] = 5f;
        floatValues["JumpForce"] = 5f;
        floatValues["Damage"] = 10f;
        floatValues["Defense"] = 0f;
        floatValues["CriticalChance"] = 0f;
        floatValues["CriticalMultiplier"] = 2f;
        floatValues["GameTime"] = 0f;
        floatValues["Distance"] = 0f;
        floatValues["Progress"] = 0f;
        floatValues["Temperature"] = 0f;
        floatValues["Volume"] = 1f;
        floatValues["MusicVolume"] = 1f;
        floatValues["EffectsVolume"] = 1f;
        floatValues["Sensitivity"] = 1f;
        intValues["Difficulty"] = 1;
        intValues["EnemiesDefeated"] = 0;
        intValues["ItemsCollected"] = 0;
        intValues["WavesCompleted"] = 0;
        intValues["TasksCompleted"] = 0;
        intValues["Deaths"] = 0;
        intValues["Attempts"] = 0;
        intValues["Checkpoints"] = 0;
        intValues["KeysCollected"] = 0;
        intValues["GatesOpened"] = 0;
        intValues["TreasuresFound"] = 0;
        intValues["CraftingMaterials"] = 0;
        intValues["SkillPoints"] = 0;
        floatValues["Reputation"] = 0f;
        floatValues["Morale"] = 100f;
        floatValues["Oxygen"] = 100f;
        floatValues["Fuel"] = 100f;
        floatValues["Shield"] = 0f;
        floatValues["Heat"] = 0f;
        floatValues["Charge"] = 0f;
        floatValues["Rage"] = 0f;
        floatValues["Focus"] = 100f;
        floatValues["Hunger"] = 100f;
        floatValues["Thirst"] = 100f;
        boolValues["FirstLaunch"] = true;
        boolValues["TutorialCompleted"] = false;
        boolValues["SoundEnabled"] = true;
        boolValues["MusicEnabled"] = true;
        stringValues["PlayerName"] = "Player";
    }

    private void HandleSceneChanged(Scene previous, Scene next)
    {
        currentSceneHandle = next.handle;
        onSceneChanged.Invoke();
        ClearSceneObjectReferences();
    }

    private void ClearSceneObjectReferences()
    {
        List<string> keys = new List<string>(registeredObjects.Keys);
        for (int i = 0; i < keys.Count; i++)
        {
            if (registeredObjects[keys[i]] == null)
                registeredObjects.Remove(keys[i]);
        }
    }

    public void PauseGame()
    {
        if (paused)
            return;
        paused = true;
        Time.timeScale = 0f;
        onGamePaused.Invoke();
    }

    public void ResumeGame()
    {
        if (!paused)
            return;
        paused = false;
        Time.timeScale = 1f;
        onGameResumed.Invoke();
    }

    public void TogglePause()
    {
        if (paused)
            ResumeGame();
        else
            PauseGame();
    }

    public void SetTimeScale(float value)
    {
        Time.timeScale = Mathf.Clamp(value, 0f, 5f);
    }

    public void ResetTimeScale()
    {
        Time.timeScale = 1f;
    }

    public void LoadScene(string sceneName)
    {
        if (string.IsNullOrWhiteSpace(sceneName))
            return;
        Time.timeScale = 1f;
        SceneManager.LoadScene(sceneName);
    }

    public void LoadScene(int buildIndex)
    {
        if (buildIndex < 0 || buildIndex >= SceneManager.sceneCountInBuildSettings)
            return;
        Time.timeScale = 1f;
        SceneManager.LoadScene(buildIndex);
    }

    public void ReloadScene()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void LoadNextScene()
    {
        int nextIndex = SceneManager.GetActiveScene().buildIndex + 1;
        if (nextIndex < SceneManager.sceneCountInBuildSettings)
            LoadScene(nextIndex);
    }

    public void LoadPreviousScene()
    {
        int previousIndex = SceneManager.GetActiveScene().buildIndex - 1;
        if (previousIndex >= 0)
            LoadScene(previousIndex);
    }

    public void SetFloat(string key, float value)
    {
        if (string.IsNullOrEmpty(key))
            return;
        floatValues[key] = value;
    }

    public float GetFloat(string key, float fallback = 0f)
    {
        return floatValues.TryGetValue(key, out float value) ? value : fallback;
    }

    public void AddFloat(string key, float amount)
    {
        SetFloat(key, GetFloat(key) + amount);
    }

    public void SetInt(string key, int value)
    {
        if (string.IsNullOrEmpty(key))
            return;
        intValues[key] = value;
    }

    public int GetInt(string key, int fallback = 0)
    {
        return intValues.TryGetValue(key, out int value) ? value : fallback;
    }

    public void AddInt(string key, int amount)
    {
        SetInt(key, GetInt(key) + amount);
    }

    public void SetBool(string key, bool value)
    {
        if (string.IsNullOrEmpty(key))
            return;
        boolValues[key] = value;
    }

    public bool GetBool(string key, bool fallback = false)
    {
        return boolValues.TryGetValue(key, out bool value) ? value : fallback;
    }

    public void SetString(string key, string value)
    {
        if (string.IsNullOrEmpty(key))
            return;
        stringValues[key] = value ?? string.Empty;
    }

    public string GetString(string key, string fallback = "")
    {
        return stringValues.TryGetValue(key, out string value) ? value : fallback;
    }

    public void SetVector3(string key, Vector3 value)
    {
        if (string.IsNullOrEmpty(key))
            return;
        vectorValues[key] = value;
    }

    public Vector3 GetVector3(string key, Vector3 fallback = default)
    {
        return vectorValues.TryGetValue(key, out Vector3 value) ? value : fallback;
    }

    public bool HasValue(string key)
    {
        return floatValues.ContainsKey(key) || intValues.ContainsKey(key) || boolValues.ContainsKey(key) || stringValues.ContainsKey(key) || vectorValues.ContainsKey(key);
    }

    public void RemoveValue(string key)
    {
        floatValues.Remove(key);
        intValues.Remove(key);
        boolValues.Remove(key);
        stringValues.Remove(key);
        vectorValues.Remove(key);
    }

    public void ClearRuntimeValues()
    {
        floatValues.Clear();
        intValues.Clear();
        boolValues.Clear();
        stringValues.Clear();
        vectorValues.Clear();
        InitializeDefaults();
    }

    public void SetCooldown(string key, float duration)
    {
        if (string.IsNullOrEmpty(key))
            return;
        cooldowns[key] = Mathf.Max(0f, duration);
    }

    public bool IsCooldownReady(string key)
    {
        return !cooldowns.TryGetValue(key, out float remaining) || remaining <= 0f;
    }

    public float GetCooldownRemaining(string key)
    {
        return cooldowns.TryGetValue(key, out float remaining) ? Mathf.Max(0f, remaining) : 0f;
    }

    public bool TryUseCooldown(string key, float duration)
    {
        if (!IsCooldownReady(key))
            return false;
        SetCooldown(key, duration);
        return true;
    }

    private void TickCooldowns(float deltaTime)
    {
        if (cooldowns.Count == 0)
            return;
        List<string> keys = new List<string>(cooldowns.Keys);
        for (int i = 0; i < keys.Count; i++)
            cooldowns[keys[i]] = Mathf.Max(0f, cooldowns[keys[i]] - deltaTime);
    }

    public void RegisterObject(string key, GameObject target)
    {
        if (string.IsNullOrEmpty(key) || target == null)
            return;
        registeredObjects[key] = target;
    }

    public GameObject GetRegisteredObject(string key)
    {
        return registeredObjects.TryGetValue(key, out GameObject target) ? target : null;
    }

    public void UnregisterObject(string key)
    {
        registeredObjects.Remove(key);
    }

    public void RegisterAction(string key, Action action)
    {
        if (string.IsNullOrEmpty(key) || action == null)
            return;
        actions[key] = action;
    }

    public void InvokeAction(string key)
    {
        if (actions.TryGetValue(key, out Action action))
            action.Invoke();
    }

    public void UnregisterAction(string key)
    {
        actions.Remove(key);
    }

    public void Subscribe(string eventName, Action listener)
    {
        if (string.IsNullOrEmpty(eventName) || listener == null)
            return;
        if (!actionListeners.TryGetValue(eventName, out List<Action> listeners))
        {
            listeners = new List<Action>();
            actionListeners[eventName] = listeners;
        }
        if (!listeners.Contains(listener))
            listeners.Add(listener);
    }

    public void Unsubscribe(string eventName, Action listener)
    {
        if (actionListeners.TryGetValue(eventName, out List<Action> listeners))
            listeners.Remove(listener);
    }

    public void Publish(string eventName)
    {
        if (!actionListeners.TryGetValue(eventName, out List<Action> listeners))
            return;
        Action[] snapshot = listeners.ToArray();
        for (int i = 0; i < snapshot.Length; i++)
            snapshot[i]?.Invoke();
    }

    public void CreatePool(string key, GameObject prefab, int amount, Transform parent = null)
    {
        if (string.IsNullOrEmpty(key) || prefab == null || amount <= 0)
            return;
        if (!objectPools.ContainsKey(key))
            objectPools[key] = new Queue<GameObject>();
        for (int i = 0; i < amount; i++)
        {
            GameObject instance = Instantiate(prefab, parent);
            instance.SetActive(false);
            objectPools[key].Enqueue(instance);
        }
    }

    public GameObject GetPooledObject(string key, Vector3 position, Quaternion rotation)
    {
        if (!objectPools.TryGetValue(key, out Queue<GameObject> pool) || pool.Count == 0)
            return null;
        GameObject instance = pool.Dequeue();
        if (instance == null)
            return GetPooledObject(key, position, rotation);
        instance.transform.SetPositionAndRotation(position, rotation);
        instance.SetActive(true);
        pool.Enqueue(instance);
        return instance;
    }

    public void ReturnToPool(GameObject instance)
    {
        if (instance == null)
            return;
        instance.SetActive(false);
    }

    public void SaveAllValues()
    {
        foreach (KeyValuePair<string, float> pair in floatValues)
            PlayerPrefs.SetFloat("UGS_F_" + pair.Key, pair.Value);
        foreach (KeyValuePair<string, int> pair in intValues)
            PlayerPrefs.SetInt("UGS_I_" + pair.Key, pair.Value);
        foreach (KeyValuePair<string, bool> pair in boolValues)
            PlayerPrefs.SetInt("UGS_B_" + pair.Key, pair.Value ? 1 : 0);
        foreach (KeyValuePair<string, string> pair in stringValues)
            PlayerPrefs.SetString("UGS_S_" + pair.Key, pair.Value);
        PlayerPrefs.Save();
    }

    public void LoadFloat(string key, float fallback = 0f)
    {
        SetFloat(key, PlayerPrefs.GetFloat("UGS_F_" + key, fallback));
    }

    public void LoadInt(string key, int fallback = 0)
    {
        SetInt(key, PlayerPrefs.GetInt("UGS_I_" + key, fallback));
    }

    public void LoadBool(string key, bool fallback = false)
    {
        SetBool(key, PlayerPrefs.GetInt("UGS_B_" + key, fallback ? 1 : 0) == 1);
    }

    public void LoadString(string key, string fallback = "")
    {
        SetString(key, PlayerPrefs.GetString("UGS_S_" + key, fallback));
    }

    private void UpdateAutosave(float deltaTime)
    {
        if (autosaveInterval <= 0f)
            return;
        autosaveTimer += deltaTime;
        if (autosaveTimer < autosaveInterval)
            return;
        autosaveTimer = 0f;
        SaveAllValues();
    }

    public void AddGameTime(float amount)
    {
        AddFloat("GameTime", Mathf.Max(0f, amount));
    }

    public string GetFormattedGameTime()
    {
        TimeSpan time = TimeSpan.FromSeconds(GetFloat("GameTime"));
        return time.ToString(@"hh\:mm\:ss");
    }

    public void AddScore(int amount)
    {
        SetInt("Score", Mathf.Max(0, GetInt("Score") + amount));
    }

    public void AddCoins(int amount)
    {
        SetInt("Coins", Mathf.Max(0, GetInt("Coins") + amount));
    }

    public bool TrySpendCoins(int amount)
    {
        if (amount < 0 || GetInt("Coins") < amount)
            return false;
        //AddCoins(-amount);
        return true;
    }

    public void AddExperience(float amount)
    {
        SetFloat("Experience", Mathf.Max(0f, GetFloat("Experience") + amount));
    }

    public void SetProgress(float value)
    {
        SetFloat("Progress", Mathf.Clamp01(value));
    }

    public void AddProgress(float amount)
    {
        //SetProgress(GetFloat("Progress") + amount);
    }

    public void SetHealth(float value)
    {
        SetFloat("Health", Mathf.Max(0f, value));
    }

    public void DamageHealth(float amount)
    {
        //SetHealth(GetFloat("Health") - Mathf.Max(0f, amount));
    }

    public void RestoreHealth(float amount)
    {
        //SetHealth(GetFloat("Health") + Mathf.Max(0f, amount));
    }

    public void SetPlayerName(string value)
    {
        SetString("PlayerName", value);
    }

    public void SetMusicEnabled(bool value)
    {
        SetBool("MusicEnabled", value);
    }

    public void SetSoundEnabled(bool value)
    {
        SetBool("SoundEnabled", value);
    }

    public void SetMusicVolume(float value)
    {
        SetFloat("MusicVolume", Mathf.Clamp01(value));
    }

    public void SetEffectsVolume(float value)
    {
        SetFloat("EffectsVolume", Mathf.Clamp01(value));
    }

    public void SetTransformPosition(Transform target, Vector3 position)
    {
        if (target != null)
            target.position = position;
    }

    public void SetTransformRotation(Transform target, Vector3 eulerAngles)
    {
        if (target != null)
            target.rotation = Quaternion.Euler(eulerAngles);
    }

    public void SetTransformScale(Transform target, Vector3 scale)
    {
        if (target != null)
            target.localScale = scale;
    }

    public void MoveTowards(Transform target, Vector3 destination, float speed)
    {
        if (target == null)
            return;
        target.position = Vector3.MoveTowards(target.position, destination, Mathf.Max(0f, speed) * Time.deltaTime);
    }

    public void RotateTowards(Transform target, Vector3 direction, float speed)
    {
        if (target == null || direction.sqrMagnitude <= 0.0001f)
            return;
        Quaternion desired = Quaternion.LookRotation(direction.normalized);
        target.rotation = Quaternion.RotateTowards(target.rotation, desired, Mathf.Max(0f, speed) * Time.deltaTime);
    }

    public float GetDistance(Transform first, Transform second)
    {
        if (first == null || second == null)
            return 0f;
        return Vector3.Distance(first.position, second.position);
    }

    public bool IsWithinRange(Transform first, Transform second, float range)
    {
        return first != null && second != null && GetDistance(first, second) <= Mathf.Max(0f, range);
    }

    public void SetActive(GameObject target, bool value)
    {
        if (target != null)
            target.SetActive(value);
    }

    public void DestroyObject(GameObject target)
    {
        if (target != null)
            Destroy(target);
    }

    public void SetRendererColor(Renderer target, Color color)
    {
        if (target != null && target.material != null)
            target.material.color = color;
    }

    public void SetCanvasGroup(CanvasGroup target, float alpha, bool interactable)
    {
        if (target == null)
            return;
        target.alpha = Mathf.Clamp01(alpha);
        target.interactable = interactable;
        target.blocksRaycasts = interactable;
    }

    public Coroutine RunRoutine(IEnumerator routine)
    {
        if (routine == null)
            return null;
        Coroutine handle = StartCoroutine(routine);
        runningRoutines.Add(handle);
        return handle;
    }

    public void StopRoutine(Coroutine routine)
    {
        if (routine == null)
            return;
        StopCoroutine(routine);
        runningRoutines.Remove(routine);
    }

    public void StopAllManagedRoutines()
    {
        for (int i = 0; i < runningRoutines.Count; i++)
        {
            if (runningRoutines[i] != null)
                StopCoroutine(runningRoutines[i]);
        }
        runningRoutines.Clear();
    }

    public float Remap(float value, float inputMin, float inputMax, float outputMin, float outputMax)
    {
        if (Mathf.Approximately(inputMin, inputMax))
            return outputMin;
        float normalized = Mathf.InverseLerp(inputMin, inputMax, value);
        return Mathf.Lerp(outputMin, outputMax, normalized);
    }

    public float SmoothValue(float current, float target, float speed)
    {
        return Mathf.Lerp(current, target, 1f - Mathf.Exp(-Mathf.Max(0f, speed) * Time.deltaTime));
    }

    public Vector3 SmoothVector(Vector3 current, Vector3 target, float speed)
    {
        return Vector3.Lerp(current, target, 1f - Mathf.Exp(-Mathf.Max(0f, speed) * Time.deltaTime));
    }

    public bool Chance(float probability)
    {
        return UnityEngine.Random.value <= Mathf.Clamp01(probability);
    }

    public int RandomRange(int minimum, int maximum)
    {
        return UnityEngine.Random.Range(minimum, maximum);
    }

    public float RandomRange(float minimum, float maximum)
    {
        return UnityEngine.Random.Range(minimum, maximum);
    }

    public Vector3 RandomInsideSphere(float radius)
    {
        return UnityEngine.Random.insideUnitSphere * Mathf.Max(0f, radius);
    }

    public Vector3 RandomInsideCircle(float radius)
    {
        Vector2 point = UnityEngine.Random.insideUnitCircle * Mathf.Max(0f, radius);
        return new Vector3(point.x, 0f, point.y);
    }

    public void ResetSession()
    {
        StopAllManagedRoutines();
        cooldowns.Clear();
        ClearRuntimeValues();
        autosaveTimer = 0f;
    }

    public void DeleteSavedValues()
    {
        List<string> keys = new List<string>();
        foreach (string key in PlayerPrefs.GetString("UGS_KEYS", string.Empty).Split('|'))
        {
            if (!string.IsNullOrEmpty(key))
                keys.Add(key);
        }
        for (int i = 0; i < keys.Count; i++)
            PlayerPrefs.DeleteKey(keys[i]);
        PlayerPrefs.DeleteKey("UGS_KEYS");
        PlayerPrefs.Save();
    }

    public float GetHealth()
    {
        return GetFloat("Health", 0f);
    }



    public float GetStamina()
    {
        return GetFloat("Stamina", 0f);
    }

    public void SetStamina(float value)
    {
        SetFloat("Stamina", value);
    }

    public void AddStamina(float amount)
    {
        SetStamina(GetStamina() + amount);
    }

    public void ResetStamina()
    {
        SetStamina(0f);
    }

    public float GetMana()
    {
        return GetFloat("Mana", 0f);
    }

    public void SetMana(float value)
    {
        SetFloat("Mana", value);
    }

    public void AddMana(float amount)
    {
        SetMana(GetMana() + amount);
    }

    public void ResetMana()
    {
        SetMana(0f);
    }

    public float GetEnergy()
    {
        return GetFloat("Energy", 0f);
    }

    public void SetEnergy(float value)
    {
        SetFloat("Energy", value);
    }

    public void AddEnergy(float amount)
    {
        SetEnergy(GetEnergy() + amount);
    }

    public void ResetEnergy()
    {
        SetEnergy(0f);
    }

    public float GetExperience()
    {
        return GetFloat("Experience", 0f);
    }

    public void SetExperience(float value)
    {
        SetFloat("Experience", value);
    }



    public void ResetExperience()
    {
        SetExperience(0f);
    }

    public int GetScore()
    {
        return GetInt("Score", 0);
    }

    public void SetScore(int value)
    {
        SetInt("Score", value);
    }


    public void ResetScore()
    {
        SetScore(0);
    }

    public int GetCoins()
    {
        return GetInt("Coins", 0);
    }

    public void SetCoins(int value)
    {
        SetInt("Coins", value);
    }


    public void ResetCoins()
    {
        SetCoins(0);
    }

    public int GetGems()
    {
        return GetInt("Gems", 0);
    }

    public void SetGems(int value)
    {
        SetInt("Gems", value);
    }

    public void AddGems(int amount)
    {
        SetGems(GetGems() + amount);
    }

    public void ResetGems()
    {
        SetGems(0);
    }

    public int GetLives()
    {
        return GetInt("Lives", 3);
    }

    public void SetLives(int value)
    {
        SetInt("Lives", value);
    }

    public void AddLives(int amount)
    {
        SetLives(GetLives() + amount);
    }

    public void ResetLives()
    {
        SetLives(3);
    }

    public int GetAmmo()
    {
        return GetInt("Ammo", 0);
    }

    public void SetAmmo(int value)
    {
        SetInt("Ammo", value);
    }

    public void AddAmmo(int amount)
    {
        SetAmmo(GetAmmo() + amount);
    }

    public void ResetAmmo()
    {
        SetAmmo(0);
    }

    public int GetLevel()
    {
        return GetInt("Level", 1);
    }

    public void SetLevel(int value)
    {
        SetInt("Level", value);
    }

    public void AddLevel(int amount)
    {
        SetLevel(GetLevel() + amount);
    }

    public void ResetLevel()
    {
        SetLevel(1);
    }

    public int GetCombo()
    {
        return GetInt("Combo", 0);
    }

    public void SetCombo(int value)
    {
        SetInt("Combo", value);
    }

    public void AddCombo(int amount)
    {
        SetCombo(GetCombo() + amount);
    }

    public void ResetCombo()
    {
        SetCombo(0);
    }

    public float GetMultiplier()
    {
        return GetFloat("Multiplier", 1f);
    }

    public void SetMultiplier(float value)
    {
        SetFloat("Multiplier", value);
    }

    public void AddMultiplier(float amount)
    {
        SetMultiplier(GetMultiplier() + amount);
    }

    public void ResetMultiplier()
    {
        SetMultiplier(1f);
    }

    public float GetMovementSpeed()
    {
        return GetFloat("MovementSpeed", 5f);
    }

    public void SetMovementSpeed(float value)
    {
        SetFloat("MovementSpeed", value);
    }

    public void AddMovementSpeed(float amount)
    {
        SetMovementSpeed(GetMovementSpeed() + amount);
    }

    public void ResetMovementSpeed()
    {
        SetMovementSpeed(5f);
    }

    public float GetJumpForce()
    {
        return GetFloat("JumpForce", 5f);
    }

    public void SetJumpForce(float value)
    {
        SetFloat("JumpForce", value);
    }

    public void AddJumpForce(float amount)
    {
        SetJumpForce(GetJumpForce() + amount);
    }

    public void ResetJumpForce()
    {
        SetJumpForce(5f);
    }

    public float GetDamage()
    {
        return GetFloat("Damage", 10f);
    }

    public void SetDamage(float value)
    {
        SetFloat("Damage", value);
    }

    public void AddDamage(float amount)
    {
        SetDamage(GetDamage() + amount);
    }

    public void ResetDamage()
    {
        SetDamage(10f);
    }

    public float GetDefense()
    {
        return GetFloat("Defense", 0f);
    }

    public void SetDefense(float value)
    {
        SetFloat("Defense", value);
    }

    public void AddDefense(float amount)
    {
        SetDefense(GetDefense() + amount);
    }

    public void ResetDefense()
    {
        SetDefense(0f);
    }

    public float GetCriticalChance()
    {
        return GetFloat("CriticalChance", 0f);
    }

    public void SetCriticalChance(float value)
    {
        SetFloat("CriticalChance", value);
    }

    public void AddCriticalChance(float amount)
    {
        SetCriticalChance(GetCriticalChance() + amount);
    }

    public void ResetCriticalChance()
    {
        SetCriticalChance(0f);
    }

    public float GetCriticalMultiplier()
    {
        return GetFloat("CriticalMultiplier", 2f);
    }

    public void SetCriticalMultiplier(float value)
    {
        SetFloat("CriticalMultiplier", value);
    }

    public void AddCriticalMultiplier(float amount)
    {
        SetCriticalMultiplier(GetCriticalMultiplier() + amount);
    }

    public void ResetCriticalMultiplier()
    {
        SetCriticalMultiplier(2f);
    }

    public float GetGameTime()
    {
        return GetFloat("GameTime", 0f);
    }

    public void SetGameTime(float value)
    {
        SetFloat("GameTime", value);
    }


    public void ResetGameTime()
    {
        SetGameTime(0f);
    }

    public float GetDistance()
    {
        return GetFloat("Distance", 0f);
    }

    public void SetDistance(float value)
    {
        SetFloat("Distance", value);
    }

    public void AddDistance(float amount)
    {
        SetDistance(GetDistance() + amount);
    }

    public void ResetDistance()
    {
        SetDistance(0f);
    }

    public float GetProgress()
    {
        return GetFloat("Progress", 0f);
    }


    public float GetTemperature()
    {
        return GetFloat("Temperature", 0f);
    }

    public void SetTemperature(float value)
    {
        SetFloat("Temperature", value);
    }

    public void AddTemperature(float amount)
    {
        SetTemperature(GetTemperature() + amount);
    }

    public void ResetTemperature()
    {
        SetTemperature(0f);
    }

    public float GetVolume()
    {
        return GetFloat("Volume", 1f);
    }

    public void SetVolume(float value)
    {
        SetFloat("Volume", value);
    }

    public void AddVolume(float amount)
    {
        SetVolume(GetVolume() + amount);
    }

    public void ResetVolume()
    {
        SetVolume(1f);
    }

    public float GetMusicVolume()
    {
        return GetFloat("MusicVolume", 1f);
    }

    public float GetEffectsVolume()
    {
        return GetFloat("EffectsVolume", 1f);
    }


    public float GetSensitivity()
    {
        return GetFloat("Sensitivity", 1f);
    }

    public void SetSensitivity(float value)
    {
        SetFloat("Sensitivity", value);
    }

    public void AddSensitivity(float amount)
    {
        SetSensitivity(GetSensitivity() + amount);
    }

    public void ResetSensitivity()
    {
        SetSensitivity(1f);
    }

    public int GetDifficulty()
    {
        return GetInt("Difficulty", 1);
    }

    public void SetDifficulty(int value)
    {
        SetInt("Difficulty", value);
    }

    public void AddDifficulty(int amount)
    {
        SetDifficulty(GetDifficulty() + amount);
    }

    public void ResetDifficulty()
    {
        SetDifficulty(1);
    }

    public int GetEnemiesDefeated()
    {
        return GetInt("EnemiesDefeated", 0);
    }

    public void SetEnemiesDefeated(int value)
    {
        SetInt("EnemiesDefeated", value);
    }

    public void AddEnemiesDefeated(int amount)
    {
        SetEnemiesDefeated(GetEnemiesDefeated() + amount);
    }

    public void ResetEnemiesDefeated()
    {
        SetEnemiesDefeated(0);
    }

    public int GetItemsCollected()
    {
        return GetInt("ItemsCollected", 0);
    }

    public void SetItemsCollected(int value)
    {
        SetInt("ItemsCollected", value);
    }

    public void AddItemsCollected(int amount)
    {
        SetItemsCollected(GetItemsCollected() + amount);
    }

    public void ResetItemsCollected()
    {
        SetItemsCollected(0);
    }

    public int GetWavesCompleted()
    {
        return GetInt("WavesCompleted", 0);
    }

    public void SetWavesCompleted(int value)
    {
        SetInt("WavesCompleted", value);
    }

    public void AddWavesCompleted(int amount)
    {
        SetWavesCompleted(GetWavesCompleted() + amount);
    }

    public void ResetWavesCompleted()
    {
        SetWavesCompleted(0);
    }

    public int GetTasksCompleted()
    {
        return GetInt("TasksCompleted", 0);
    }

    public void SetTasksCompleted(int value)
    {
        SetInt("TasksCompleted", value);
    }

    public void AddTasksCompleted(int amount)
    {
        SetTasksCompleted(GetTasksCompleted() + amount);
    }

    public void ResetTasksCompleted()
    {
        SetTasksCompleted(0);
    }

    public int GetDeaths()
    {
        return GetInt("Deaths", 0);
    }

    public void SetDeaths(int value)
    {
        SetInt("Deaths", value);
    }

    public void AddDeaths(int amount)
    {
        SetDeaths(GetDeaths() + amount);
    }

    public void ResetDeaths()
    {
        SetDeaths(0);
    }

    public int GetAttempts()
    {
        return GetInt("Attempts", 0);
    }

    public void SetAttempts(int value)
    {
        SetInt("Attempts", value);
    }

    public void AddAttempts(int amount)
    {
        SetAttempts(GetAttempts() + amount);
    }

    public void ResetAttempts()
    {
        SetAttempts(0);
    }

    public int GetCheckpoints()
    {
        return GetInt("Checkpoints", 0);
    }

    public void SetCheckpoints(int value)
    {
        SetInt("Checkpoints", value);
    }

    public void AddCheckpoints(int amount)
    {
        SetCheckpoints(GetCheckpoints() + amount);
    }

    public void ResetCheckpoints()
    {
        SetCheckpoints(0);
    }

    public int GetKeysCollected()
    {
        return GetInt("KeysCollected", 0);
    }

    public void SetKeysCollected(int value)
    {
        SetInt("KeysCollected", value);
    }

    public void AddKeysCollected(int amount)
    {
        SetKeysCollected(GetKeysCollected() + amount);
    }

    public void ResetKeysCollected()
    {
        SetKeysCollected(0);
    }

    public int GetGatesOpened()
    {
        return GetInt("GatesOpened", 0);
    }

    public void SetGatesOpened(int value)
    {
        SetInt("GatesOpened", value);
    }

    public void AddGatesOpened(int amount)
    {
        SetGatesOpened(GetGatesOpened() + amount);
    }

    public void ResetGatesOpened()
    {
        SetGatesOpened(0);
    }

    public int GetTreasuresFound()
    {
        return GetInt("TreasuresFound", 0);
    }

    public void SetTreasuresFound(int value)
    {
        SetInt("TreasuresFound", value);
    }

    public void AddTreasuresFound(int amount)
    {
        SetTreasuresFound(GetTreasuresFound() + amount);
    }

    public void ResetTreasuresFound()
    {
        SetTreasuresFound(0);
    }

    public int GetCraftingMaterials()
    {
        return GetInt("CraftingMaterials", 0);
    }

    public void SetCraftingMaterials(int value)
    {
        SetInt("CraftingMaterials", value);
    }

    public void AddCraftingMaterials(int amount)
    {
        SetCraftingMaterials(GetCraftingMaterials() + amount);
    }

    public void ResetCraftingMaterials()
    {
        SetCraftingMaterials(0);
    }

    public int GetSkillPoints()
    {
        return GetInt("SkillPoints", 0);
    }

    public void SetSkillPoints(int value)
    {
        SetInt("SkillPoints", value);
    }

    public void AddSkillPoints(int amount)
    {
        SetSkillPoints(GetSkillPoints() + amount);
    }

    public void ResetSkillPoints()
    {
        SetSkillPoints(0);
    }

    public float GetReputation()
    {
        return GetFloat("Reputation", 0f);
    }

    public void SetReputation(float value)
    {
        SetFloat("Reputation", value);
    }

    public void AddReputation(float amount)
    {
        SetReputation(GetReputation() + amount);
    }

    public void ResetReputation()
    {
        SetReputation(0f);
    }

    public float GetMorale()
    {
        return GetFloat("Morale", 100f);
    }

    public void SetMorale(float value)
    {
        SetFloat("Morale", value);
    }

    public void AddMorale(float amount)
    {
        SetMorale(GetMorale() + amount);
    }

    public void ResetMorale()
    {
        SetMorale(100f);
    }

    public float GetOxygen()
    {
        return GetFloat("Oxygen", 100f);
    }

    public void SetOxygen(float value)
    {
        SetFloat("Oxygen", value);
    }

    public void AddOxygen(float amount)
    {
        SetOxygen(GetOxygen() + amount);
    }

    public void ResetOxygen()
    {
        SetOxygen(100f);
    }

    public float GetFuel()
    {
        return GetFloat("Fuel", 100f);
    }

    public void SetFuel(float value)
    {
        SetFloat("Fuel", value);
    }

    public void AddFuel(float amount)
    {
        SetFuel(GetFuel() + amount);
    }

    public void ResetFuel()
    {
        SetFuel(100f);
    }

    public float GetShield()
    {
        return GetFloat("Shield", 0f);
    }

    public void SetShield(float value)
    {
        SetFloat("Shield", value);
    }

    public void AddShield(float amount)
    {
        SetShield(GetShield() + amount);
    }

    public void ResetShield()
    {
        SetShield(0f);
    }

    public float GetHeat()
    {
        return GetFloat("Heat", 0f);
    }

    public void SetHeat(float value)
    {
        SetFloat("Heat", value);
    }

    public void AddHeat(float amount)
    {
        SetHeat(GetHeat() + amount);
    }

    public void ResetHeat()
    {
        SetHeat(0f);
    }

    public float GetCharge()
    {
        return GetFloat("Charge", 0f);
    }

    public void SetCharge(float value)
    {
        SetFloat("Charge", value);
    }

    public void AddCharge(float amount)
    {
        SetCharge(GetCharge() + amount);
    }

    public void ResetCharge()
    {
        SetCharge(0f);
    }

    public float GetRage()
    {
        return GetFloat("Rage", 0f);
    }

    public void SetRage(float value)
    {
        SetFloat("Rage", value);
    }

    public void AddRage(float amount)
    {
        SetRage(GetRage() + amount);
    }

    public void ResetRage()
    {
        SetRage(0f);
    }

    public float GetFocus()
    {
        return GetFloat("Focus", 100f);
    }

    public void SetFocus(float value)
    {
        SetFloat("Focus", value);
    }

    public void AddFocus(float amount)
    {
        SetFocus(GetFocus() + amount);
    }

    public void ResetFocus()
    {
        SetFocus(100f);
    }

    public float GetHunger()
    {
        return GetFloat("Hunger", 100f);
    }

    public void SetHunger(float value)
    {
        SetFloat("Hunger", value);
    }

    public void AddHunger(float amount)
    {
        SetHunger(GetHunger() + amount);
    }

    public void ResetHunger()
    {
        SetHunger(100f);
    }

    public float GetThirst()
    {
        return GetFloat("Thirst", 100f);
    }

    public void SetThirst(float value)
    {
        SetFloat("Thirst", value);
    }

    public void AddThirst(float amount)
    {
        SetThirst(GetThirst() + amount);
    }

    public void ResetThirst()
    {
        SetThirst(100f);
    }

    public bool IsValueAtLeast1(string key)
    {
        return GetFloat(key) >= 1f;
    }

    public bool IsValueBelow1(string key)
    {
        return GetFloat(key) < 1f;
    }

    public bool IsValueAtLeast2(string key)
    {
        return GetFloat(key) >= 2f;
    }

    public bool IsValueBelow2(string key)
    {
        return GetFloat(key) < 2f;
    }

    public bool IsValueAtLeast3(string key)
    {
        return GetFloat(key) >= 3f;
    }

    public bool IsValueBelow3(string key)
    {
        return GetFloat(key) < 3f;
    }

    public bool IsValueAtLeast4(string key)
    {
        return GetFloat(key) >= 4f;
    }

    public bool IsValueBelow4(string key)
    {
        return GetFloat(key) < 4f;
    }

    public bool IsValueAtLeast5(string key)
    {
        return GetFloat(key) >= 5f;
    }

    public bool IsValueBelow5(string key)
    {
        return GetFloat(key) < 5f;
    }

    public bool IsValueAtLeast6(string key)
    {
        return GetFloat(key) >= 6f;
    }

    public bool IsValueBelow6(string key)
    {
        return GetFloat(key) < 6f;
    }

    public bool IsValueAtLeast7(string key)
    {
        return GetFloat(key) >= 7f;
    }

    public bool IsValueBelow7(string key)
    {
        return GetFloat(key) < 7f;
    }

    public bool IsValueAtLeast8(string key)
    {
        return GetFloat(key) >= 8f;
    }

    public bool IsValueBelow8(string key)
    {
        return GetFloat(key) < 8f;
    }

    public bool IsValueAtLeast9(string key)
    {
        return GetFloat(key) >= 9f;
    }

    public bool IsValueBelow9(string key)
    {
        return GetFloat(key) < 9f;
    }

    public bool IsValueAtLeast10(string key)
    {
        return GetFloat(key) >= 10f;
    }

    public bool IsValueBelow10(string key)
    {
        return GetFloat(key) < 10f;
    }

    public bool IsValueAtLeast11(string key)
    {
        return GetFloat(key) >= 11f;
    }

    public bool IsValueBelow11(string key)
    {
        return GetFloat(key) < 11f;
    }

    public bool IsValueAtLeast12(string key)
    {
        return GetFloat(key) >= 12f;
    }

    public bool IsValueBelow12(string key)
    {
        return GetFloat(key) < 12f;
    }

    public bool IsValueAtLeast13(string key)
    {
        return GetFloat(key) >= 13f;
    }

    public bool IsValueBelow13(string key)
    {
        return GetFloat(key) < 13f;
    }

    public bool IsValueAtLeast14(string key)
    {
        return GetFloat(key) >= 14f;
    }

    public bool IsValueBelow14(string key)
    {
        return GetFloat(key) < 14f;
    }

    public bool IsValueAtLeast15(string key)
    {
        return GetFloat(key) >= 15f;
    }

    public bool IsValueBelow15(string key)
    {
        return GetFloat(key) < 15f;
    }

    public bool IsValueAtLeast16(string key)
    {
        return GetFloat(key) >= 16f;
    }

    public bool IsValueBelow16(string key)
    {
        return GetFloat(key) < 16f;
    }

    public bool IsValueAtLeast17(string key)
    {
        return GetFloat(key) >= 17f;
    }

    public bool IsValueBelow17(string key)
    {
        return GetFloat(key) < 17f;
    }

    public bool IsValueAtLeast18(string key)
    {
        return GetFloat(key) >= 18f;
    }

    public bool IsValueBelow18(string key)
    {
        return GetFloat(key) < 18f;
    }

    public bool IsValueAtLeast19(string key)
    {
        return GetFloat(key) >= 19f;
    }

    public bool IsValueBelow19(string key)
    {
        return GetFloat(key) < 19f;
    }

    public bool IsValueAtLeast20(string key)
    {
        return GetFloat(key) >= 20f;
    }

    public bool IsValueBelow20(string key)
    {
        return GetFloat(key) < 20f;
    }

    public bool IsValueAtLeast21(string key)
    {
        return GetFloat(key) >= 21f;
    }

    public bool IsValueBelow21(string key)
    {
        return GetFloat(key) < 21f;
    }

    public bool IsValueAtLeast22(string key)
    {
        return GetFloat(key) >= 22f;
    }

    public bool IsValueBelow22(string key)
    {
        return GetFloat(key) < 22f;
    }

    public bool IsValueAtLeast23(string key)
    {
        return GetFloat(key) >= 23f;
    }

    public bool IsValueBelow23(string key)
    {
        return GetFloat(key) < 23f;
    }

    public bool IsValueAtLeast24(string key)
    {
        return GetFloat(key) >= 24f;
    }

    public bool IsValueBelow24(string key)
    {
        return GetFloat(key) < 24f;
    }

    public bool IsValueAtLeast25(string key)
    {
        return GetFloat(key) >= 25f;
    }

    public bool IsValueBelow25(string key)
    {
        return GetFloat(key) < 25f;
    }

    public bool IsValueAtLeast26(string key)
    {
        return GetFloat(key) >= 26f;
    }

    public bool IsValueBelow26(string key)
    {
        return GetFloat(key) < 26f;
    }

    public bool IsValueAtLeast27(string key)
    {
        return GetFloat(key) >= 27f;
    }

    public bool IsValueBelow27(string key)
    {
        return GetFloat(key) < 27f;
    }

    public bool IsValueAtLeast28(string key)
    {
        return GetFloat(key) >= 28f;
    }

    public bool IsValueBelow28(string key)
    {
        return GetFloat(key) < 28f;
    }

    public bool IsValueAtLeast29(string key)
    {
        return GetFloat(key) >= 29f;
    }

    public bool IsValueBelow29(string key)
    {
        return GetFloat(key) < 29f;
    }

    public bool IsValueAtLeast30(string key)
    {
        return GetFloat(key) >= 30f;
    }

    public bool IsValueBelow30(string key)
    {
        return GetFloat(key) < 30f;
    }

    public bool IsValueAtLeast31(string key)
    {
        return GetFloat(key) >= 31f;
    }

    public bool IsValueBelow31(string key)
    {
        return GetFloat(key) < 31f;
    }

    public bool IsValueAtLeast32(string key)
    {
        return GetFloat(key) >= 32f;
    }

    public bool IsValueBelow32(string key)
    {
        return GetFloat(key) < 32f;
    }

    public bool IsValueAtLeast33(string key)
    {
        return GetFloat(key) >= 33f;
    }

    public bool IsValueBelow33(string key)
    {
        return GetFloat(key) < 33f;
    }

    public bool IsValueAtLeast34(string key)
    {
        return GetFloat(key) >= 34f;
    }

    public bool IsValueBelow34(string key)
    {
        return GetFloat(key) < 34f;
    }

    public bool IsValueAtLeast35(string key)
    {
        return GetFloat(key) >= 35f;
    }

    public bool IsValueBelow35(string key)
    {
        return GetFloat(key) < 35f;
    }

    public bool IsValueAtLeast36(string key)
    {
        return GetFloat(key) >= 36f;
    }

    public bool IsValueBelow36(string key)
    {
        return GetFloat(key) < 36f;
    }

    public bool IsValueAtLeast37(string key)
    {
        return GetFloat(key) >= 37f;
    }

    public bool IsValueBelow37(string key)
    {
        return GetFloat(key) < 37f;
    }

    public bool IsValueAtLeast38(string key)
    {
        return GetFloat(key) >= 38f;
    }

    public bool IsValueBelow38(string key)
    {
        return GetFloat(key) < 38f;
    }

    public bool IsValueAtLeast39(string key)
    {
        return GetFloat(key) >= 39f;
    }

    public bool IsValueBelow39(string key)
    {
        return GetFloat(key) < 39f;
    }

    public bool IsValueAtLeast40(string key)
    {
        return GetFloat(key) >= 40f;
    }

    public bool IsValueBelow40(string key)
    {
        return GetFloat(key) < 40f;
    }

    public bool IsValueAtLeast41(string key)
    {
        return GetFloat(key) >= 41f;
    }

    public bool IsValueBelow41(string key)
    {
        return GetFloat(key) < 41f;
    }

    public bool IsValueAtLeast42(string key)
    {
        return GetFloat(key) >= 42f;
    }

    public bool IsValueBelow42(string key)
    {
        return GetFloat(key) < 42f;
    }

    public bool IsValueAtLeast43(string key)
    {
        return GetFloat(key) >= 43f;
    }

    public bool IsValueBelow43(string key)
    {
        return GetFloat(key) < 43f;
    }

    public bool IsValueAtLeast44(string key)
    {
        return GetFloat(key) >= 44f;
    }

    public bool IsValueBelow44(string key)
    {
        return GetFloat(key) < 44f;
    }

    public bool IsValueAtLeast45(string key)
    {
        return GetFloat(key) >= 45f;
    }

    public bool IsValueBelow45(string key)
    {
        return GetFloat(key) < 45f;
    }

    public bool IsValueAtLeast46(string key)
    {
        return GetFloat(key) >= 46f;
    }

    public bool IsValueBelow46(string key)
    {
        return GetFloat(key) < 46f;
    }

    public bool IsValueAtLeast47(string key)
    {
        return GetFloat(key) >= 47f;
    }

    public bool IsValueBelow47(string key)
    {
        return GetFloat(key) < 47f;
    }

    public bool IsValueAtLeast48(string key)
    {
        return GetFloat(key) >= 48f;
    }

    public bool IsValueBelow48(string key)
    {
        return GetFloat(key) < 48f;
    }

    public bool IsValueAtLeast49(string key)
    {
        return GetFloat(key) >= 49f;
    }

    public bool IsValueBelow49(string key)
    {
        return GetFloat(key) < 49f;
    }

    public bool IsValueAtLeast50(string key)
    {
        return GetFloat(key) >= 50f;
    }

    public bool IsValueBelow50(string key)
    {
        return GetFloat(key) < 50f;
    }

    public bool IsValueAtLeast51(string key)
    {
        return GetFloat(key) >= 51f;
    }

    public bool IsValueBelow51(string key)
    {
        return GetFloat(key) < 51f;
    }

    public bool IsValueAtLeast52(string key)
    {
        return GetFloat(key) >= 52f;
    }

    public bool IsValueBelow52(string key)
    {
        return GetFloat(key) < 52f;
    }

    public bool IsValueAtLeast53(string key)
    {
        return GetFloat(key) >= 53f;
    }

    public bool IsValueBelow53(string key)
    {
        return GetFloat(key) < 53f;
    }

    public bool IsValueAtLeast54(string key)
    {
        return GetFloat(key) >= 54f;
    }

    public bool IsValueBelow54(string key)
    {
        return GetFloat(key) < 54f;
    }

    public bool IsValueAtLeast55(string key)
    {
        return GetFloat(key) >= 55f;
    }

    public bool IsValueBelow55(string key)
    {
        return GetFloat(key) < 55f;
    }

    public bool IsValueAtLeast56(string key)
    {
        return GetFloat(key) >= 56f;
    }

    public bool IsValueBelow56(string key)
    {
        return GetFloat(key) < 56f;
    }

    public bool IsValueAtLeast57(string key)
    {
        return GetFloat(key) >= 57f;
    }

    public bool IsValueBelow57(string key)
    {
        return GetFloat(key) < 57f;
    }

    public bool IsValueAtLeast58(string key)
    {
        return GetFloat(key) >= 58f;
    }

    public bool IsValueBelow58(string key)
    {
        return GetFloat(key) < 58f;
    }

    public bool IsValueAtLeast59(string key)
    {
        return GetFloat(key) >= 59f;
    }

    public bool IsValueBelow59(string key)
    {
        return GetFloat(key) < 59f;
    }

    public bool IsValueAtLeast60(string key)
    {
        return GetFloat(key) >= 60f;
    }

    public bool IsValueBelow60(string key)
    {
        return GetFloat(key) < 60f;
    }

    public bool IsValueAtLeast61(string key)
    {
        return GetFloat(key) >= 61f;
    }

    public bool IsValueBelow61(string key)
    {
        return GetFloat(key) < 61f;
    }

    public bool IsValueAtLeast62(string key)
    {
        return GetFloat(key) >= 62f;
    }

    public bool IsValueBelow62(string key)
    {
        return GetFloat(key) < 62f;
    }

    public bool IsValueAtLeast63(string key)
    {
        return GetFloat(key) >= 63f;
    }

    public bool IsValueBelow63(string key)
    {
        return GetFloat(key) < 63f;
    }

    public bool IsValueAtLeast64(string key)
    {
        return GetFloat(key) >= 64f;
    }

    public bool IsValueBelow64(string key)
    {
        return GetFloat(key) < 64f;
    }

    public bool IsValueAtLeast65(string key)
    {
        return GetFloat(key) >= 65f;
    }

    public bool IsValueBelow65(string key)
    {
        return GetFloat(key) < 65f;
    }

    public bool IsValueAtLeast66(string key)
    {
        return GetFloat(key) >= 66f;
    }

    public bool IsValueBelow66(string key)
    {
        return GetFloat(key) < 66f;
    }

    public bool IsValueAtLeast67(string key)
    {
        return GetFloat(key) >= 67f;
    }

    public bool IsValueBelow67(string key)
    {
        return GetFloat(key) < 67f;
    }

    public bool IsValueAtLeast68(string key)
    {
        return GetFloat(key) >= 68f;
    }

    public bool IsValueBelow68(string key)
    {
        return GetFloat(key) < 68f;
    }

    public bool IsValueAtLeast69(string key)
    {
        return GetFloat(key) >= 69f;
    }

    public bool IsValueBelow69(string key)
    {
        return GetFloat(key) < 69f;
    }

    public bool IsValueAtLeast70(string key)
    {
        return GetFloat(key) >= 70f;
    }

    public bool IsValueBelow70(string key)
    {
        return GetFloat(key) < 70f;
    }

    public bool IsValueAtLeast71(string key)
    {
        return GetFloat(key) >= 71f;
    }

    public bool IsValueBelow71(string key)
    {
        return GetFloat(key) < 71f;
    }

    public bool IsValueAtLeast72(string key)
    {
        return GetFloat(key) >= 72f;
    }

    public bool IsValueBelow72(string key)
    {
        return GetFloat(key) < 72f;
    }

    public bool IsValueAtLeast73(string key)
    {
        return GetFloat(key) >= 73f;
    }

    public bool IsValueBelow73(string key)
    {
        return GetFloat(key) < 73f;
    }

    public bool IsValueAtLeast74(string key)
    {
        return GetFloat(key) >= 74f;
    }

    public bool IsValueBelow74(string key)
    {
        return GetFloat(key) < 74f;
    }

    public bool IsValueAtLeast75(string key)
    {
        return GetFloat(key) >= 75f;
    }

    public bool IsValueBelow75(string key)
    {
        return GetFloat(key) < 75f;
    }

    public bool IsValueAtLeast76(string key)
    {
        return GetFloat(key) >= 76f;
    }

    public bool IsValueBelow76(string key)
    {
        return GetFloat(key) < 76f;
    }

    public bool IsValueAtLeast77(string key)
    {
        return GetFloat(key) >= 77f;
    }

    public bool IsValueBelow77(string key)
    {
        return GetFloat(key) < 77f;
    }

    public bool IsValueAtLeast78(string key)
    {
        return GetFloat(key) >= 78f;
    }

    public bool IsValueBelow78(string key)
    {
        return GetFloat(key) < 78f;
    }

    public bool IsValueAtLeast79(string key)
    {
        return GetFloat(key) >= 79f;
    }

    public bool IsValueBelow79(string key)
    {
        return GetFloat(key) < 79f;
    }

    public bool IsValueAtLeast80(string key)
    {
        return GetFloat(key) >= 80f;
    }

    public bool IsValueBelow80(string key)
    {
        return GetFloat(key) < 80f;
    }

    public bool IsValueAtLeast81(string key)
    {
        return GetFloat(key) >= 81f;
    }

    public bool IsValueBelow81(string key)
    {
        return GetFloat(key) < 81f;
    }

    public bool IsValueAtLeast82(string key)
    {
        return GetFloat(key) >= 82f;
    }

    public bool IsValueBelow82(string key)
    {
        return GetFloat(key) < 82f;
    }

    public bool IsValueAtLeast83(string key)
    {
        return GetFloat(key) >= 83f;
    }

    public bool IsValueBelow83(string key)
    {
        return GetFloat(key) < 83f;
    }

    public bool IsValueAtLeast84(string key)
    {
        return GetFloat(key) >= 84f;
    }

    public bool IsValueBelow84(string key)
    {
        return GetFloat(key) < 84f;
    }

    public bool IsValueAtLeast85(string key)
    {
        return GetFloat(key) >= 85f;
    }

    public bool IsValueBelow85(string key)
    {
        return GetFloat(key) < 85f;
    }

    public bool IsValueAtLeast86(string key)
    {
        return GetFloat(key) >= 86f;
    }

    public bool IsValueBelow86(string key)
    {
        return GetFloat(key) < 86f;
    }

    public bool IsValueAtLeast87(string key)
    {
        return GetFloat(key) >= 87f;
    }

    public bool IsValueBelow87(string key)
    {
        return GetFloat(key) < 87f;
    }

    public bool IsValueAtLeast88(string key)
    {
        return GetFloat(key) >= 88f;
    }

    public bool IsValueBelow88(string key)
    {
        return GetFloat(key) < 88f;
    }

    public bool IsValueAtLeast89(string key)
    {
        return GetFloat(key) >= 89f;
    }

    public bool IsValueBelow89(string key)
    {
        return GetFloat(key) < 89f;
    }

    public bool IsValueAtLeast90(string key)
    {
        return GetFloat(key) >= 90f;
    }

    public bool IsValueBelow90(string key)
    {
        return GetFloat(key) < 90f;
    }

    public bool IsValueAtLeast91(string key)
    {
        return GetFloat(key) >= 91f;
    }

    public bool IsValueBelow91(string key)
    {
        return GetFloat(key) < 91f;
    }

    public bool IsValueAtLeast92(string key)
    {
        return GetFloat(key) >= 92f;
    }

    public bool IsValueBelow92(string key)
    {
        return GetFloat(key) < 92f;
    }

    public bool IsValueAtLeast93(string key)
    {
        return GetFloat(key) >= 93f;
    }

    public bool IsValueBelow93(string key)
    {
        return GetFloat(key) < 93f;
    }

    public bool IsValueAtLeast94(string key)
    {
        return GetFloat(key) >= 94f;
    }

    public bool IsValueBelow94(string key)
    {
        return GetFloat(key) < 94f;
    }

    public bool IsValueAtLeast95(string key)
    {
        return GetFloat(key) >= 95f;
    }

    public bool IsValueBelow95(string key)
    {
        return GetFloat(key) < 95f;
    }

    public bool IsValueAtLeast96(string key)
    {
        return GetFloat(key) >= 96f;
    }

    public bool IsValueBelow96(string key)
    {
        return GetFloat(key) < 96f;
    }

    public bool IsValueAtLeast97(string key)
    {
        return GetFloat(key) >= 97f;
    }

    public bool IsValueBelow97(string key)
    {
        return GetFloat(key) < 97f;
    }

    public bool IsValueAtLeast98(string key)
    {
        return GetFloat(key) >= 98f;
    }

    public bool IsValueBelow98(string key)
    {
        return GetFloat(key) < 98f;
    }

    public bool IsValueAtLeast99(string key)
    {
        return GetFloat(key) >= 99f;
    }

    public bool IsValueBelow99(string key)
    {
        return GetFloat(key) < 99f;
    }

    public bool IsValueAtLeast100(string key)
    {
        return GetFloat(key) >= 100f;
    }

    public bool IsValueBelow100(string key)
    {
        return GetFloat(key) < 100f;
    }

    public float ClampRuntimeFloat1(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt2(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag3(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat4(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat5(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues6(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue7(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio8(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue9(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue10(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat11(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt12(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag13(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat14(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat15(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues16(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue17(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio18(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue19(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue20(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat21(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt22(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag23(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat24(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat25(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues26(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue27(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio28(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue29(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue30(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat31(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt32(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag33(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat34(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat35(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues36(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue37(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio38(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue39(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue40(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat41(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt42(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag43(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat44(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat45(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues46(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue47(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio48(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue49(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue50(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat51(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt52(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag53(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat54(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat55(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues56(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue57(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio58(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue59(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue60(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat61(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt62(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag63(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat64(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat65(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues66(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue67(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio68(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue69(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue70(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat71(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt72(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag73(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat74(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat75(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues76(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue77(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio78(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue79(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue80(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat81(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt82(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag83(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat84(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat85(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues86(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue87(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio88(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue89(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue90(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat91(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt92(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag93(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat94(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat95(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues96(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue97(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio98(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue99(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue100(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat101(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt102(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag103(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat104(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat105(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues106(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue107(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio108(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue109(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue110(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat111(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt112(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag113(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat114(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat115(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues116(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue117(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio118(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue119(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue120(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat121(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt122(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag123(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat124(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat125(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues126(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue127(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio128(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue129(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue130(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat131(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt132(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag133(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat134(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat135(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues136(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue137(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio138(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue139(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue140(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat141(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt142(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag143(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat144(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat145(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues146(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue147(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio148(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue149(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue150(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat151(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt152(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag153(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat154(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat155(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues156(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue157(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio158(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue159(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue160(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat161(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt162(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag163(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat164(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat165(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues166(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue167(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio168(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue169(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue170(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat171(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt172(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag173(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat174(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat175(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues176(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue177(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio178(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue179(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue180(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat181(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt182(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag183(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat184(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat185(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues186(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue187(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio188(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue189(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue190(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat191(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt192(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag193(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat194(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat195(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues196(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue197(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio198(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue199(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue200(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat201(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt202(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag203(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat204(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat205(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues206(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue207(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio208(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue209(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue210(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat211(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt212(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag213(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat214(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat215(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues216(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue217(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio218(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue219(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue220(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat221(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt222(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag223(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat224(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat225(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues226(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue227(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio228(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue229(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue230(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat231(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt232(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag233(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat234(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat235(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues236(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue237(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio238(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue239(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue240(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat241(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt242(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag243(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat244(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat245(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues246(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue247(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio248(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue249(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue250(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat251(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt252(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag253(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat254(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat255(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues256(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue257(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio258(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue259(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue260(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat261(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt262(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag263(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat264(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat265(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues266(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue267(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio268(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue269(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue270(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat271(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt272(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag273(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat274(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat275(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues276(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue277(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio278(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue279(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue280(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat281(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt282(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag283(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat284(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat285(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues286(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue287(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio288(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue289(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue290(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat291(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt292(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag293(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat294(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat295(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues296(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue297(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio298(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue299(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue300(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat301(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt302(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag303(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat304(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat305(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues306(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue307(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio308(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue309(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue310(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat311(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt312(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag313(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat314(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat315(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues316(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue317(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio318(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue319(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue320(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat321(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt322(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag323(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat324(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat325(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues326(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue327(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio328(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue329(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue330(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat331(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt332(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag333(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat334(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat335(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues336(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue337(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio338(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue339(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue340(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat341(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt342(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag343(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat344(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat345(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues346(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue347(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio348(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue349(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue350(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat351(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt352(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag353(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat354(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat355(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues356(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue357(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio358(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue359(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue360(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat361(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt362(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag363(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat364(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat365(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues366(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue367(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }

    public float GetRuntimeRatio368(string numeratorKey, string denominatorKey)
    {
        float denominator = GetFloat(denominatorKey);
        return Mathf.Abs(denominator) <= 0.0001f ? 0f : GetFloat(numeratorKey) / denominator;
    }

    public void IncreaseRuntimeValue369(string key, float amount, float maximum)
    {
        SetFloat(key, Mathf.Min(maximum, GetFloat(key) + amount));
    }

    public void DecreaseRuntimeValue370(string key, float amount, float minimum)
    {
        SetFloat(key, Mathf.Max(minimum, GetFloat(key) - amount));
    }

    public float ClampRuntimeFloat371(string key, float minimum, float maximum)
    {
        float value = Mathf.Clamp(GetFloat(key), minimum, maximum);
        SetFloat(key, value);
        return value;
    }

    public int ClampRuntimeInt372(string key, int minimum, int maximum)
    {
        int value = Mathf.Clamp(GetInt(key), minimum, maximum);
        SetInt(key, value);
        return value;
    }

    public bool ToggleRuntimeFlag373(string key)
    {
        bool value = !GetBool(key);
        SetBool(key, value);
        return value;
    }

    public void MultiplyRuntimeFloat374(string key, float multiplier)
    {
        SetFloat(key, GetFloat(key) * multiplier);
    }

    public void DivideRuntimeFloat375(string key, float divisor)
    {
        if (Mathf.Abs(divisor) > 0.0001f)
            SetFloat(key, GetFloat(key) / divisor);
    }

    public bool CompareRuntimeValues376(string firstKey, string secondKey)
    {
        return Mathf.Approximately(GetFloat(firstKey), GetFloat(secondKey));
    }

    public void CopyRuntimeValue377(string sourceKey, string destinationKey)
    {
        if (floatValues.ContainsKey(sourceKey))
            SetFloat(destinationKey, GetFloat(sourceKey));
    }





}