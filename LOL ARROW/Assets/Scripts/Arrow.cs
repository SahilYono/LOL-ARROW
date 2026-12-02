using System.Collections;
using System.Collections.Generic;
using Core;
using UnityEngine;
using UnityEngine.EventSystems;
[RequireComponent(typeof(LineRenderer))]
[RequireComponent(typeof(EdgeCollider2D))]
public class Arrow : MonoBehaviour, IPointerClickHandler
{
    public enum Direction { Up, Down, Left, Right }
    public Direction arrowDirection;

    [Header("Movement Settings")]
    public float escapeSpeed = 14f;
    public float exitDistance = 18f;

    [HideInInspector] public GameManager gameManager;
    [HideInInspector] public GridManager gridManager;

    public List<Vector2Int> GridCells { get; private set; } = new List<Vector2Int>();

    private LineRenderer lineRenderer;
    private EdgeCollider2D edgeCollider;
    private List<Vector3> worldPath = new List<Vector3>();
    private bool isMoving = false;

    private void Awake()
    {
        lineRenderer = GetComponent<LineRenderer>();
        edgeCollider = GetComponent<EdgeCollider2D>();
        lineRenderer.useWorldSpace = true;
    }

    public void Initialize(List<Vector2Int> cells, Direction dir, GridManager grid, GameManager gm)
    {
        GridCells = new List<Vector2Int>(cells);
        arrowDirection = dir;
        gridManager = grid;
        gameManager = gm;

        worldPath.Clear();
        foreach (var cell in GridCells)
        {
            worldPath.Add(gridManager.GridToWorld(cell));
        }

        // Place arrow head at index 0
        transform.position = worldPath[0];
        RotateHead(dir);

        // Setup LineRenderer
        lineRenderer.positionCount = worldPath.Count;
        lineRenderer.SetPositions(worldPath.ToArray());

        // Setup EdgeCollider2D in local space so the entire body is clickable
        UpdateEdgeCollider();
    }

    private void UpdateEdgeCollider()
    {
        List<Vector2> localPoints = new List<Vector2>();
        foreach (var wp in worldPath)
        {
            localPoints.Add(transform.InverseTransformPoint(wp));
        }
        edgeCollider.SetPoints(localPoints);
        edgeCollider.edgeRadius = 0.25f; // Generous tap area for mobile
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (isMoving || gameManager == null || !gameManager.IsGameplayActive) return;

        if (gridManager.IsPathClear(this))
        {
            // Free the grid cells immediately so the player can tap the next arrow right away
            gridManager.ClearCells(GridCells, this);
            edgeCollider.enabled = false;
            StartCoroutine(EscapeSnakeRoutine());
            AudioManager.Instance.PlayMoveSound();
        }
        else
        {
            StartCoroutine(BumpShakeRoutine());
            gameManager.OnWrongMove();
        }
    }

    private IEnumerator EscapeSnakeRoutine()
    {
        isMoving = true;

        // Calculate total body length
        float bodyLength = 0f;
        for (int i = 0; i < worldPath.Count - 1; i++)
        {
            bodyLength += Vector3.Distance(worldPath[i], worldPath[i + 1]);
        }

        // Build full travel track: Tail -> ... -> Head -> Exit Point
        List<Vector3> track = new List<Vector3>(worldPath);
        track.Reverse(); // Now index 0 is tail, last index is head

        Vector3 moveDir = (Vector3)(Vector2)GetGridDirection(arrowDirection);
        Vector3 exitPoint = worldPath[0] + moveDir * exitDistance;
        track.Add(exitPoint);

        // Precompute cumulative distances along the track
        float[] cumDist = new float[track.Count];
        cumDist[0] = 0f;
        for (int i = 1; i < track.Count; i++)
        {
            cumDist[i] = cumDist[i - 1] + Vector3.Distance(track[i - 1], track[i]);
        }

        float totalTrackLength = cumDist[cumDist.Length - 1];
        float headDist = bodyLength;

        while (headDist < totalTrackLength)
        {
            headDist = Mathf.Min(headDist + escapeSpeed * Time.deltaTime, totalTrackLength);
            float tailDist = Mathf.Max(0f, headDist - bodyLength);

            // Sample points along the track between tailDist and headDist
            List<Vector3> currentLine = SampleTrackSegment(track, cumDist, tailDist, headDist);

            // Head is the last point of the sampled segment
            transform.position = currentLine[currentLine.Count - 1];

            lineRenderer.positionCount = currentLine.Count;
            lineRenderer.SetPositions(currentLine.ToArray());

            yield return null;
        }

        gameManager.OnArrowRemoved(this);
        Destroy(gameObject);
    }

    private List<Vector3> SampleTrackSegment(List<Vector3> track, float[] cumDist, float startDist, float endDist)
    {
        List<Vector3> points = new List<Vector3>();
        points.Add(GetPointAtDistance(track, cumDist, startDist));

        for (int i = 1; i < track.Count - 1; i++)
        {
            if (cumDist[i] > startDist && cumDist[i] < endDist)
            {
                points.Add(track[i]);
            }
        }

        points.Add(GetPointAtDistance(track, cumDist, endDist));
        return points;
    }

    private Vector3 GetPointAtDistance(List<Vector3> track, float[] cumDist, float dist)
    {
        for (int i = 0; i < cumDist.Length - 1; i++)
        {
            if (dist >= cumDist[i] && dist <= cumDist[i + 1])
            {
                float segLen = cumDist[i + 1] - cumDist[i];
                float t = segLen > 0.0001f ? (dist - cumDist[i]) / segLen : 0f;
                return Vector3.Lerp(track[i], track[i + 1], t);
            }
        }
        return track[track.Count - 1];
    }

    private IEnumerator BumpShakeRoutine()
    {
        isMoving = true;
        Vector3 originalHeadPos = worldPath[0];
        Vector3 bumpDir = (Vector3)(Vector2)GetGridDirection(arrowDirection);

        float duration = 0.2f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            // Quick forward bump and bounce back
            float offset = Mathf.Sin((elapsed / duration) * Mathf.PI) * 0.2f;
            Vector3 bumpedPos = originalHeadPos + bumpDir * offset;

            transform.position = bumpedPos;
            lineRenderer.SetPosition(0, bumpedPos);

            elapsed += Time.deltaTime;
            yield return null;
        }

        // Properly reset both Transform and LineRenderer
        transform.position = originalHeadPos;
        lineRenderer.SetPosition(0, originalHeadPos);
        isMoving = false;
    }

    public static Vector2Int GetGridDirection(Direction dir)
    {
        return dir switch
        {
            Direction.Up => Vector2Int.up,
            Direction.Down => Vector2Int.down,
            Direction.Left => Vector2Int.left,
            Direction.Right => Vector2Int.right,
            _ => Vector2Int.up
        };
    }

    private void RotateHead(Direction dir)
    {
        float zRot = dir switch
        {
            Direction.Up => 0f,
            Direction.Right => -90f,
            Direction.Down => 180f,
            Direction.Left => 90f,
            _ => 0f
        };
        transform.rotation = Quaternion.Euler(0, 0, zRot);
    }
}