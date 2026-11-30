using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class FPSCounter : MonoBehaviour
{
    [Header("Assign ONE of these")]
    [SerializeField] private Text legacyText;
    [SerializeField] private TMP_Text tmpText;

    [Header("Settings")]
    [SerializeField] private float updateInterval = 0.5f;
    [SerializeField] private string format = "FPS: {0}";

    private float accumulatedTime;
    private int frameCount;

    private void Update()
    {

        accumulatedTime += Time.unscaledDeltaTime;
        frameCount++;

        if (accumulatedTime >= updateInterval)
        {
            int fps = Mathf.RoundToInt(frameCount / accumulatedTime);
            string result = string.Format(format, fps);

            if (legacyText != null) legacyText.text = result;
            if (tmpText != null) tmpText.text = result;

            accumulatedTime = 0f;
            frameCount = 0;
        }
    }
}