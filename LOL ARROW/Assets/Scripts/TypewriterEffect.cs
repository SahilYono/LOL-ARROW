using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class TypewriterEffect : MonoBehaviour
{
    [Header("Text")]
    [TextArea(3, 10)]
    [SerializeField] private string message = "Write your text here...";

    [Header("Target (leave empty = auto-find)")]
    [SerializeField] private Text legacyTarget;
    [SerializeField] private TMP_Text tmpTarget;

    [Header("Timing")]
    [Tooltip("Seconds to wait before typing starts.")]
    [SerializeField] private float startDelay = 0f;
    [Tooltip("Seconds between each character.")]
    [SerializeField] private float timePerCharacter = 0.05f;
    [Tooltip("Extra pause after . , ! ? : ;")]
    [SerializeField] private bool pauseOnPunctuation = true;
    [SerializeField] private float punctuationPause = 0.25f;
    [Tooltip("Keep typing while the game is paused (Time.timeScale = 0).")]
    [SerializeField] private bool useUnscaledTime = true;

    [Header("Behaviour")]
    [SerializeField] private bool playOnEnable = true;
    [SerializeField] private bool loop = false;
    [SerializeField] private float loopDelay = 1.5f;
    [Tooltip("Click / tap / press Space to finish the text instantly.")]
    [SerializeField] private bool skipOnInput = false;

    [Header("Sound (optional)")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip typeSound;
    [Tooltip("Play the sound every N characters.")]
    [SerializeField] private int soundEveryNChars = 2;

    [Header("Events")]
    public UnityEvent onStarted;
    public UnityEvent onCompleted;

    public bool IsTyping { get; private set; }

    private Coroutine routine;


    private void Awake()
    {
        if (legacyTarget == null && tmpTarget == null)
        {
            tmpTarget = GetComponentInChildren<TMP_Text>(true);
            if (tmpTarget == null)
                legacyTarget = GetComponentInChildren<Text>(true);
        }

        if (legacyTarget == null && tmpTarget == null)
            Debug.LogWarning("TypewriterEffect: no Text or TMP_Text found. Assign a target.", this);
    }

    private void OnEnable()
    {
        if (playOnEnable) Play();
    }

    private void OnDisable()
    {
        Stop();
    }

    private void Update()
    {
        if (!skipOnInput || !IsTyping) return;

        if (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space) || Input.touchCount > 0)
            Skip();
    }


    public void Play() => Play(message);

    public void Play(string newMessage)
    {
        Stop();
        message = newMessage;
        routine = StartCoroutine(TypeRoutine());
    }

    public void Stop()
    {
        if (routine != null) StopCoroutine(routine);
        routine = null;
        IsTyping = false;
    }

    public void Skip()
    {
        if (!IsTyping) return;
        Stop();
        ShowAll();
        onCompleted?.Invoke();
    }

    public void Clear()
    {
        Stop();
        SetText("");
    }

    // ------------------------------------------------------------- internals

    private IEnumerator TypeRoutine()
    {
        do
        {
            IsTyping = true;
            SetText("");
            onStarted?.Invoke();

            if (startDelay > 0f) yield return Wait(startDelay);

            if (tmpTarget != null)
                yield return TypeTMP();
            else if (legacyTarget != null)
                yield return TypeLegacy();

            IsTyping = false;
            onCompleted?.Invoke();

            if (loop) yield return Wait(loopDelay);

        } while (loop);

        routine = null;
    }

    private IEnumerator TypeTMP()
    {
        tmpTarget.text = message;
        tmpTarget.maxVisibleCharacters = 0;
        tmpTarget.ForceMeshUpdate();

        int total = tmpTarget.textInfo.characterCount;
        TMP_TextInfo info = tmpTarget.textInfo;

        for (int i = 1; i <= total; i++)
        {
            tmpTarget.maxVisibleCharacters = i;
            char c = info.characterInfo[i - 1].character;
            PlaySound(i);
            yield return Wait(DelayFor(c));
        }

        tmpTarget.maxVisibleCharacters = int.MaxValue;
    }

    private IEnumerator TypeLegacy()
    {
        StringBuilder sb = new StringBuilder();
        Stack<string> openTags = new Stack<string>();
        int visibleCount = 0;
        int i = 0;

        while (i < message.Length)
        {
            char c = message[i];

            if (c == '<' && legacyTarget.supportRichText)
            {
                int end = message.IndexOf('>', i);
                if (end > i)
                {
                    string tag = message.Substring(i, end - i + 1);
                    sb.Append(tag);
                    TrackTag(tag, openTags);
                    i = end + 1;
                    continue;
                }
            }

            sb.Append(c);
            i++;
            visibleCount++;

            legacyTarget.text = sb.ToString() + ClosingTags(openTags);
            PlaySound(visibleCount);
            yield return Wait(DelayFor(c));
        }

        legacyTarget.text = message;
    }

    private static void TrackTag(string tag, Stack<string> openTags)
    {
        if (tag.StartsWith("</"))
        {
            if (openTags.Count > 0) openTags.Pop();
            return;
        }

        string name = tag.Trim('<', '>');
        int cut = name.IndexOfAny(new[] { '=', ' ' });
        if (cut > 0) name = name.Substring(0, cut);
        openTags.Push(name);
    }

    private static string ClosingTags(Stack<string> openTags)
    {
        StringBuilder sb = new StringBuilder();
        foreach (string t in openTags) sb.Append("</").Append(t).Append('>');
        return sb.ToString();
    }

    private float DelayFor(char c)
    {
        if (pauseOnPunctuation && (c == '.' || c == ',' || c == '!' || c == '?' || c == ':' || c == ';'))
            return timePerCharacter + punctuationPause;
        return timePerCharacter;
    }

    private object Wait(float seconds)
    {
        if (seconds <= 0f) return null;
        return useUnscaledTime ? (object)new WaitForSecondsRealtime(seconds) : new WaitForSeconds(seconds);
    }

    private void PlaySound(int charIndex)
    {
        if (audioSource == null || typeSound == null) return;
        if (soundEveryNChars < 1) soundEveryNChars = 1;
        if (charIndex % soundEveryNChars == 0) audioSource.PlayOneShot(typeSound);
    }

    private void ShowAll()
    {
        if (tmpTarget != null)
        {
            tmpTarget.text = message;
            tmpTarget.maxVisibleCharacters = int.MaxValue;
        }
        else if (legacyTarget != null)
        {
            legacyTarget.text = message;
        }
    }

    private void SetText(string value)
    {
        if (tmpTarget != null)
        {
            tmpTarget.text = value;
            tmpTarget.maxVisibleCharacters = int.MaxValue;
        }
        else if (legacyTarget != null)
        {
            legacyTarget.text = value;
        }
    }
}