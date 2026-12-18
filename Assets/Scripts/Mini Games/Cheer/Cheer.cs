using UnityEngine;
using UnityEngine.UI;


[System.Serializable]
public struct ComboSprite
{
    public CheerCombo combo;
    public Sprite sprite;
}

public class Cheer : MonoBehaviour
{
    [Header("Scene UI Image")]
    [Tooltip("Drag in your UI Image component here (the one that will display the cheer pose).")]
    [SerializeField] private Image characterImage;

    [Header("Assign one sprite per combo below")]
    [Tooltip("Make sure your assets are imported as 'Sprite (2D and UI)'")]
    [SerializeField] private ComboSprite[] comboSprites;

    [Header("Fail State")]
    [SerializeField] private Sprite failSprite;

    [Header("Sizing")]
    [Tooltip("Height every pose is drawn at; width follows the sprite's aspect ratio. 0 = use the Image's height at startup. " +
             "Poses are sized this way rather than at native size because some characters' art is exported at a different resolution.")]
    [SerializeField] private float displayHeight = 0f;

    void Awake()
    {
        if (displayHeight <= 0f && characterImage != null)
            displayHeight = characterImage.rectTransform.rect.height;
    }

    /// <summary>
    /// Call this at runtime to pick which combo to show.
    /// </summary>
    public void SetCombo(CheerCombo combo)
    {
        // linear search is fine here—only 7 entries
        for (int i = 0; i < comboSprites.Length; i++)
        {
            if (comboSprites[i].combo == combo)
            {
                ApplySprite(comboSprites[i].sprite);
                return;
            }
        }
        Debug.LogWarning($"[Cheer] No sprite assigned for combo {combo}");
    }

    public void ShowFail()
    {
        if (failSprite == null) return;
        ApplySprite(failSprite);
    }

    void ApplySprite(Sprite s)
    {
        characterImage.sprite = s;
        if (s == null || displayHeight <= 0f || s.rect.height <= 0f)
        {
            characterImage.SetNativeSize();
            return;
        }
        var rt = characterImage.rectTransform;
        rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, displayHeight);
        rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, displayHeight * s.rect.width / s.rect.height);
    }
}
