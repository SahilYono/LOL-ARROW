using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

[RequireComponent(typeof(TextMeshProUGUI))]
public class CreditsScroller : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    [Header("Scrolling Settings")]
    [SerializeField] private float scrollSpeed = 40f;
    [SerializeField] private float startPositionY = -1000f;

    [Header("Reset Settings")]
    [SerializeField] private float resetTime = 30f;

    [Header("Delay Settings")]
    [SerializeField] private float startDelay = 3f;

    private RectTransform rectTransform;
    private TextMeshProUGUI textMeshPro;

    private bool isPaused = false;
    private float delayTimer = 0f;
    private float resetTimer = 0f;

    private void Awake()
    {
        rectTransform = GetComponent<RectTransform>();
        textMeshPro = GetComponent<TextMeshProUGUI>();
    }

    private void OnEnable()
    {
        delayTimer = 0f;
        resetTimer = 0f;
        isPaused = false;

        ResetPosition();
    }

    private void Update()
    {
        if (isPaused)
            return;

        if (delayTimer < startDelay)
        {
            delayTimer += Time.deltaTime;
            return;
        }

        resetTimer += Time.deltaTime;

        if (resetTimer >= resetTime)
        {
            ResetPosition();
            resetTimer = 0f;
            delayTimer = 0f;
            return;
        }

        Vector2 pos = rectTransform.anchoredPosition;
        pos.y += scrollSpeed * Time.deltaTime;
        rectTransform.anchoredPosition = pos;
    }

    private void ResetPosition()
    {
        Vector2 pos = rectTransform.anchoredPosition;
        pos.y = startPositionY;
        rectTransform.anchoredPosition = pos;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        isPaused = true;

        CheckForLinkClick(eventData);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        isPaused = false;
    }

    private void CheckForLinkClick(PointerEventData eventData)
    {
        int linkIndex = TMP_TextUtilities.FindIntersectingLink(
            textMeshPro,
            eventData.position,
            eventData.pressEventCamera
        );

        if (linkIndex != -1)
        {
            TMP_LinkInfo linkInfo = textMeshPro.textInfo.linkInfo[linkIndex];
            string url = linkInfo.GetLinkID();

            Application.OpenURL(url);
        }
    }
    public void OpenURL(string url)
    {
        if (!string.IsNullOrEmpty(url))
        {
            Application.OpenURL(url);
            Debug.Log("Opening URL: " + url);
        }
        else
        {
            Debug.LogWarning("URL is NULL!");
        }
    }
}