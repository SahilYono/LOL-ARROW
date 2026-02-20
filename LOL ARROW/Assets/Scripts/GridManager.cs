using System.Collections.Generic;
using UnityEngine;

public class GridManager : MonoBehaviour
{
    public int gridWidth = 5;
    public int gridHeight = 5;
    public float cellSize = 1f;

    public GameObject snakeArrowPrefab;
    public GameObject dotPrefab;

    public Transform arrowsParent;
    public Transform dotsParent;
    public Transform gridLinesParent;

    private Dictionary<Vector2Int, SnakeArrow> arrowsOnGrid = new Dictionary<Vector2Int, SnakeArrow>();
    private Dictionary<Vector2Int, GameObject> dotsAtPositions = new Dictionary<Vector2Int, GameObject>();

    private bool showGridLines = false;
    private List<GameObject> activeGridLines = new List<GameObject>();

    public void ShowDotAt(Vector2Int gridPos)
    {
        if (dotsAtPositions.ContainsKey(gridPos))
            return;

        Vector3 worldPos = GridToWorld(gridPos.x, gridPos.y);
        GameObject dot = Instantiate(dotPrefab, worldPos, Quaternion.identity, dotsParent);
        dot.transform.localScale = Vector3.one * 0.05f;

        SpriteRenderer sr = dot.GetComponent<SpriteRenderer>();
        if (sr != null)
            sr.color = new Color(0.7f, 0.7f, 0.7f, 0.6f);

        dotsAtPositions[gridPos] = dot;
    }

    public Vector3 GridToWorld(int x, int y)
    {
        float offsetX = (gridWidth - 1) * cellSize / 2f;
        float offsetY = (gridHeight - 1) * cellSize / 2f;
        return new Vector3(x * cellSize - offsetX, y * cellSize - offsetY, 0);
    }

    public bool IsInsideGrid(Vector2Int pos)
    {
        return pos.x >= 0 && pos.x < gridWidth && pos.y >= 0 && pos.y < gridHeight;
    }

    public bool HasArrowAt(Vector2Int pos)
    {
        return arrowsOnGrid.ContainsKey(pos);
    }

    // NEW: Get which arrow is at a position
    public SnakeArrow GetArrowAt(Vector2Int pos)
    {
        if (arrowsOnGrid.ContainsKey(pos))
            return arrowsOnGrid[pos];
        return null;
    }

    public void AddArrowToGrid(Vector2Int pos, SnakeArrow arrow)
    {
        arrowsOnGrid[pos] = arrow;
    }

    public void RemoveArrowFromGrid(Vector2Int pos)
    {
        if (arrowsOnGrid.ContainsKey(pos))
        {
            arrowsOnGrid.Remove(pos);
        }
    }

    public int GetArrowCount()
    {
        HashSet<SnakeArrow> uniqueArrows = new HashSet<SnakeArrow>();

        foreach (var arrow in arrowsOnGrid.Values)
        {
            if (arrow != null && arrow.gameObject != null)
            {
                uniqueArrows.Add(arrow);
            }
        }

        return uniqueArrows.Count;
    }

    public void ToggleGridLines()
    {
        showGridLines = !showGridLines;

        if (showGridLines)
            DrawAllGridLines();
        else
            ClearAllGridLines();
    }

    void DrawAllGridLines()
    {
        ClearAllGridLines();

        HashSet<SnakeArrow> uniqueArrows = new HashSet<SnakeArrow>();
        foreach (var arrow in arrowsOnGrid.Values)
        {
            if (arrow != null && arrow.gameObject != null)
                uniqueArrows.Add(arrow);
        }

        Debug.Log($"Drawing grid lines for {uniqueArrows.Count} arrows");

        foreach (SnakeArrow arrow in uniqueArrows)
        {
            DrawArrowPathLine(arrow);
        }

        Debug.Log($"Total grid lines created: {activeGridLines.Count}");
    }

    void DrawArrowPathLine(SnakeArrow arrow)
    {
        if (arrow == null || arrow.bodyPath.Count == 0) return;

        Vector2Int headPos = arrow.bodyPath[arrow.bodyPath.Count - 1];
        Vector2Int direction = arrow.GetDirectionVector();

        Vector3 startWorld = GridToWorld(headPos.x, headPos.y);

        // Find the furthest position in that direction (even outside grid)
        Vector2Int endPos = headPos;

        // Keep extending until we're way off the grid
        for (int i = 0; i < 10; i++)
        {
            endPos += direction;
        }

        Vector3 endWorld = GridToWorld(endPos.x, endPos.y);

        // If line is too short (head at edge), make it visible anyway
        float minLineLength = cellSize * 2f; // Minimum 2 cells long
        float currentLength = Vector3.Distance(startWorld, endWorld);

        if (currentLength < minLineLength)
        {
            Vector3 lineDir = (endWorld - startWorld).normalized;
            if (lineDir == Vector3.zero)
            {
                // If direction is zero (shouldn't happen), use arrow direction
                lineDir = new Vector3(direction.x, direction.y, 0).normalized;
            }
            endWorld = startWorld + lineDir * minLineLength;
        }

        GameObject lineObj = new GameObject($"GridLine_{headPos.x}_{headPos.y}");
        lineObj.transform.parent = gridLinesParent;

        LineRenderer lr = lineObj.AddComponent<LineRenderer>();
        lr.startWidth = 0.05f; // Slightly thicker so it's more visible
        lr.endWidth = 0.05f;
        lr.positionCount = 2;
        lr.SetPosition(0, startWorld);
        lr.SetPosition(1, endWorld);
        lr.material = new Material(Shader.Find("Sprites/Default"));
        lr.startColor = new Color(0.6f, 0.6f, 0.6f, 0.9f); // Brighter
        lr.endColor = new Color(0.6f, 0.6f, 0.6f, 0.9f);
        lr.sortingOrder = 0; // Behind arrows

        activeGridLines.Add(lineObj);

        Debug.Log($"Grid line drawn for arrow at {headPos}, direction {direction}, length {Vector3.Distance(startWorld, endWorld)}");
    }

    void ClearAllGridLines()
    {
        foreach (GameObject line in activeGridLines)
        {
            if (line != null) Destroy(line);
        }
        activeGridLines.Clear();
    }

    public void HideGridLines()
    {
        if (showGridLines)
        {
            showGridLines = false;
            ClearAllGridLines();
        }
    }

    public void ClearAllArrows()
    {
        foreach (Transform child in arrowsParent)
            Destroy(child.gameObject);

        foreach (Transform child in dotsParent)
            Destroy(child.gameObject);

        ClearAllGridLines();

        arrowsOnGrid.Clear();
        dotsAtPositions.Clear();
    }
}