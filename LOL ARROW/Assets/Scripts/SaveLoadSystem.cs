using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SaveSystem
{
    public interface ISaveable
    {
        string SaveId { get; }
        string CaptureState();
        void RestoreState(string state);
    }

    [Serializable]
    public class SaveEntry
    {
        public string key;
        public string value;
    }

    [Serializable]
    public class SaveFile
    {
        public int version = 1;
        public string savedAtUtc;
        public string sceneName;
        public List<SaveEntry> values = new List<SaveEntry>();
        public List<SaveEntry> objects = new List<SaveEntry>();
    }

    public class SaveLoadSystem : MonoBehaviour
    {
        [SerializeField, Min(1)] private int slotCount = 3;
        [SerializeField] private string filePrefix = "save_slot_";
        [SerializeField] private bool autoSave = false;
        [SerializeField, Min(5f)] private float autoSaveSeconds = 120f;
        [SerializeField] private bool saveOnPause = true;
        [SerializeField] private bool saveOnQuit = true;
        [SerializeField] private bool logToConsole = true;

        private readonly Dictionary<string, string> values = new Dictionary<string, string>();
        private readonly Dictionary<string, string> objectStates = new Dictionary<string, string>();
        private readonly Dictionary<string, ISaveable> saveables = new Dictionary<string, ISaveable>();
        private float autoSaveTimer;

        public static SaveLoadSystem Instance { get; private set; }
        public int CurrentSlot { get; private set; }
        public int SlotCount { get { return slotCount; } }

        public event Action<int> OnSaved;
        public event Action<int> OnLoaded;
        public event Action<string> OnError;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            transform.SetParent(null);
            DontDestroyOnLoad(gameObject);
        }

        private void Update()
        {
            if (!autoSave)
            {
                return;
            }

            autoSaveTimer += Time.unscaledDeltaTime;
            if (autoSaveTimer >= autoSaveSeconds)
            {
                autoSaveTimer = 0f;
                Save(CurrentSlot);
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && saveOnPause && Instance == this)
            {
                Save(CurrentSlot);
            }
        }

        private void OnApplicationQuit()
        {
            if (saveOnQuit && Instance == this)
            {
                Save(CurrentSlot);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void Register(ISaveable saveable)
        {
            if (saveable == null || string.IsNullOrEmpty(saveable.SaveId))
            {
                Report("Cannot register an object without a SaveId.");
                return;
            }

            ISaveable existing;
            if (saveables.TryGetValue(saveable.SaveId, out existing) && existing != saveable)
            {
                Report("Duplicate SaveId: " + saveable.SaveId);
                return;
            }

            saveables[saveable.SaveId] = saveable;

            string state;
            if (objectStates.TryGetValue(saveable.SaveId, out state))
            {
                saveable.RestoreState(state);
            }
        }

        public void Unregister(ISaveable saveable)
        {
            if (saveable == null || string.IsNullOrEmpty(saveable.SaveId))
            {
                return;
            }

            ISaveable existing;
            if (saveables.TryGetValue(saveable.SaveId, out existing) && existing == saveable)
            {
                objectStates[saveable.SaveId] = saveable.CaptureState();
                saveables.Remove(saveable.SaveId);
            }
        }

        public void SetString(string key, string value)
        {
            if (!string.IsNullOrEmpty(key))
            {
                values[key] = value;
            }
        }

        public string GetString(string key, string fallback = "")
        {
            string value;
            return key != null && values.TryGetValue(key, out value) ? value : fallback;
        }

        public void SetInt(string key, int value)
        {
            SetString(key, value.ToString(CultureInfo.InvariantCulture));
        }

        public int GetInt(string key, int fallback = 0)
        {
            int result;
            return int.TryParse(GetString(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out result) ? result : fallback;
        }

        public void SetFloat(string key, float value)
        {
            SetString(key, value.ToString("R", CultureInfo.InvariantCulture));
        }

        public float GetFloat(string key, float fallback = 0f)
        {
            float result;
            return float.TryParse(GetString(key), NumberStyles.Float, CultureInfo.InvariantCulture, out result) ? result : fallback;
        }

        public void SetBool(string key, bool value)
        {
            SetString(key, value ? "true" : "false");
        }

        public bool GetBool(string key, bool fallback = false)
        {
            bool result;
            return bool.TryParse(GetString(key), out result) ? result : fallback;
        }

        public void SetObject<T>(string key, T value)
        {
            SetString(key, JsonUtility.ToJson(value));
        }

        public T GetObject<T>(string key, T fallback = default(T))
        {
            string json = GetString(key);
            return string.IsNullOrEmpty(json) ? fallback : JsonUtility.FromJson<T>(json);
        }

        public bool HasKey(string key)
        {
            return key != null && values.ContainsKey(key);
        }

        public void DeleteKey(string key)
        {
            if (key != null)
            {
                values.Remove(key);
            }
        }

        public bool Save(int slot)
        {
            if (!IsValidSlot(slot))
            {
                return false;
            }

            try
            {
                foreach (var pair in saveables)
                {
                    objectStates[pair.Key] = pair.Value.CaptureState();
                }

                var file = new SaveFile
                {
                    savedAtUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                    sceneName = SceneManager.GetActiveScene().name,
                    values = ToList(values),
                    objects = ToList(objectStates)
                };

                string path = PathFor(slot);
                string temporary = path + ".tmp";
                File.WriteAllText(temporary, JsonUtility.ToJson(file, true));

                if (Read(path) != null)
                {
                    File.Copy(path, path + ".bak", true);
                }

                File.Copy(temporary, path, true);
                File.Delete(temporary);

                CurrentSlot = slot;
                Log("Saved slot " + slot);
                if (OnSaved != null) OnSaved(slot);
                return true;
            }
            catch (Exception error)
            {
                Report("Save failed: " + error.Message);
                return false;
            }
        }

        public bool Load(int slot)
        {
            if (!IsValidSlot(slot))
            {
                return false;
            }

            SaveFile file = GetSlotInfo(slot);
            if (file == null)
            {
                Report("No readable save in slot " + slot);
                return false;
            }

            FromList(file.values, values);
            FromList(file.objects, objectStates);
            CurrentSlot = slot;

            foreach (var pair in new List<KeyValuePair<string, ISaveable>>(saveables))
            {
                string state;
                if (objectStates.TryGetValue(pair.Key, out state))
                {
                    pair.Value.RestoreState(state);
                }
            }

            Log("Loaded slot " + slot);
            if (OnLoaded != null) OnLoaded(slot);
            return true;
        }

        public SaveFile GetSlotInfo(int slot)
        {
            if (!IsValidSlot(slot))
            {
                return null;
            }

            string path = PathFor(slot);
            return Read(path) ?? Read(path + ".bak");
        }

        public bool HasSave(int slot)
        {
            return GetSlotInfo(slot) != null;
        }

        public void Delete(int slot)
        {
            if (!IsValidSlot(slot))
            {
                return;
            }

            try
            {
                string path = PathFor(slot);
                File.Delete(path);
                File.Delete(path + ".bak");
                File.Delete(path + ".tmp");
                Log("Deleted slot " + slot);
            }
            catch (Exception error)
            {
                Report("Delete failed: " + error.Message);
            }
        }

        public void NewGame(int slot)
        {
            if (!IsValidSlot(slot))
            {
                return;
            }

            Delete(slot);
            values.Clear();
            objectStates.Clear();
            CurrentSlot = slot;
        }

        [ContextMenu("Save Current Slot")]
        private void SaveCurrent()
        {
            Save(CurrentSlot);
        }

        [ContextMenu("Load Current Slot")]
        private void LoadCurrent()
        {
            Load(CurrentSlot);
        }

        [ContextMenu("Delete Current Slot")]
        private void DeleteCurrent()
        {
            Delete(CurrentSlot);
        }

        private bool IsValidSlot(int slot)
        {
            if (slot >= 0 && slot < slotCount)
            {
                return true;
            }

            Report("Invalid slot: " + slot);
            return false;
        }

        private string PathFor(int slot)
        {
            return Path.Combine(Application.persistentDataPath, filePrefix + slot + ".json");
        }

        private SaveFile Read(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return null;
                }

                SaveFile file = JsonUtility.FromJson<SaveFile>(File.ReadAllText(path));
                return file != null && !string.IsNullOrEmpty(file.savedAtUtc) ? file : null;
            }
            catch (Exception error)
            {
                Report("Could not read " + path + ": " + error.Message);
                return null;
            }
        }

        private static List<SaveEntry> ToList(Dictionary<string, string> source)
        {
            var list = new List<SaveEntry>();
            foreach (var pair in source)
            {
                list.Add(new SaveEntry { key = pair.Key, value = pair.Value });
            }
            return list;
        }

        private static void FromList(List<SaveEntry> source, Dictionary<string, string> target)
        {
            target.Clear();
            foreach (var entry in source)
            {
                target[entry.key] = entry.value;
            }
        }

        private void Log(string message)
        {
            if (logToConsole) Debug.Log("[Save] " + message, this);
        }

        private void Report(string message)
        {
            Debug.LogWarning("[Save] " + message, this);
            if (OnError != null) OnError(message);
        }
    }
}
