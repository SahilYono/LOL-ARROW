// AnalyticsManager.cs
// Universal analytics manager for Unity that ONLY writes to the Console.
// No network calls, no files, no PlayerPrefs, no third-party SDKs.
//
// Usage from any script:
//     using UniversalAnalytics;
//     AnalyticsManager.Instance.TrackLevelStart(1, "Easy");
//
// To test: enter Play Mode, right-click the component header and pick "Run Full Demo".

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace UniversalAnalytics
{
    /// <summary>Groups events so they can be filtered and counted.</summary>
    public enum AnalyticsCategory
    {
        Lifecycle,
        Level,
        Player,
        Combat,
        Economy,
        Purchase,
        Ads,
        UI,
        Social,
        Tutorial,
        Performance,
        Custom
    }

    /// <summary>How important a console message is.</summary>
    public enum AnalyticsLogLevel
    {
        Info,
        Warning,
        Error
    }

    /// <summary>Console-only analytics manager. Add it to a GameObject or let it create itself.</summary>
    public class AnalyticsManager : MonoBehaviour
    {
        #region Singleton

        private static AnalyticsManager instance;
        private static bool isQuitting;

        /// <summary>Global access point. Returns null while the game is quitting.</summary>
        public static AnalyticsManager Instance
        {
            get
            {
                if (instance == null && !isQuitting)
                {
#if UNITY_2023_1_OR_NEWER
                    instance = FindAnyObjectByType<AnalyticsManager>();
#else
                    instance = FindObjectOfType<AnalyticsManager>();
#endif
                    if (instance == null)
                    {
                        var host = new GameObject("AnalyticsManager");
                        instance = host.AddComponent<AnalyticsManager>();
                    }
                }
                return instance;
            }
        }

        // Keeps statics correct when "Domain Reload" is disabled in the editor.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            isQuitting = false;
        }

        #endregion

        #region Inspector Settings

        [Header("General")]
        [SerializeField] private bool analyticsEnabled = true;
        [SerializeField] private bool persistAcrossScenes = true;

        [Header("Console Output")]
        [SerializeField] private bool useRichTextColors = true;
        [SerializeField] private bool showTimestamps = true;
        [SerializeField] private bool showSessionId = false;

        [Header("Heartbeat")]
        [SerializeField] private bool heartbeatEnabled = false;
        [SerializeField, Min(1f)] private float heartbeatSeconds = 60f;

        #endregion

        #region State

        private const string Prefix = "[Analytics]";

        private readonly Dictionary<string, int> eventCounts = new Dictionary<string, int>();
        private readonly Dictionary<AnalyticsCategory, int> categoryCounts = new Dictionary<AnalyticsCategory, int>();
        private readonly Dictionary<string, float> activeTimers = new Dictionary<string, float>();
        private readonly Dictionary<string, object> globalProperties = new Dictionary<string, object>();
        private readonly HashSet<AnalyticsCategory> mutedCategories = new HashSet<AnalyticsCategory>();

        private string sessionId;
        private float sessionStartTime;
        private int totalEvents;
        private Coroutine heartbeatRoutine;

        public bool IsEnabled { get { return analyticsEnabled; } }
        public string SessionId { get { return sessionId; } }
        public int TotalEvents { get { return totalEvents; } }
        public float SessionDuration { get { return Time.realtimeSinceStartup - sessionStartTime; } }

        #endregion

        #region Unity Lifecycle

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(this);
                return;
            }

            instance = this;

            if (persistAcrossScenes)
            {
                transform.SetParent(null);
                DontDestroyOnLoad(gameObject);
            }

            StartSession();
        }

        private void OnEnable()
        {
            if (instance == this && heartbeatEnabled)
            {
                heartbeatRoutine = StartCoroutine(Heartbeat());
            }
        }

        private void OnDisable()
        {
            if (heartbeatRoutine != null)
            {
                StopCoroutine(heartbeatRoutine);
                heartbeatRoutine = null;
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (instance == this)
            {
                Write(paused ? "Application paused" : "Application resumed", AnalyticsLogLevel.Info);
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (instance == this)
            {
                Write(focused ? "Application focused" : "Application lost focus", AnalyticsLogLevel.Info);
            }
        }

        private void OnApplicationQuit()
        {
            isQuitting = true;
            if (instance == this)
            {
                EndSession();
            }
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        private IEnumerator Heartbeat()
        {
            while (true)
            {
                yield return new WaitForSecondsRealtime(Mathf.Max(1f, heartbeatSeconds));
                Write("Heartbeat: " + FormatValue(SessionDuration) + "s, events: " + totalEvents, AnalyticsLogLevel.Info);
            }
        }

        #endregion

        #region Session

        private void StartSession()
        {
            sessionId = Guid.NewGuid().ToString("N").Substring(0, 12);
            sessionStartTime = Time.realtimeSinceStartup;
            totalEvents = 0;
            eventCounts.Clear();
            categoryCounts.Clear();
            activeTimers.Clear();

            Write("Session started: " + sessionId, AnalyticsLogLevel.Info);
            Write("Platform: " + Application.platform + ", Unity: " + Application.unityVersion + ", App: " + Application.version, AnalyticsLogLevel.Info);
        }

        private void EndSession()
        {
            Write("Session ended after " + FormatValue(SessionDuration) + "s", AnalyticsLogLevel.Info);
            PrintSummary();
        }

        #endregion

        #region Core Logging

        /// <summary>The single entry point every event goes through.</summary>
        public void LogEvent(AnalyticsCategory category, string eventName, Dictionary<string, object> parameters = null, AnalyticsLogLevel level = AnalyticsLogLevel.Info)
        {
            if (!analyticsEnabled || mutedCategories.Contains(category))
            {
                return;
            }

            if (string.IsNullOrEmpty(eventName))
            {
                Write("Ignored an event with no name", AnalyticsLogLevel.Warning);
                return;
            }

            totalEvents++;
            Increment(eventCounts, eventName);
            Increment(categoryCounts, category);

            var builder = new StringBuilder();
            builder.Append(Colorize("[" + category + "]", ColorFor(category)));
            builder.Append(' ').Append(eventName);
            AppendProperties(builder, parameters);
            AppendProperties(builder, globalProperties);

            Write(builder.ToString(), level);
        }

        /// <summary>Logs any event you name yourself.</summary>
        public void TrackCustom(string eventName, Dictionary<string, object> parameters = null)
        {
            LogEvent(AnalyticsCategory.Custom, eventName, parameters);
        }

        private void Write(string message, AnalyticsLogLevel level)
        {
            if (!analyticsEnabled)
            {
                return;
            }

            var builder = new StringBuilder(Prefix);

            if (showTimestamps)
            {
                builder.Append(" [").Append(DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)).Append(']');
            }

            if (showSessionId)
            {
                builder.Append(" [").Append(sessionId).Append(']');
            }

            builder.Append(' ').Append(message);
            string output = builder.ToString();

            switch (level)
            {
                case AnalyticsLogLevel.Warning:
                    Debug.LogWarning(output, this);
                    break;
                case AnalyticsLogLevel.Error:
                    Debug.LogError(output, this);
                    break;
                default:
                    Debug.Log(output, this);
                    break;
            }
        }

        private static void AppendProperties(StringBuilder builder, Dictionary<string, object> properties)
        {
            if (properties == null)
            {
                return;
            }

            foreach (var pair in properties)
            {
                builder.Append(" | ").Append(pair.Key).Append('=').Append(FormatValue(pair.Value));
            }
        }

        private static string FormatValue(object value)
        {
            if (value == null)
            {
                return "null";
            }

            if (value is float)
            {
                return ((float)value).ToString("0.##", CultureInfo.InvariantCulture);
            }

            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        private static void Increment<T>(Dictionary<T, int> table, T key)
        {
            int current;
            table.TryGetValue(key, out current);
            table[key] = current + 1;
        }

        private string Colorize(string text, string color)
        {
            return useRichTextColors ? "<color=" + color + ">" + text + "</color>" : text;
        }

        private static string ColorFor(AnalyticsCategory category)
        {
            string[] palette = { "cyan", "lime", "yellow", "orange", "magenta", "teal" };
            return palette[(int)category % palette.Length];
        }

        #endregion

        #region Controls

        public void SetEnabled(bool value)
        {
            analyticsEnabled = value;
            if (value)
            {
                Write("Analytics enabled", AnalyticsLogLevel.Info);
            }
        }

        public void MuteCategory(AnalyticsCategory category)
        {
            mutedCategories.Add(category);
        }

        public void UnmuteCategory(AnalyticsCategory category)
        {
            mutedCategories.Remove(category);
        }

        public void SetGlobalProperty(string key, object value)
        {
            if (!string.IsNullOrEmpty(key))
            {
                globalProperties[key] = value;
            }
        }

        public void RemoveGlobalProperty(string key)
        {
            if (!string.IsNullOrEmpty(key))
            {
                globalProperties.Remove(key);
            }
        }

        #endregion

        #region Timers

        public void StartTimer(string timerName)
        {
            if (string.IsNullOrEmpty(timerName))
            {
                return;
            }

            activeTimers[timerName] = Time.realtimeSinceStartup;
            Write("Timer started: " + timerName, AnalyticsLogLevel.Info);
        }

        /// <summary>Stops a timer and returns its length in seconds, or -1 if it does not exist.</summary>
        public float StopTimer(string timerName)
        {
            float startedAt;
            if (string.IsNullOrEmpty(timerName) || !activeTimers.TryGetValue(timerName, out startedAt))
            {
                Write("No timer named: " + timerName, AnalyticsLogLevel.Warning);
                return -1f;
            }

            float elapsed = Time.realtimeSinceStartup - startedAt;
            activeTimers.Remove(timerName);
            Write("Timer stopped: " + timerName + " = " + FormatValue(elapsed) + "s", AnalyticsLogLevel.Info);
            return elapsed;
        }

        #endregion

        #region Reports

        public int GetEventCount(string eventName)
        {
            int count;
            return eventName != null && eventCounts.TryGetValue(eventName, out count) ? count : 0;
        }

        [ContextMenu("Print Summary")]
        public void PrintSummary()
        {
            var builder = new StringBuilder("===== SESSION SUMMARY =====");
            builder.AppendLine();
            builder.Append("Total events: ").Append(totalEvents).AppendLine();

            foreach (var pair in categoryCounts)
            {
                builder.Append("Category ").Append(pair.Key).Append(": ").Append(pair.Value).AppendLine();
            }

            foreach (var pair in eventCounts)
            {
                builder.Append("  ").Append(pair.Key).Append(": ").Append(pair.Value).AppendLine();
            }

            Write(builder.ToString(), AnalyticsLogLevel.Info);
        }

        #endregion

        #region Lifecycle Events

        /// <summary>Logs the "game_launch" event.</summary>
        public void TrackGameLaunch(string buildType)
        {
            var data = new Dictionary<string, object>
            {
                { "build_type", buildType }
            };

            LogEvent(AnalyticsCategory.Lifecycle, "game_launch", data);
        }

        /// <summary>Logs the "first_open" event.</summary>
        public void TrackFirstOpen(string country)
        {
            var data = new Dictionary<string, object>
            {
                { "country", country }
            };

            LogEvent(AnalyticsCategory.Lifecycle, "first_open", data);
        }

        /// <summary>Logs the "main_menu_opened" event.</summary>
        public void TrackMainMenuOpened()
        {
            LogEvent(AnalyticsCategory.Lifecycle, "main_menu_opened", null);
        }

        /// <summary>Logs the "game_quit" event.</summary>
        public void TrackGameQuit(string reason)
        {
            var data = new Dictionary<string, object>
            {
                { "reason", reason }
            };

            LogEvent(AnalyticsCategory.Lifecycle, "game_quit", data);
        }

        /// <summary>Logs the "scene_loaded" event.</summary>
        public void TrackSceneLoaded(string sceneName, float loadSeconds)
        {
            var data = new Dictionary<string, object>
            {
                { "scene_name", sceneName },
                { "load_seconds", loadSeconds }
            };

            LogEvent(AnalyticsCategory.Lifecycle, "scene_loaded", data);
        }

        /// <summary>Logs the "settings_changed" event.</summary>
        public void TrackSettingsChanged(string settingName, string newValue)
        {
            var data = new Dictionary<string, object>
            {
                { "setting_name", settingName },
                { "new_value", newValue }
            };

            LogEvent(AnalyticsCategory.Lifecycle, "settings_changed", data);
        }

        /// <summary>Logs the "language_changed" event.</summary>
        public void TrackLanguageChanged(string language)
        {
            var data = new Dictionary<string, object>
            {
                { "language", language }
            };

            LogEvent(AnalyticsCategory.Lifecycle, "language_changed", data);
        }

        /// <summary>Logs the "update_prompt" event.</summary>
        public void TrackUpdatePrompt(string newVersion, bool accepted)
        {
            var data = new Dictionary<string, object>
            {
                { "new_version", newVersion },
                { "accepted", accepted }
            };

            LogEvent(AnalyticsCategory.Lifecycle, "update_prompt", data);
        }

        #endregion

        #region Level Events

        /// <summary>Logs the "level_start" event.</summary>
        public void TrackLevelStart(int level, string difficulty)
        {
            var data = new Dictionary<string, object>
            {
                { "level", level },
                { "difficulty", difficulty }
            };

            LogEvent(AnalyticsCategory.Level, "level_start", data);
        }

        /// <summary>Logs the "level_complete" event.</summary>
        public void TrackLevelComplete(int level, int score, float seconds)
        {
            var data = new Dictionary<string, object>
            {
                { "level", level },
                { "score", score },
                { "seconds", seconds }
            };

            LogEvent(AnalyticsCategory.Level, "level_complete", data);
        }

        /// <summary>Logs the "level_fail" event.</summary>
        public void TrackLevelFail(int level, string reason)
        {
            var data = new Dictionary<string, object>
            {
                { "level", level },
                { "reason", reason }
            };

            LogEvent(AnalyticsCategory.Level, "level_fail", data);
        }

        /// <summary>Logs the "level_restart" event.</summary>
        public void TrackLevelRestart(int level, int attempt)
        {
            var data = new Dictionary<string, object>
            {
                { "level", level },
                { "attempt", attempt }
            };

            LogEvent(AnalyticsCategory.Level, "level_restart", data);
        }

        /// <summary>Logs the "level_quit" event.</summary>
        public void TrackLevelQuit(int level, float progress)
        {
            var data = new Dictionary<string, object>
            {
                { "level", level },
                { "progress", progress }
            };

            LogEvent(AnalyticsCategory.Level, "level_quit", data);
        }

        /// <summary>Logs the "checkpoint_reached" event.</summary>
        public void TrackCheckpointReached(int level, int checkpoint)
        {
            var data = new Dictionary<string, object>
            {
                { "level", level },
                { "checkpoint", checkpoint }
            };

            LogEvent(AnalyticsCategory.Level, "checkpoint_reached", data);
        }

        /// <summary>Logs the "secret_found" event.</summary>
        public void TrackSecretFound(int level, string secretId)
        {
            var data = new Dictionary<string, object>
            {
                { "level", level },
                { "secret_id", secretId }
            };

            LogEvent(AnalyticsCategory.Level, "secret_found", data);
        }

        /// <summary>Logs the "stars_earned" event.</summary>
        public void TrackStarsEarned(int level, int stars)
        {
            var data = new Dictionary<string, object>
            {
                { "level", level },
                { "stars", stars }
            };

            LogEvent(AnalyticsCategory.Level, "stars_earned", data);
        }

        #endregion

        #region Player Events

        /// <summary>Logs the "player_spawn" event.</summary>
        public void TrackPlayerSpawn(string spawnPoint)
        {
            var data = new Dictionary<string, object>
            {
                { "spawn_point", spawnPoint }
            };

            LogEvent(AnalyticsCategory.Player, "player_spawn", data);
        }

        /// <summary>Logs the "player_death" event.</summary>
        public void TrackPlayerDeath(string cause, Vector3 position)
        {
            var data = new Dictionary<string, object>
            {
                { "cause", cause },
                { "position", position }
            };

            LogEvent(AnalyticsCategory.Player, "player_death", data, AnalyticsLogLevel.Warning);
        }

        /// <summary>Logs the "player_respawn" event.</summary>
        public void TrackPlayerRespawn(int livesLeft)
        {
            var data = new Dictionary<string, object>
            {
                { "lives_left", livesLeft }
            };

            LogEvent(AnalyticsCategory.Player, "player_respawn", data);
        }

        /// <summary>Logs the "player_level_up" event.</summary>
        public void TrackPlayerLevelUp(int newLevel, int experience)
        {
            var data = new Dictionary<string, object>
            {
                { "new_level", newLevel },
                { "experience", experience }
            };

            LogEvent(AnalyticsCategory.Player, "player_level_up", data);
        }

        /// <summary>Logs the "experience_gained" event.</summary>
        public void TrackExperienceGained(int amount, string source)
        {
            var data = new Dictionary<string, object>
            {
                { "amount", amount },
                { "source", source }
            };

            LogEvent(AnalyticsCategory.Player, "experience_gained", data);
        }

        /// <summary>Logs the "skill_unlocked" event.</summary>
        public void TrackSkillUnlocked(string skillId)
        {
            var data = new Dictionary<string, object>
            {
                { "skill_id", skillId }
            };

            LogEvent(AnalyticsCategory.Player, "skill_unlocked", data);
        }

        /// <summary>Logs the "skill_used" event.</summary>
        public void TrackSkillUsed(string skillId, float cooldown)
        {
            var data = new Dictionary<string, object>
            {
                { "skill_id", skillId },
                { "cooldown", cooldown }
            };

            LogEvent(AnalyticsCategory.Player, "skill_used", data);
        }

        /// <summary>Logs the "character_selected" event.</summary>
        public void TrackCharacterSelected(string characterId)
        {
            var data = new Dictionary<string, object>
            {
                { "character_id", characterId }
            };

            LogEvent(AnalyticsCategory.Player, "character_selected", data);
        }

        #endregion

        #region Combat Events

        /// <summary>Logs the "enemy_killed" event.</summary>
        public void TrackEnemyKilled(string enemyId, string weaponId)
        {
            var data = new Dictionary<string, object>
            {
                { "enemy_id", enemyId },
                { "weapon_id", weaponId }
            };

            LogEvent(AnalyticsCategory.Combat, "enemy_killed", data);
        }

        /// <summary>Logs the "boss_started" event.</summary>
        public void TrackBossStarted(string bossId)
        {
            var data = new Dictionary<string, object>
            {
                { "boss_id", bossId }
            };

            LogEvent(AnalyticsCategory.Combat, "boss_started", data);
        }

        /// <summary>Logs the "boss_defeated" event.</summary>
        public void TrackBossDefeated(string bossId, float seconds)
        {
            var data = new Dictionary<string, object>
            {
                { "boss_id", bossId },
                { "seconds", seconds }
            };

            LogEvent(AnalyticsCategory.Combat, "boss_defeated", data);
        }

        /// <summary>Logs the "damage_taken" event.</summary>
        public void TrackDamageTaken(float amount, string source)
        {
            var data = new Dictionary<string, object>
            {
                { "amount", amount },
                { "source", source }
            };

            LogEvent(AnalyticsCategory.Combat, "damage_taken", data);
        }

        /// <summary>Logs the "damage_dealt" event.</summary>
        public void TrackDamageDealt(float amount, string target)
        {
            var data = new Dictionary<string, object>
            {
                { "amount", amount },
                { "target", target }
            };

            LogEvent(AnalyticsCategory.Combat, "damage_dealt", data);
        }

        /// <summary>Logs the "weapon_equipped" event.</summary>
        public void TrackWeaponEquipped(string weaponId)
        {
            var data = new Dictionary<string, object>
            {
                { "weapon_id", weaponId }
            };

            LogEvent(AnalyticsCategory.Combat, "weapon_equipped", data);
        }

        /// <summary>Logs the "combo_achieved" event.</summary>
        public void TrackComboAchieved(int comboCount)
        {
            var data = new Dictionary<string, object>
            {
                { "combo_count", comboCount }
            };

            LogEvent(AnalyticsCategory.Combat, "combo_achieved", data);
        }

        /// <summary>Logs the "healing_received" event.</summary>
        public void TrackHealingReceived(float amount, string source)
        {
            var data = new Dictionary<string, object>
            {
                { "amount", amount },
                { "source", source }
            };

            LogEvent(AnalyticsCategory.Combat, "healing_received", data);
        }

        #endregion

        #region Economy Events

        /// <summary>Logs the "currency_earned" event.</summary>
        public void TrackCurrencyEarned(string currency, int amount, string source)
        {
            var data = new Dictionary<string, object>
            {
                { "currency", currency },
                { "amount", amount },
                { "source", source }
            };

            LogEvent(AnalyticsCategory.Economy, "currency_earned", data);
        }

        /// <summary>Logs the "currency_spent" event.</summary>
        public void TrackCurrencySpent(string currency, int amount, string item)
        {
            var data = new Dictionary<string, object>
            {
                { "currency", currency },
                { "amount", amount },
                { "item", item }
            };

            LogEvent(AnalyticsCategory.Economy, "currency_spent", data);
        }

        /// <summary>Logs the "item_acquired" event.</summary>
        public void TrackItemAcquired(string itemId, int quantity)
        {
            var data = new Dictionary<string, object>
            {
                { "item_id", itemId },
                { "quantity", quantity }
            };

            LogEvent(AnalyticsCategory.Economy, "item_acquired", data);
        }

        /// <summary>Logs the "item_consumed" event.</summary>
        public void TrackItemConsumed(string itemId, int quantity)
        {
            var data = new Dictionary<string, object>
            {
                { "item_id", itemId },
                { "quantity", quantity }
            };

            LogEvent(AnalyticsCategory.Economy, "item_consumed", data);
        }

        /// <summary>Logs the "item_upgraded" event.</summary>
        public void TrackItemUpgraded(string itemId, int newTier)
        {
            var data = new Dictionary<string, object>
            {
                { "item_id", itemId },
                { "new_tier", newTier }
            };

            LogEvent(AnalyticsCategory.Economy, "item_upgraded", data);
        }

        /// <summary>Logs the "item_crafted" event.</summary>
        public void TrackItemCrafted(string itemId, int quantity)
        {
            var data = new Dictionary<string, object>
            {
                { "item_id", itemId },
                { "quantity", quantity }
            };

            LogEvent(AnalyticsCategory.Economy, "item_crafted", data);
        }

        /// <summary>Logs the "shop_opened" event.</summary>
        public void TrackShopOpened(string shopName)
        {
            var data = new Dictionary<string, object>
            {
                { "shop_name", shopName }
            };

            LogEvent(AnalyticsCategory.Economy, "shop_opened", data);
        }

        /// <summary>Logs the "daily_reward_claimed" event.</summary>
        public void TrackDailyRewardClaimed(int day, string reward)
        {
            var data = new Dictionary<string, object>
            {
                { "day", day },
                { "reward", reward }
            };

            LogEvent(AnalyticsCategory.Economy, "daily_reward_claimed", data);
        }

        #endregion

        #region Purchase Events

        /// <summary>Logs the "purchase_started" event.</summary>
        public void TrackPurchaseStarted(string productId, float price, string currencyCode)
        {
            var data = new Dictionary<string, object>
            {
                { "product_id", productId },
                { "price", price },
                { "currency_code", currencyCode }
            };

            LogEvent(AnalyticsCategory.Purchase, "purchase_started", data);
        }

        /// <summary>Logs the "purchase_completed" event.</summary>
        public void TrackPurchaseCompleted(string productId, float price, string currencyCode)
        {
            var data = new Dictionary<string, object>
            {
                { "product_id", productId },
                { "price", price },
                { "currency_code", currencyCode }
            };

            LogEvent(AnalyticsCategory.Purchase, "purchase_completed", data);
        }

        /// <summary>Logs the "purchase_failed" event.</summary>
        public void TrackPurchaseFailed(string productId, string error)
        {
            var data = new Dictionary<string, object>
            {
                { "product_id", productId },
                { "error", error }
            };

            LogEvent(AnalyticsCategory.Purchase, "purchase_failed", data, AnalyticsLogLevel.Warning);
        }

        /// <summary>Logs the "purchase_cancelled" event.</summary>
        public void TrackPurchaseCancelled(string productId)
        {
            var data = new Dictionary<string, object>
            {
                { "product_id", productId }
            };

            LogEvent(AnalyticsCategory.Purchase, "purchase_cancelled", data);
        }

        /// <summary>Logs the "purchase_restored" event.</summary>
        public void TrackPurchaseRestored(string productId)
        {
            var data = new Dictionary<string, object>
            {
                { "product_id", productId }
            };

            LogEvent(AnalyticsCategory.Purchase, "purchase_restored", data);
        }

        /// <summary>Logs the "offer_shown" event.</summary>
        public void TrackOfferShown(string offerId)
        {
            var data = new Dictionary<string, object>
            {
                { "offer_id", offerId }
            };

            LogEvent(AnalyticsCategory.Purchase, "offer_shown", data);
        }

        /// <summary>Logs the "subscription_started" event.</summary>
        public void TrackSubscriptionStarted(string planId)
        {
            var data = new Dictionary<string, object>
            {
                { "plan_id", planId }
            };

            LogEvent(AnalyticsCategory.Purchase, "subscription_started", data);
        }

        /// <summary>Logs the "subscription_ended" event.</summary>
        public void TrackSubscriptionEnded(string planId, string reason)
        {
            var data = new Dictionary<string, object>
            {
                { "plan_id", planId },
                { "reason", reason }
            };

            LogEvent(AnalyticsCategory.Purchase, "subscription_ended", data);
        }

        #endregion

        #region Ads Events

        /// <summary>Logs the "ad_requested" event.</summary>
        public void TrackAdRequested(string placement, string adType)
        {
            var data = new Dictionary<string, object>
            {
                { "placement", placement },
                { "ad_type", adType }
            };

            LogEvent(AnalyticsCategory.Ads, "ad_requested", data);
        }

        /// <summary>Logs the "ad_loaded" event.</summary>
        public void TrackAdLoaded(string placement, float loadSeconds)
        {
            var data = new Dictionary<string, object>
            {
                { "placement", placement },
                { "load_seconds", loadSeconds }
            };

            LogEvent(AnalyticsCategory.Ads, "ad_loaded", data);
        }

        /// <summary>Logs the "ad_failed" event.</summary>
        public void TrackAdFailed(string placement, string error)
        {
            var data = new Dictionary<string, object>
            {
                { "placement", placement },
                { "error", error }
            };

            LogEvent(AnalyticsCategory.Ads, "ad_failed", data, AnalyticsLogLevel.Warning);
        }

        /// <summary>Logs the "ad_shown" event.</summary>
        public void TrackAdShown(string placement, string adType)
        {
            var data = new Dictionary<string, object>
            {
                { "placement", placement },
                { "ad_type", adType }
            };

            LogEvent(AnalyticsCategory.Ads, "ad_shown", data);
        }

        /// <summary>Logs the "ad_clicked" event.</summary>
        public void TrackAdClicked(string placement)
        {
            var data = new Dictionary<string, object>
            {
                { "placement", placement }
            };

            LogEvent(AnalyticsCategory.Ads, "ad_clicked", data);
        }

        /// <summary>Logs the "ad_closed" event.</summary>
        public void TrackAdClosed(string placement, bool completed)
        {
            var data = new Dictionary<string, object>
            {
                { "placement", placement },
                { "completed", completed }
            };

            LogEvent(AnalyticsCategory.Ads, "ad_closed", data);
        }

        /// <summary>Logs the "ad_reward_granted" event.</summary>
        public void TrackAdRewardGranted(string placement, string reward)
        {
            var data = new Dictionary<string, object>
            {
                { "placement", placement },
                { "reward", reward }
            };

            LogEvent(AnalyticsCategory.Ads, "ad_reward_granted", data);
        }

        /// <summary>Logs the "ads_removed" event.</summary>
        public void TrackAdsRemoved(string method)
        {
            var data = new Dictionary<string, object>
            {
                { "method", method }
            };

            LogEvent(AnalyticsCategory.Ads, "ads_removed", data);
        }

        #endregion

        #region UI Events

        /// <summary>Logs the "screen_view" event.</summary>
        public void TrackScreenView(string screenName)
        {
            var data = new Dictionary<string, object>
            {
                { "screen_name", screenName }
            };

            LogEvent(AnalyticsCategory.UI, "screen_view", data);
        }

        /// <summary>Logs the "button_click" event.</summary>
        public void TrackButtonClick(string buttonName, string screenName)
        {
            var data = new Dictionary<string, object>
            {
                { "button_name", buttonName },
                { "screen_name", screenName }
            };

            LogEvent(AnalyticsCategory.UI, "button_click", data);
        }

        /// <summary>Logs the "popup_shown" event.</summary>
        public void TrackPopupShown(string popupName)
        {
            var data = new Dictionary<string, object>
            {
                { "popup_name", popupName }
            };

            LogEvent(AnalyticsCategory.UI, "popup_shown", data);
        }

        /// <summary>Logs the "popup_closed" event.</summary>
        public void TrackPopupClosed(string popupName, float secondsOpen)
        {
            var data = new Dictionary<string, object>
            {
                { "popup_name", popupName },
                { "seconds_open", secondsOpen }
            };

            LogEvent(AnalyticsCategory.UI, "popup_closed", data);
        }

        /// <summary>Logs the "tab_selected" event.</summary>
        public void TrackTabSelected(string tabName)
        {
            var data = new Dictionary<string, object>
            {
                { "tab_name", tabName }
            };

            LogEvent(AnalyticsCategory.UI, "tab_selected", data);
        }

        /// <summary>Logs the "slider_changed" event.</summary>
        public void TrackSliderChanged(string sliderName, float value)
        {
            var data = new Dictionary<string, object>
            {
                { "slider_name", sliderName },
                { "value", value }
            };

            LogEvent(AnalyticsCategory.UI, "slider_changed", data);
        }

        /// <summary>Logs the "toggle_changed" event.</summary>
        public void TrackToggleChanged(string toggleName, bool isOn)
        {
            var data = new Dictionary<string, object>
            {
                { "toggle_name", toggleName },
                { "is_on", isOn }
            };

            LogEvent(AnalyticsCategory.UI, "toggle_changed", data);
        }

        /// <summary>Logs the "search_performed" event.</summary>
        public void TrackSearchPerformed(string query, int resultCount)
        {
            var data = new Dictionary<string, object>
            {
                { "query", query },
                { "result_count", resultCount }
            };

            LogEvent(AnalyticsCategory.UI, "search_performed", data);
        }

        #endregion

        #region Social Events

        /// <summary>Logs the "login" event.</summary>
        public void TrackLogin(string method)
        {
            var data = new Dictionary<string, object>
            {
                { "method", method }
            };

            LogEvent(AnalyticsCategory.Social, "login", data);
        }

        /// <summary>Logs the "logout" event.</summary>
        public void TrackLogout(string method)
        {
            var data = new Dictionary<string, object>
            {
                { "method", method }
            };

            LogEvent(AnalyticsCategory.Social, "logout", data);
        }

        /// <summary>Logs the "share" event.</summary>
        public void TrackShare(string platform, string contentType)
        {
            var data = new Dictionary<string, object>
            {
                { "platform", platform },
                { "content_type", contentType }
            };

            LogEvent(AnalyticsCategory.Social, "share", data);
        }

        /// <summary>Logs the "friend_invited" event.</summary>
        public void TrackFriendInvited(string method)
        {
            var data = new Dictionary<string, object>
            {
                { "method", method }
            };

            LogEvent(AnalyticsCategory.Social, "friend_invited", data);
        }

        /// <summary>Logs the "leaderboard_viewed" event.</summary>
        public void TrackLeaderboardViewed(string leaderboardId)
        {
            var data = new Dictionary<string, object>
            {
                { "leaderboard_id", leaderboardId }
            };

            LogEvent(AnalyticsCategory.Social, "leaderboard_viewed", data);
        }

        /// <summary>Logs the "score_submitted" event.</summary>
        public void TrackScoreSubmitted(string leaderboardId, int score)
        {
            var data = new Dictionary<string, object>
            {
                { "leaderboard_id", leaderboardId },
                { "score", score }
            };

            LogEvent(AnalyticsCategory.Social, "score_submitted", data);
        }

        /// <summary>Logs the "achievement_unlocked" event.</summary>
        public void TrackAchievementUnlocked(string achievementId)
        {
            var data = new Dictionary<string, object>
            {
                { "achievement_id", achievementId }
            };

            LogEvent(AnalyticsCategory.Social, "achievement_unlocked", data);
        }

        /// <summary>Logs the "chat_message_sent" event.</summary>
        public void TrackChatMessageSent(string channel, int length)
        {
            var data = new Dictionary<string, object>
            {
                { "channel", channel },
                { "length", length }
            };

            LogEvent(AnalyticsCategory.Social, "chat_message_sent", data);
        }

        #endregion

        #region Tutorial Events

        /// <summary>Logs the "tutorial_start" event.</summary>
        public void TrackTutorialStart(string tutorialId)
        {
            var data = new Dictionary<string, object>
            {
                { "tutorial_id", tutorialId }
            };

            LogEvent(AnalyticsCategory.Tutorial, "tutorial_start", data);
        }

        /// <summary>Logs the "tutorial_step" event.</summary>
        public void TrackTutorialStep(string tutorialId, int step)
        {
            var data = new Dictionary<string, object>
            {
                { "tutorial_id", tutorialId },
                { "step", step }
            };

            LogEvent(AnalyticsCategory.Tutorial, "tutorial_step", data);
        }

        /// <summary>Logs the "tutorial_complete" event.</summary>
        public void TrackTutorialComplete(string tutorialId, float seconds)
        {
            var data = new Dictionary<string, object>
            {
                { "tutorial_id", tutorialId },
                { "seconds", seconds }
            };

            LogEvent(AnalyticsCategory.Tutorial, "tutorial_complete", data);
        }

        /// <summary>Logs the "tutorial_skip" event.</summary>
        public void TrackTutorialSkip(string tutorialId, int step)
        {
            var data = new Dictionary<string, object>
            {
                { "tutorial_id", tutorialId },
                { "step", step }
            };

            LogEvent(AnalyticsCategory.Tutorial, "tutorial_skip", data);
        }

        /// <summary>Logs the "hint_shown" event.</summary>
        public void TrackHintShown(string hintId)
        {
            var data = new Dictionary<string, object>
            {
                { "hint_id", hintId }
            };

            LogEvent(AnalyticsCategory.Tutorial, "hint_shown", data);
        }

        /// <summary>Logs the "hint_used" event.</summary>
        public void TrackHintUsed(string hintId)
        {
            var data = new Dictionary<string, object>
            {
                { "hint_id", hintId }
            };

            LogEvent(AnalyticsCategory.Tutorial, "hint_used", data);
        }

        #endregion

        #region Performance Events

        /// <summary>Logs the "low_frame_rate" event.</summary>
        public void TrackLowFrameRate(float fps, string sceneName)
        {
            var data = new Dictionary<string, object>
            {
                { "fps", fps },
                { "scene_name", sceneName }
            };

            LogEvent(AnalyticsCategory.Performance, "low_frame_rate", data, AnalyticsLogLevel.Warning);
        }

        /// <summary>Logs the "memory_warning" event.</summary>
        public void TrackMemoryWarning(float usedMegabytes)
        {
            var data = new Dictionary<string, object>
            {
                { "used_megabytes", usedMegabytes }
            };

            LogEvent(AnalyticsCategory.Performance, "memory_warning", data, AnalyticsLogLevel.Warning);
        }

        /// <summary>Logs the "loading_time" event.</summary>
        public void TrackLoadingTime(string label, float seconds)
        {
            var data = new Dictionary<string, object>
            {
                { "label", label },
                { "seconds", seconds }
            };

            LogEvent(AnalyticsCategory.Performance, "loading_time", data);
        }

        /// <summary>Logs the "network_latency" event.</summary>
        public void TrackNetworkLatency(float milliseconds)
        {
            var data = new Dictionary<string, object>
            {
                { "milliseconds", milliseconds }
            };

            LogEvent(AnalyticsCategory.Performance, "network_latency", data);
        }

        /// <summary>Logs the "connection_lost" event.</summary>
        public void TrackConnectionLost(string reason)
        {
            var data = new Dictionary<string, object>
            {
                { "reason", reason }
            };

            LogEvent(AnalyticsCategory.Performance, "connection_lost", data, AnalyticsLogLevel.Warning);
        }

        /// <summary>Logs the "connection_restored" event.</summary>
        public void TrackConnectionRestored(float secondsOffline)
        {
            var data = new Dictionary<string, object>
            {
                { "seconds_offline", secondsOffline }
            };

            LogEvent(AnalyticsCategory.Performance, "connection_restored", data);
        }

        #endregion

        #region Demo

        [ContextMenu("Run Full Demo")]
        public void RunFullDemo()
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning(Prefix + " Enter Play Mode to run the demo.");
                return;
            }

            // Lifecycle
            TrackGameLaunch("sample");
            TrackFirstOpen("sample");
            TrackMainMenuOpened();
            TrackGameQuit("sample");
            TrackSceneLoaded("sample", 1.5f);
            TrackSettingsChanged("sample", "sample");
            TrackLanguageChanged("sample");
            TrackUpdatePrompt("sample", true);

            // Level
            TrackLevelStart(1, "sample");
            TrackLevelComplete(1, 1, 1.5f);
            TrackLevelFail(1, "sample");
            TrackLevelRestart(1, 1);
            TrackLevelQuit(1, 1.5f);
            TrackCheckpointReached(1, 1);
            TrackSecretFound(1, "sample");
            TrackStarsEarned(1, 1);

            // Player
            TrackPlayerSpawn("sample");
            TrackPlayerDeath("sample", Vector3.zero);
            TrackPlayerRespawn(1);
            TrackPlayerLevelUp(1, 1);
            TrackExperienceGained(1, "sample");
            TrackSkillUnlocked("sample");
            TrackSkillUsed("sample", 1.5f);
            TrackCharacterSelected("sample");

            // Combat
            TrackEnemyKilled("sample", "sample");
            TrackBossStarted("sample");
            TrackBossDefeated("sample", 1.5f);
            TrackDamageTaken(1.5f, "sample");
            TrackDamageDealt(1.5f, "sample");
            TrackWeaponEquipped("sample");
            TrackComboAchieved(1);
            TrackHealingReceived(1.5f, "sample");

            // Economy
            TrackCurrencyEarned("sample", 1, "sample");
            TrackCurrencySpent("sample", 1, "sample");
            TrackItemAcquired("sample", 1);
            TrackItemConsumed("sample", 1);
            TrackItemUpgraded("sample", 1);
            TrackItemCrafted("sample", 1);
            TrackShopOpened("sample");
            TrackDailyRewardClaimed(1, "sample");

            // Purchase
            TrackPurchaseStarted("sample", 1.5f, "sample");
            TrackPurchaseCompleted("sample", 1.5f, "sample");
            TrackPurchaseFailed("sample", "sample");
            TrackPurchaseCancelled("sample");
            TrackPurchaseRestored("sample");
            TrackOfferShown("sample");
            TrackSubscriptionStarted("sample");
            TrackSubscriptionEnded("sample", "sample");

            // Ads
            TrackAdRequested("sample", "sample");
            TrackAdLoaded("sample", 1.5f);
            TrackAdFailed("sample", "sample");
            TrackAdShown("sample", "sample");
            TrackAdClicked("sample");
            TrackAdClosed("sample", true);
            TrackAdRewardGranted("sample", "sample");
            TrackAdsRemoved("sample");

            // UI
            TrackScreenView("sample");
            TrackButtonClick("sample", "sample");
            TrackPopupShown("sample");
            TrackPopupClosed("sample", 1.5f);
            TrackTabSelected("sample");
            TrackSliderChanged("sample", 1.5f);
            TrackToggleChanged("sample", true);
            TrackSearchPerformed("sample", 1);

            // Social
            TrackLogin("sample");
            TrackLogout("sample");
            TrackShare("sample", "sample");
            TrackFriendInvited("sample");
            TrackLeaderboardViewed("sample");
            TrackScoreSubmitted("sample", 1);
            TrackAchievementUnlocked("sample");
            TrackChatMessageSent("sample", 1);

            // Tutorial
            TrackTutorialStart("sample");
            TrackTutorialStep("sample", 1);
            TrackTutorialComplete("sample", 1.5f);
            TrackTutorialSkip("sample", 1);
            TrackHintShown("sample");
            TrackHintUsed("sample");

            // Performance
            TrackLowFrameRate(1.5f, "sample");
            TrackMemoryWarning(1.5f);
            TrackLoadingTime("sample", 1.5f);
            TrackNetworkLatency(1.5f);
            TrackConnectionLost("sample");
            TrackConnectionRestored(1.5f);

            TrackCustom("demo_finished");
            PrintSummary();
        }

        #endregion
    }
}
