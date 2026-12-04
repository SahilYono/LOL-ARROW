using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class CollectableManager : MonoBehaviour
{
    public enum CollectableType
    {
        Heart,
        Trophy,
        Coin,
        Potion,
        Gem,
        Star
    }

    [Header("References")]
    public GridManager gridManager;
    public GameManager gameManager;
    public Transform collectablesParent;

    [Header("Collectable Prefabs")]
    public GameObject heartPrefab;
    public GameObject trophyPrefab;
    public GameObject coinPrefab;
    public GameObject potionPrefab;
    public GameObject gemPrefab;
    public GameObject starPrefab;

    [Header("Effects")]
    public GameObject collectParticlePrefab;
    public float idleBobSpeed = 3f;
    public float idleBobHeight = 0.08f;

    [Header("Spawn Limits Per Level")]
    public int heartCount = 1;
    public int potionCount = 1;
    public int minCoins = 2;
    public int maxCoins = 5;
    public int starCount = 3;
    public int gemCount = 1;
    public int trophyCount = 1;

    [Header("UI Counters")]
    public TextMeshProUGUI trophyText;
    public TextMeshProUGUI coinText;
    public TextMeshProUGUI potionText;
    public TextMeshProUGUI gemText;
    public TextMeshProUGUI starText;

    // Saved totals
    private int totalTrophies;
    private int totalCoins;
    private int totalPotions;
    private int totalGems;
    private int starsThisLevel;

    private const string TROPHY_KEY = "Col_Trophies";
    private const string COIN_KEY = "Col_Coins";
    private const string POTION_KEY = "Col_Potions";
    private const string GEM_KEY = "Col_Gems";

    private class ActiveCollectable
    {
        public CollectableType type;
        public Arrow ownerArrow;
        public GameObject obj;
        public Vector3 basePos;
        public float phaseOffset;
        public bool collected;
    }

    private readonly List<ActiveCollectable> activeItems = new List<ActiveCollectable>();

    private void Awake()
    {
        totalTrophies = PlayerPrefs.GetInt(TROPHY_KEY, 0);
        totalCoins = PlayerPrefs.GetInt(COIN_KEY, 0);
        totalPotions = PlayerPrefs.GetInt(POTION_KEY, 0);
        totalGems = PlayerPrefs.GetInt(GEM_KEY, 0);
        UpdateAllUI();
    }

    private void Update()
    {
        // Gentle idle bobbing animation for all uncollected items
        for (int i = 0; i < activeItems.Count; i++)
        {
            var item = activeItems[i];
            if (item.collected || item.obj == null) continue;

            float yOffset = Mathf.Sin(Time.time * idleBobSpeed + item.phaseOffset) * idleBobHeight;
            item.obj.transform.position = item.basePos + new Vector3(0f, yOffset, 0f);
        }
    }

    /// <summary>
    /// Spawns all collectables on random snake body cells for the current level.
    /// </summary>
    public void SpawnCollectablesForLevel(List<Arrow> levelArrows)
    {
        ClearAllCollectables();
        starsThisLevel = 0;
        UpdateAllUI();

        if (levelArrows == null || levelArrows.Count == 0 || gridManager == null) return;

        // Gather all snake body cells (prefer tail/body cells so we don't cover the snake's face)
        List<(Arrow arrow, Vector2Int cell)> candidateSlots = new List<(Arrow, Vector2Int)>();

        foreach (var arrow in levelArrows)
        {
            if (arrow == null || arrow.GridCells == null) continue;

            int startIndex = arrow.GridCells.Count > 1 ? 1 : 0;
            for (int i = startIndex; i < arrow.GridCells.Count; i++)
            {
                candidateSlots.Add((arrow, arrow.GridCells[i]));
            }
        }

        ShuffleList(candidateSlots);

        // Build the exact spawn list based on your limits
        List<CollectableType> toSpawn = new List<CollectableType>();
        AddMultiple(toSpawn, CollectableType.Heart, heartCount);
        AddMultiple(toSpawn, CollectableType.Potion, potionCount);
        AddMultiple(toSpawn, CollectableType.Coin, Random.Range(minCoins, maxCoins + 1));
        AddMultiple(toSpawn, CollectableType.Star, starCount);
        AddMultiple(toSpawn, CollectableType.Gem, gemCount);
        AddMultiple(toSpawn, CollectableType.Trophy, trophyCount);

        ShuffleList(toSpawn);

        Transform parent = collectablesParent != null ? collectablesParent : transform;
        int spawnLimit = Mathf.Min(toSpawn.Count, candidateSlots.Count);

        for (int i = 0; i < spawnLimit; i++)
        {
            CollectableType type = toSpawn[i];
            GameObject prefab = GetPrefab(type);
            if (prefab == null) continue;

            var slot = candidateSlots[i];
            Vector3 worldPos = gridManager.GridToWorld(slot.cell);
            worldPos.z = -0.1f; // Render cleanly in front of the snake body

            GameObject spawnedObj = Instantiate(prefab, worldPos, Quaternion.identity, parent);

            // Ensure sprite renders above the snake line
            SpriteRenderer sr = spawnedObj.GetComponentInChildren<SpriteRenderer>();
            if (sr != null) sr.sortingOrder = 10;

            activeItems.Add(new ActiveCollectable
            {
                type = type,
                ownerArrow = slot.arrow,
                obj = spawnedObj,
                basePos = worldPos,
                phaseOffset = Random.Range(0f, Mathf.PI * 2f),
                collected = false
            });
        }
    }

    /// <summary>
    /// Called when a snake escapes. Collects all items sitting on that snake's path.
    /// </summary>
    public void CollectFromArrow(Arrow arrow)
    {
        if (arrow == null) return;

        for (int i = activeItems.Count - 1; i >= 0; i--)
        {
            var item = activeItems[i];
            if (item.collected || item.ownerArrow != arrow) continue;

            item.collected = true;
            ApplyReward(item.type);

            if (item.obj != null)
            {
                StartCoroutine(PlayCollectEffect(item.obj));
            }

            activeItems.RemoveAt(i);
        }
    }

    private void ApplyReward(CollectableType type)
    {
        switch (type)
        {
            case CollectableType.Heart:
                if (gameManager != null) gameManager.AddLife(1);
                break;

            case CollectableType.Trophy:
                totalTrophies++;
                PlayerPrefs.SetInt(TROPHY_KEY, totalTrophies);
                break;

            case CollectableType.Coin:
                totalCoins++;
                PlayerPrefs.SetInt(COIN_KEY, totalCoins);
                break;

            case CollectableType.Potion:
                totalPotions++;
                PlayerPrefs.SetInt(POTION_KEY, totalPotions);
                break;

            case CollectableType.Gem:
                totalGems++;
                PlayerPrefs.SetInt(GEM_KEY, totalGems);
                break;

            case CollectableType.Star:
                starsThisLevel = Mathf.Min(starsThisLevel + 1, starCount);
                break;
        }

        PlayerPrefs.Save();
        UpdateAllUI();
    }

    private IEnumerator PlayCollectEffect(GameObject target)
    {
        if (collectParticlePrefab != null)
        {
            GameObject fx = Instantiate(collectParticlePrefab, target.transform.position, Quaternion.identity);
            Destroy(fx, 1.5f);
        }

        Vector3 startPos = target.transform.position;
        Vector3 endPos = startPos + Vector3.up * 0.9f;
        Vector3 startScale = target.transform.localScale;
        Vector3 popScale = startScale * 1.45f;

        SpriteRenderer sr = target.GetComponentInChildren<SpriteRenderer>();
        Color startColor = sr != null ? sr.color : Color.white;

        float duration = 0.45f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);

            // Float upward
            target.transform.position = Vector3.Lerp(startPos, endPos, t);

            // Pop up then shrink slightly
            if (t < 0.35f)
                target.transform.localScale = Vector3.Lerp(startScale, popScale, t / 0.35f);
            else
                target.transform.localScale = Vector3.Lerp(popScale, Vector3.zero, (t - 0.35f) / 0.65f);

            // Fade out
            if (sr != null)
            {
                Color c = startColor;
                c.a = Mathf.Lerp(1f, 0f, t);
                sr.color = c;
            }

            yield return null;
        }

        Destroy(target);
    }

    public void ClearAllCollectables()
    {
        foreach (var item in activeItems)
        {
            if (item.obj != null) Destroy(item.obj);
        }
        activeItems.Clear();
    }

    private void UpdateAllUI()
    {
        if (trophyText != null) trophyText.text = totalTrophies.ToString();
        if (coinText != null) coinText.text = totalCoins.ToString();
        if (potionText != null) potionText.text = totalPotions.ToString();
        if (gemText != null) gemText.text = totalGems.ToString();
        if (starText != null) starText.text = $"{starsThisLevel}/{starCount}";
    }

    private GameObject GetPrefab(CollectableType type)
    {
        return type switch
        {
            CollectableType.Heart => heartPrefab,
            CollectableType.Trophy => trophyPrefab,
            CollectableType.Coin => coinPrefab,
            CollectableType.Potion => potionPrefab,
            CollectableType.Gem => gemPrefab,
            CollectableType.Star => starPrefab,
            _ => null
        };
    }

    private void AddMultiple(List<CollectableType> list, CollectableType type, int count)
    {
        for (int i = 0; i < count; i++) list.Add(type);
    }

    private void ShuffleList<T>(List<T> list)
    {
        for (int i = 0; i < list.Count; i++)
        {
            int r = Random.Range(i, list.Count);
            (list[i], list[r]) = (list[r], list[i]);
        }
    }
}