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

    [Header("Dynamic Color Thresholds")]
    [SerializeField] private int goodFpsThreshold = 50;
    [SerializeField] private int warningFpsThreshold = 30;

    [Header("Colors")]
    [SerializeField] private Color goodColor = Color.green;
    [SerializeField] private Color warningColor = Color.yellow;
    [SerializeField] private Color lowColor = Color.red;

    private float accumulatedTime;
    private int frameCount;
    private int lastDisplayedFps = -1;

    private void Awake()
    {
        if (legacyText == null) legacyText = GetComponent<Text>();
        if (tmpText == null) tmpText = GetComponent<TMP_Text>();
    }

    private void Update()
    {
        accumulatedTime += Time.unscaledDeltaTime;
        frameCount++;

        if (accumulatedTime >= updateInterval)
        {
            int fps = Mathf.RoundToInt(frameCount / accumulatedTime);

            if (fps != lastDisplayedFps)
            {
                lastDisplayedFps = fps;
                string result = string.Format(format, fps);
                Color targetColor = GetColorForFps(fps);

                if (legacyText != null)
                {
                    legacyText.text = result;
                    legacyText.color = targetColor;
                }

                if (tmpText != null)
                {
                    tmpText.text = result;
                    tmpText.color = targetColor;
                }
            }

            accumulatedTime = 0f;
            frameCount = 0;
        }
    }

    private Color GetColorForFps(int fps)
    {
        if (fps >= goodFpsThreshold)
        {
            return goodColor;
        }
        else if (fps >= warningFpsThreshold)
        {
            return warningColor;
        }
        else
        {
            return lowColor;
        }
    }
}