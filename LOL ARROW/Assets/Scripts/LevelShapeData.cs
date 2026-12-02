using UnityEngine;

[CreateAssetMenu(fileName = "NewLevelShape", menuName = "ArrowOut/Level Shape")]
public class LevelShapeData : ScriptableObject
{
    public string shapeName;
    [Tooltip("Black/transparent pixels = void. White pixels = playable grid cells.")]
    public Texture2D shapeMask;

    public bool[,] GetValidMask(out int width, out int height)
    {
        width = shapeMask.width;
        height = shapeMask.height;
        bool[,] mask = new bool[width, height];

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                // White or opaque pixels are valid playable cells
                Color c = shapeMask.GetPixel(x, y);
                mask[x, y] = c.a > 0.5f && c.grayscale > 0.5f;
            }
        }
        return mask;
    }
}