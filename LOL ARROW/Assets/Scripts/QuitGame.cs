using UnityEngine;

public class QuitGame : MonoBehaviour
{
    void Update()
    {
        // Quits the game when the Escape key is pressed
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            ExitApplication();
        }
    }

    // Public method you can also link to a UI Button's OnClick() event
    public void ExitApplication()
    {
        Debug.Log("Quitting application...");

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
    }
}
