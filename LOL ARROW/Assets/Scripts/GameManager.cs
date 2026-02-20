using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class GameManager : MonoBehaviour
{
    public int maxLives = 3;
    private int currentLives;

    public GameObject[] hearts;
    public GameObject winPanel;
    public GameObject losePanel;
    public GameObject homeConfirmPanel;

    private GridManager gridManager;
    private LevelManager levelManager;
    private AdManager adManager;

    private int totalArrows;
    private int clearedArrows;

    void Start()
    {
        gridManager = FindObjectOfType<GridManager>();
        levelManager = FindObjectOfType<LevelManager>();
        adManager = FindObjectOfType<AdManager>();

        currentLives = maxLives;
        UpdateLivesUI();

        winPanel.SetActive(false);
        losePanel.SetActive(false);
        homeConfirmPanel.SetActive(false);

        StartLevel();
    }

    void StartLevel()
    {
        currentLives = maxLives;
        clearedArrows = 0;
        UpdateLivesUI();

        // Load level
        levelManager.LoadCurrentLevel();

        // Wait a frame for arrows to register, then count them
        Invoke("CountArrows", 0.1f);
    }

    void CountArrows()
    {
        totalArrows = gridManager.GetArrowCount();
        Debug.Log($"Level started with {totalArrows} arrows");
    }

    public void ArrowCleared()
    {
        clearedArrows++;
        Debug.Log($"Arrow cleared! {clearedArrows}/{totalArrows}");

        // Check win condition
        if (clearedArrows >= totalArrows)
        {
            Debug.Log("All arrows cleared - YOU WIN!");
            Invoke("ShowWinScreen", 0.5f);
        }
    }

    public void LoseLife()
    {
        currentLives--;
        UpdateLivesUI();
        Debug.Log($"Lost life! Remaining: {currentLives}");

        if (currentLives <= 0)
        {
            Debug.Log("No lives left - GAME OVER");
            Invoke("ShowLoseScreen", 0.5f);
        }
    }

    void UpdateLivesUI()
    {
        for (int i = 0; i < hearts.Length; i++)
        {
            hearts[i].SetActive(i < currentLives);
        }
    }

    void ShowWinScreen()
    {
        
        if (adManager != null) adManager.ShowRewardedAd();
        winPanel.SetActive(true);
    }

    void ShowLoseScreen()
    {
        
        if (adManager != null) adManager.ShowRewardedAd();
        losePanel.SetActive(true);
    }

    public void NextLevel()
    {
        winPanel.SetActive(false);
        levelManager.NextLevel();
        gridManager.ClearAllArrows();
        StartLevel();
    }

    public void RetryLevel()
    {
        losePanel.SetActive(false);
        gridManager.ClearAllArrows();
        StartLevel();
    }

    public void ShowHomeConfirmPanel()
    {
        homeConfirmPanel.SetActive(true);
    }

    public void ConfirmGoHome()
    {
        SceneManager.LoadScene("MainMenu");
    }

    public void CancelGoHome()
    {
        homeConfirmPanel.SetActive(false);
    }
}
