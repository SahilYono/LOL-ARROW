using UnityEngine;
using System.Collections.Generic;

public class LevelManager : MonoBehaviour
{
    public int currentLevel = 1;
    public LevelDataAsset[] levelAssets;

    private GridManager gridManager;
    public GameObject snakeArrowPrefab;

    void Start()
    {
        gridManager = FindObjectOfType<GridManager>();
    }

    public void LoadCurrentLevel()
    {
        if (levelAssets == null || levelAssets.Length == 0)
        {
            Debug.LogError("No level assets assigned in LevelManager!");
            return;
        }

        int index = currentLevel - 1;

        if (index < 0 || index >= levelAssets.Length)
        {
            Debug.LogError($"Level {currentLevel} not found! Only {levelAssets.Length} levels exist.");
            return;
        }

        LevelDataAsset asset = levelAssets[index];

        if (asset == null)
        {
            Debug.LogError($"Level {currentLevel} asset is null!");
            return;
        }

        foreach (ArrowData arrowData in asset.levelData.arrows)
        {
            CreateSnakeArrow(arrowData.path, arrowData.color, arrowData.headDirection);
        }

        Debug.Log($"Loaded Level {currentLevel} with {asset.levelData.arrows.Count} arrows.");
    }

    void CreateSnakeArrow(List<Vector2Int> path, Color color, int headDirection)
    {
        GameObject arrowObj = Instantiate(snakeArrowPrefab, Vector3.zero, Quaternion.identity, gridManager.arrowsParent);
        arrowObj.name = $"SnakeArrow_{color}";

        SnakeArrow snake = arrowObj.GetComponent<SnakeArrow>();
        snake.bodyPath = new List<Vector2Int>(path);
        snake.arrowColor = color;
        snake.headDirection = headDirection;
    }

    public void NextLevel()
    {
        currentLevel++;
        if (currentLevel > levelAssets.Length)
            currentLevel = 1;
    }
}