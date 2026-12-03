using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Canvas))]
public class CanvasOptimizer : MonoBehaviour
{
    [Header("Raycast Optimization")]
    [Tooltip("Automatically turns off Raycast Target on Images/Texts that have no Button, Toggle, Slider, etc.")]
    public bool disableUnnecessaryRaycasts = true;

    [Tooltip("Removes GraphicRaycaster completely if the Canvas has zero interactive UI controls")]
    public bool stripRaycasterIfNonInteractive = true;

    [Header("Canvas & Layout Optimization")]
    [Tooltip("Disables Pixel Perfect on nested child canvases to prevent extra matrix calculations")]
    public bool optimizePixelPerfect = true;

    [Tooltip("Automatically disables LayoutGroups after initial layout build to stop per-frame recalculations")]
    public bool freezeStaticLayoutGroups = false;

    [Header("Visibility & Offscreen Culling")]
    [Tooltip("Disables Canvas component when CanvasGroup alpha reaches 0 so invisible UI costs zero draw calls")]
    public bool autoDisableZeroAlphaCanvas = true;

    [Tooltip("How often (in seconds) to check CanvasGroup alpha visibility")]
    public float visibilityCheckInterval = 0.2f;

    [Header("World Space Canvas Culling")]
    [Tooltip("For World Space Canvases (like health bars), stops rendering beyond this distance")]
    public bool cullDistantWorldCanvas = true;
    public float worldCanvasMaxDistance = 45f;

    private Canvas targetCanvas;
    private CanvasGroup canvasGroup;
    private GraphicRaycaster graphicRaycaster;
    private Transform cameraTransform;
    private float checkTimer;
    private float maxDistanceSqr;
    private bool hasInteractiveElements;

    private void Awake()
    {
        targetCanvas = GetComponent<Canvas>();
        canvasGroup = GetComponent<CanvasGroup>();
        graphicRaycaster = GetComponent<GraphicRaycaster>();
        maxDistanceSqr = worldCanvasMaxDistance * worldCanvasMaxDistance;

        if (Camera.main != null)
        {
            cameraTransform = Camera.main.transform;
        }

        OptimizeCanvasSettings();
        OptimizeChildGraphics();
    }

    private void Start()
    {
        if (freezeStaticLayoutGroups)
        {
            Canvas.ForceUpdateCanvases();
            DisableLayoutGroups();
        }
    }

    private void Update()
    {
        checkTimer += Time.unscaledDeltaTime;
        if (checkTimer < visibilityCheckInterval)
        {
            return;
        }
        checkTimer = 0f;

        if (autoDisableZeroAlphaCanvas && canvasGroup != null)
        {
            bool shouldBeVisible = canvasGroup.alpha > 0.005f;
            if (targetCanvas.enabled != shouldBeVisible)
            {
                targetCanvas.enabled = shouldBeVisible;
                if (graphicRaycaster != null && hasInteractiveElements)
                {
                    graphicRaycaster.enabled = shouldBeVisible;
                }
            }
        }

        if (cullDistantWorldCanvas && targetCanvas.renderMode == RenderMode.WorldSpace)
        {
            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }

            if (cameraTransform != null)
            {
                float sqrDist = (cameraTransform.position - transform.position).sqrMagnitude;
                bool withinRange = sqrDist <= maxDistanceSqr;

                if (autoDisableZeroAlphaCanvas && canvasGroup != null && canvasGroup.alpha <= 0.005f)
                {
                    withinRange = false;
                }

                if (targetCanvas.enabled != withinRange)
                {
                    targetCanvas.enabled = withinRange;
                }
            }
        }
    }

    public void OptimizeCanvasSettings()
    {
        if (optimizePixelPerfect && !targetCanvas.isRootCanvas)
        {
            targetCanvas.overridePixelPerfect = true;
            targetCanvas.pixelPerfect = false;
        }

        if (targetCanvas.renderMode == RenderMode.WorldSpace && targetCanvas.worldCamera == null)
        {
            targetCanvas.worldCamera = Camera.main;
        }
    }

    public void OptimizeChildGraphics()
    {
        Selectable[] selectables = GetComponentsInChildren<Selectable>(true);
        ScrollRect[] scrollRects = GetComponentsInChildren<ScrollRect>(true);
        InputField[] inputFields = GetComponentsInChildren<InputField>(true);

        hasInteractiveElements = selectables.Length > 0 || scrollRects.Length > 0 || inputFields.Length > 0;

        if (stripRaycasterIfNonInteractive && !hasInteractiveElements && graphicRaycaster != null)
        {
            graphicRaycaster.enabled = false;
        }

        if (!disableUnnecessaryRaycasts)
        {
            return;
        }

        HashSet<Graphic> requiredRaycastGraphics = new HashSet<Graphic>();

        for (int i = 0; i < selectables.Length; i++)
        {
            if (selectables[i].targetGraphic != null)
            {
                requiredRaycastGraphics.Add(selectables[i].targetGraphic);
            }

            Graphic ownGraphic = selectables[i].GetComponent<Graphic>();
            if (ownGraphic != null)
            {
                requiredRaycastGraphics.Add(ownGraphic);
            }
        }

        for (int i = 0; i < scrollRects.Length; i++)
        {
            Graphic scrollGraphic = scrollRects[i].GetComponent<Graphic>();
            if (scrollGraphic != null)
            {
                requiredRaycastGraphics.Add(scrollGraphic);
            }

            if (scrollRects[i].viewport != null)
            {
                Graphic vpGraphic = scrollRects[i].viewport.GetComponent<Graphic>();
                if (vpGraphic != null)
                {
                    requiredRaycastGraphics.Add(vpGraphic);
                }
            }
        }

        Graphic[] allGraphics = GetComponentsInChildren<Graphic>(true);
        for (int i = 0; i < allGraphics.Length; i++)
        {
            Graphic g = allGraphics[i];
            if (g == null)
            {
                continue;
            }

            if (requiredRaycastGraphics.Contains(g))
            {
                continue;
            }

            if (g.GetComponent<Selectable>() != null || g.GetComponent<UnityEngine.EventSystems.IPointerClickHandler>() != null || g.GetComponent<UnityEngine.EventSystems.IDragHandler>() != null)
            {
                continue;
            }

            g.raycastTarget = false;
        }
    }

    private void DisableLayoutGroups()
    {
        LayoutGroup[] layouts = GetComponentsInChildren<LayoutGroup>(true);
        for (int i = 0; i < layouts.Length; i++)
        {
            layouts[i].enabled = false;
        }

        ContentSizeFitter[] fitters = GetComponentsInChildren<ContentSizeFitter>(true);
        for (int i = 0; i < fitters.Length; i++)
        {
            fitters[i].enabled = false;
        }
    }

    public void RefreshOptimization()
    {
        OptimizeCanvasSettings();
        OptimizeChildGraphics();
    }
}