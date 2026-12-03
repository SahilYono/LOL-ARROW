using System.Collections.Generic;
using UnityEngine;

public class Universal2DRenderOptimizer : MonoBehaviour
{
    [Header("Target & Distance Settings")]
    [Tooltip("Usually your Main Camera or Player")]
    public Transform focusTarget;

    [Tooltip("Objects further than this distance from the target will stop rendering")]
    public float renderRadius = 25f;

    [Tooltip("Buffer zone to prevent flickering at the edge of the screen")]
    public float hysteresisBuffer = 3f;

    [Header("One-By-One Processing Settings")]
    [Tooltip("How many objects to check per frame. Lower = smoother FPS, Higher = faster pop-in")]
    public int checksPerFrame = 50;

    [Tooltip("Automatically find all SpriteRenderers in the scene on Start")]
    public bool autoCollectSprites = true;

    private List<OptimizableItem> trackedItems = new List<OptimizableItem>();
    private int currentIndex = 0;
    private float renderRadiusSqr;
    private float disableRadiusSqr;

    private struct OptimizableItem
    {
        public Transform transform;
        public SpriteRenderer renderer;
        public Collider2D collider;
        public bool isActive;
    }

    void Start()
    {
        if (focusTarget == null && Camera.main != null)
        {
            focusTarget = Camera.main.transform;
        }

        renderRadiusSqr = renderRadius * renderRadius;
        float disableDist = renderRadius + hysteresisBuffer;
        disableRadiusSqr = disableDist * disableDist;

        if (autoCollectSprites)
        {
            CollectAllSceneSprites();
        }
    }

    public void CollectAllSceneSprites()
    {
        trackedItems.Clear();
        SpriteRenderer[] allRenderers = FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None);

        foreach (var sr in allRenderers)
        {
            if (sr.transform.IsChildOf(focusTarget)) continue;

            trackedItems.Add(new OptimizableItem
            {
                transform = sr.transform,
                renderer = sr,
                collider = sr.GetComponent<Collider2D>(),
                isActive = sr.enabled
            });
        }
    }

    void Update()
    {
        if (focusTarget == null || trackedItems.Count == 0) return;

        Vector2 targetPos = focusTarget.position;
        int itemsToProcess = Mathf.Min(checksPerFrame, trackedItems.Count);

        for (int i = 0; i < itemsToProcess; i++)
        {
            if (currentIndex >= trackedItems.Count)
            {
                currentIndex = 0;
            }

            OptimizableItem item = trackedItems[currentIndex];

            if (item.transform == null)
            {
                trackedItems.RemoveAt(currentIndex);
                continue;
            }

            Vector2 itemPos = item.transform.position;
            float sqrDist = (targetPos - itemPos).sqrMagnitude;

            // Toggle visibility based on distance + buffer
            if (item.isActive && sqrDist > disableRadiusSqr)
            {
                SetItemState(ref item, false);
                trackedItems[currentIndex] = item;
            }
            else if (!item.isActive && sqrDist <= renderRadiusSqr)
            {
                SetItemState(ref item, true);
                trackedItems[currentIndex] = item;
            }

            currentIndex++;
        }
    }

    private void SetItemState(ref OptimizableItem item, bool state)
    {
        item.isActive = state;
        if (item.renderer != null) item.renderer.enabled = state;
        if (item.collider != null) item.collider.enabled = state;
    }

    public void RegisterNewObject(GameObject obj)
    {
        SpriteRenderer sr = obj.GetComponent<SpriteRenderer>();
        if (sr != null)
        {
            trackedItems.Add(new OptimizableItem
            {
                transform = obj.transform,
                renderer = sr,
                collider = obj.GetComponent<Collider2D>(),
                isActive = sr.enabled
            });
        }
    }
}