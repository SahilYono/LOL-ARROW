using UnityEngine;
using UnityEditor;
using System.Collections.Generic;

#if UNITY_EDITOR
public class SimpleLevelEditor : EditorWindow
{
    private int gridWidth = 10;
    private int gridHeight = 10;
    private float cellSize = 40f; // Editor cell size

    private List<ArrowData> currentArrows = new List<ArrowData>();
    private ArrowData currentArrow = null;
    private Color currentColor = Color.blue;
    private int currentHeadDirection = 0;

    private Vector2 scrollPos;
    private LevelDataAsset currentLevelAsset;

    private bool isDrawing = false;
    private HashSet<Vector2Int> occupiedCells = new HashSet<Vector2Int>();

    private string[] directionNames = { "Up ↑", "Right →", "Down ↓", "Left ←" };

    [MenuItem("Tools/Simple Level Editor")]
    public static void ShowWindow()
    {
        GetWindow<SimpleLevelEditor>("Level Editor");
    }

    void OnGUI()
    {
        GUILayout.Label("Snake Arrow Level Editor", EditorStyles.boldLabel);

        EditorGUILayout.Space(10);

        // Load/Save Section
        EditorGUILayout.BeginHorizontal();
        currentLevelAsset = (LevelDataAsset)EditorGUILayout.ObjectField("Level Asset", currentLevelAsset, typeof(LevelDataAsset), false);

        if (GUILayout.Button("Load", GUILayout.Width(60)))
        {
            LoadLevel();
        }
        if (GUILayout.Button("Save", GUILayout.Width(60)))
        {
            SaveLevel();
        }
        if (GUILayout.Button("New", GUILayout.Width(60)))
        {
            CreateNewLevel();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(10);

        // Arrow Drawing Controls
        EditorGUILayout.LabelField("Draw New Arrow", EditorStyles.boldLabel);
        currentColor = EditorGUILayout.ColorField("Arrow Color", currentColor);
        currentHeadDirection = EditorGUILayout.Popup("Head Direction", currentHeadDirection, directionNames);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button(isDrawing ? "Cancel Drawing" : "Start Drawing Arrow"))
        {
            if (isDrawing)
            {
                CancelDrawing();
            }
            else
            {
                StartDrawing();
            }
        }

        if (isDrawing && currentArrow != null && currentArrow.path.Count > 0)
        {
            if (GUILayout.Button("Finish Arrow"))
            {
                FinishDrawing();
            }
        }
        EditorGUILayout.EndHorizontal();

        if (isDrawing)
        {
            EditorGUILayout.HelpBox("Click on grid cells to draw arrow path. Each cell must be adjacent to the previous one.", MessageType.Info);
        }

        EditorGUILayout.Space(10);

        // Validation
        if (GUILayout.Button("Validate Level (Check Rules)"))
        {
            ValidateLevel();
        }

        EditorGUILayout.Space(10);

        // Grid Display
        scrollPos = EditorGUILayout.BeginScrollView(scrollPos);
        DrawGrid();
        EditorGUILayout.EndScrollView();

        EditorGUILayout.Space(10);

        // Arrow List
        EditorGUILayout.LabelField("Current Arrows:", EditorStyles.boldLabel);
        for (int i = 0; i < currentArrows.Count; i++)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.ColorField(GUIContent.none, currentArrows[i].color, false, false, false, GUILayout.Width(40));
            EditorGUILayout.LabelField($"Arrow {i + 1}: {currentArrows[i].path.Count} cells, Dir: {directionNames[currentArrows[i].headDirection]}");
            if (GUILayout.Button("Delete", GUILayout.Width(60)))
            {
                DeleteArrow(i);
            }
            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.Space(10);
        if (GUILayout.Button("Clear All Arrows"))
        {
            if (EditorUtility.DisplayDialog("Clear All", "Delete all arrows?", "Yes", "No"))
            {
                currentArrows.Clear();
                occupiedCells.Clear();
                Repaint();
            }
        }
    }

    void DrawGrid()
    {
        Rect gridRect = GUILayoutUtility.GetRect(gridWidth * cellSize, gridHeight * cellSize);

        // Draw background
        EditorGUI.DrawRect(gridRect, new Color(0.2f, 0.2f, 0.2f));

        // Draw grid lines
        Handles.color = new Color(0.3f, 0.3f, 0.3f);
        for (int x = 0; x <= gridWidth; x++)
        {
            Vector3 start = new Vector3(gridRect.x + x * cellSize, gridRect.y, 0);
            Vector3 end = new Vector3(gridRect.x + x * cellSize, gridRect.y + gridHeight * cellSize, 0);
            Handles.DrawLine(start, end);
        }
        for (int y = 0; y <= gridHeight; y++)
        {
            Vector3 start = new Vector3(gridRect.x, gridRect.y + y * cellSize, 0);
            Vector3 end = new Vector3(gridRect.x + gridWidth * cellSize, gridRect.y + y * cellSize, 0);
            Handles.DrawLine(start, end);
        }

        // Draw existing arrows
        foreach (ArrowData arrow in currentArrows)
        {
            DrawArrow(gridRect, arrow, arrow.color);
        }

        // Draw current arrow being drawn
        if (isDrawing && currentArrow != null)
        {
            DrawArrow(gridRect, currentArrow, currentColor);
        }

        // Handle clicks
        Event e = Event.current;
        if (e.type == EventType.MouseDown && e.button == 0)
        {
            if (gridRect.Contains(e.mousePosition) && isDrawing)
            {
                Vector2Int cell = GetCellFromMouse(e.mousePosition, gridRect);
                AddCellToCurrentArrow(cell);
                e.Use();
            }
        }
    }

    void DrawArrow(Rect gridRect, ArrowData arrow, Color color)
    {
        if (arrow.path.Count == 0) return;

        // Draw path segments
        Handles.color = color;
        for (int i = 0; i < arrow.path.Count - 1; i++)
        {
            Vector3 start = GetCellCenter(gridRect, arrow.path[i]);
            Vector3 end = GetCellCenter(gridRect, arrow.path[i + 1]);
            Handles.DrawLine(start, end, 5f);
        }

        // Draw cells
        foreach (Vector2Int cell in arrow.path)
        {
            Rect cellRect = GetCellRect(gridRect, cell);
            cellRect = new Rect(cellRect.x + 2, cellRect.y + 2, cellRect.width - 4, cellRect.height - 4);
            EditorGUI.DrawRect(cellRect, new Color(color.r, color.g, color.b, 0.3f));
        }

        // Draw head (arrow tip)
        if (arrow.path.Count > 0)
        {
            Vector2Int head = arrow.path[arrow.path.Count - 1];
            Rect headRect = GetCellRect(gridRect, head);
            headRect = new Rect(headRect.x + 5, headRect.y + 5, headRect.width - 10, headRect.height - 10);
            EditorGUI.DrawRect(headRect, color);

            // Draw direction indicator
            Vector3 center = GetCellCenter(gridRect, head);
            Vector3 dirOffset = GetDirectionOffset(arrow.headDirection) * cellSize * 0.3f;
            Handles.color = Color.white;
            Handles.DrawLine(center, center + dirOffset, 3f);
        }
    }

    Vector3 GetDirectionOffset(int dir)
    {
        switch (dir)
        {
            case 0: return Vector3.up;
            case 1: return Vector3.right;
            case 2: return Vector3.down;
            case 3: return Vector3.left;
            default: return Vector3.zero;
        }
    }

    Vector3 GetCellCenter(Rect gridRect, Vector2Int cell)
    {
        return new Vector3(
            gridRect.x + cell.x * cellSize + cellSize / 2,
            gridRect.y + (gridHeight - 1 - cell.y) * cellSize + cellSize / 2,
            0
        );
    }

    Rect GetCellRect(Rect gridRect, Vector2Int cell)
    {
        return new Rect(
            gridRect.x + cell.x * cellSize,
            gridRect.y + (gridHeight - 1 - cell.y) * cellSize,
            cellSize,
            cellSize
        );
    }

    Vector2Int GetCellFromMouse(Vector2 mousePos, Rect gridRect)
    {
        int x = Mathf.FloorToInt((mousePos.x - gridRect.x) / cellSize);
        int y = gridHeight - 1 - Mathf.FloorToInt((mousePos.y - gridRect.y) / cellSize);
        return new Vector2Int(Mathf.Clamp(x, 0, gridWidth - 1), Mathf.Clamp(y, 0, gridHeight - 1));
    }

    void StartDrawing()
    {
        isDrawing = true;
        currentArrow = new ArrowData();
        currentArrow.color = currentColor;
        currentArrow.headDirection = currentHeadDirection;
    }

    void AddCellToCurrentArrow(Vector2Int cell)
    {
        if (currentArrow.path.Count > 0)
        {
            Vector2Int last = currentArrow.path[currentArrow.path.Count - 1];

            // Must be adjacent (not diagonal)
            int dx = Mathf.Abs(cell.x - last.x);
            int dy = Mathf.Abs(cell.y - last.y);

            if ((dx == 1 && dy == 0) || (dx == 0 && dy == 1))
            {
                // Check if cell is already occupied by another arrow
                if (occupiedCells.Contains(cell))
                {
                    EditorUtility.DisplayDialog("Invalid Cell", "This cell is already occupied by another arrow!", "OK");
                    return;
                }

                currentArrow.path.Add(cell);
                Repaint();
            }
            else if (cell == last)
            {
                // Clicked same cell - ignore
                return;
            }
            else
            {
                EditorUtility.DisplayDialog("Invalid Move", "Cells must be adjacent (no diagonals)!", "OK");
            }
        }
        else
        {
            // First cell
            if (occupiedCells.Contains(cell))
            {
                EditorUtility.DisplayDialog("Invalid Cell", "This cell is already occupied by another arrow!", "OK");
                return;
            }
            currentArrow.path.Add(cell);
            Repaint();
        }
    }

    void FinishDrawing()
    {
        if (currentArrow.path.Count < 2)
        {
            EditorUtility.DisplayDialog("Invalid Arrow", "Arrow must have at least 2 cells!", "OK");
            return;
        }

        // Add to occupied cells
        foreach (Vector2Int cell in currentArrow.path)
        {
            occupiedCells.Add(cell);
        }

        currentArrows.Add(currentArrow);
        isDrawing = false;
        currentArrow = null;
        Repaint();
    }

    void CancelDrawing()
    {
        isDrawing = false;
        currentArrow = null;
        Repaint();
    }

    void DeleteArrow(int index)
    {
        // Remove from occupied cells
        foreach (Vector2Int cell in currentArrows[index].path)
        {
            occupiedCells.Remove(cell);
        }

        currentArrows.RemoveAt(index);
        Repaint();
    }

    void CreateNewLevel()
    {
        string path = EditorUtility.SaveFilePanelInProject("Create New Level", "Level_1", "asset", "Create new level asset");
        if (!string.IsNullOrEmpty(path))
        {
            LevelDataAsset asset = CreateInstance<LevelDataAsset>();
            asset.levelData.levelNumber = 1;
            asset.levelData.arrows = new List<ArrowData>();

            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();

            currentLevelAsset = asset;
            currentArrows.Clear();
            occupiedCells.Clear();

            EditorUtility.DisplayDialog("Success", "New level created!", "OK");
        }
    }

    void LoadLevel()
    {
        if (currentLevelAsset == null)
        {
            EditorUtility.DisplayDialog("Error", "No level asset selected!", "OK");
            return;
        }

        currentArrows = new List<ArrowData>(currentLevelAsset.levelData.arrows);

        // Rebuild occupied cells
        occupiedCells.Clear();
        foreach (ArrowData arrow in currentArrows)
        {
            foreach (Vector2Int cell in arrow.path)
            {
                occupiedCells.Add(cell);
            }
        }

        Repaint();
        EditorUtility.DisplayDialog("Success", $"Level {currentLevelAsset.levelData.levelNumber} loaded!", "OK");
    }

    void SaveLevel()
    {
        if (currentLevelAsset == null)
        {
            EditorUtility.DisplayDialog("Error", "No level asset selected! Create a new level first.", "OK");
            return;
        }

        currentLevelAsset.levelData.arrows = new List<ArrowData>(currentArrows);

        EditorUtility.SetDirty(currentLevelAsset);
        AssetDatabase.SaveAssets();

        EditorUtility.DisplayDialog("Success", $"Level {currentLevelAsset.levelData.levelNumber} saved!", "OK");
    }

    void ValidateLevel()
    {
        if (currentArrows.Count == 0)
        {
            EditorUtility.DisplayDialog("Validation", "No arrows in level!", "OK");
            return;
        }

        List<string> errors = new List<string>();

        // Rule 1: No overlapping cells
        HashSet<Vector2Int> allCells = new HashSet<Vector2Int>();
        foreach (ArrowData arrow in currentArrows)
        {
            foreach (Vector2Int cell in arrow.path)
            {
                if (allCells.Contains(cell))
                {
                    errors.Add($"ERROR: Multiple arrows at cell {cell}");
                }
                allCells.Add(cell);
            }
        }

        // Rule 2: No arrows pointing at each other
        Dictionary<Vector2Int, int> headPositions = new Dictionary<Vector2Int, int>();
        for (int i = 0; i < currentArrows.Count; i++)
        {
            if (currentArrows[i].path.Count > 0)
            {
                Vector2Int head = currentArrows[i].path[currentArrows[i].path.Count - 1];
                headPositions[head] = i;
            }
        }

        for (int i = 0; i < currentArrows.Count; i++)
        {
            Vector2Int head = currentArrows[i].path[currentArrows[i].path.Count - 1];
            Vector2Int targetCell = head + GetDirectionVector(currentArrows[i].headDirection);

            if (headPositions.ContainsKey(targetCell))
            {
                int otherArrow = headPositions[targetCell];
                Vector2Int otherDir = GetDirectionVector(currentArrows[otherArrow].headDirection);
                Vector2Int thisDir = GetDirectionVector(currentArrows[i].headDirection);

                // Check if pointing at each other
                if (otherDir == -thisDir)
                {
                    errors.Add($"WARNING: Arrow {i + 1} and Arrow {otherArrow + 1} heads are pointing at each other!");
                }
            }
        }

        // Display results
        if (errors.Count == 0)
        {
            EditorUtility.DisplayDialog("Validation Success", "✓ All rules passed!\n✓ No overlapping arrows\n✓ No heads pointing at each other\n\nLevel is valid!", "OK");
        }
        else
        {
            string errorMsg = string.Join("\n", errors);
            EditorUtility.DisplayDialog("Validation Failed", errorMsg, "OK");
        }
    }

    Vector2Int GetDirectionVector(int dir)
    {
        switch (dir)
        {
            case 0: return Vector2Int.up;
            case 1: return Vector2Int.right;
            case 2: return Vector2Int.down;
            case 3: return Vector2Int.left;
            default: return Vector2Int.zero;
        }
    }
}
#endif