using BlockPet.Feed;
using BlockPet.Hand;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlockPet.UI.CoinShop
{
    /// <summary>
    /// 買金幣（設計文件 5.29，2026-12-10；設計稿「金幣與商店入口」→ CoinShop）。
    /// 入口：狀態欄金幣膠囊、商店頁金幣膠囊。從下方滑上來、幾乎全螢幕的面板（上方留 14 看得到營地）。
    /// 金幣包表在 <see cref="CoinPacks"/>；現階段點金幣包只說「購買功能即將開放」、不加金幣（真的付款【未定】，之後接 Apple 內購）。
    /// 標題字型：設計是 Huninn，使用者決定先用現有的 Noto Sans Black（2026-12-10）。
    /// 執行時自己建一個 Screen Space Overlay（39：商店 32、圖鑑 38 之上，提示 PetDialog 40 之下）。
    /// </summary>
    public class CoinShopScreen : MonoBehaviour
    {
        const float DesignW = 390f;
        const float PanelTop = 14f;
        const float PadX = 18f, PadTop = 10f;
        const float Cols = 3f, ColGap = 10f, RowGap = 20f;
        const float CardH = 168f, HotExtra = 20f;

        static readonly Color Ink = Hex(0x3A2E22);
        static readonly Color Paper = Hex(0xFFF8EC);
        static readonly Color CardBg = Hex(0xFFFCF4);
        static readonly Color CardLine = Hex(0xEFE6D4);
        static readonly Color Grabber = Hex(0xE2D6C0);
        static readonly Color Close = Hex(0x6B5D4E);
        static readonly Color Sub = Hex(0x8A7B68);
        static readonly Color NameCol = Hex(0x6B5D4E);
        static readonly Color Yellow = Hex(0xF6C945);
        static readonly Color YellowEdge = Hex(0xD9A92C);
        static readonly Color BadgeBg = Hex(0xF2E9D8);
        static readonly Color BadgeFg = Hex(0xC2621A);
        static readonly Color Ribbon = Hex(0xE86B4F);
        static readonly Color CoinFace = Hex(0xFFD54F);
        static readonly Color CoinEdge = Hex(0xE0A21E);

        static CoinShopScreen _instance;

        TMP_FontAsset _font;
        RectTransform _root, _design, _panel;
        CanvasGroup _group;
        TMP_Text _balance;
        bool _open;
        float _t;
        int _shownCoins = int.MinValue;

        public static bool IsOpen => _instance != null && _instance._open;

        /// <summary>打開買金幣。font 可以是 null（用 TMP 預設字型）。</summary>
        public static void Open(TMP_FontAsset font)
        {
            if (_instance == null)
            {
                var go = new GameObject("CoinShop (runtime)", typeof(RectTransform));
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<CoinShopScreen>();
                _instance._font = font != null ? font : BlockPet.UI.Home.Home9Skin.Load()?.font;
                _instance.Build();
            }
            _instance.Show();
        }

        public static void CloseIfOpen() { if (_instance != null) _instance._open = false; }

        void Show()
        {
            _open = true;
            _shownCoins = int.MinValue;
            gameObject.SetActive(true);
            RefreshBalance();
        }

        static int Coins => EconomyManager.Instance != null ? EconomyManager.Instance.CurrentMoney : -1;

        void Update()
        {
            float w = _root.rect.width;
            float h = _root.rect.height;
            float scale = w > 0f ? w / DesignW : 1f;
            _design.localScale = Vector3.one * scale;
            if (scale > 0f) _design.sizeDelta = new Vector2(DesignW, h / scale);

            // 從下方滑上來（0.25 秒）
            _t = Mathf.MoveTowards(_t, _open ? 1f : 0f, Time.unscaledDeltaTime / 0.25f);
            float e = 1f - (1f - _t) * (1f - _t);
            _group.alpha = Mathf.Clamp01(_t * 2f);
            _group.blocksRaycasts = _open;
            if (_panel != null) _panel.anchoredPosition = new Vector2(0f, -PanelTop - (1f - e) * (_design.sizeDelta.y));
            if (!_open && _t <= 0f) { gameObject.SetActive(false); return; }
            RefreshBalance();
        }

        void RefreshBalance()
        {
            int c = Coins;
            if (c == _shownCoins || _balance == null) return;
            _shownCoins = c;
            _balance.text = c < 0 ? "—" : c.ToString("N0");
        }

        void TapPack(CoinPack pack)
        {
            int before = Coins;
            var r = CoinPacks.Tap(pack, before);
            // 現在還不能買：只提示，不動金幣（5.29【未定】）。接內購時在這裡把 r.coins 寫進營地錢包並記帳。
            BlockPet.UI.Common.PetDialog.Toast(r.message);
        }

        // ─── 介面 ──────────────────────────────────────────────────────

        void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 39;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(DesignW, 844f);
            scaler.matchWidthOrHeight = 0f;
            gameObject.AddComponent<GraphicRaycaster>();
            _group = gameObject.AddComponent<CanvasGroup>();
            _root = (RectTransform)transform;

            // 暗色遮罩（點了關）
            var dim = new GameObject("Dim", typeof(RectTransform)).GetComponent<RectTransform>();
            dim.SetParent(_root, false);
            dim.anchorMin = Vector2.zero;
            dim.anchorMax = Vector2.one;
            dim.offsetMin = dim.offsetMax = Vector2.zero;
            dim.gameObject.AddComponent<Image>().color = new Color(20f / 255f, 20f / 255f, 10f / 255f, 0.45f);
            dim.gameObject.AddComponent<Button>().onClick.AddListener(() => _open = false);

            // 390 寬的設計座標，高度跟螢幕
            _design = new GameObject("Design", typeof(RectTransform)).GetComponent<RectTransform>();
            _design.SetParent(_root, false);
            _design.anchorMin = _design.anchorMax = new Vector2(0.5f, 1f);
            _design.pivot = new Vector2(0.5f, 1f);
            _design.sizeDelta = new Vector2(DesignW, 844f);

            // 面板：上方留 14、上緣圓角 28、撐到底（下緣圓角藏在畫面外）
            _panel = new GameObject("Panel", typeof(RectTransform)).GetComponent<RectTransform>();
            _panel.SetParent(_design, false);
            _panel.anchorMin = new Vector2(0f, 0f);
            _panel.anchorMax = new Vector2(1f, 1f);
            _panel.pivot = new Vector2(0.5f, 1f);
            _panel.offsetMin = new Vector2(0f, -40f);
            _panel.offsetMax = new Vector2(0f, -PanelTop);
            var panelBg = UIShapes.AddRounded(_panel.gameObject, Paper, 28f);
            panelBg.raycastTarget = true; // 點面板不關

            var content = Place(_panel, "Content", 0, 0, DesignW, 800);

            // 抓把 40×5
            UIShapes.AddRounded(Place(content, "Grabber", (DesignW - 40f) / 2f, PadTop, 40, 5).gameObject, Grabber, 2.5f).raycastTarget = false;

            // 頂部（高 44）：左 ×、中「買金幣」、右營地金幣
            float headY = PadTop + 5f + 8f;
            var close = Place(content, "Close", PadX - 6f, headY, 44, 44);
            var closeHit = close.gameObject.AddComponent<Image>();
            closeHit.color = new Color(0, 0, 0, 0);
            DrawX(close, 14f, 2.2f, Close);
            close.gameObject.AddComponent<Button>().onClick.AddListener(() => _open = false);

            Label(content, 80, headY, DesignW - 160f, 44, "買金幣", 24, Ink, TextAlignmentOptions.Center);

            // 營地金幣膠囊（高 34、白底、陰影；金幣 20、數字 16 Black）
            var chip = Place(content, "Balance", DesignW - PadX - 104f, headY + 5f, 104, 34);
            UIShapes.AddShadow(chip, new Color(0.3f, 0.2f, 0.1f, 0.12f), 17f, 6f, 2f);
            UIShapes.AddRounded(Place(chip, "Bg", 0, 0, 104, 34).gameObject, Color.white, 17f).raycastTarget = false;
            Coin(chip, 8f, 7f, 20f);
            _balance = Label(chip, 32, 0, 66, 34, "", 16, Ink, TextAlignmentOptions.Left);
            _balance.enableWordWrapping = false;
            _balance.fontStyle = FontStyles.Bold;

            float subY = headY + 44f + 6f;
            Label(content, PadX, subY, DesignW - PadX * 2f, 18, "金幣是營地共用的，大家一起用", 13, Sub, TextAlignmentOptions.Center).fontStyle = FontStyles.Bold;

            // 3 欄金幣包
            float gridY = subY + 18f + 20f;
            float cardW = (DesignW - PadX * 2f - ColGap * (Cols - 1f)) / Cols;
            var packs = CoinPacks.All;
            float y = gridY;
            for (int row = 0; row * 3 < packs.Length; row++)
            {
                float rowH = CardH;
                for (int c = 0; c < 3 && row * 3 + c < packs.Length; c++)
                    if (!string.IsNullOrEmpty(packs[row * 3 + c].tag)) rowH = CardH + HotExtra;
                for (int c = 0; c < 3 && row * 3 + c < packs.Length; c++)
                {
                    int i = row * 3 + c;
                    BuildCard(content, packs[i], i, PadX + c * (cardW + ColGap), y, cardW, rowH);
                }
                y += rowH + RowGap;
            }
        }

        void BuildCard(RectTransform parent, CoinPack pack, int index, float x, float y, float w, float h)
        {
            bool hot = !string.IsNullOrEmpty(pack.tag);
            var card = Place(parent, "Pack_" + pack.id, x, y, w, h);

            // 邊框：一般 1.5 #EFE6D4；熱門 2 #F6C945；圓角 18
            float border = hot ? 2f : 1.5f;
            var edge = UIShapes.AddRounded(card.gameObject, hot ? Yellow : CardLine, 18f);
            var fill = Place(card, "Fill", border, border, w - border * 2f, h - border * 2f);
            UIShapes.AddRounded(fill.gameObject, CardBg, 18f - border).raycastTarget = false;

            // 內容（padding 14 6 12、間距 4）：數量（金幣 14＋數字 16 Black）、金幣堆 64×52、名字 12、購買鈕 30
            float top = 14f;
            var amount = Place(card, "Amount", 6, top, w - 12f, 22);
            string amountText = CoinPacks.AmountLabel(pack);
            var amountLabel = Label(amount, 0, 0, w - 12f, 22, amountText, 16, Ink, TextAlignmentOptions.Center);
            amountLabel.fontStyle = FontStyles.Bold;
            amountLabel.enableWordWrapping = false;
            float tw = amountLabel.GetPreferredValues(amountText).x;
            float groupW = 14f + 3f + tw;
            float gx = (w - 12f - groupW) / 2f;
            Coin(amount, gx, 4f, 14f);
            amountLabel.rectTransform.anchoredPosition = new Vector2(gx + 17f, 0f);
            amountLabel.rectTransform.sizeDelta = new Vector2(tw + 2f, 22f);
            amountLabel.alignment = TextAlignmentOptions.Left;

            var pile = Place(card, "Pile", (w - 64f) / 2f, top + 22f + 4f, 64, 52);
            DrawPile(pile, index);

            Label(card, 4, top + 22f + 4f + 52f + 4f, w - 8f, 16, pack.name, 12, NameCol, TextAlignmentOptions.Center);

            // 購買鈕（高 30、圓角 12、黃底、下緣 #D9A92C、11 Black）；熱門卡下面多 20 給角標
            float btnY = h - 12f - (hot ? HotExtra : 0f) - 30f;
            var btn = Place(card, "Buy", 8, btnY, w - 16f, 30);
            UIShapes.AddRounded(Place(btn, "Edge", 0, 2, w - 16f, 30).gameObject, YellowEdge, 12f).raycastTarget = false;
            var btnBg = UIShapes.AddRounded(Place(btn, "Bg", 0, 0, w - 16f, 30).gameObject, Yellow, 12f);
            var price = Label(btn, 0, 0, w - 16f, 30, CoinPacks.PriceLabel(pack), 11, Ink, TextAlignmentOptions.Center);
            price.fontStyle = FontStyles.Bold;
            price.enableWordWrapping = false;

            // 整張卡都能點（設計：點金幣包）
            var b = card.gameObject.AddComponent<Button>();
            b.targetGraphic = btnBg;
            b.onClick.AddListener(() => TapPack(pack));

            // 多送 % 角標：右上（top −9、right 8）
            string bonus = CoinPacks.BonusLabel(pack);
            if (bonus.Length > 0)
            {
                var badge = Place(card, "Bonus", w - 8f - 40f, -9f, 40, 18);
                UIShapes.AddRounded(badge.gameObject, BadgeBg, 9f).raycastTarget = false;
                var bl = Label(badge, 0, 0, 40, 18, bonus, 10, BadgeFg, TextAlignmentOptions.Center);
                bl.fontStyle = FontStyles.Bold;
                bl.enableWordWrapping = false;
            }

            // 熱門／最划算：下方緞帶（高 24、#E86B4F、白字 11）
            if (hot)
            {
                var rib = Place(card, "Ribbon", border, h - border - 24f, w - border * 2f, 24);
                UIShapes.AddRounded(rib.gameObject, Ribbon, 12f).raycastTarget = false;
                var rl = Label(rib, 0, 0, w - border * 2f, 24, pack.tag, 11, Color.white, TextAlignmentOptions.Center);
                rl.fontStyle = FontStyles.Bold;
            }
        }

        /// <summary>金幣堆：包越大堆越多（1～6 層的小金字塔）。</summary>
        static void DrawPile(RectTransform pile, int index)
        {
            int n = Mathf.Clamp(index + 1, 1, 6);
            // 由下往上：底排最多 3 個
            int[] rows = n <= 1 ? new[] { 1 } : n == 2 ? new[] { 2 } : n == 3 ? new[] { 2, 1 }
                : n == 4 ? new[] { 3, 1 } : n == 5 ? new[] { 3, 2 } : new[] { 3, 2, 1 };
            const float d = 22f;
            float baseY = 52f - d;
            for (int r = 0; r < rows.Length; r++)
            {
                int k = rows[r];
                float rowW = k * d - (k - 1) * 4f;
                float x0 = (64f - rowW) / 2f;
                for (int i = 0; i < k; i++)
                    Coin(pile, x0 + i * (d - 4f), baseY - r * 14f, d);
            }
        }

        /// <summary>金幣：#FFD54F 圓、內圈 #E0A21E。</summary>
        static void Coin(RectTransform parent, float x, float y, float size)
        {
            var c = Place(parent, "Coin", x, y, size, size);
            UIShapes.AddRounded(c.gameObject, CoinEdge, size / 2f).raycastTarget = false;
            float inset = Mathf.Max(1.5f, size * 0.1f);
            UIShapes.AddRounded(Place(c, "Face", inset, inset, size - inset * 2f, size - inset * 2f).gameObject, CoinFace, size / 2f - inset).raycastTarget = false;
            float inner = size * 0.28f;
            UIShapes.AddThinRing(Place(c, "Inner", inner, inner, size - inner * 2f, size - inner * 2f).gameObject, CoinEdge, (size - inner * 2f) / 2f);
        }

        /// <summary>關閉 ×：兩條圓角線。</summary>
        static void DrawX(RectTransform parent, float len, float stroke, Color color)
        {
            for (int i = 0; i < 2; i++)
            {
                var l = new GameObject("Line", typeof(RectTransform)).GetComponent<RectTransform>();
                l.SetParent(parent, false);
                l.anchorMin = l.anchorMax = new Vector2(0.5f, 0.5f);
                l.sizeDelta = new Vector2(len, stroke);
                l.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? 45f : -45f);
                UIShapes.AddRounded(l.gameObject, color, stroke / 2f).raycastTarget = false;
            }
        }

        static RectTransform Place(Transform parent, string name, float left, float top, float w, float h)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(left, -top);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        TMP_Text Label(RectTransform parent, float left, float top, float w, float h, string value, float size, Color color, TextAlignmentOptions align)
        {
            var t = Place(parent, "Text", left, top, w, h).gameObject.AddComponent<TextMeshProUGUI>();
            if (_font != null) t.font = _font;
            t.text = value;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.enableWordWrapping = true;
            t.raycastTarget = false;
            return t;
        }

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
    }
}
