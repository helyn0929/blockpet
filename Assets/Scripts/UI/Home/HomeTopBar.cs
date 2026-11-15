using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Top-left pet avatar on the HomePage.
/// Shows the current pet's sprite (mapped from PetCollectionManager.CurrentPetIndex)
/// and the pet's display name. Tapping it navigates to the Room selection page.
/// Attach to the TopBar GameObject and wire references in the Inspector.
/// </summary>
public class HomeTopBar : MonoBehaviour
{
    [Header("Avatar button (top-left)")]
    [SerializeField] Button avatarButton;
    [SerializeField] Image avatarImage;
    [SerializeField] TextMeshProUGUI petNameLabel;

    [Header("Pet sprites (index matches PetCollectionManager.CurrentPetIndex)")]
    [Tooltip("Assign one sprite per pet index. If index >= array length the last sprite is used.")]
    [SerializeField] Sprite[] petSprites;

    [Header("Navigation")]
    [SerializeField] PageManager pageManager;

    void Awake()
    {
        if (pageManager == null) pageManager = FindObjectOfType<PageManager>(true);
    }

    void OnEnable()
    {
        if (avatarButton != null)
            avatarButton.onClick.AddListener(OnAvatarTapped);

        AvatarManager.OnAvatarChanged += RefreshAvatar;
        RefreshAvatar();
    }

    void OnDisable()
    {
        if (avatarButton != null)
            avatarButton.onClick.RemoveListener(OnAvatarTapped);

        AvatarManager.OnAvatarChanged -= RefreshAvatar;
    }

    /// <summary>寵物圖（與舊頭像同樣的對應方式），給新版頂部狀態欄用。</summary>
    public Sprite GetPetSprite(int petIndex)
    {
        var breed = BlockPet.UI.PetBreedArt.ForCurrentRoom(petIndex); // 品種圖；還是蛋就是蛋（2026-11-15）
        if (breed != null) return breed;
        if (petSprites == null || petSprites.Length == 0) return null;
        return petSprites[Mathf.Abs(petIndex) % petSprites.Length];
    }

    void RefreshAvatar()
    {
        int petIndex = PetCollectionManager.Instance != null
            ? PetCollectionManager.Instance.CurrentPetIndex
            : 0;

        // Set pet sprite — same mapping as RoomUIController (petIndex % length)
        if (avatarImage != null && petSprites != null && petSprites.Length > 0)
        {
            avatarImage.sprite = GetPetSprite(petIndex);
            avatarImage.preserveAspect = true;
        }

        // Set pet name
        if (petNameLabel != null)
        {
            string name = PetCollectionManager.Instance != null
                ? PetCollectionManager.Instance.GetPetDisplayName()
                : "";
            petNameLabel.text = name;
        }
    }

    void OnAvatarTapped()
    {
        if (pageManager == null) pageManager = FindObjectOfType<PageManager>(true);
        pageManager?.ShowPetSettingPage();
    }
}
