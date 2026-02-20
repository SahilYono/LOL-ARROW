using UnityEngine;
using UnityEngine.SceneManagement;

public class MenuManager : MonoBehaviour
{
    private AdManager adManager;

    
    void Start()
    {
        adManager = FindObjectOfType<AdManager>();
    }

    // Button: Play Game (Start Level 1
    public void PlayGame()
    {
        SceneManager.LoadScene("GameScene");
    }

    // Button: Quit Game (for desktop)
    public void QuitGame()
    {
        Application.Quit();
    }
}