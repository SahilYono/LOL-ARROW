using System.Collections.Generic;
using UnityEngine;

public class GridManager : MonoBehaviour
{
    [Header("Grid Settings")]
    public int width = 5;
    public int height = 7;
    public float cellSize = 1.2f;

    [Header("Visuals")]
    public GameObject baseTilePrefab; // Optional subtle dark square sprite for the shape silhouette
    public GameObject dotPrefab;

    [Header("Parents")]
    public Transform arrowsParent;
    public Transform dotsParent;
    public Transform gridLinesParent;

    // Tracks which arrow occupies each cell (null = empty)
    private Arrow[,] grid;
    private bool[,] validMask;
    private Vector2 originOffset;

    private readonly List<GameObject> spawnedTiles = new List<GameObject>();
    private readonly Dictionary<Vector2Int, GameObject> dotsAtPositions = new Dictionary<Vector2Int, GameObject>();
    private readonly List<GameObject> activeGridLines = new List<GameObject>();
    private bool showGridLines = false;

    // ---------------- Setup ----------------

    public void InitializeGrid(int gridWidth, int gridHeight, float spacing, bool[,] mask = null)
    {
        width = gridWidth;
        height = gridHeight;
        cellSize = spacing;
        grid = new Arrow[width, height];
        validMask = mask;

        // Center the grid around (0, 0)
        originOffset = new Vector2(
            -(width - 1) * cellSize * 0.5f,
            -(height - 1) * cellSize * 0.5f
        );

        SpawnBaseTiles();
    }

    public bool IsValidPlayableCell(Vector2Int cell)
    {
        if (!IsInsideGrid(cell)) return false;
        return validMask == null || validMask[cell.x, cell.y];
    }

    private void SpawnBaseTiles()
    {
        foreach (var t in spawnedTiles) Destroy(t);
        spawnedTiles.Clear();

        if (baseTilePrefab == null) return;

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                Vector2Int cell = new Vector2Int(x, y);
                if (!IsValidPlayableCell(cell)) continue;

                GameObject tile = Instantiate(baseTilePrefab, GridToWorld(cell), Quaternion.identity, transform);
                spawnedTiles.Add(tile);
            }
        }
    }

    // ---------------- Queries ----------------

    public bool IsInsideGrid(Vector2Int cell)
    {
        return cell.x >= 0 && cell.x < width && cell.y >= 0 && cell.y < height;
    }

    public bool IsCellEmpty(Vector2Int cell)
    {
        return IsInsideGrid(cell) && grid[cell.x, cell.y] == null;
    }

    public Vector3 GridToWorld(Vector2Int cell)
    {
        return new Vector3(
            originOffset.x + cell.x * cellSize,
            originOffset.y + cell.y * cellSize,
            0f
        );
    }

    // Kept for old call sites that used GridToWorld(x, y)
    public Vector3 GridToWorld(int x, int y)
    {
        return GridToWorld(new Vector2Int(x, y));
    }

    public Arrow GetArrowAt(Vector2Int cell)
    {
        return IsInsideGrid(cell) ? grid[cell.x, cell.y] : null;
    }

    public bool HasArrowAt(Vector2Int cell)
    {
        return GetArrowAt(cell) != null;
    }

    public int GetArrowCount()
    {
        return CollectUniqueArrows().Count;
    }

    private HashSet<Arrow> CollectUniqueArrows()
    {
        HashSet<Arrow> unique = new HashSet<Arrow>();
        if (grid == null) return unique;

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                Arrow a = grid[x, y];
                if (a != null && a.gameObject != null)
                    unique.Add(a);
            }
        }
        return unique;
    }

    // ---------------- Dots ----------------

    public void ShowDotAt(Vector2Int gridPos)
    {
        if (dotPrefab == null) return;
        if (dotsAtPositions.ContainsKey(gridPos)) return;

        Vector3 worldPos = GridToWorld(gridPos);
        Transform parent = dotsParent != null ? dotsParent : transform;
        GameObject dot = Instantiate(dotPrefab, worldPos, Quaternion.identity, parent);
        dot.transform.localScale = Vector3.one * 0.05f;

        SpriteRenderer sr = dot.GetComponent<SpriteRenderer>();
        if (sr != null)
            sr.color = new Color(0.7f, 0.7f, 0.7f, 0.6f);

        dotsAtPositions[gridPos] = dot;
    }

    public void ClearAllDots()
    {
        foreach (var dot in dotsAtPositions.Values)
            if (dot != null) Destroy(dot);
        dotsAtPositions.Clear();
    }

    // ---------------- Grid lines ----------------

    public void ToggleGridLines()
    {
        showGridLines = !showGridLines;

        if (showGridLines)
            DrawAllGridLines();
        else
            ClearAllGridLines();
    }

    public void HideGridLines()
    {
        if (showGridLines)
        {
            showGridLines = false;
            ClearAllGridLines();
        }
    }

    private void DrawAllGridLines()
    {
        ClearAllGridLines();

        HashSet<Arrow> uniqueArrows = CollectUniqueArrows();
        Debug.Log($"Drawing grid lines for {uniqueArrows.Count} arrows");

        foreach (Arrow arrow in uniqueArrows)
            DrawArrowPathLine(arrow);

        Debug.Log($"Total grid lines created: {activeGridLines.Count}");
    }

    private void DrawArrowPathLine(Arrow arrow)
    {
        if (arrow == null || arrow.GridCells == null || arrow.GridCells.Count == 0) return;

        Vector2Int headPos = arrow.GridCells[0];
        Vector2Int dir = Arrow.GetGridDirection(arrow.arrowDirection);
        if (dir == Vector2Int.zero) return;

        Vector3 startWorld = GridToWorld(headPos);

        // Extend past the edge of the grid so the line always leaves the board
        int steps = Mathf.Max(width, height) + 1;
        Vector2Int endPos = headPos + dir * steps;
        Vector3 endWorld = GridToWorld(endPos);

        GameObject lineObj = new GameObject($"GridLine_{headPos.x}_{headPos.y}");
        lineObj.transform.SetParent(gridLinesParent != null ? gridLinesParent : transform, false);

        LineRenderer lr = lineObj.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.startWidth = 0.05f;
        lr.endWidth = 0.05f;
        lr.positionCount = 2;
        lr.SetPosition(0, startWorld);
        lr.SetPosition(1, endWorld);
        lr.material = new Material(Shader.Find("Sprites/Default"));
        lr.startColor = new Color(0.6f, 0.6f, 0.6f, 0.9f);
        lr.endColor = new Color(0.6f, 0.6f, 0.6f, 0.9f);
        lr.sortingOrder = 0; // Behind arrows

        activeGridLines.Add(lineObj);
    }

    private void ClearAllGridLines()
    {
        foreach (GameObject line in activeGridLines)
            if (line != null) Destroy(line);
        activeGridLines.Clear();
    }

    // ---------------- Occupancy ----------------

    public void OccupyCells(List<Vector2Int> cells, Arrow arrow)
    {
        foreach (var cell in cells)
        {
            if (IsInsideGrid(cell))
                grid[cell.x, cell.y] = arrow;
        }
    }

    public void ClearCells(List<Vector2Int> cells, Arrow arrow)
    {
        foreach (var cell in cells)
        {
            if (IsInsideGrid(cell) && grid[cell.x, cell.y] == arrow)
                grid[cell.x, cell.y] = null;
        }
    }

    /// <summary>
    /// Walks cell-by-cell from the arrow's head in its facing direction until exiting the grid.
    /// </summary>
    public bool IsPathClear(Arrow arrow)
    {
        Vector2Int dir = Arrow.GetGridDirection(arrow.arrowDirection);
        Vector2Int current = arrow.GridCells[0] + dir;

        while (IsInsideGrid(current))
        {
            Arrow occupant = grid[current.x, current.y];
            if (occupant != null && occupant != arrow)
                return false; // Blocked by another arrow's head or tail
            current += dir;
        }

        return true;
    }

    // ---------------- Cleanup ----------------

    public void ClearAllArrows()
    {
        if (arrowsParent != null)
            foreach (Transform child in arrowsParent)
                Destroy(child.gameObject);

        ClearAllDots();
        ClearAllGridLines();

        if (grid != null)
            System.Array.Clear(grid, 0, grid.Length);
    }

    // Visualize the grid in the Unity Scene view
    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 1f, 1f, 0.25f);
        Vector2 offset = new Vector2(-(width - 1) * cellSize * 0.5f, -(height - 1) * cellSize * 0.5f);

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                Vector3 pos = new Vector3(offset.x + x * cellSize, offset.y + y * cellSize, 0f);
                Gizmos.DrawWireCube(pos, Vector3.one * (cellSize * 0.9f));
            }
        }
    }
}