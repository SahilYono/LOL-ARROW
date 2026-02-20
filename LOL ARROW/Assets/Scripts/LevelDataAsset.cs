using UnityEngine;
using System.Collections.Generic;

[System.Serializable]
public class ArrowData
{
    public List<Vector2Int> path = new List<Vector2Int>();
    public Color color = Color.blue;
    public int headDirection = 0; // 0=up, 1=right, 2=down, 3=left
}

[System.Serializable]
public class LevelData
{
    public int levelNumber;
    public List<ArrowData> arrows = new List<ArrowData>();
}

[CreateAssetMenu(fileName = "NewLevel", menuName = "Snake Arrow/Level Data")]
public class LevelDataAsset : ScriptableObject
{
    public LevelData levelData = new LevelData();
}