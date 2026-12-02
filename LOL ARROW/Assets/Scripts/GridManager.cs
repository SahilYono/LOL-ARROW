using System.Collections.Generic;
using UnityEngine;

public class GridManager : MonoBehaviour
{
    [Header("Grid Settings")]
    public int width = 5;
    public int height = 7;
    public float cellSize = 1.2f;

    // Tracks which arrow occupies each cell (null = empty)
    private Arrow[,] grid;
    private Vector2 originOffset;

    public void InitializeGrid(int gridWidth, int gridHeight, float spacing)
    {
        width = gridWidth;
        height = gridHeight;
        cellSize = spacing;
        grid = new Arrow[width, height];

        // Center the grid around (0, 0)
        originOffset = new Vector2(
            -(width - 1) * cellSize * 0.5f,
            -(height - 1) * cellSize * 0.5f
        );
    }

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
            {
                return false; // Blocked by another arrow's head or tail
            }
            current += dir;
        }

        return true;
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