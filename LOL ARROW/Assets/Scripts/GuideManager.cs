using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public enum GuideTarget
{
    UI,
    SceneObject,
    NamedObject,
    TaggedObject,
    WorldPosition
}

public enum GuideComplete
{
    TargetClicked,
    AnyTap,
    Delay,
    Manual,
    SwipeDirection,
    HoldTarget
}

public enum GuideScope
{
    Any,
    IntroOnly,
    AfterIntro,
    BeforeIntro
}

public enum GuideHandAnimation
{
    None,
    TapBounce,
    Pulse,
    FloatVertical,
    SwipeBetweenTargets,
    CircularOrbit
}

public enum GuideSwipeDirection
{
    Any,
    Up,
    Down,
    Left,
    Right
}

public enum GuideMessageAnchor
{
    Fixed,
    AboveTarget,
    BelowTarget,
    LeftOfTarget,
    RightOfTarget,
    AutoClamp
}

public enum GuideState
{
    Idle,
    WaitingToStart,
    Running,
    TransitionDelay,
    Paused,
    Completed
}

[Serializable]
public class GuideStep
{
    public int requiredLevel = 0;
    public string stepId;
    public string name;
    public GuideTarget targetType = GuideTarget.UI;
    public RectTransform uiTarget;
    public Transform sceneTarget;
    public string targetObjectName;
    public string targetTag;
    public Vector3 worldPosition;
    public Vector2 handOffset;
    public Vector2 secondaryHandOffset;
    public RectTransform swipeEndUiTarget;
    public Transform swipeEndSceneTarget;
    [TextArea] public string message;
    public GuideMessageAnchor messageAnchor = GuideMessageAnchor.Fixed;
    public Vector2 messageOffset = new Vector2(0f, 120f);
    public bool useTypewriter = false;
    public float typewriterSpeed = 45f;
    public bool lockOtherButtons = true;
    public bool blockWorldTapsDuringUI = false;
    public bool showBlackScreen = true;
    public bool highlightTarget = true;
    public bool showFocusFrame = false;
    public Vector2 focusFramePadding = new Vector2(20f, 20f);
    public GuideHandAnimation handAnimation = GuideHandAnimation.TapBounce;
    public float handAnimationSpeed = 3.5f;
    public float handAnimationAmplitude = 18f;
    public float handRotationZ = 0f;
    public GuideComplete completeOn = GuideComplete.TargetClicked;
    public GuideSwipeDirection requiredSwipeDirection = GuideSwipeDirection.Any;
    public float minSwipeDistance = 80f;
    public float holdDuration = 0.6f;
    public float delay = 2f;
    public float autoSkipTimeout = 0f;
    public Button[] nonClickableButtons;
    public AudioClip stepStartSfx;
    public AudioClip stepCompleteSfx;
    public UnityEvent onStart;
    public UnityEvent onComplete;
    public float delayBeforeNext = 0f;
    public float showDelay = 0f;
    public bool saveCheckpointOnComplete = false;
}

[Serializable]
public class GuideVisualSettings
{
    public float overlayFadeDuration = 0.2f;
    public float targetOverlayAlpha = 0.65f;
    public float handFollowSmoothSpeed = 18f;
    public float focusFramePulseSpeed = 4f;
    public float focusFramePulseScale = 0.06f;
    public float messageFadeDuration = 0.18f;
    public Vector2 screenClampPadding = new Vector2(40f, 40f);
    public float worldFallbackRectSize = 90f;
    public int highlightOrderOffset = 10;
    public int handOrderOffset = 20;
    public int spriteHandSortingOrder = 100;
}

public class GuideManager : MonoBehaviour
{
    [Header("Identity & Scope")]
    [SerializeField] private string guideId = "Gameplay";
    [SerializeField] private int onlyOnLevel = 0;
    [SerializeField] private string currentLevelPrefsKey = "ArrowOut_CurrentLevel";
    [SerializeField] private float startDelay = 1.5f;
    [SerializeField] private bool autoStartOnEnable = false;
    [SerializeField] private bool allowResumeFromCheckpoint = false;
    [SerializeField] private GuideScope scope = GuideScope.Any;

    [Header("Core References")]
    [SerializeField] private Canvas canvas;
    [SerializeField] private TMP_Text message;
    [SerializeField] private RectTransform messageContainer;
    [SerializeField] private CanvasGroup messageCanvasGroup;
    [SerializeField] private GameObject blackScreen;
    [SerializeField] private CanvasGroup blackScreenCanvasGroup;
    [SerializeField] private RectTransform focusFrame;
    [SerializeField] private ScrollRect scrollView;
    [SerializeField] private AudioSource sfxSource;

    [Header("Hands")]
    [SerializeField] private RectTransform hand;
    [SerializeField] private Transform spriteHand;

    [Header("Buttons & Steps")]
    [SerializeField] private Button[] blockedButtons;
    [SerializeField] private Button skipGuideButton;
    [SerializeField] private List<GuideStep> steps = new List<GuideStep>();

    [Header("Visual Tuning")]
    [SerializeField] private GuideVisualSettings visualSettings = new GuideVisualSettings();

    [Header("Events")]
    public UnityEvent onStarted;
    public UnityEvent onStepChanged;
    public UnityEvent onPaused;
    public UnityEvent onResumed;
    public UnityEvent onSkipped;
    public UnityEvent onFinished;

    private const string GUIDE_DONE_PREFIX = "GuideDone_";
    private const string GUIDE_CHECKPOINT_PREFIX = "GuideCheckpoint_";
    private const string INTRO_ACTIVE_KEY = "Guide_IntroActive";
    private const string INTRO_DONE_KEY = "Guide_IntroDone";
    private const string AFTER_INTRO_ENDED_KEY = "AfterIntroGuideEnded";

    public static GuideManager Active { get; private set; }
    public GuideState CurrentState { get; private set; } = GuideState.Idle;
    public int CurrentStepIndex => index;
    public int TotalSteps => steps != null ? steps.Count : 0;
    public bool IsRunning => CurrentState == GuideState.Running || CurrentState == GuideState.TransitionDelay;
    public bool IsPaused => CurrentState == GuideState.Paused;
    public string GuideId => guideId;

    private string DoneKey => GUIDE_DONE_PREFIX + guideId;
    private string CheckpointKey => GUIDE_CHECKPOINT_PREFIX + guideId;

    private int index = -1;
    private float stepStartUnscaled;
    private float pauseStartUnscaled;
    private float accumulatedPauseDuration;
    private Camera cam;

    private Canvas highlightedCanvas;
    private GraphicRaycaster addedRaycaster;
    private bool addedHighlightCanvas;
    private bool prevOverride;
    private int prevOrder;

    private readonly Dictionary<Button, bool> savedButtonStates = new Dictionary<Button, bool>();
    private readonly Dictionary<string, Transform> cachedNamedTargets = new Dictionary<string, Transform>();
    private readonly List<int> completedStepHistory = new List<int>();

    private bool savedScrollVertical;
    private bool savedScrollHorizontal;
    private bool hasSavedScrollState;

    private Coroutine startRoutine;
    private Coroutine transitionRoutine;
    private Coroutine overlayFadeRoutine;
    private Coroutine messageFadeRoutine;
    private Coroutine typewriterRoutine;

    private Vector3 handBaseScale = Vector3.one;
    private Vector3 spriteHandBaseScale = Vector3.one;
    private Vector3 focusFrameBaseScale = Vector3.one;
    private Vector2 smoothedScreenPos;
    private bool hasSmoothedPos;

    private bool isPointerDown;
    private bool isHoldingTarget;
    private float holdElapsed;
    private Vector2 pointerDownScreenPos;

    private Func<int> customLevelProvider;
    private Func<GuideStep, RectTransform> customUiResolver;
    private Func<GuideStep, Transform> customWorldResolver;

    private void Awake()
    {
        CacheInitialScales();
        EnsureCanvasReference();
        BindSkipButton();
    }

    private void Start()
    {
        if (!autoStartOnEnable)
        {
            TryInitializeGuide();
        }
    }

    private void OnEnable()
    {
        if (autoStartOnEnable && CurrentState == GuideState.Idle)
        {
            TryInitializeGuide();
        }
    }

    private void OnDisable()
    {
        if (CurrentState == GuideState.WaitingToStart || CurrentState == GuideState.Running || CurrentState == GuideState.TransitionDelay)
        {
            StopAllInternalCoroutines();
            Unhighlight();
            UnlockButtons();
            RestoreScrollState();
        }
    }

    private void OnDestroy()
    {
        UnbindSkipButton();
        StopAllInternalCoroutines();
        Unhighlight();
        UnlockButtons();
        RestoreScrollState();

        if (Active == this)
        {
            Active = null;
        }
    }

    private void CacheInitialScales()
    {
        if (hand != null)
        {
            handBaseScale = hand.localScale;
        }

        if (spriteHand != null)
        {
            spriteHandBaseScale = spriteHand.localScale;
        }

        if (focusFrame != null)
        {
            focusFrameBaseScale = focusFrame.localScale;
        }
    }

    private void EnsureCanvasReference()
    {
        if (canvas == null)
        {
            canvas = GetComponentInParent<Canvas>();
        }

        if (canvas == null)
        {
            canvas = FindFirstObjectByType<Canvas>();
        }
    }

    private void BindSkipButton()
    {
        if (skipGuideButton != null)
        {
            skipGuideButton.onClick.AddListener(SkipGuide);
        }
    }

    private void UnbindSkipButton()
    {
        if (skipGuideButton != null)
        {
            skipGuideButton.onClick.RemoveListener(SkipGuide);
        }
    }

    public void SetCustomLevelProvider(Func<int> provider)
    {
        customLevelProvider = provider;
    }

    public void SetCustomUiResolver(Func<GuideStep, RectTransform> resolver)
    {
        customUiResolver = resolver;
    }

    public void SetCustomWorldResolver(Func<GuideStep, Transform> resolver)
    {
        customWorldResolver = resolver;
    }

    public void TryInitializeGuide()
    {
        if (!ShouldRunGuide())
        {
            DisableGuideSilently();
            return;
        }

        PrepareCameraAndSorting();
        Active = this;
        CurrentState = GuideState.WaitingToStart;
        ShowAllVisuals(false);
        SetBlackScreenImmediate(false);

        int startIndex = 0;
        if (allowResumeFromCheckpoint)
        {
            int savedStep = PlayerPrefs.GetInt(CheckpointKey, 0);
            if (savedStep >= 0 && savedStep < steps.Count)
            {
                startIndex = savedStep;
            }
        }

        startRoutine = StartCoroutine(StartAfterRealtimeDelay(startIndex, startDelay));
    }

    public void ForceStart(int startStepIndex = 0)
    {
        if (steps == null || steps.Count == 0)
        {
            return;
        }

        StopAllInternalCoroutines();
        PrepareCameraAndSorting();
        enabled = true;
        Active = this;
        CurrentState = GuideState.WaitingToStart;
        ShowAllVisuals(false);

        int clamped = Mathf.Clamp(startStepIndex, 0, steps.Count - 1);
        Begin(clamped);
        onStarted?.Invoke();
    }

    private bool ShouldRunGuide()
    {
        if (steps == null || steps.Count == 0)
        {
            return false;
        }

        if (scope == GuideScope.AfterIntro && PlayerPrefs.GetInt(AFTER_INTRO_ENDED_KEY, 0) == 1)
        {
            MarkCompletedWithoutCallback();
            return false;
        }

        if (PlayerPrefs.GetInt(DoneKey, 0) == 1)
        {
            return false;
        }

        if (IsWrongScope())
        {
            return false;
        }

        if (onlyOnLevel > 0 && GetCurrentLevelNumber() != onlyOnLevel)
        {
            return false;
        }

        return true;
    }

    private bool IsWrongScope()
    {
        bool introActive = IsIntroActive();
        bool introDone = IsIntroDone();

        switch (scope)
        {
            case GuideScope.IntroOnly:
                return !introActive;
            case GuideScope.AfterIntro:
                return !introDone;
            case GuideScope.BeforeIntro:
                return introDone;
            default:
                return false;
        }
    }

    private int GetCurrentLevelNumber()
    {
        if (customLevelProvider != null)
        {
            return customLevelProvider.Invoke();
        }

        return PlayerPrefs.GetInt(currentLevelPrefsKey, 1);
    }

    private void DisableGuideSilently()
    {
        ShowAllVisuals(false);
        SetBlackScreenImmediate(false);
        CurrentState = GuideState.Completed;
        enabled = false;
    }

    private void PrepareCameraAndSorting()
    {
        EnsureCanvasReference();
        cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();

        if (hand != null)
        {
            PutOnTop(hand, visualSettings.handOrderOffset);
        }

        if (spriteHand != null)
        {
            SpriteRenderer sr = spriteHand.GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                sr.sortingOrder = visualSettings.spriteHandSortingOrder;
            }
        }

        if (focusFrame != null)
        {
            PutOnTop(focusFrame, visualSettings.highlightOrderOffset + 5);
        }

        if (messageContainer != null)
        {
            PutOnTop(messageContainer, visualSettings.handOrderOffset + 2);
        }
        else if (message != null)
        {
            PutOnTop(message, visualSettings.handOrderOffset + 2);
        }

        if (skipGuideButton != null)
        {
            PutOnTop(skipGuideButton, visualSettings.handOrderOffset + 5);
        }
    }

    private IEnumerator StartAfterRealtimeDelay(int startIndex, float delaySeconds)
    {
        if (delaySeconds > 0f)
        {
            yield return new WaitForSecondsRealtime(delaySeconds);
        }

        startRoutine = null;
        onStarted?.Invoke();
        Begin(startIndex);
    }

    private void Begin(int stepIndex)
    {
        if (stepIndex < 0 || stepIndex >= steps.Count)
        {
            Finish();
            return;
        }

        GuideStep step = steps[stepIndex];
        if (step.requiredLevel > 0 && GetCurrentLevelNumber() != step.requiredLevel)
        {
            GoTo(stepIndex + 1);
            return;
        }

        index = stepIndex;
        CurrentState = GuideState.Running;
        stepStartUnscaled = Time.unscaledTime;
        accumulatedPauseDuration = 0f;
        hasSmoothedPos = false;
        ResetPointerTracking();

        if (step.lockOtherButtons)
        {
            LockButtons(step);
        }

        ApplyMessageForStep(step);
        SetBlackScreenVisible(step.showBlackScreen);

        if (step.highlightTarget)
        {
            Highlight(step);
        }
        else
        {
            Unhighlight();
        }

        if (focusFrame != null)
        {
            focusFrame.gameObject.SetActive(false);
        }

        DisableScrollForGuide();
        PlayStepAudio(step.stepStartSfx);

        step.onStart?.Invoke();
        onStepChanged?.Invoke();
    }

    private void Update()
    {
        if (CurrentState != GuideState.Running || index < 0 || index >= steps.Count)
        {
            return;
        }

        GuideStep step = steps[index];
        float elapsed = GetStepElapsedTime();

        if (step.autoSkipTimeout > 0f && elapsed >= step.autoSkipTimeout)
        {
            Next();
            return;
        }

        bool hasTarget = TryGetScreenPos(step, out Vector2 rawScreenPos);
        bool isVisible = elapsed >= step.showDelay;
        bool useSprite = !IsUI(step) && spriteHand != null;

        UpdateHandVisibility(isVisible, hasTarget, useSprite);
        UpdateMessageVisibility(step, isVisible);
        UpdateFocusFrame(step, isVisible && hasTarget && step.showFocusFrame);

        if (hasTarget)
        {
            UpdateHandTransform(step, rawScreenPos, useSprite, elapsed);
            UpdateMessagePosition(step, rawScreenPos);
        }

        EvaluateStepCompletion(step, hasTarget, elapsed);
    }

    private float GetStepElapsedTime()
    {
        return Mathf.Max(0f, Time.unscaledTime - stepStartUnscaled - accumulatedPauseDuration);
    }

    private void UpdateHandVisibility(bool isVisible, bool hasTarget, bool useSprite)
    {
        if (hand != null)
        {
            bool shouldShowUiHand = isVisible && hasTarget && !useSprite;
            if (hand.gameObject.activeSelf != shouldShowUiHand)
            {
                hand.gameObject.SetActive(shouldShowUiHand);
            }
        }

        if (spriteHand != null)
        {
            bool shouldShowSpriteHand = isVisible && hasTarget && useSprite;
            if (spriteHand.gameObject.activeSelf != shouldShowSpriteHand)
            {
                spriteHand.gameObject.SetActive(shouldShowSpriteHand);
            }
        }
    }

    private void UpdateMessageVisibility(GuideStep step, bool isVisible)
    {
        bool hasText = !string.IsNullOrEmpty(step.message);
        bool show = isVisible && hasText;

        if (messageContainer != null)
        {
            if (messageContainer.gameObject.activeSelf != show)
            {
                messageContainer.gameObject.SetActive(show);
                if (show && messageCanvasGroup != null)
                {
                    FadeMessageAlpha(1f);
                }
            }
        }
        else if (message != null)
        {
            if (message.gameObject.activeSelf != show)
            {
                message.gameObject.SetActive(show);
            }
        }
    }

    private void UpdateHandTransform(GuideStep step, Vector2 targetScreenPos, bool useSprite, float elapsed)
    {
        Vector2 desiredScreen = targetScreenPos + step.handOffset;

        if (!hasSmoothedPos)
        {
            smoothedScreenPos = desiredScreen;
            hasSmoothedPos = true;
        }
        else
        {
            float lerpFactor = 1f - Mathf.Exp(-visualSettings.handFollowSmoothSpeed * Time.unscaledDeltaTime);
            smoothedScreenPos = Vector2.Lerp(smoothedScreenPos, desiredScreen, lerpFactor);
        }

        Vector2 animatedScreen = ApplyHandAnimationOffset(step, smoothedScreenPos, elapsed, out float scaleMultiplier);

        if (useSprite)
        {
            if (cam == null)
            {
                return;
            }

            Vector3 worldPos = cam.ScreenToWorldPoint(new Vector3(animatedScreen.x, animatedScreen.y, Mathf.Abs(cam.transform.position.z)));
            worldPos.z = 0f;
            spriteHand.position = worldPos;
            spriteHand.localScale = spriteHandBaseScale * scaleMultiplier;
            spriteHand.rotation = Quaternion.Euler(0f, 0f, step.handRotationZ);
        }
        else if (hand != null && canvas != null)
        {
            RectTransform canvasRect = canvas.transform as RectTransform;
            if (canvasRect != null)
            {
                RectTransformUtility.ScreenPointToWorldPointInRectangle(canvasRect, animatedScreen, canvas.worldCamera, out Vector3 worldPos);
                hand.position = worldPos;
                hand.localScale = handBaseScale * scaleMultiplier;
                hand.localRotation = Quaternion.Euler(0f, 0f, step.handRotationZ);
            }
        }
    }

    private Vector2 ApplyHandAnimationOffset(GuideStep step, Vector2 baseScreenPos, float elapsed, out float scaleMultiplier)
    {
        scaleMultiplier = 1f;
        float speed = step.handAnimationSpeed;
        float amp = step.handAnimationAmplitude;

        switch (step.handAnimation)
        {
            case GuideHandAnimation.TapBounce:
                {
                    float wave = Mathf.Abs(Mathf.Sin(elapsed * speed));
                    scaleMultiplier = Mathf.Lerp(0.88f, 1.06f, wave);
                    return baseScreenPos + new Vector2(0f, wave * amp);
                }

            case GuideHandAnimation.Pulse:
                {
                    float wave = (Mathf.Sin(elapsed * speed) + 1f) * 0.5f;
                    scaleMultiplier = Mathf.Lerp(0.85f, 1.15f, wave);
                    return baseScreenPos;
                }

            case GuideHandAnimation.FloatVertical:
                {
                    float offset = Mathf.Sin(elapsed * speed) * amp;
                    return baseScreenPos + new Vector2(0f, offset);
                }

            case GuideHandAnimation.CircularOrbit:
                {
                    float angle = elapsed * speed;
                    return baseScreenPos + new Vector2(Mathf.Cos(angle) * amp, Mathf.Sin(angle) * amp);
                }

            case GuideHandAnimation.SwipeBetweenTargets:
                {
                    if (TryGetSwipeEndScreenPos(step, out Vector2 endPos))
                    {
                        float t = Mathf.Repeat(elapsed * (speed * 0.25f), 1f);
                        float eased = t * t * (3f - 2f * t);
                        scaleMultiplier = Mathf.Lerp(0.92f, 1.04f, Mathf.Sin(t * Mathf.PI));
                        return Vector2.Lerp(baseScreenPos, endPos + step.secondaryHandOffset, eased);
                    }
                    return baseScreenPos;
                }

            default:
                return baseScreenPos;
        }
    }

    private void UpdateMessagePosition(GuideStep step, Vector2 targetScreenPos)
    {
        if (step.messageAnchor == GuideMessageAnchor.Fixed || canvas == null)
        {
            return;
        }

        RectTransform targetRect = messageContainer != null ? messageContainer : (message != null ? message.rectTransform : null);
        if (targetRect == null)
        {
            return;
        }

        Vector2 anchorOffset = step.messageOffset;

        switch (step.messageAnchor)
        {
            case GuideMessageAnchor.AboveTarget:
                anchorOffset = new Vector2(step.messageOffset.x, Mathf.Abs(step.messageOffset.y));
                break;
            case GuideMessageAnchor.BelowTarget:
                anchorOffset = new Vector2(step.messageOffset.x, -Mathf.Abs(step.messageOffset.y));
                break;
            case GuideMessageAnchor.LeftOfTarget:
                anchorOffset = new Vector2(-Mathf.Abs(step.messageOffset.x), step.messageOffset.y);
                break;
            case GuideMessageAnchor.RightOfTarget:
                anchorOffset = new Vector2(Mathf.Abs(step.messageOffset.x), step.messageOffset.y);
                break;
            case GuideMessageAnchor.AutoClamp:
                float verticalDir = targetScreenPos.y > Screen.height * 0.55f ? -1f : 1f;
                anchorOffset = new Vector2(step.messageOffset.x, Mathf.Abs(step.messageOffset.y) * verticalDir);
                break;
        }

        Vector2 desiredScreen = targetScreenPos + anchorOffset;
        desiredScreen.x = Mathf.Clamp(desiredScreen.x, visualSettings.screenClampPadding.x, Screen.width - visualSettings.screenClampPadding.x);
        desiredScreen.y = Mathf.Clamp(desiredScreen.y, visualSettings.screenClampPadding.y, Screen.height - visualSettings.screenClampPadding.y);

        RectTransform canvasRect = canvas.transform as RectTransform;
        if (canvasRect != null)
        {
            RectTransformUtility.ScreenPointToWorldPointInRectangle(canvasRect, desiredScreen, canvas.worldCamera, out Vector3 worldPos);
            targetRect.position = worldPos;
        }
    }

    private void UpdateFocusFrame(GuideStep step, bool shouldShow)
    {
        if (focusFrame == null || canvas == null)
        {
            return;
        }

        if (!shouldShow || !TryGetScreenRect(step, out Rect screenRect))
        {
            if (focusFrame.gameObject.activeSelf)
            {
                focusFrame.gameObject.SetActive(false);
            }
            return;
        }

        if (!focusFrame.gameObject.activeSelf)
        {
            focusFrame.gameObject.SetActive(true);
        }

        RectTransform canvasRect = canvas.transform as RectTransform;
        if (canvasRect == null)
        {
            return;
        }

        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenRect.min, canvas.worldCamera, out Vector2 localMin);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenRect.max, canvas.worldCamera, out Vector2 localMax);

        Vector2 size = (localMax - localMin) + step.focusFramePadding;
        Vector2 center = (localMin + localMax) * 0.5f;

        focusFrame.anchoredPosition = center;
        focusFrame.sizeDelta = new Vector2(Mathf.Abs(size.x), Mathf.Abs(size.y));

        float pulse = 1f + Mathf.Sin(Time.unscaledTime * visualSettings.focusFramePulseSpeed) * visualSettings.focusFramePulseScale;
        focusFrame.localScale = focusFrameBaseScale * pulse;
    }

    private void EvaluateStepCompletion(GuideStep step, bool hasTarget, float elapsed)
    {
        switch (step.completeOn)
        {
            case GuideComplete.Delay:
                if (elapsed >= step.delay)
                {
                    Next();
                }
                break;

            case GuideComplete.AnyTap:
                if (WasPointerPressedThisFrame(out _))
                {
                    Next();
                }
                break;

            case GuideComplete.TargetClicked:
                if (hasTarget && WasPointerPressedThisFrame(out Vector2 pressPos) && HitTarget(step, pressPos))
                {
                    Next();
                }
                break;

            case GuideComplete.SwipeDirection:
                EvaluateSwipeCompletion(step);
                break;

            case GuideComplete.HoldTarget:
                EvaluateHoldCompletion(step, hasTarget);
                break;
        }
    }

    private void EvaluateSwipeCompletion(GuideStep step)
    {
        if (WasPointerPressedThisFrame(out Vector2 startPos))
        {
            isPointerDown = true;
            pointerDownScreenPos = startPos;
        }

        if (isPointerDown && WasPointerReleasedThisFrame(out Vector2 endPos))
        {
            isPointerDown = false;
            Vector2 delta = endPos - pointerDownScreenPos;

            if (delta.magnitude >= step.minSwipeDistance && MatchesSwipeDirection(delta, step.requiredSwipeDirection))
            {
                Next();
            }
        }
    }

    private bool MatchesSwipeDirection(Vector2 delta, GuideSwipeDirection required)
    {
        if (required == GuideSwipeDirection.Any)
        {
            return true;
        }

        bool horizontal = Mathf.Abs(delta.x) >= Mathf.Abs(delta.y);

        switch (required)
        {
            case GuideSwipeDirection.Up:
                return !horizontal && delta.y > 0f;
            case GuideSwipeDirection.Down:
                return !horizontal && delta.y < 0f;
            case GuideSwipeDirection.Left:
                return horizontal && delta.x < 0f;
            case GuideSwipeDirection.Right:
                return horizontal && delta.x > 0f;
            default:
                return true;
        }
    }

    private void EvaluateHoldCompletion(GuideStep step, bool hasTarget)
    {
        if (!hasTarget)
        {
            isHoldingTarget = false;
            holdElapsed = 0f;
            return;
        }

        if (WasPointerPressedThisFrame(out Vector2 pressPos))
        {
            isHoldingTarget = HitTarget(step, pressPos);
            holdElapsed = 0f;
        }

        if (isHoldingTarget)
        {
            if (IsPointerHeld(out Vector2 currentPos) && HitTarget(step, currentPos))
            {
                holdElapsed += Time.unscaledDeltaTime;
                if (holdElapsed >= step.holdDuration)
                {
                    isHoldingTarget = false;
                    holdElapsed = 0f;
                    Next();
                }
            }
            else
            {
                isHoldingTarget = false;
                holdElapsed = 0f;
            }
        }
    }

    private void ResetPointerTracking()
    {
        isPointerDown = false;
        isHoldingTarget = false;
        holdElapsed = 0f;
        pointerDownScreenPos = Vector2.zero;
    }

    public void Next()
    {
        if (index < 0 || index >= steps.Count)
        {
            return;
        }

        GuideStep completedStep = steps[index];
        if (!completedStepHistory.Contains(index))
        {
            completedStepHistory.Add(index);
        }

        if (completedStep.saveCheckpointOnComplete)
        {
            PlayerPrefs.SetInt(CheckpointKey, index + 1);
            PlayerPrefs.Save();
        }

        StopTypewriter();
        Unhighlight();
        UnlockButtons();
        PlayStepAudio(completedStep.stepCompleteSfx);

        completedStep.onComplete?.Invoke();

        int nextIndex = index + 1;
        index = -1;
        ShowAllVisuals(false);

        if (completedStep.delayBeforeNext > 0f)
        {
            CurrentState = GuideState.TransitionDelay;
            transitionRoutine = StartCoroutine(NextAfterDelay(nextIndex, completedStep.delayBeforeNext));
        }
        else
        {
            GoTo(nextIndex);
        }
    }

    public void PreviousStep()
    {
        if (index <= 0)
        {
            return;
        }

        StopTransitionCoroutine();
        Unhighlight();
        UnlockButtons();
        Begin(index - 1);
    }

    public void JumpToStep(int targetIndex)
    {
        if (steps == null || targetIndex < 0 || targetIndex >= steps.Count)
        {
            return;
        }

        StopTransitionCoroutine();
        Unhighlight();
        UnlockButtons();
        Begin(targetIndex);
    }

    public void JumpToStepById(string id)
    {
        if (string.IsNullOrEmpty(id) || steps == null)
        {
            return;
        }

        for (int i = 0; i < steps.Count; i++)
        {
            if (string.Equals(steps[i].stepId, id, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(steps[i].name, id, StringComparison.OrdinalIgnoreCase))
            {
                JumpToStep(i);
                return;
            }
        }
    }

    public void PauseGuide()
    {
        if (CurrentState != GuideState.Running)
        {
            return;
        }

        CurrentState = GuideState.Paused;
        pauseStartUnscaled = Time.unscaledTime;
        ShowAllVisuals(false);
        SetBlackScreenImmediate(false);
        onPaused?.Invoke();
    }

    public void ResumeGuide()
    {
        if (CurrentState != GuideState.Paused)
        {
            return;
        }

        accumulatedPauseDuration += Time.unscaledTime - pauseStartUnscaled;
        CurrentState = GuideState.Running;

        if (index >= 0 && index < steps.Count)
        {
            SetBlackScreenVisible(steps[index].showBlackScreen);
        }

        onResumed?.Invoke();
    }

    public void SkipGuide()
    {
        if (CurrentState == GuideState.Completed)
        {
            return;
        }

        onSkipped?.Invoke();
        Finish();
    }

    private IEnumerator NextAfterDelay(int nextIndex, float seconds)
    {
        yield return new WaitForSecondsRealtime(seconds);
        transitionRoutine = null;
        GoTo(nextIndex);
    }

    private void GoTo(int nextIndex)
    {
        if (nextIndex >= steps.Count)
        {
            Finish();
        }
        else
        {
            Begin(nextIndex);
        }
    }

    public void Finish()
    {
        StopAllInternalCoroutines();
        RestoreScrollState();

        index = -1;
        CurrentState = GuideState.Completed;

        PlayerPrefs.SetInt(DoneKey, 1);
        PlayerPrefs.DeleteKey(CheckpointKey);
        PlayerPrefs.Save();

        ShowAllVisuals(false);
        SetBlackScreenImmediate(false);
        Unhighlight();
        UnlockButtons();

        onFinished?.Invoke();
        enabled = false;

        if (Active == this)
        {
            Active = null;
        }
    }

    private void ApplyMessageForStep(GuideStep step)
    {
        StopTypewriter();

        if (message == null)
        {
            return;
        }

        if (string.IsNullOrEmpty(step.message))
        {
            message.text = string.Empty;
            return;
        }

        if (step.useTypewriter && step.typewriterSpeed > 0f)
        {
            message.text = string.Empty;
            typewriterRoutine = StartCoroutine(TypewriterRoutine(step.message, step.typewriterSpeed, step.showDelay));
        }
        else
        {
            message.text = step.message;
        }
    }

    private IEnumerator TypewriterRoutine(string fullText, float charsPerSecond, float initialDelay)
    {
        if (initialDelay > 0f)
        {
            yield return new WaitForSecondsRealtime(initialDelay);
        }

        float charDelay = 1f / Mathf.Max(1f, charsPerSecond);
        int totalChars = fullText.Length;

        for (int i = 1; i <= totalChars; i++)
        {
            if (message != null)
            {
                message.text = fullText.Substring(0, i);
            }
            yield return new WaitForSecondsRealtime(charDelay);
        }

        typewriterRoutine = null;
    }

    private void StopTypewriter()
    {
        if (typewriterRoutine != null)
        {
            StopCoroutine(typewriterRoutine);
            typewriterRoutine = null;
        }
    }

    private void SetBlackScreenVisible(bool visible)
    {
        if (blackScreen == null)
        {
            return;
        }

        if (blackScreenCanvasGroup == null || visualSettings.overlayFadeDuration <= 0f)
        {
            blackScreen.SetActive(visible);
            return;
        }

        if (overlayFadeRoutine != null)
        {
            StopCoroutine(overlayFadeRoutine);
        }

        overlayFadeRoutine = StartCoroutine(FadeBlackScreenRoutine(visible));
    }

    private void SetBlackScreenImmediate(bool visible)
    {
        if (overlayFadeRoutine != null)
        {
            StopCoroutine(overlayFadeRoutine);
            overlayFadeRoutine = null;
        }

        if (blackScreen != null)
        {
            blackScreen.SetActive(visible);
        }

        if (blackScreenCanvasGroup != null)
        {
            blackScreenCanvasGroup.alpha = visible ? visualSettings.targetOverlayAlpha : 0f;
        }
    }

    private IEnumerator FadeBlackScreenRoutine(bool visible)
    {
        if (visible && !blackScreen.activeSelf)
        {
            blackScreen.SetActive(true);
            blackScreenCanvasGroup.alpha = 0f;
        }

        float startAlpha = blackScreenCanvasGroup.alpha;
        float endAlpha = visible ? visualSettings.targetOverlayAlpha : 0f;
        float elapsed = 0f;

        while (elapsed < visualSettings.overlayFadeDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / visualSettings.overlayFadeDuration);
            blackScreenCanvasGroup.alpha = Mathf.Lerp(startAlpha, endAlpha, t);
            yield return null;
        }

        blackScreenCanvasGroup.alpha = endAlpha;

        if (!visible)
        {
            blackScreen.SetActive(false);
        }

        overlayFadeRoutine = null;
    }

    private void FadeMessageAlpha(float targetAlpha)
    {
        if (messageCanvasGroup == null || visualSettings.messageFadeDuration <= 0f)
        {
            return;
        }

        if (messageFadeRoutine != null)
        {
            StopCoroutine(messageFadeRoutine);
        }

        messageFadeRoutine = StartCoroutine(FadeCanvasGroupRoutine(messageCanvasGroup, targetAlpha, visualSettings.messageFadeDuration));
    }

    private IEnumerator FadeCanvasGroupRoutine(CanvasGroup group, float targetAlpha, float duration)
    {
        float startAlpha = group.alpha;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            group.alpha = Mathf.Lerp(startAlpha, targetAlpha, Mathf.Clamp01(elapsed / duration));
            yield return null;
        }

        group.alpha = targetAlpha;
    }

    private void PlayStepAudio(AudioClip clip)
    {
        if (clip != null && sfxSource != null)
        {
            sfxSource.PlayOneShot(clip);
        }
    }

    private void LockButtons(GuideStep step)
    {
        RectTransform uiTarget = ResolveUI(step);
        Button allowed = uiTarget != null ? uiTarget.GetComponentInParent<Button>() : null;

        LockButtonArray(step.nonClickableButtons, allowed);
        LockButtonArray(blockedButtons, allowed);
    }

    private void LockButtonArray(Button[] list, Button allowed)
    {
        if (list == null)
        {
            return;
        }

        for (int i = 0; i < list.Length; i++)
        {
            Button button = list[i];
            if (button == null || button == skipGuideButton)
            {
                continue;
            }

            if (!savedButtonStates.ContainsKey(button))
            {
                savedButtonStates[button] = button.interactable;
            }

            button.interactable = (button == allowed) && savedButtonStates[button];
        }
    }

    private void UnlockButtons()
    {
        foreach (KeyValuePair<Button, bool> kv in savedButtonStates)
        {
            if (kv.Key != null)
            {
                kv.Key.interactable = kv.Value;
            }
        }

        savedButtonStates.Clear();
    }

    private void DisableScrollForGuide()
    {
        if (scrollView == null)
        {
            return;
        }

        if (!hasSavedScrollState)
        {
            savedScrollVertical = scrollView.vertical;
            savedScrollHorizontal = scrollView.horizontal;
            hasSavedScrollState = true;
        }

        scrollView.vertical = false;
        scrollView.horizontal = false;
    }

    private void RestoreScrollState()
    {
        if (scrollView == null || !hasSavedScrollState)
        {
            return;
        }

        scrollView.vertical = savedScrollVertical;
        scrollView.horizontal = savedScrollHorizontal;
        hasSavedScrollState = false;
    }

    private bool IsUI(GuideStep step)
    {
        return step.targetType == GuideTarget.UI;
    }

    private RectTransform ResolveUI(GuideStep step)
    {
        if (customUiResolver != null)
        {
            RectTransform custom = customUiResolver.Invoke(step);
            if (custom != null)
            {
                return custom;
            }
        }

        if (step.targetType == GuideTarget.UI)
        {
            return step.uiTarget;
        }

        return null;
    }

    private Transform ResolveWorld(GuideStep step)
    {
        if (customWorldResolver != null)
        {
            Transform custom = customWorldResolver.Invoke(step);
            if (custom != null)
            {
                return custom;
            }
        }

        switch (step.targetType)
        {
            case GuideTarget.SceneObject:
                return step.sceneTarget;

            case GuideTarget.NamedObject:
                if (string.IsNullOrEmpty(step.targetObjectName))
                {
                    return null;
                }

                if (cachedNamedTargets.TryGetValue(step.targetObjectName, out Transform cached) && cached != null)
                {
                    return cached;
                }

                GameObject foundByName = GameObject.Find(step.targetObjectName);
                if (foundByName != null)
                {
                    cachedNamedTargets[step.targetObjectName] = foundByName.transform;
                    return foundByName.transform;
                }
                return null;

            case GuideTarget.TaggedObject:
                if (string.IsNullOrEmpty(step.targetTag))
                {
                    return null;
                }

                GameObject foundByTag = GameObject.FindGameObjectWithTag(step.targetTag);
                return foundByTag != null ? foundByTag.transform : null;

            default:
                return null;
        }
    }

    private bool TryGetScreenPos(GuideStep step, out Vector2 screen)
    {
        screen = default;

        if (IsUI(step))
        {
            RectTransform rect = ResolveUI(step);
            if (rect == null || !rect.gameObject.activeInHierarchy)
            {
                return false;
            }

            Camera uiCam = canvas != null ? canvas.worldCamera : null;
            screen = RectTransformUtility.WorldToScreenPoint(uiCam, rect.position);
            return true;
        }

        if (cam == null)
        {
            cam = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
            if (cam == null)
            {
                return false;
            }
        }

        if (step.targetType == GuideTarget.WorldPosition)
        {
            screen = cam.WorldToScreenPoint(step.worldPosition);
            return true;
        }

        Transform target = ResolveWorld(step);
        if (target == null || !target.gameObject.activeInHierarchy)
        {
            return false;
        }

        SpriteRenderer sr = target.GetComponentInChildren<SpriteRenderer>();
        Vector3 worldPos = sr != null ? sr.bounds.center : target.position;
        screen = cam.WorldToScreenPoint(worldPos);
        return true;
    }

    private bool TryGetSwipeEndScreenPos(GuideStep step, out Vector2 screen)
    {
        screen = default;

        if (step.swipeEndUiTarget != null && step.swipeEndUiTarget.gameObject.activeInHierarchy)
        {
            Camera uiCam = canvas != null ? canvas.worldCamera : null;
            screen = RectTransformUtility.WorldToScreenPoint(uiCam, step.swipeEndUiTarget.position);
            return true;
        }

        if (step.swipeEndSceneTarget != null && step.swipeEndSceneTarget.gameObject.activeInHierarchy && cam != null)
        {
            screen = cam.WorldToScreenPoint(step.swipeEndSceneTarget.position);
            return true;
        }

        return false;
    }

    private bool TryGetScreenRect(GuideStep step, out Rect rect)
    {
        rect = default;
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
        Vector2 max = new Vector2(float.MinValue, float.MinValue);

        void Encapsulate(Vector2 p)
        {
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
        }

        if (IsUI(step))
        {
            RectTransform uiRect = ResolveUI(step);
            if (uiRect == null)
            {
                return false;
            }

            Camera uiCam = canvas != null ? canvas.worldCamera : null;
            Vector3[] corners = new Vector3[4];
            uiRect.GetWorldCorners(corners);

            for (int i = 0; i < 4; i++)
            {
                Encapsulate(RectTransformUtility.WorldToScreenPoint(uiCam, corners[i]));
            }
        }
        else
        {
            if (cam == null)
            {
                return false;
            }

            if (step.targetType == GuideTarget.WorldPosition)
            {
                Vector2 center = cam.WorldToScreenPoint(step.worldPosition);
                float half = visualSettings.worldFallbackRectSize * 0.5f;
                rect = Rect.MinMaxRect(center.x - half, center.y - half, center.x + half, center.y + half);
                return true;
            }

            Transform target = ResolveWorld(step);
            if (target == null)
            {
                return false;
            }

            Collider2D col = target.GetComponentInChildren<Collider2D>();
            Renderer rend = target.GetComponentInChildren<Renderer>();

            if (col != null || rend != null)
            {
                Bounds bounds = col != null ? col.bounds : rend.bounds;
                for (int x = -1; x <= 1; x += 2)
                {
                    for (int y = -1; y <= 1; y += 2)
                    {
                        Vector3 corner = bounds.center + new Vector3(bounds.extents.x * x, bounds.extents.y * y, 0f);
                        Encapsulate(cam.WorldToScreenPoint(corner));
                    }
                }
            }
            else
            {
                Vector2 center = cam.WorldToScreenPoint(target.position);
                float half = visualSettings.worldFallbackRectSize * 0.5f;
                rect = Rect.MinMaxRect(center.x - half, center.y - half, center.x + half, center.y + half);
                return true;
            }
        }

        rect = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        return true;
    }

    private bool HitTarget(GuideStep step, Vector2 screenPos)
    {
        if (IsUI(step))
        {
            RectTransform rect = ResolveUI(step);
            Camera uiCam = canvas != null ? canvas.worldCamera : null;
            return rect != null && RectTransformUtility.RectangleContainsScreenPoint(rect, screenPos, uiCam);
        }

        if (cam == null)
        {
            return false;
        }

        if (step.targetType == GuideTarget.WorldPosition)
        {
            Vector2 center = cam.WorldToScreenPoint(step.worldPosition);
            return Vector2.Distance(center, screenPos) <= visualSettings.worldFallbackRectSize * 0.5f;
        }

        Transform target = ResolveWorld(step);
        if (target == null)
        {
            return false;
        }

        RaycastHit2D hit = Physics2D.GetRayIntersection(cam.ScreenPointToRay(screenPos), Mathf.Infinity);
        if (hit.collider != null && (hit.collider.transform == target || hit.collider.transform.IsChildOf(target)))
        {
            return true;
        }

        return false;
    }

    public bool BlocksTap(Vector2 screenPos)
    {
        if (CurrentState != GuideState.Running || index < 0 || index >= steps.Count)
        {
            return false;
        }

        GuideStep step = steps[index];
        if (!step.lockOtherButtons)
        {
            return false;
        }

        if (IsUI(step))
        {
            return step.blockWorldTapsDuringUI;
        }

        return !HitTarget(step, screenPos);
    }

    private void Highlight(GuideStep step)
    {
        Unhighlight();

        if (canvas == null)
        {
            return;
        }

        RectTransform rect = ResolveUI(step);
        if (rect == null)
        {
            return;
        }

        Canvas targetCanvas = rect.GetComponent<Canvas>();
        addedHighlightCanvas = false;
        addedRaycaster = null;

        if (targetCanvas == null)
        {
            targetCanvas = rect.gameObject.AddComponent<Canvas>();
            addedHighlightCanvas = true;

            if (rect.GetComponent<GraphicRaycaster>() == null)
            {
                addedRaycaster = rect.gameObject.AddComponent<GraphicRaycaster>();
            }
        }

        prevOverride = targetCanvas.overrideSorting;
        prevOrder = targetCanvas.sortingOrder;
        targetCanvas.overrideSorting = true;
        targetCanvas.sortingOrder = canvas.sortingOrder + visualSettings.highlightOrderOffset;
        highlightedCanvas = targetCanvas;
    }

    private void Unhighlight()
    {
        if (highlightedCanvas == null)
        {
            return;
        }

        if (addedHighlightCanvas)
        {
            if (addedRaycaster != null)
            {
                Destroy(addedRaycaster);
                addedRaycaster = null;
            }

            Destroy(highlightedCanvas);
            addedHighlightCanvas = false;
        }
        else
        {
            highlightedCanvas.overrideSorting = prevOverride;
            highlightedCanvas.sortingOrder = prevOrder;
        }

        highlightedCanvas = null;
    }

    private void PutOnTop(Component component, int offset)
    {
        if (component == null || canvas == null)
        {
            return;
        }

        Canvas targetCanvas = component.GetComponent<Canvas>();
        if (targetCanvas == null)
        {
            targetCanvas = component.gameObject.AddComponent<Canvas>();
        }

        targetCanvas.overrideSorting = true;
        targetCanvas.sortingOrder = canvas.sortingOrder + offset;
    }

    private void ShowAllVisuals(bool visible)
    {
        if (hand != null)
        {
            hand.gameObject.SetActive(visible);
        }

        if (spriteHand != null)
        {
            spriteHand.gameObject.SetActive(visible);
        }

        if (focusFrame != null)
        {
            focusFrame.gameObject.SetActive(visible);
        }

        if (messageContainer != null)
        {
            messageContainer.gameObject.SetActive(visible);
        }
        else if (message != null)
        {
            message.gameObject.SetActive(visible);
        }
    }

    private void StopTransitionCoroutine()
    {
        if (transitionRoutine != null)
        {
            StopCoroutine(transitionRoutine);
            transitionRoutine = null;
        }
    }

    private void StopAllInternalCoroutines()
    {
        if (startRoutine != null)
        {
            StopCoroutine(startRoutine);
            startRoutine = null;
        }

        StopTransitionCoroutine();
        StopTypewriter();

        if (overlayFadeRoutine != null)
        {
            StopCoroutine(overlayFadeRoutine);
            overlayFadeRoutine = null;
        }

        if (messageFadeRoutine != null)
        {
            StopCoroutine(messageFadeRoutine);
            messageFadeRoutine = null;
        }
    }

    private static bool WasPointerPressedThisFrame(out Vector2 pos)
    {
        Touchscreen touch = Touchscreen.current;
        if (touch != null && touch.primaryTouch.press.wasPressedThisFrame)
        {
            pos = touch.primaryTouch.position.ReadValue();
            return true;
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            pos = mouse.position.ReadValue();
            return true;
        }

        pos = default;
        return false;
    }

    private static bool WasPointerReleasedThisFrame(out Vector2 pos)
    {
        Touchscreen touch = Touchscreen.current;
        if (touch != null && touch.primaryTouch.press.wasReleasedThisFrame)
        {
            pos = touch.primaryTouch.position.ReadValue();
            return true;
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasReleasedThisFrame)
        {
            pos = mouse.position.ReadValue();
            return true;
        }

        pos = default;
        return false;
    }

    private static bool IsPointerHeld(out Vector2 pos)
    {
        Touchscreen touch = Touchscreen.current;
        if (touch != null && touch.primaryTouch.press.isPressed)
        {
            pos = touch.primaryTouch.position.ReadValue();
            return true;
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.isPressed)
        {
            pos = mouse.position.ReadValue();
            return true;
        }

        pos = default;
        return false;
    }

    public static bool IsIntroActive()
    {
        return PlayerPrefs.GetInt(INTRO_ACTIVE_KEY, 0) == 1;
    }

    public static bool IsIntroDone()
    {
        return PlayerPrefs.GetInt(INTRO_DONE_KEY, 0) == 1;
    }

    public static void SetIntroState(bool active, bool done)
    {
        PlayerPrefs.SetInt(INTRO_ACTIVE_KEY, active ? 1 : 0);
        PlayerPrefs.SetInt(INTRO_DONE_KEY, done ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static void EndAfterIntroForRegularLevel()
    {
        PlayerPrefs.SetInt(AFTER_INTRO_ENDED_KEY, 1);
        PlayerPrefs.Save();

        GuideManager[] guides = Resources.FindObjectsOfTypeAll<GuideManager>();
        for (int i = 0; i < guides.Length; i++)
        {
            GuideManager guide = guides[i];
            if (guide == null || guide.scope != GuideScope.AfterIntro)
            {
                continue;
            }

            guide.CompleteForRegularLevelEntry();
        }
    }

    private void CompleteForRegularLevelEntry()
    {
        if (index >= 0)
        {
            Finish();
        }
        else
        {
            MarkCompletedWithoutCallback();
        }
    }

    private void MarkCompletedWithoutCallback()
    {
        StopAllInternalCoroutines();
        RestoreScrollState();

        index = -1;
        CurrentState = GuideState.Completed;

        PlayerPrefs.SetInt(DoneKey, 1);
        PlayerPrefs.DeleteKey(CheckpointKey);
        PlayerPrefs.Save();

        ShowAllVisuals(false);
        SetBlackScreenImmediate(false);
        Unhighlight();
        UnlockButtons();

        enabled = false;

        if (Active == this)
        {
            Active = null;
        }
    }

    [ContextMenu("Reset Guide (Show Again)")]
    public void ResetGuide()
    {
        PlayerPrefs.DeleteKey(DoneKey);
        PlayerPrefs.DeleteKey(CheckpointKey);

        if (scope == GuideScope.AfterIntro)
        {
            PlayerPrefs.DeleteKey(AFTER_INTRO_ENDED_KEY);
        }

        PlayerPrefs.Save();
    }
}