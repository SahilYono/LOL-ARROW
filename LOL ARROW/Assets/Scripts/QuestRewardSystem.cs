// QuestRewardSystem.cs
// Single-file quest and reward system for any Unity game (2D or 3D).
//
// Quick start:
//   1. Put this file in Assets and add the component to an empty GameObject.
//   2. Create quests in the Inspector, or call RegisterQuest() from code.
//   3. Report gameplay:   quests.ReportProgress("goblin", 1);
//   4. Pay the player:    quests.OnRewardGranted += (quest, reward) => { ... };
//
// Test: enter Play Mode, then use the component's context menu (Demo entries).

using System;
using System.Collections.Generic;
using UnityEngine;

namespace QuestSystem
{
    public enum QuestState { Locked, Available, Active, Completed, Claimed, Failed }

    public enum RewardType { Currency, Experience, Item, Unlock, Custom }

    #region Data Definitions

    [Serializable]
    public class QuestObjective
    {
        [Tooltip("Unique within its quest.")]
        public string id;
        public string description;
        [Tooltip("What gameplay reports, e.g. goblin, coin, reach_village.")]
        public string targetId;
        [Min(1)] public int requiredAmount = 1;
        public bool optional;

        public QuestObjective() { }

        public QuestObjective(string id, string targetId, int requiredAmount, string description = "", bool optional = false)
        {
            this.id = id;
            this.targetId = targetId;
            this.requiredAmount = requiredAmount;
            this.description = description;
            this.optional = optional;
        }
    }

    [Serializable]
    public class QuestReward
    {
        public RewardType type;
        [Tooltip("e.g. gold, gems, xp, iron_sword, level_2")]
        public string id;
        [Min(1)] public int amount = 1;

        public QuestReward() { }

        public QuestReward(RewardType type, string id, int amount = 1)
        {
            this.type = type;
            this.id = id;
            this.amount = amount;
        }

        public override string ToString()
        {
            return amount + " x " + id + " (" + type + ")";
        }
    }

    [Serializable]
    public class QuestDefinition
    {
        [Header("Identity")]
        public string id;
        public string title;
        [TextArea] public string description;
        public string category = "Main";

        [Header("Goals and Rewards")]
        public List<QuestObjective> objectives = new List<QuestObjective>();
        public List<QuestReward> rewards = new List<QuestReward>();

        [Header("Rules")]
        [Tooltip("Quest IDs that must be claimed before this one unlocks.")]
        public List<string> prerequisites = new List<string>();
        [Min(1)] public int requiredPlayerLevel = 1;
        public bool autoAccept;
        public bool autoClaim;
        public bool repeatable;
        [Tooltip("Real-time wait before a repeatable quest returns.")]
        [Min(0)] public float cooldownSeconds;
        [Tooltip("0 means no time limit. Counts game time.")]
        [Min(0)] public float timeLimitSeconds;
    }

    #endregion

    #region Runtime and Save Data

    /// <summary>The player's progress on one quest.</summary>
    [Serializable]
    public class QuestProgress
    {
        public string questId;
        public QuestState state = QuestState.Locked;
        public List<string> objectiveIds = new List<string>();
        public List<int> amounts = new List<int>();
        public float timeRemaining;
        public int timesCompleted;
        public long claimedAtUtcTicks;

        public int GetAmount(string objectiveId)
        {
            int index = objectiveIds.IndexOf(objectiveId);
            return index < 0 ? 0 : amounts[index];
        }

        internal void SetAmount(string objectiveId, int value)
        {
            int index = objectiveIds.IndexOf(objectiveId);
            if (index < 0)
            {
                objectiveIds.Add(objectiveId);
                amounts.Add(value);
            }
            else
            {
                amounts[index] = value;
            }
        }

        internal void ResetObjectives()
        {
            objectiveIds.Clear();
            amounts.Clear();
        }
    }

    [Serializable]
    public class WalletEntry
    {
        public string key;
        public int amount;
    }

    [Serializable]
    public class QuestSaveData
    {
        public int playerLevel = 1;
        public List<QuestProgress> quests = new List<QuestProgress>();
        public List<WalletEntry> wallet = new List<WalletEntry>();
    }

    #endregion

    public class QuestRewardSystem : MonoBehaviour
    {
        #region Settings, State and Events

        [SerializeField] private List<QuestDefinition> quests = new List<QuestDefinition>();
        [SerializeField, Min(1)] private int playerLevel = 1;

        [Header("Saving (PlayerPrefs)")]
        [SerializeField] private bool autoSave = true;
        [SerializeField] private string saveKey = "quest_reward_save";

        [Header("Debug")]
        [SerializeField] private bool logToConsole = true;

        private readonly Dictionary<string, QuestDefinition> definitions = new Dictionary<string, QuestDefinition>();
        private readonly Dictionary<string, QuestProgress> progress = new Dictionary<string, QuestProgress>();
        private readonly Dictionary<string, int> wallet = new Dictionary<string, int>();
        private bool started;
        private bool dirty;

        public static QuestRewardSystem Instance { get; private set; }
        public int PlayerLevel { get { return playerLevel; } }

        public event Action<QuestDefinition> OnQuestUnlocked;
        public event Action<QuestDefinition> OnQuestAccepted;
        public event Action<QuestDefinition, QuestObjective, int> OnObjectiveProgress;
        public event Action<QuestDefinition> OnQuestCompleted;
        public event Action<QuestDefinition> OnQuestClaimed;
        public event Action<QuestDefinition> OnQuestFailed;
        public event Action<QuestDefinition> OnQuestAbandoned;
        public event Action<QuestDefinition, QuestReward> OnRewardGranted;

        /// <summary>Optional check, e.g. return false when the inventory is full.</summary>
        public Func<QuestReward, bool> CanReceiveReward;

        #endregion

        #region Unity Lifecycle

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            foreach (var quest in quests)
            {
                AddDefinition(quest);
            }

            if (autoSave)
            {
                Load();
            }
        }

        // Waiting until Start lets other scripts subscribe in Awake or OnEnable.
        private void Start()
        {
            started = true;
            RefreshAvailability();
        }

        private void Update()
        {
            foreach (var entry in new List<QuestProgress>(progress.Values))
            {
                QuestDefinition quest = GetQuest(entry.questId);
                if (quest == null)
                {
                    continue;
                }

                if (entry.state == QuestState.Active && quest.timeLimitSeconds > 0f)
                {
                    entry.timeRemaining -= Time.deltaTime;
                    if (entry.timeRemaining <= 0f)
                    {
                        FailQuest(quest.id);
                    }
                }
                else if (entry.state == QuestState.Claimed && quest.repeatable && CooldownRemaining(quest.id) <= 0f)
                {
                    entry.state = QuestState.Locked;
                    RefreshAvailability();
                }
            }
        }

        private void LateUpdate()
        {
            if (dirty && autoSave)
            {
                Save();
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && autoSave && Instance == this)
            {
                Save();
            }
        }

        private void OnApplicationQuit()
        {
            if (autoSave && Instance == this)
            {
                Save();
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        #endregion

        #region Registration

        /// <summary>Adds a quest from code. Returns false if it is invalid or a duplicate.</summary>
        public bool RegisterQuest(QuestDefinition quest)
        {
            if (!AddDefinition(quest))
            {
                return false;
            }

            if (!quests.Contains(quest))
            {
                quests.Add(quest);
            }

            if (started)
            {
                RefreshAvailability();
            }
            return true;
        }

        private bool AddDefinition(QuestDefinition quest)
        {
            if (quest == null || string.IsNullOrEmpty(quest.id) || definitions.ContainsKey(quest.id))
            {
                Warn("Skipped a quest with a missing or duplicate ID.");
                return false;
            }

            var ids = new HashSet<string>();
            bool hasRequired = false;
            foreach (var objective in quest.objectives)
            {
                if (string.IsNullOrEmpty(objective.id) || !ids.Add(objective.id))
                {
                    Warn("Quest '" + quest.id + "' has a missing or duplicate objective ID.");
                    return false;
                }
                hasRequired |= !objective.optional;
            }

            if (!hasRequired)
            {
                Warn("Quest '" + quest.id + "' needs at least one required objective.");
                return false;
            }

            definitions.Add(quest.id, quest);
            return true;
        }

        #endregion

        #region Queries

        public QuestDefinition GetQuest(string questId)
        {
            QuestDefinition quest;
            return questId != null && definitions.TryGetValue(questId, out quest) ? quest : null;
        }

        public QuestProgress GetProgress(string questId)
        {
            if (GetQuest(questId) == null)
            {
                return null;
            }

            QuestProgress entry;
            if (!progress.TryGetValue(questId, out entry))
            {
                entry = new QuestProgress { questId = questId };
                progress.Add(questId, entry);
            }
            return entry;
        }

        public QuestState GetState(string questId)
        {
            QuestProgress entry = GetProgress(questId);
            return entry == null ? QuestState.Locked : entry.state;
        }

        public List<QuestDefinition> GetQuests(QuestState state, string category = null)
        {
            var result = new List<QuestDefinition>();
            foreach (var quest in definitions.Values)
            {
                if (GetState(quest.id) == state && (category == null || quest.category == category))
                {
                    result.Add(quest);
                }
            }
            return result;
        }

        /// <summary>Completion of required objectives from 0 to 1, for progress bars.</summary>
        public float GetCompletionPercent(string questId)
        {
            QuestDefinition quest = GetQuest(questId);
            if (quest == null)
            {
                return 0f;
            }

            QuestState state = GetState(questId);
            if (state == QuestState.Completed || state == QuestState.Claimed)
            {
                return 1f;
            }

            QuestProgress entry = GetProgress(questId);
            float have = 0f;
            float need = 0f;
            foreach (var objective in quest.objectives)
            {
                if (objective.optional)
                {
                    continue;
                }
                need += Mathf.Max(1, objective.requiredAmount);
                have += entry.GetAmount(objective.id);
            }
            return need <= 0f ? 0f : Mathf.Clamp01(have / need);
        }

        public float CooldownRemaining(string questId)
        {
            QuestDefinition quest = GetQuest(questId);
            if (quest == null || GetState(questId) != QuestState.Claimed)
            {
                return 0f;
            }

            double passed = TimeSpan.FromTicks(DateTime.UtcNow.Ticks - GetProgress(questId).claimedAtUtcTicks).TotalSeconds;
            return Mathf.Max(0f, quest.cooldownSeconds - (float)passed);
        }

        #endregion

        #region Quest Actions

        public void SetPlayerLevel(int level)
        {
            playerLevel = Mathf.Max(1, level);
            dirty = true;
            if (started)
            {
                RefreshAvailability();
            }
        }

        /// <summary>Starts an available quest, or retries a failed one.</summary>
        public bool AcceptQuest(string questId)
        {
            QuestState state = GetState(questId);
            QuestDefinition quest = GetQuest(questId);
            if (quest == null || (state != QuestState.Available && state != QuestState.Failed))
            {
                return false;
            }

            QuestProgress entry = GetProgress(questId);
            entry.ResetObjectives();
            entry.timeRemaining = quest.timeLimitSeconds;
            entry.state = QuestState.Active;
            dirty = true;
            Log("Accepted: " + quest.title);
            if (OnQuestAccepted != null) OnQuestAccepted(quest);
            return true;
        }

        /// <summary>Call from gameplay. Advances every active quest that wants this target.</summary>
        public void ReportProgress(string targetId, int amount = 1)
        {
            if (string.IsNullOrEmpty(targetId) || amount <= 0)
            {
                return;
            }

            // A snapshot stops one report from also counting for a quest it has just unlocked.
            foreach (var quest in GetQuests(QuestState.Active))
            {
                QuestProgress entry = GetProgress(quest.id);
                bool changed = false;

                foreach (var objective in quest.objectives)
                {
                    if (entry.state != QuestState.Active || objective.targetId != targetId)
                    {
                        continue;
                    }

                    int before = entry.GetAmount(objective.id);
                    int required = Mathf.Max(1, objective.requiredAmount);
                    int after = before + Mathf.Min(amount, required - before);
                    if (after <= before)
                    {
                        continue;
                    }

                    entry.SetAmount(objective.id, after);
                    changed = true;
                    dirty = true;
                    Log(quest.title + ": " + objective.id + " " + after + "/" + required);
                    if (OnObjectiveProgress != null) OnObjectiveProgress(quest, objective, after);
                }

                if (changed)
                {
                    CheckCompletion(quest);
                }
            }
        }

        private void CheckCompletion(QuestDefinition quest)
        {
            QuestProgress entry = GetProgress(quest.id);
            if (entry.state != QuestState.Active)
            {
                return;
            }

            foreach (var objective in quest.objectives)
            {
                if (!objective.optional && entry.GetAmount(objective.id) < Mathf.Max(1, objective.requiredAmount))
                {
                    return;
                }
            }

            entry.state = QuestState.Completed;
            dirty = true;
            Log("Completed: " + quest.title);
            if (OnQuestCompleted != null) OnQuestCompleted(quest);

            if (quest.autoClaim)
            {
                ClaimRewards(quest.id);
            }
        }

        /// <summary>Pays out a completed quest exactly once.</summary>
        public bool ClaimRewards(string questId)
        {
            QuestDefinition quest = GetQuest(questId);
            if (quest == null || GetState(questId) != QuestState.Completed)
            {
                return false;
            }

            if (CanReceiveReward != null)
            {
                foreach (var reward in quest.rewards)
                {
                    if (!CanReceiveReward(reward))
                    {
                        Warn("Cannot receive " + reward + " yet. Try claiming again later.");
                        return false;
                    }
                }
            }

            // Mark as claimed before paying, so a callback cannot claim twice.
            QuestProgress entry = GetProgress(questId);
            entry.state = QuestState.Claimed;
            entry.claimedAtUtcTicks = DateTime.UtcNow.Ticks;
            entry.timesCompleted++;
            dirty = true;

            foreach (var reward in quest.rewards)
            {
                AddToWallet(reward.id, reward.amount);
                Log("Reward: " + reward);
                if (OnRewardGranted != null) OnRewardGranted(quest, reward);
            }

            if (OnQuestClaimed != null) OnQuestClaimed(quest);
            RefreshAvailability();
            return true;
        }

        public bool AbandonQuest(string questId)
        {
            if (GetState(questId) != QuestState.Active)
            {
                return false;
            }

            QuestProgress entry = GetProgress(questId);
            entry.ResetObjectives();
            entry.state = QuestState.Available;
            dirty = true;
            if (OnQuestAbandoned != null) OnQuestAbandoned(GetQuest(questId));
            return true;
        }

        public bool FailQuest(string questId)
        {
            if (GetState(questId) != QuestState.Active)
            {
                return false;
            }

            GetProgress(questId).state = QuestState.Failed;
            dirty = true;
            Log("Failed: " + GetQuest(questId).title);
            if (OnQuestFailed != null) OnQuestFailed(GetQuest(questId));
            return true;
        }

        private void RefreshAvailability()
        {
            foreach (var quest in new List<QuestDefinition>(definitions.Values))
            {
                QuestProgress entry = GetProgress(quest.id);
                if (entry.state == QuestState.Locked && IsUnlocked(quest))
                {
                    entry.state = QuestState.Available;
                    dirty = true;
                    if (OnQuestUnlocked != null) OnQuestUnlocked(quest);
                }

                if (entry.state == QuestState.Available && quest.autoAccept)
                {
                    AcceptQuest(quest.id);
                }
            }
        }

        private bool IsUnlocked(QuestDefinition quest)
        {
            if (playerLevel < quest.requiredPlayerLevel)
            {
                return false;
            }

            foreach (var requiredId in quest.prerequisites)
            {
                QuestProgress required = GetProgress(requiredId);
                if (required == null || required.timesCompleted == 0)
                {
                    return false;
                }
            }
            return true;
        }

        #endregion

        #region Wallet

        /// <summary>Built-in totals, useful if your game has no inventory yet.</summary>
        public int GetBalance(string rewardId)
        {
            int amount;
            return rewardId != null && wallet.TryGetValue(rewardId, out amount) ? amount : 0;
        }

        public bool Spend(string rewardId, int amount)
        {
            if (amount <= 0 || GetBalance(rewardId) < amount)
            {
                return false;
            }

            wallet[rewardId] -= amount;
            dirty = true;
            return true;
        }

        private void AddToWallet(string rewardId, int amount)
        {
            if (!string.IsNullOrEmpty(rewardId) && amount > 0)
            {
                wallet[rewardId] = GetBalance(rewardId) + amount;
            }
        }

        #endregion

        #region Save and Load

        public void Save()
        {
            var data = new QuestSaveData { playerLevel = playerLevel };
            data.quests.AddRange(progress.Values);
            foreach (var pair in wallet)
            {
                data.wallet.Add(new WalletEntry { key = pair.Key, amount = pair.Value });
            }

            PlayerPrefs.SetString(saveKey, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
            dirty = false;
        }

        public void Load()
        {
            if (!PlayerPrefs.HasKey(saveKey))
            {
                return;
            }

            QuestSaveData data;
            try
            {
                data = JsonUtility.FromJson<QuestSaveData>(PlayerPrefs.GetString(saveKey));
            }
            catch (ArgumentException error)
            {
                Warn("Save data could not be read: " + error.Message);
                return;
            }

            if (data == null)
            {
                return;
            }

            playerLevel = Mathf.Max(1, data.playerLevel);
            progress.Clear();
            wallet.Clear();

            // Entries for quests registered later are kept here until then.
            foreach (var entry in data.quests)
            {
                progress[entry.questId] = entry;
            }

            foreach (var item in data.wallet)
            {
                wallet[item.key] = item.amount;
            }
        }

        [ContextMenu("Reset All Progress")]
        public void ResetAll()
        {
            progress.Clear();
            wallet.Clear();
            playerLevel = 1;
            PlayerPrefs.DeleteKey(saveKey);
            dirty = false;
            if (started)
            {
                RefreshAvailability();
            }
        }

        #endregion

        #region Logging and Demo

        private void Log(string message)
        {
            if (logToConsole) Debug.Log("[Quest] " + message, this);
        }

        private void Warn(string message)
        {
            Debug.LogWarning("[Quest] " + message, this);
        }

        [ContextMenu("Demo/1 Add Demo Quest")]
        private void AddDemoQuest()
        {
            if (!Application.isPlaying || GetQuest("demo_hunt") != null)
            {
                return;
            }

            var quest = new QuestDefinition { id = "demo_hunt", title = "Goblin Trouble", autoAccept = true };
            quest.objectives.Add(new QuestObjective("kill", "goblin", 3, "Defeat 3 goblins"));
            quest.rewards.Add(new QuestReward(RewardType.Currency, "gold", 100));
            quest.rewards.Add(new QuestReward(RewardType.Experience, "xp", 50));
            RegisterQuest(quest);
        }

        [ContextMenu("Demo/2 Defeat a Goblin")]
        private void DemoKill()
        {
            if (Application.isPlaying) ReportProgress("goblin");
        }

        [ContextMenu("Demo/3 Claim Reward")]
        private void DemoClaim()
        {
            if (Application.isPlaying && ClaimRewards("demo_hunt"))
            {
                Log("Gold balance: " + GetBalance("gold"));
            }
        }

        #endregion
    }
}
