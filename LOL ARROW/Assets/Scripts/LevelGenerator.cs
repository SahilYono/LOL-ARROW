using System.Collections.Generic;
using UnityEngine;

public class LevelGenerator : MonoBehaviour
{
    public enum DifficultyTier
    {
        Easy,
        Medium,
        Hard,
        ExtraHard
    }

    [Header("References")]
    public GridManager gridManager;
    public GameManager gameManager;
    public GameObject arrowPrefab;

    [Header("Grid Size")]
    public int easySquareSize = 5;
    public int defaultGridWidth = 5;
    public int defaultGridHeight = 7;
    public float spacing = 1.2f;

    [Header("Tail Settings")]
    public int minTailSegments = 1;
    public int maxTailSegments = 3;

    [Header("Seed Settings")]
    [Tooltip("Change this number if you ever want to reshuffle all levels globally.")]
    public int globalSeedOffset = 1001;

    [Header("Shapes (Used from Level 11+)")]
    public List<LevelShapeData> availableShapes;

    public DifficultyTier CurrentDifficulty { get; private set; } = DifficultyTier.Easy;

    private int gridWidth;
    private int gridHeight;

    private struct ArrowBlueprint
    {
        public List<Vector2Int> cells;
        public Arrow.Direction direction;
    }

    public DifficultyTier GetDifficultyForLevel(int levelNumber)
    {
        if (levelNumber <= 10) return DifficultyTier.Easy;
        if (levelNumber <= 50) return DifficultyTier.Medium;
        if (levelNumber <= 100) return DifficultyTier.Hard;
        return DifficultyTier.ExtraHard;
    }

    public void GenerateSolvableLevel(int levelNumber = 1)
    {
        ClearExistingArrows();

        // Deterministic RNG locked to this levelNumber
        int levelSeed = (levelNumber * 73856093) ^ globalSeedOffset;
        System.Random rng = new System.Random(levelSeed);

        CurrentDifficulty = GetDifficultyForLevel(levelNumber);
        bool[,] validMask = null;

        if (CurrentDifficulty == DifficultyTier.Easy)
        {
            // Simple square puzzle for Easy levels (1-10)
            gridWidth = easySquareSize;
            gridHeight = easySquareSize;
        }
        else if (availableShapes != null && availableShapes.Count > 0)
        {
            // Pick a random shape for Medium, Hard, and Extra Hard (repeats naturally)
            int shapeIndex = rng.Next(0, availableShapes.Count);
            LevelShapeData selectedShape = availableShapes[shapeIndex];
            validMask = selectedShape.GetValidMask(out gridWidth, out gridHeight);
        }
        else
        {
            gridWidth = defaultGridWidth;
            gridHeight = defaultGridHeight;
        }

        gridManager.InitializeGrid(gridWidth, gridHeight, spacing, validMask);

        List<ArrowBlueprint> validBlueprints = BuildGuaranteedSolvableLayout(validMask, levelNumber, CurrentDifficulty, rng);

        foreach (var bp in validBlueprints)
        {
            GameObject arrowObj = Instantiate(arrowPrefab, transform);
            Arrow arrowComp = arrowObj.GetComponent<Arrow>();

            arrowComp.Initialize(bp.cells, bp.direction, gridManager, gameManager);
            gridManager.OccupyCells(bp.cells, arrowComp);
            gameManager.RegisterArrow(arrowComp);
        }
    }

    private List<ArrowBlueprint> BuildGuaranteedSolvableLayout(bool[,] validMask, int levelNumber, DifficultyTier tier, System.Random rng)
    {
        bool[,] occupied = new bool[gridWidth, gridHeight];
        List<ArrowBlueprint> blueprints = new List<ArrowBlueprint>();
        List<Vector2Int> allCells = new List<Vector2Int>();

        for (int x = 0; x < gridWidth; x++)
        {
            for (int y = 0; y < gridHeight; y++)
            {
                bool isValid = validMask == null || validMask[x, y];
                if (isValid)
                {
                    allCells.Add(new Vector2Int(x, y));
                }
                else
                {
                    occupied[x, y] = true;
                }
            }
        }

        GetTierParameters(levelNumber, tier, out float fillRatio, out int dynamicMaxTail);

        int validCellCount = allCells.Count;
        int targetCount = Mathf.Max(4, Mathf.RoundToInt(validCellCount * fillRatio));

        for (int pass = 0; pass < 2; pass++)
        {
            SortCellsCenterOut(allCells, rng);

            foreach (var startCell in allCells)
            {
                if (blueprints.Count >= targetCount) break;
                if (occupied[startCell.x, startCell.y]) continue;

                List<Vector2Int> path = new List<Vector2Int> { startCell };
                occupied[startCell.x, startCell.y] = true;

                int desiredTailLength = rng.Next(minTailSegments, dynamicMaxTail + 1);
                Vector2Int current = startCell;

                for (int s = 0; s < desiredTailLength; s++)
                {
                    List<Vector2Int> neighbors = GetEmptyNeighbors(current, occupied);
                    if (neighbors.Count == 0) break;

                    Vector2Int next = neighbors[rng.Next(0, neighbors.Count)];
                    path.Add(next);
                    occupied[next.x, next.y] = true;
                    current = next;
                }

                if (path.Count - 1 < minTailSegments)
                {
                    FreeCells(path, occupied);
                    continue;
                }

                if (TryAddIfSolvable(path, blueprints, rng))
                {
                    continue;
                }

                List<Vector2Int> reversedPath = new List<Vector2Int>(path);
                reversedPath.Reverse();

                if (TryAddIfSolvable(reversedPath, blueprints, rng))
                {
                    continue;
                }

                FreeCells(path, occupied);
            }
        }

        return blueprints;
    }

    private void GetTierParameters(int levelNumber, DifficultyTier tier, out float fillRatio, out int dynamicMaxTail)
    {
        switch (tier)
        {
            case DifficultyTier.Easy:
                float easyT = Mathf.InverseLerp(1f, 10f, levelNumber);
                fillRatio = Mathf.Lerp(0.30f, 0.42f, easyT);
                dynamicMaxTail = Mathf.Max(minTailSegments + 1, maxTailSegments);
                break;

            case DifficultyTier.Medium:
                float medT = Mathf.InverseLerp(11f, 50f, levelNumber);
                fillRatio = Mathf.Lerp(0.42f, 0.55f, medT);
                dynamicMaxTail = maxTailSegments + 1;
                break;

            case DifficultyTier.Hard:
                float hardT = Mathf.InverseLerp(51f, 100f, levelNumber);
                fillRatio = Mathf.Lerp(0.55f, 0.65f, hardT);
                dynamicMaxTail = maxTailSegments + 2;
                break;

            case DifficultyTier.ExtraHard:
            default:
                float extraT = Mathf.InverseLerp(101f, 150f, levelNumber);
                fillRatio = Mathf.Lerp(0.65f, 0.75f, extraT);
                dynamicMaxTail = maxTailSegments + 3;
                break;
        }
    }

    private void SortCellsCenterOut(List<Vector2Int> cells, System.Random rng)
    {
        Vector2 center = new Vector2((gridWidth - 1) * 0.5f, (gridHeight - 1) * 0.5f);

        Dictionary<Vector2Int, float> scores = new Dictionary<Vector2Int, float>(cells.Count);
        foreach (var c in cells)
        {
            float dist = Vector2.Distance(c, center);
            float jitter = (float)rng.NextDouble() * 1.5f;
            scores[c] = dist + jitter;
        }

        cells.Sort((a, b) => scores[a].CompareTo(scores[b]));
    }

    private bool TryAddIfSolvable(List<Vector2Int> path, List<ArrowBlueprint> blueprints, System.Random rng)
    {
        Arrow.Direction dir = PickValidDirection(path, rng);

        if (PointsIntoOwnBody(path, dir))
            return false;

        ArrowBlueprint candidate = new ArrowBlueprint { cells = path, direction = dir };
        blueprints.Add(candidate);

        if (IsLayoutSolvable(blueprints))
        {
            return true;
        }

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

    private Arrow.Direction PickValidDirection(List<Vector2Int> path, System.Random rng)
    {
        if (path.Count > 1)
        {
            Vector2Int forward = path[0] - path[1];

            if (forward == Vector2Int.up) return Arrow.Direction.Up;
            if (forward == Vector2Int.down) return Arrow.Direction.Down;
            if (forward == Vector2Int.left) return Arrow.Direction.Left;
            if (forward == Vector2Int.right) return Arrow.Direction.Right;
        }

        return (Arrow.Direction)rng.Next(0, 4);
    }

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
}