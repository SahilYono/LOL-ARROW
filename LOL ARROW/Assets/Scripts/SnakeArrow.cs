using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class SnakeArrow : MonoBehaviour
{
    [Header("Arrow Path")]
    public List<Vector2Int> bodyPath = new List<Vector2Int>();

    [Header("Visual Settings")]
    public Color arrowColor = Color.blue;
    public float bodyWidth = 0.35f;
    public float headSize = 0.7f;

    [Header("Direction")]
    public int headDirection;

    private GridManager gridManager;
    private GameManager gameManager;
    private List<GameObject> segmentObjects = new List<GameObject>();
    private GameObject headObject;
    private bool isMoving = false;
    private bool isDestroyed = false;

    // Track initial positions for dots
    private List<Vector2Int> initialBodyPositions = new List<Vector2Int>();

    void Start()
    {
        gridManager = FindObjectOfType<GridManager>();
        gameManager = FindObjectOfType<GameManager>();

        // Save initial positions for dots
        initialBodyPositions = new List<Vector2Int>(bodyPath);

        DrawArrow();

        foreach (Vector2Int pos in bodyPath)
        {
            gridManager.AddArrowToGrid(pos, this);
        }

        Debug.Log($"Snake arrow created: {gameObject.name}, Length: {bodyPath.Count}");
    }

    void DrawArrow()
    {
        // Draw body with colliders on each segment
        for (int i = 0; i < bodyPath.Count - 1; i++)
        {
            GameObject segment = CreateSegment(bodyPath[i], bodyPath[i + 1]);
            segmentObjects.Add(segment);
        }

        // Draw head
        Vector2Int headPos = bodyPath[bodyPath.Count - 1];
        headObject = CreateArrowHead(headPos);
    }

    GameObject CreateSegment(Vector2Int start, Vector2Int end)
    {
        GameObject segObj = new GameObject("Segment");
        segObj.transform.parent = transform;

        Vector3 startWorld = gridManager.GridToWorld(start.x, start.y);
        Vector3 endWorld = gridManager.GridToWorld(end.x, end.y);
        Vector3 midPoint = (startWorld + endWorld) / 2f;

        segObj.transform.position = midPoint;

        // LineRenderer in WORLD SPACE for smooth bending
        LineRenderer lr = segObj.AddComponent<LineRenderer>();
        lr.startWidth = bodyWidth;
        lr.endWidth = bodyWidth;
        lr.positionCount = 2;
        lr.useWorldSpace = true;

        lr.SetPosition(0, startWorld);
        lr.SetPosition(1, endWorld);

        lr.material = new Material(Shader.Find("Sprites/Default"));
        lr.startColor = arrowColor;
        lr.endColor = arrowColor;
        lr.sortingOrder = 1;
        lr.numCornerVertices = 5;
        lr.numCapVertices = 5;

        // Collider
        float length = Vector3.Distance(startWorld, endWorld);
        Vector3 direction = endWorld - startWorld;
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        segObj.transform.rotation = Quaternion.Euler(0, 0, angle);

        BoxCollider2D col = segObj.AddComponent<BoxCollider2D>();
        col.size = new Vector2(length, bodyWidth);
        col.offset = Vector2.zero;

        // Click handler
        ArrowBodyClick clickHandler = segObj.AddComponent<ArrowBodyClick>();
        clickHandler.parentArrow = this;

        return segObj;
    }

    GameObject CreateArrowHead(Vector2Int pos)
    {
        GameObject head = new GameObject("ArrowHead");
        head.transform.parent = transform;
        
        // Calculate offset based on head direction to prevent body showing behind
        Vector2Int dir = GetDirectionVector();
        float headOffset = bodyWidth * 2f; // Offset by half the body width
        Vector3 offsetVector = new Vector3(dir.x, dir.y, 0) * headOffset;
        
        head.transform.position = gridManager.GridToWorld(pos.x, pos.y) + offsetVector;
        head.transform.localScale = Vector3.one * headSize;

        SpriteRenderer sr = head.AddComponent<SpriteRenderer>();
        sr.sprite = CreateTriangleSprite();
        sr.color = arrowColor;
        sr.sortingOrder = 2;

        head.transform.rotation = Quaternion.Euler(0, 0, -headDirection * 90);

        PolygonCollider2D col = head.AddComponent<PolygonCollider2D>();
        //col.size = new Vector2(1f, 1f);
        col.offset = Vector2.zero;

        ArrowBodyClick clickHandler = head.AddComponent<ArrowBodyClick>();
        clickHandler.parentArrow = this;

        return head;
    }

    Sprite CreateTriangleSprite()
    {
        Texture2D tex = new Texture2D(64, 64);
        Color[] pixels = new Color[64 * 64];

        for (int y = 0; y < 64; y++)
        {
            for (int x = 0; x < 64; x++)
            {
                if (y < 48 && x > 16 + y * 0.4f && x < 48 - y * 0.4f)
                    pixels[y * 64 + x] = Color.white;
                else
                    pixels[y * 64 + x] = Color.clear;
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();

        return Sprite.Create(tex, new Rect(0, 0, 64, 64), new Vector2(0.5f, 0.5f), 64);
    }

    public void OnArrowClicked()
    {
        if (isMoving || isDestroyed)
        {
            isMoving=true;
            Debug.Log("Arrow already moving or destroyed");
            return;
        }

        Debug.Log($"=== ARROW CLICKED: {gameObject.name}, Color: {arrowColor} ===");

        gridManager.HideGridLines();

        if (IsPathClear())
        {
            Debug.Log("✓ Path is CLEAR - Arrow will move!");
            StartCoroutine(MoveAndDisappear());
        }
        else
        {
            Debug.Log("✗ Path is BLOCKED - Losing life!");
            StartCoroutine(ShowBlockedEffect());
        }
    }

    bool IsPathClear()
    {
        if (bodyPath.Count == 0) return false;

        Vector2Int headPos = bodyPath[bodyPath.Count - 1];
        Vector2Int dir = GetDirectionVector();
        Vector2Int checkPos = headPos + dir;

        Debug.Log($"Checking path from {headPos} in direction {dir}");

        while (gridManager.IsInsideGrid(checkPos))
        {
            SnakeArrow otherArrow = gridManager.GetArrowAt(checkPos);

            if (otherArrow != null && otherArrow != this)
            {
                Debug.Log($"BLOCKED by another arrow at {checkPos}");
                return false;
            }

            checkPos += dir;
        }

        Debug.Log("Path is clear!");
        return true;
    }

    public Vector2Int GetDirectionVector()
    {
        switch (headDirection)
        {
            case 0: return Vector2Int.up;
            case 1: return Vector2Int.right;
            case 2: return Vector2Int.down;
            case 3: return Vector2Int.left;
            default: return Vector2Int.zero;
        }
    }

    IEnumerator MoveAndDisappear()
    {
        isMoving = true;

        // Unregister all positions
        foreach (Vector2Int pos in bodyPath)
        {
            gridManager.RemoveArrowFromGrid(pos);
        }

        // Show dots at initial positions
        foreach (Vector2Int pos in initialBodyPositions)
        {
            gridManager.ShowDotAt(pos);
        }

        Vector2Int moveDir = GetDirectionVector();
        Vector3 moveDirWorld = new Vector3(moveDir.x, moveDir.y, 0) * gridManager.cellSize;

        float moveSpeed = 8f; // Steps per second
        int totalSteps = bodyPath.Count + 6;

        for (int step = 0; step < totalSteps; step++)
        {
            float stepDuration = 1f / moveSpeed;
            float elapsed = 0f;

            // Save current positions in world space BEFORE changing bodyPath
            List<Vector3> previousPositions = new List<Vector3>();
            foreach (Vector2Int pos in bodyPath)
            {
                previousPositions.Add(gridManager.GridToWorld(pos.x, pos.y));
            }

            // Update the bodyPath (remove tail, add new head)
            if (bodyPath.Count > 0)
            {
                bodyPath.RemoveAt(0); // Remove tail

                if (bodyPath.Count > 0)
                {
                    Vector2Int currentHead = bodyPath[bodyPath.Count - 1];
                    Vector2Int newHead = currentHead + moveDir;
                    bodyPath.Add(newHead); // Add new head
                }
            }

            // Calculate NEW target positions
            List<Vector3> targetPositions = new List<Vector3>();
            foreach (Vector2Int pos in bodyPath)
            {
                targetPositions.Add(gridManager.GridToWorld(pos.x, pos.y));
            }

            // Smooth interpolation - each point follows the one in front
            while (elapsed < stepDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / stepDuration);

                if (bodyPath.Count >= 2)
                {
                    // Build interpolated positions - each point moves toward where the next point WAS
                    List<Vector3> interpolatedPositions = new List<Vector3>();

                    for (int i = 0; i < bodyPath.Count; i++)
                    {
                        if (i == bodyPath.Count - 1)
                        {
                            // Head: moves from old head position to new head position
                            Vector3 oldHeadPos = previousPositions.Count > 0 ? previousPositions[previousPositions.Count - 1] : targetPositions[i];
                            interpolatedPositions.Add(Vector3.Lerp(oldHeadPos, targetPositions[i], t));
                        }
                        else
                        {
                            // Body: each point moves to where the next point was before
                            Vector3 currentPos = previousPositions[i];
                            Vector3 nextPointOldPos = previousPositions[i + 1];
                            interpolatedPositions.Add(Vector3.Lerp(currentPos, nextPointOldPos, t));
                        }
                    }

                    // Update line segments with interpolated positions
                    for (int i = 0; i < segmentObjects.Count && i < interpolatedPositions.Count - 1; i++)
                    {
                        if (segmentObjects[i] != null)
                        {
                            LineRenderer lr = segmentObjects[i].GetComponent<LineRenderer>();
                            if (lr != null)
                            {
                                lr.SetPosition(0, interpolatedPositions[i]);
                                lr.SetPosition(1, interpolatedPositions[i + 1]);

                                // Update collider
                                Vector3 midPoint = (interpolatedPositions[i] + interpolatedPositions[i + 1]) / 2f;
                                segmentObjects[i].transform.position = midPoint;

                                Vector3 direction = interpolatedPositions[i + 1] - interpolatedPositions[i];
                                float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
                                segmentObjects[i].transform.rotation = Quaternion.Euler(0, 0, angle);

                                BoxCollider2D col = segmentObjects[i].GetComponent<BoxCollider2D>();
                                if (col != null)
                                {
                                    col.size = new Vector2(Vector3.Distance(interpolatedPositions[i], interpolatedPositions[i + 1]), bodyWidth);
                                }
                            }
                        }
                    }

                    // Update head position
                    if (headObject != null && interpolatedPositions.Count > 0)
                    {
                        Vector2Int dir = GetDirectionVector();
                        float headOffset = bodyWidth * 0.5f;
                        Vector3 offsetVector = new Vector3(dir.x, dir.y, 0) * headOffset;
                        
                        headObject.transform.position = interpolatedPositions[interpolatedPositions.Count - 1] + offsetVector;
                    }
                }
                else
                {
                    // Arrow is disappearing
                    foreach (GameObject seg in segmentObjects)
                    {
                        if (seg != null) seg.SetActive(false);
                    }
                    if (headObject != null) headObject.SetActive(false);
                }

                yield return null;
            }

            // Redraw segments to ensure clean state
            if (bodyPath.Count >= 2)
            {
                RedrawArrow();
            }
        }

        isDestroyed = true;
        Destroy(gameObject);
        gameManager.ArrowCleared();
    }

    void RedrawArrow()
    {
        foreach (GameObject seg in segmentObjects)
        {
            if (seg != null) Destroy(seg);
        }
        segmentObjects.Clear();

        if (bodyPath.Count < 2)
        {
            if (headObject != null) headObject.SetActive(false);
            return;
        }

        // Redraw segments
        for (int i = 0; i < bodyPath.Count - 1; i++)
        {
            GameObject segment = CreateSegment(bodyPath[i], bodyPath[i + 1]);
            segmentObjects.Add(segment);
        }

        // Move head
        if (bodyPath.Count > 0 && headObject != null)
        {
            Vector2Int newHeadPos = bodyPath[bodyPath.Count - 1];
            Vector2Int dir = GetDirectionVector();
            float headOffset = bodyWidth * 0.5f;
            Vector3 offsetVector = new Vector3(dir.x, dir.y, 0) * headOffset;
            
            headObject.transform.position = gridManager.GridToWorld(newHeadPos.x, newHeadPos.y) + offsetVector;
            headObject.SetActive(true);
        }
    }

    IEnumerator ShowBlockedEffect()
    {
        Vector3 originalPos = transform.position;
        float shakeAmount = 0.1f;
        float shakeDuration = 0.5f;
        float elapsed = 0f;

        while (elapsed < shakeDuration)
        {
            float x = Random.Range(-shakeAmount, shakeAmount);
            float y = Random.Range(-shakeAmount, shakeAmount);
            transform.position = originalPos + new Vector3(x, y, 0);

            elapsed += Time.deltaTime;
            yield return null;
        }

        transform.position = originalPos;
        gameManager.LoseLife();
    }

    void SetArrowColor(Color color)
    {
        foreach (GameObject seg in segmentObjects)
        {
            if (seg != null)
            {
                LineRenderer lr = seg.GetComponent<LineRenderer>();
                if (lr != null)
                {
                    lr.startColor = color;
                    lr.endColor = color;
                }
            }
        }

        if (headObject != null)
        {
            SpriteRenderer sr = headObject.GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                sr.color = color;
            }
        }
    }
}