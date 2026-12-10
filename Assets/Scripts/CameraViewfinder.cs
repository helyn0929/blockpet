using BlockPet.Hand;
using BlockPet.Home;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 相機取景框（設計文件 5.27 的 2026-12-11 改版；設計稿「拍照畫面」CameraView，畫框 390×848）：
/// - 取景框 340×340、左上 (25, 185)、水平置中；白邊 4、圓角 26、陰影 0 6 18 rgba(10,20,30,0.35)；框裡底色 #3A3A36。
/// - 相機預覽（CameraController 的 RawImage）搬進框裡，照框的圓角裁掉；拍好、送出前的照片也在框裡。
/// - 縮放鈕在框裡底部置中、離框底 12：一排高 46、左右留 6、間距 2。
///   選到的直徑 38、底 rgba(40,40,40,0.45)、字 #F6C945 13 Black、寫「1×」；沒選到的直徑 30、透明底、白字 12 Black、只寫數字。
///   字都有陰影 0 1 3 rgba(0,0,0,0.6)。按鈕照手機的鏡頭（<see cref="CameraLensRules"/>），只在預覽時出現、切鏡頭中不能點。
/// - 取代舊的鏡頭列（CameraLensBar：框外的魚眼＋1×2×3×）。由 CameraController 自動掛上，介面在執行時建立。
/// </summary>
public class CameraViewfinder : MonoBehaviour
{
    const float DesignW = 390f;
    const float FrameX = 25f, FrameY = 185f, FrameSize = 340f, Border = 4f, Radius = 26f;
    const float RowBottom = 12f, RowH = 46f, RowPad = 6f, RowGap = 2f;
    const float BtnOn = 38f, BtnOff = 30f, FontOn = 13f, FontOff = 12f;
    static readonly Color Yellow = new Color(0xF6 / 255f, 0xC9 / 255f, 0x45 / 255f);
    static readonly Color OnBg = new Color(40f / 255f, 40f / 255f, 40f / 255f, 0.45f);
    static readonly Color Inside = new Color(0x3A / 255f, 0x3A / 255f, 0x36 / 255f);

    CameraController _cam;
    Canvas _canvas;
    RectTransform _root, _frame, _row;
    RawImage _preview;
    TMP_FontAsset _font;
    Material _shadowMat;
    readonly System.Collections.Generic.List<(RectTransform rt, Image bg, TMP_Text text)> _btns =
        new System.Collections.Generic.List<(RectTransform, Image, TMP_Text)>();
    string _shown;

    public void Init(CameraController cam, RawImage preview)
    {
        _cam = cam;
        _preview = preview;
        var skin = BlockPet.UI.Polaroid.PolaroidSkin.Load();
        _font = skin != null ? skin.font : null;
        Build();
    }

    void OnDestroy()
    {
        if (_canvas != null) Destroy(_canvas.gameObject);
        if (_shadowMat != null) Destroy(_shadowMat);
    }

    void LateUpdate()
    {
        if (_cam == null || _canvas == null) return;
        bool show = _preview != null && _preview.gameObject.activeSelf && _cam.IsCameraActive();
        if (_canvas.gameObject.activeSelf != show) _canvas.gameObject.SetActive(show);
        if (!show) return;

        float k = _root.rect.width / DesignW;
        _frame.localScale = Vector3.one * k;
        _frame.anchoredPosition = new Vector2(0f, -FrameY * k);

        bool zoomRow = _cam.CurrentState == CameraState.Preview;
        if (_row.gameObject.activeSelf != zoomRow) _row.gameObject.SetActive(zoomRow);
        if (zoomRow) Refresh();
    }

    void Refresh()
    {
        var set = _cam.LensSet;
        var presets = CameraLensRules.Presets(set);
        float zoom = _cam.Zoom;
        int sel = CameraLensRules.Selected(set, zoom);
        string key = presets.Length + "|" + sel + "|" + CameraLensRules.Label(set, sel, zoom) + "|" + (presets.Length > 0 ? presets[presets.Length - 1] : 0f);
        if (key == _shown) return;
        _shown = key;

        while (_btns.Count < presets.Length) _btns.Add(MakeButton(_btns.Count));
        float total = RowPad * 2f + RowGap * (presets.Length - 1);
        for (int i = 0; i < presets.Length; i++) total += i == sel ? BtnOn : BtnOff;
        _row.sizeDelta = new Vector2(total, RowH);

        float x = RowPad;
        for (int i = 0; i < _btns.Count; i++)
        {
            var b = _btns[i];
            bool used = i < presets.Length;
            b.rt.gameObject.SetActive(used);
            if (!used) continue;
            bool on = i == sel;
            float size = on ? BtnOn : BtnOff;
            b.rt.sizeDelta = new Vector2(size, size);
            b.rt.anchoredPosition = new Vector2(x + size / 2f, 0f);
            x += size + RowGap;
            b.bg.color = on ? OnBg : new Color(0f, 0f, 0f, 0f);
            b.text.color = on ? Yellow : Color.white;
            b.text.fontSize = on ? FontOn : FontOff;
            b.text.text = CameraLensRules.Label(set, i, zoom);
        }
    }

    // ─── 建立介面 ──────────────────────────────────────────────────

    void Build()
    {
        var go = new GameObject("CameraViewfinder (runtime)", typeof(RectTransform));
        _canvas = go.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 11; // 相機畫面（場景 Canvas 0、狀態欄 10）之上，和舊鏡頭列一樣
        go.AddComponent<GraphicRaycaster>();
        _root = (RectTransform)go.transform;

        // 取景框：以設計單位建立，再整個依螢幕寬等比縮放
        _frame = new GameObject("Frame", typeof(RectTransform)).GetComponent<RectTransform>();
        _frame.SetParent(_root, false);
        _frame.anchorMin = _frame.anchorMax = new Vector2(0.5f, 1f);
        _frame.pivot = new Vector2(0.5f, 1f);
        _frame.sizeDelta = new Vector2(FrameSize, FrameSize); // 左 25＝(390−340)/2，水平置中

        UIShapes.AddShadow(_frame, new Color(10f / 255f, 20f / 255f, 30f / 255f, 0.35f), Radius, 18f, 6f);
        UIShapes.AddRounded(Stretch(_frame, "Border", 0f).gameObject, Color.white, Radius).raycastTarget = false;

        var inner = Stretch(_frame, "Inside", Border);
        var maskImg = UIShapes.AddRounded(inner.gameObject, Inside, Radius - Border);
        maskImg.raycastTarget = false;
        inner.gameObject.AddComponent<Mask>().showMaskGraphic = true;

        if (_preview != null)
        {
            var rt = _preview.rectTransform;
            rt.SetParent(inner, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            rt.localPosition = Vector3.zero;
            rt.localRotation = Quaternion.identity;
            rt.localScale = Vector3.one;
            _preview.raycastTarget = false;
        }

        // 縮放鈕一排：框裡底部置中、離框底 12
        _row = new GameObject("ZoomRow", typeof(RectTransform)).GetComponent<RectTransform>();
        _row.SetParent(inner, false);
        _row.anchorMin = _row.anchorMax = new Vector2(0.5f, 0f);
        _row.pivot = new Vector2(0.5f, 0f);
        _row.anchoredPosition = new Vector2(0f, RowBottom);
        _row.sizeDelta = new Vector2(BtnOn + RowPad * 2f, RowH);

        if (_font != null)
        {
            _shadowMat = new Material(_font.material);
            _shadowMat.EnableKeyword(ShaderUtilities.Keyword_Underlay);
            _shadowMat.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.6f));
            _shadowMat.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.4f);
            _shadowMat.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.6f);
        }
        go.SetActive(false);
    }

    (RectTransform, Image, TMP_Text) MakeButton(int index)
    {
        var rt = new GameObject("Zoom" + index, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(_row, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(BtnOff, BtnOff);
        var bg = UIShapes.AddRounded(rt.gameObject, new Color(0f, 0f, 0f, 0f), BtnOn); // 半徑大於邊長一半 → 圓形
        bg.raycastTarget = true;

        var t = new GameObject("Text", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        t.rectTransform.SetParent(rt, false);
        t.rectTransform.anchorMin = Vector2.zero;
        t.rectTransform.anchorMax = Vector2.one;
        t.rectTransform.offsetMin = t.rectTransform.offsetMax = Vector2.zero;
        if (_font != null) t.font = _font;
        if (_shadowMat != null) t.fontSharedMaterial = _shadowMat;
        t.fontSize = FontOff;
        t.alignment = TextAlignmentOptions.Center;
        t.enableWordWrapping = false;
        t.overflowMode = TextOverflowModes.Overflow;
        t.raycastTarget = false;

        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = bg;
        b.transition = Selectable.Transition.None;
        int i = index;
        b.onClick.AddListener(() => { if (_cam != null) _cam.PickPreset(i); _shown = null; });
        return (rt, bg, t);
    }

    static RectTransform Stretch(Transform parent, string name, float inset)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(inset, inset);
        rt.offsetMax = new Vector2(-inset, -inset);
        return rt;
    }
}
