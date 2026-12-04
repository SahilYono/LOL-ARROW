using System.Collections.Generic;
using Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class GameManager : MonoBehaviour
{
    [Header("References")]
    public LevelGenerator levelGenerator;
    public CollectableManager collectableManager;

    [Header("Game Settings")]
    public int maxLives = 3;
    private int currentLives;
    private int currentLevel = 1;

    [Header("UI References")]
    public GameObject winScreen;
    public GameObject gameOverScreen;
    public List<Image> heartIcons;
    public TextMeshProUGUI levelText;

    private readonly List<Arrow> activeArrows = new List<Arrow>();
    public bool IsGameplayActive { get; private set; } = true;

    private const string LEVEL_KEY = "ArrowOut_CurrentLevel";

    private void Start()
    {
        currentLevel = PlayerPrefs.GetInt(LEVEL_KEY, 1);
        StartLevel();
    }

    public void StartLevel()
    {
        IsGameplayActive = true;
        currentLives = maxLives;
        activeArrows.Clear();

        UpdateLivesUI();
        UpdateLevelUI();

        if (winScreen) winScreen.SetActive(false);
        if (gameOverScreen) gameOverScreen.SetActive(false);

        if (levelGenerator != null)
        {
            levelGenerator.GenerateSolvableLevel(currentLevel);
        }

        if (collectableManager != null)
        {
            collectableManager.SpawnCollectablesForLevel(activeArrows);
        }
    }

    public void RegisterArrow(Arrow arrow)
    {
        if (!activeArrows.Contains(arrow))
        {
            activeArrows.Add(arrow);
        }
    }

    public void OnWrongMove()
    {
        if (!IsGameplayActive) return;

        currentLives--;
        UpdateLivesUI();

        if (currentLives <= 0)
        {
            TriggerGameOver();
        }
    }

    public void AddLife(int amount = 1)
    {
        currentLives = Mathf.Min(currentLives + amount, maxLives);
        UpdateLivesUI();
    }

    public void OnArrowRemoved(Arrow arrow)
    {
        if (collectableManager != null)
        {
            collectableManager.CollectFromArrow(arrow);
        }

        activeArrows.Remove(arrow);

        if (activeArrows.Count == 0 && IsGameplayActive)
        {
            TriggerWin();
        }
    }

    private void UpdateLivesUI()
    {
        for (int i = 0; i < heartIcons.Count; i++)
        {
            if (heartIcons[i] == null) continue;
            heartIcons[i].color = i < currentLives ? Color.red : new Color(1f, 1f, 1f, 0.3f);
        }
    }

    private void UpdateLevelUI()
    {
        if (levelText != null)
        {
            levelText.text = $"Level {currentLevel}";
        }
    }

    private void TriggerWin()
    {
        IsGameplayActive = false;
        if (winScreen) winScreen.SetActive(true);
        AudioManager.Instance.PlayWinSound();
    }

    private void TriggerGameOver()
    {
        IsGameplayActive = false;
        if (gameOverScreen) gameOverScreen.SetActive(true);
        AudioManager.Instance.PlayLoseSound();
    }

    public void RestartLevel()
    {
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }
    public void MainmenuScene()
    {
        SceneManager.LoadScene("mainmenu");
    }

    public void LoadNextLevel()
    {
        currentLevel++;
        PlayerPrefs.SetInt(LEVEL_KEY, currentLevel);
        PlayerPrefs.Save();
        StartLevel();
    }
}