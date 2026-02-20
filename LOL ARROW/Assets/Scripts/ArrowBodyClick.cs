using UnityEngine;

public class ArrowBodyClick : MonoBehaviour
{
    public SnakeArrow parentArrow;

    void OnMouseDown()
    {
        Debug.Log($"Clicked on {gameObject.name}");

        if (parentArrow != null)
        {
            parentArrow.OnArrowClicked();
        }
        else
        {
            Debug.LogError("Parent arrow not assigned!");
        }
    }
}
