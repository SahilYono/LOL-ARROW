using System.Collections.Generic;
using UnityEngine;

public class LevelGenerator : MonoBehaviour
{
    [Header("References")]
    public GridManager gridManager;
    public GameManager gameManager;
    public GameObject arrowPrefab;

    [Header("Grid Size")]
    public int gridWidth = 5;
    public int gridHeight = 7;
    public float spacing = 1.2f;

    [Header("Difficulty")]
    [Range(1, 10)] public int difficultyLevel = 1;
    public int minTailSegments = 1;
    public int maxTailSegments = 3;

    private struct ArrowBlueprint
    {
        public List<Vector2Int> cells;
        public Arrow.Direction direction;
    }

    public void GenerateSolvableLevel()
    {
        ClearExistingArrows();
        gridManager.InitializeGrid(gridWidth, gridHeight, spacing);

        List<ArrowBlueprint> validBlueprints = BuildGuaranteedSolvableLayout();

        // Spawn the verified arrows
        foreach (var bp in validBlueprints)
        {
            GameObject arrowObj = Instantiate(arrowPrefab, transform);
            Arrow arrowComp = arrowObj.GetComponent<Arrow>();

            arrowComp.Initialize(bp.cells, bp.direction, gridManager, gameManager);
            gridManager.OccupyCells(bp.cells, arrowComp);
            gameManager.RegisterArrow(arrowComp);
        }
    }

    private List<ArrowBlueprint> BuildGuaranteedSolvableLayout()
    {
        bool[,] occupied = new bool[gridWidth, gridHeight];
        List<ArrowBlueprint> blueprints = new List<ArrowBlueprint>();

        // Normalize difficulty from 1..10 to 0.0..1.0
        float t = Mathf.InverseLerp(1f, 10f, difficultyLevel);

        int totalCells = gridWidth * gridHeight;
        float fillRatio = Mathf.Lerp(0.18f, 0.45f, t);
        int targetCount = Mathf.Max(4, Mathf.RoundToInt(totalCells * fillRatio));
        int dynamicMaxTail = Mathf.RoundToInt(Mathf.Lerp(minTailSegments + 1, maxTailSegments + 2, t));

        List<Vector2Int> allCells = new List<Vector2Int>();
        for (int x = 0; x < gridWidth; x++)
            for (int y = 0; y < gridHeight; y++)
                allCells.Add(new Vector2Int(x, y));

        // Do 2 passes over the grid so high difficulties pack tightly without deadlocks
        for (int pass = 0; pass < 2; pass++)
        {
            SortCellsCenterOut(allCells);

            foreach (var startCell in allCells)
            {
                if (blueprints.Count >= targetCount) break;
                if (occupied[startCell.x, startCell.y]) continue;

                // 1. Grow a non-overlapping snake path
                List<Vector2Int> path = new List<Vector2Int> { startCell };
                occupied[startCell.x, startCell.y] = true;

                int desiredTailLength = Random.Range(minTailSegments, dynamicMaxTail + 1);
                Vector2Int current = startCell;

                for (int s = 0; s < desiredTailLength; s++)
                {
                    List<Vector2Int> neighbors = GetEmptyNeighbors(current, occupied);
                    if (neighbors.Count == 0) break;

                    Vector2Int next = neighbors[Random.Range(0, neighbors.Count)];
                    path.Add(next);
                    occupied[next.x, next.y] = true;
                    current = next;
                }

                // Reject if too short
                if (path.Count - 1 < minTailSegments)
                {
                    FreeCells(path, occupied);
                    continue;
                }

                // 2. Try adding the snake as-is
                if (TryAddIfSolvable(path, blueprints))
                {
                    continue;
                }

                // 3. If it caused a deadlock, try reversing head & tail
                List<Vector2Int> reversedPath = new List<Vector2Int>(path);
                reversedPath.Reverse();

                if (TryAddIfSolvable(reversedPath, blueprints))
                {
                    continue;
                }

                // 4. Neither orientation is solvable — undo and move on
                FreeCells(path, occupied);
            }
        }

        return blueprints;
    }
    private void SortCellsCenterOut(List<Vector2Int> cells)
    {
        Vector2 center = new Vector2((gridWidth - 1) * 0.5f, (gridHeight - 1) * 0.5f);

        // Precompute distance + small random jitter so every level has a unique cluster shape
        Dictionary<Vector2Int, float> scores = new Dictionary<Vector2Int, float>(cells.Count);
        foreach (var c in cells)
        {
            float dist = Vector2.Distance(c, center);
            scores[c] = dist + Random.Range(0f, 1.5f);
        }

        cells.Sort((a, b) => scores[a].CompareTo(scores[b]));
    }
    private bool TryAddIfSolvable(List<Vector2Int> path, List<ArrowBlueprint> blueprints)
    {
        Arrow.Direction dir = PickValidDirection(path);

        // Prevent a curled snake from pointing directly into its own body
        if (PointsIntoOwnBody(path, dir))
            return false;

        ArrowBlueprint candidate = new ArrowBlueprint { cells = path, direction = dir };
        blueprints.Add(candidate);

        if (IsLayoutSolvable(blueprints))
        {
            return true;
        }

        // Revert if adding this snake created a deadlock
        blueprints.RemoveAt(blueprints.Count - 1);
        return false;
    }

    private bool PointsIntoOwnBody(List<Vector2Int> path, Arrow.Direction dir)
    {
        Vector2Int step = Arrow.GetGridDirection(dir);
        Vector2Int curr = path[0] + step;

        while (curr.x >= 0 && curr.x < gridWidth && curr.y >= 0 && curr.y < gridHeight)
        {
            if (path.Contains(curr))
                return true;
            curr += step;
        }

        return false;
    }

    private void FreeCells(List<Vector2Int> cells, bool[,] occupied)
    {
        foreach (var c in cells)
            occupied[c.x, c.y] = false;
    }

    private Arrow.Direction PickValidDirection(List<Vector2Int> path)
    {
        if (path.Count > 1)
        {
            Vector2Int forward = path[0] - path[1];

            if (forward == Vector2Int.up) return Arrow.Direction.Up;
            if (forward == Vector2Int.down) return Arrow.Direction.Down;
            if (forward == Vector2Int.left) return Arrow.Direction.Left;
            if (forward == Vector2Int.right) return Arrow.Direction.Right;
        }

        return (Arrow.Direction)Random.Range(0, 4);
    }

    /// <summary>
    /// Simulates solving the puzzle. Returns true only if every arrow can be removed.
    /// </summary>
    private bool IsLayoutSolvable(List<ArrowBlueprint> blueprints)
    {
        int[,] simGrid = new int[gridWidth, gridHeight];
        for (int x = 0; x < gridWidth; x++)
            for (int y = 0; y < gridHeight; y++)
                simGrid[x, y] = -1;

        for (int i = 0; i < blueprints.Count; i++)
        {
            foreach (var c in blueprints[i].cells)
                simGrid[c.x, c.y] = i;
        }

        bool[] removed = new bool[blueprints.Count];
        int removedCount = 0;
        bool progress = true;

        while (progress)
        {
            progress = false;

            for (int i = 0; i < blueprints.Count; i++)
            {
                if (removed[i]) continue;

                if (CanBlueprintEscape(blueprints[i], i, simGrid))
                {
                    removed[i] = true;
                    removedCount++;
                    progress = true;

                    foreach (var c in blueprints[i].cells)
                        simGrid[c.x, c.y] = -1;
                }
            }
        }

        return removedCount == blueprints.Count;
    }

    private bool CanBlueprintEscape(ArrowBlueprint bp, int id, int[,] simGrid)
    {
        Vector2Int dir = Arrow.GetGridDirection(bp.direction);
        Vector2Int curr = bp.cells[0] + dir;

        while (curr.x >= 0 && curr.x < gridWidth && curr.y >= 0 && curr.y < gridHeight)
        {
            if (simGrid[curr.x, curr.y] != -1 && simGrid[curr.x, curr.y] != id)
                return false;
            curr += dir;
        }

        return true;
    }

    private List<Vector2Int> GetEmptyNeighbors(Vector2Int cell, bool[,] occupied)
    {
        List<Vector2Int> result = new List<Vector2Int>();
        Vector2Int[] dirs = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };

        foreach (var d in dirs)
        {
            Vector2Int n = cell + d;
            if (n.x >= 0 && n.x < gridWidth && n.y >= 0 && n.y < gridHeight && !occupied[n.x, n.y])
            {
                result.Add(n);
            }
        }
        return result;
    }

    private void ClearExistingArrows()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Destroy(transform.GetChild(i).gameObject);
        }
    }

    /*private void ShuffleList<T>(List<T> list)
    {
        for (int i = 0; i < list.Count; i++)
        {
            int r = Random.Range(i, list.Count);
            (list[i], list[r]) = (list[r], list[i]);
        }
    }*/
}