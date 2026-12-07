using System;
using System.Collections.Generic;
using BlockPet.Hand;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlockPet.UI.Common
{
    /// <summary>
    /// 小型確認視窗＋提示（2026-12-07 多寵物改版用：進化確認、要現在孵嗎、叫寵物出來選地、地都滿了…）。
    /// 執行時建立，蓋在所有畫面上面；暗色遮罩＋奶油色卡片＋標題＋說明＋直排按鈕（第一顆黃色）。點遮罩＝最後一顆（取消）。
    /// 版面設計稿沒有給，照現有的視窗風格（RoomInfo 改名視窗、復活視窗）【暫定】。
    /// </summary>
    public class PetDialog : MonoBehaviour
    {
        const float DesignW = 390f, CardW = 318f;
        static readonly Color Ink = new Color(0x3A / 255f, 0x2E / 255f, 0x22 / 255f);
        static readonly Color Muted = new Color(0x8A / 255f, 0x6A / 255f, 0x4E / 255f);
        static readonly Color Paper = new Color(1f, 248f / 255f, 236f / 255f);
        static readonly Color Yellow = new Color(0xF6 / 255f, 0xC9 / 255f, 0x45 / 255f);
        static readonly Color YellowEdge = new Color(0xD9 / 255f, 0xA9 / 255f, 0x2C / 255f);
        static readonly Color Line = new Color(0xE8 / 255f, 0xD9 / 255f, 0xC0 / 255f);

        static PetDialog _instance;
        Canvas _canvas;
        RectTransform _root, _card, _toast;
        TMP_Text _toastText;
        CanvasGroup _toastGroup;
        float _toastUntil;
        TMP_FontAsset _font;
        Action<int> _onPick;
        int _cancelIndex;

        public static bool IsOpen => _instance != null && _instance._card != null;

        static PetDialog Instance
        {
            get
            {
                if (_instance != null) return _instance;
                var go = new GameObject("PetDialog (runtime)", typeof(RectTransform));
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<PetDialog>();
                return _instance;
            }
        }

        void Awake()
        {
            _font = BlockPet.UI.Decorate.DecorateSkin.Load()?.font;
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 40; // 圖鑑、商店、進化畫面之上
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(DesignW, 844f);
            scaler.matchWidthOrHeight = 0f;
            gameObject.AddComponent<GraphicRaycaster>();
            _root = (RectTransform)transform;
            BuildToast();
        }

        /// <summary>問一個問題：buttons 由上到下（第一顆黃色主要按鈕），最後一顆當取消（點暗處也是它）。onPick(第幾顆)。</summary>
        public static void Ask(string title, string body, IList<string> buttons, Action<int> onPick) =>
            Instance.Open(title, body, buttons, onPick);

        /// <summary>畫面下方的小提示，2.4 秒後消失。</summary>
        public static void Toast(string text) => Instance.ShowToast(text);

        public static void Close() { if (_instance != null) _instance.CloseCard(); }

        void Open(string title, string body, IList<string> buttons, Action<int> onPick)
        {
            CloseCard();
            _onPick = onPick;
            _cancelIndex = buttons != null && buttons.Count > 0 ? buttons.Count - 1 : -1;

            var dimGo = new GameObject("Dialog", typeof(RectTransform));
            _card = (RectTransform)dimGo.transform;
            _card.SetParent(_root, false);
            _card.anchorMin = Vector2.zero; _card.anchorMax = Vector2.one;
            _card.offsetMin = _card.offsetMax = Vector2.zero;
            var dim = dimGo.AddComponent<Image>();
            dim.color = new Color(0.12f, 0.1f, 0.08f, 0.55f);
            var dimBtn = dimGo.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.AddListener(() => Pick(_cancelIndex));

            int n = buttons != null ? buttons.Count : 0;
            var bodyText = string.IsNullOrEmpty(body) ? null : body;
            float y = 22f;
            var card = Rect(_card, "Card", 0, 0, CardW, 100);
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
            card.pivot = new Vector2(0.5f, 0.5f);
            UIShapes.AddShadow(card, new Color(0.12f, 0.1f, 0.06f, 0.25f), 22, 18, 6);
            var bg = UIShapes.AddRounded(Rect(card, "Bg", 0, 0, CardW, 100).gameObject, Paper, 22);
            bg.gameObject.AddComponent<Button>().transition = Selectable.Transition.None; // 點卡片不關掉

            var t = Label(card, 20, y, CardW - 40f, 30, title ?? "", 19, Ink, TextAlignmentOptions.Center);
            t.fontStyle = FontStyles.Bold;
            t.enableWordWrapping = true;
            float th = Mathf.Max(26f, t.GetPreferredValues(title ?? "", CardW - 40f, 0f).y);
            t.rectTransform.sizeDelta = new Vector2(CardW - 40f, th);
            y += th + 8f;
            if (bodyText != null)
            {
                var b = Label(card, 22, y, CardW - 44f, 20, bodyText, 13, Muted, TextAlignmentOptions.Center);
                b.enableWordWrapping = true;
                float bh = b.GetPreferredValues(bodyText, CardW - 44f, 0f).y;
                b.rectTransform.sizeDelta = new Vector2(CardW - 44f, bh);
                y += bh + 14f;
            }
            else y += 6f;

            for (int i = 0; i < n; i++)
            {
                int idx = i;
                bool primary = i == 0 && n > 1 || n == 1;
                bool cancel = i == n - 1 && n > 1;
                var bt = Rect(card, "Btn" + i, 20, y, CardW - 40f, 44);
                if (primary)
                {
                    UIShapes.AddRounded(Rect(bt, "Edge", 0, 3, CardW - 40f, 44).gameObject, YellowEdge, 14).raycastTarget = false;
                    var f = UIShapes.AddRounded(Rect(bt, "Fill", 0, 0, CardW - 40f, 44).gameObject, Yellow, 14);
                    bt.gameObject.AddComponent<Button>().targetGraphic = f;
                }
                else
                {
                    UIShapes.AddRounded(Rect(bt, "Edge", 0, 0, CardW - 40f, 44).gameObject, cancel ? new Color(0, 0, 0, 0) : Line, 14).raycastTarget = false;
                    var f = UIShapes.AddRounded(Rect(bt, "Fill", 1.5f, 1.5f, CardW - 43f, 41).gameObject, cancel ? new Color(1, 1, 1, 0.001f) : Color.white, 12.5f);
                    bt.gameObject.AddComponent<Button>().targetGraphic = f;
                }
                var lbl = Label(bt, 0, 0, CardW - 40f, 44, buttons[i], 15, cancel ? Muted : Ink, TextAlignmentOptions.Center);
                lbl.fontStyle = primary ? FontStyles.Bold : FontStyles.Normal;
                bt.GetComponent<Button>().onClick.AddListener(() => Pick(idx));
                y += 44f + 10f;
            }
            y += 10f;
            card.sizeDelta = new Vector2(CardW, y);
            ((RectTransform)bg.transform).sizeDelta = new Vector2(CardW, y);
            _toast.SetAsLastSibling();
        }

        void Pick(int i)
        {
            var cb = _onPick;
            CloseCard();
            cb?.Invoke(i);
        }

        void CloseCard()
        {
            _onPick = null;
            if (_card != null) Destroy(_card.gameObject);
            _card = null;
        }

        void BuildToast()
        {
            _toast = Rect(_root, "Toast", 0, 0, 300, 40);
            _toast.anchorMin = _toast.anchorMax = new Vector2(0.5f, 0f);
            _toast.pivot = new Vector2(0.5f, 0f);
            _toast.anchoredPosition = new Vector2(0f, 120f);
            _toastGroup = _toast.gameObject.AddComponent<CanvasGroup>();
            _toastGroup.alpha = 0f;
            _toastGroup.blocksRaycasts = false;
            UIShapes.AddRounded(_toast.gameObject, new Color(0.23f, 0.18f, 0.13f, 0.92f), 20).raycastTarget = false;
            _toastText = Label(_toast, 14, 0, 272, 40, "", 13, Color.white, TextAlignmentOptions.Center);
            _toastText.enableWordWrapping = true;
        }

        void ShowToast(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            _toastText.text = text;
            float w = Mathf.Clamp(_toastText.GetPreferredValues(text).x + 32f, 120f, 340f);
            float h = Mathf.Max(40f, _toastText.GetPreferredValues(text, w - 28f, 0f).y + 18f);
            _toast.sizeDelta = new Vector2(w, h);
            _toastText.rectTransform.sizeDelta = new Vector2(w - 28f, h);
            _toastUntil = Time.unscaledTime + 2.4f;
            _toast.SetAsLastSibling();
        }

        void Update()
        {
            float target = Time.unscaledTime < _toastUntil ? 1f : 0f;
            _toastGroup.alpha = Mathf.MoveTowards(_toastGroup.alpha, target, Time.unscaledDeltaTime * 5f);
        }

        // ─── 小工具（左上角座標，同其他執行時畫面） ───────────────────────────

        static RectTransform Rect(RectTransform parent, string name, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        TMP_Text Label(RectTransform parent, float x, float y, float w, float h, string text, float size, Color color, TextAlignmentOptions align)
        {
            var rt = Rect(parent, "Text", x, y, w, h);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (_font != null) t.font = _font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.enableWordWrapping = false;
            t.raycastTarget = false;
            return t;
        }
    }
}
