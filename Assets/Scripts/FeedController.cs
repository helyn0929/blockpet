using UnityEngine;

public class FeedController : MonoBehaviour
{
    [Header("真正的那隻狗 (PetBase)")]
    public Transform pet;
    public Animator petAnimator;
    
    [Header("那張會飛的照片 (FlyingPhoto)")]
    public GameObject flyingPhotoObject; 

    [Header("UI 引用")]
    public AlbumUI albumUI;
    public GameObject feedButton;   
    public GameObject fedText;     

    private Vector3 _petStartPos;

    void Awake()
    {
        // 紀錄初始位置，防止連續點擊導致位置偏移
        if (pet != null) _petStartPos = pet.position;
    }

    /// <summary>fisheye＝相機開了魚眼：辨識用的是沒有變形的原圖，照片存原圖＋標記（5.27 ③）。</summary>
    public void FeedWithPhoto(Texture2D photo, bool fisheye = false)
    {
        if (photo == null)
        {
            Debug.LogWarning("[FeedController] FeedWithPhoto called with null photo");
            return;
        }
        if (SaveManager.Instance == null)
        {
            Debug.LogWarning("[FeedController] SaveManager.Instance is null, cannot save photo.");
            return;
        }

        // 1. 觸發動畫
        if (petAnimator != null) petAnimator.SetTrigger("Eat");

        // 照片辨識（第 3 步），類別跟著照片存、分享到營地
        var vision = BlockPet.Vision.PhotoClassifier.Instance != null ? BlockPet.Vision.PhotoClassifier.Instance.Classify(photo) : default;
        if (vision.Ok) Debug.Log($"[FeedController] 照片辨識：{vision.category}（{vision.confidence:P0}）");
        SaveManager.Instance.SavePhoto(photo, vision.category, vision.confidence, fisheye);

        // 2. 顯示飛行的照片：回到首頁時照片從畫面中間縮小飛到寵物身上、寵物吃掉翻跟斗（2026-12-11，HandController）
        if (flyingPhotoObject != null) flyingPhotoObject.SetActive(true);
        var hand = FindObjectOfType<BlockPet.Hand.HandController>();
        if (hand != null) hand.PlayCameraFeed(photo);

        // 3. 存入資料並更新相簿 UI(short memory)
        //if (AlbumManager.Instance != null) AlbumManager.Instance.AddPhoto(photo);
        //if (albumUI != null) albumUI.AddPhotoItem(photo);

        // 4. 執行餵食回饋 (僅跳動)
        ApplyFeedEffect();
    }

    void ApplyFeedEffect()
    {
        if (pet == null) return;
        
        // 跳動效果：使用絕對座標，確保狗狗會回到正確位置
        pet.position = _petStartPos + Vector3.up * 0.2f;
        Invoke(nameof(ResetPetPos), 0.2f);

        // UI 狀態切換
        if(feedButton != null) feedButton.SetActive(false);
        if(fedText != null) fedText.SetActive(true);
        
        // 1.5 秒後重置按鈕，可以繼續拍照
        Invoke(nameof(ResetFlow), 1.5f);
    }

    void ResetPetPos() => pet.position = _petStartPos;

    void ResetFlow()
    {
        if(feedButton != null) feedButton.SetActive(true);
        if(fedText != null) fedText.SetActive(false);
    }
}