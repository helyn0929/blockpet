using BlockPet.Hand;
using BlockPet.UI.Home;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 相機畫面底部三顆（設計文件 5.27「12-11」，2026-12-11；設計稿 CameraView）：外觀和首頁底部（5.25）同一套、同樣大小。
/// 只換外觀和位置：三顆按了還是走原本的 OnChatButtonPressed（左）、OnCameraButtonPressed（中）、OnAlbumButtonPressed（右），
/// 行為完全不變；場景裡原本的三顆在相機模式藏起來（首頁模式照舊）。
/// - 整排寬 290、左右各留 50，三顆中心距畫面底 72（設計單位，依螢幕寬等比縮放，和取景框一樣），左右兩顆貼齊兩端。
/// - 拍照中：左翻轉鏡頭（前後鏡頭同一個圖示）、中快門、右退出。
/// - 拍完：左邊藏起來、中間換成「餵給寵物」（紅圓＋白色刀叉）、右邊換成「重拍」（2026-12-11 使用者決定）。
/// </summary>
public partial class CameraUIManager
{
    const float BarDesignW = 390f, BarW = 290f, BarCenterFromBottom = 72f;
    const float SideSize = 50f, ShutterSize = 72f;

    Canvas _barCanvas;
    RectTransform _barRoot, _barRow;
    Button _barFlip, _barShutter, _barExit;
    Image _barShutterImg, _barExitIcon;
    Home9Skin _barSkin;

    void BuildCameraBar()
    {
        _barSkin = Home9Skin.Load();
        var go = new GameObject("CameraBottomBar (runtime)", typeof(RectTransform));
        _barCanvas = go.AddComponent<Canvas>();
        _barCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _barCanvas.sortingOrder = 11; // 和取景框一樣：相機畫面（場景 Canvas 0、狀態欄 10）之上
        go.AddComponent<GraphicRaycaster>();
        _barRoot = (RectTransform)go.transform;

        // 整排以設計單位建立，再依螢幕寬等比縮放；用底部錨點，各種高度的手機都貼底
        _barRow = new GameObject("Row", typeof(RectTransform)).GetComponent<RectTransform>();
        _barRow.SetParent(_barRoot, false);
        _barRow.anchorMin = _barRow.anchorMax = new Vector2(0.5f, 0f);
        _barRow.pivot = new Vector2(0.5f, 0.5f);
        _barRow.sizeDelta = new Vector2(BarW, ShutterSize);

        // 左：翻轉鏡頭（50 毛玻璃圓＋繞圈箭頭 28）
        _barFlip = GlassButton("Flip", -(BarW - SideSize) / 2f, out _);
        BarIcon(_barFlip.transform, _barSkin != null ? _barSkin.iconFlip : null, 28f);
        _barFlip.onClick.AddListener(OnChatButtonPressed);

        // 中：快門（72 紅圓，圖含白邊和相機；陰影 0 6 14 rgba(30,30,20,0.4)）
        var mid = BarPlace("Shutter", 0f, ShutterSize);
        UIShapes.AddShadow(mid, new Color(0.12f, 0.12f, 0.08f, 0.4f), ShutterSize / 2f, 14f, 6f);
        _barShutterImg = BarFill(mid).gameObject.AddComponent<Image>(); // 底圖放在陰影後面的子物件，陰影才在下面
        if (_barSkin == null || _barSkin.buttonCamera == null) _barShutterImg.color = new Color(0.91f, 0.42f, 0.31f); // 沒有素材：先用紅色圓（不該發生）
        _barShutter = mid.gameObject.AddComponent<Button>();
        _barShutter.targetGraphic = _barShutterImg;
        _barShutter.transition = Selectable.Transition.None;
        mid.gameObject.AddComponent<ButtonScalePress>();
        _barShutter.onClick.AddListener(OnCameraButtonPressed);

        // 右：退出（50 毛玻璃圓＋叉叉 26）；拍完換成重拍（繞圈箭頭 28）
        _barExit = GlassButton("Exit", (BarW - SideSize) / 2f, out _);
        _barExitIcon = BarIcon(_barExit.transform, null, 26f);
        _barExit.onClick.AddListener(OnAlbumButtonPressed);

        _barCanvas.gameObject.SetActive(false);
    }

    /// <summary>每格：相機模式才顯示；照模式換圖、跟著原本按鈕能不能按。</summary>
    void UpdateCameraBar()
    {
        if (_barCanvas == null) return;
        bool show = mode != UIMode.Home;
        if (_barCanvas.gameObject.activeSelf != show) _barCanvas.gameObject.SetActive(show);
        if (!show) return;

        float k = _barRoot.rect.width / BarDesignW;
        _barRow.localScale = Vector3.one * k;
        _barRow.anchoredPosition = new Vector2(0f, BarCenterFromBottom * k);

        bool taken = mode == UIMode.PhotoTaken;
        _barFlip.gameObject.SetActive(!taken);
        var shutterSprite = _barSkin == null ? null : (taken ? _barSkin.buttonFeed : _barSkin.buttonCamera);
        if (shutterSprite != null && _barShutterImg.sprite != shutterSprite) _barShutterImg.sprite = shutterSprite;

        var exitSprite = _barSkin == null ? null : (taken ? _barSkin.iconRetake : _barSkin.iconClose);
        if (exitSprite != null && _barExitIcon.sprite != exitSprite)
        {
            _barExitIcon.sprite = exitSprite;
            float s = taken ? 28f : 26f;
            _barExitIcon.rectTransform.sizeDelta = new Vector2(s, s);
            _barExitIcon.enabled = true;
        }

        // 能不能按跟著原本的三顆（切鏡頭中、拍完後左邊不能按…都照舊）
        Mirror(_barFlip, chatButton);
        Mirror(_barShutter, cameraButton);
        Mirror(_barExit, albumButton);
    }

    static void Mirror(Button to, Button from)
    {
        if (to != null && from != null && to.interactable != from.interactable) to.interactable = from.interactable;
    }

    RectTransform BarPlace(string name, float centerX, float size)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(_barRow, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(centerX, 0f);
        rt.sizeDelta = new Vector2(size, size);
        return rt;
    }

    /// <summary>50 毛玻璃圓（同首頁相簿／聊天：圖 home_btn_round＝底 #FFF8EC 72%＋邊白 85%；陰影 0 3 8 rgba(30,40,20,0.22)）。</summary>
    Button GlassButton(string name, float centerX, out Image bg)
    {
        var rt = BarPlace(name, centerX, SideSize);
        UIShapes.AddShadow(rt, new Color(0.12f, 0.16f, 0.08f, 0.22f), SideSize / 2f, 8f, 3f);
        var glass = new Color(1f, 0.973f, 0.925f, 0.72f);
        if (_barSkin != null && _barSkin.buttonRound != null)
        {
            bg = BarFill(rt).gameObject.AddComponent<Image>();
            bg.sprite = _barSkin.buttonRound;
        }
        else
        {
            bg = UIShapes.AddRounded(BarFill(rt).gameObject, glass, SideSize / 2f);
            UIShapes.AddThinRing(BarFill(rt).gameObject, new Color(1f, 1f, 1f, 0.85f), SideSize / 2f).raycastTarget = false;
        }
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        b.transition = Selectable.Transition.None;
        rt.gameObject.AddComponent<ButtonScalePress>(); // 按下縮一點，同首頁
        return b;
    }

    /// <summary>撐滿按鈕的子物件（畫在之前加的陰影上面）。</summary>
    static RectTransform BarFill(RectTransform parent)
    {
        var rt = new GameObject("Bg", typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return rt;
    }

    static Image BarIcon(Transform parent, Sprite sprite, float size)
    {
        var rt = new GameObject("Icon", typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(size, size);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.raycastTarget = false;
        img.enabled = sprite != null;
        return img;
    }

    void OnDestroyCameraBar()
    {
        if (_barCanvas != null) Destroy(_barCanvas.gameObject);
    }
}
