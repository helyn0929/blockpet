using System;
using System.Collections.Generic;
using BlockPet.Data;
using BlockPet.Hand;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlockPet.UI.Room
{
    /// <summary>
    /// 選擇寵物空間：半圓幻燈片轉盤（設計文件 5.8「2026-12-08 定案」、設計稿 RoomsReel／RoomsReelHungry）。
    /// 白色圓盤（圓心 (195, 590)、半徑 240）上 8 扇圓角窗，每扇是一個房間的最新照片；選中的轉到 12 點鐘、金框＋金色小三角；
    /// 右邊把選中房間的最新照片投影成拍立得（照那張的畫框、濾鏡）；寵物頭上一個對話框放最新一則留言（2026-12-08 使用者決定不放「＋N」）。
    /// 操作：一打開轉一圈多停在最新有照片的房間；在圓盤上繞圈轉一次一格、有震動；點窗轉過去；點圓心進去。
    /// 排法（新增在背面、空窗、超過 7 間）在 <see cref="RoomReelRules"/>。
    /// </summary>
    public partial class RoomRingController
    {
        // ─── 版面數值（設計座標 390 × 772，左上原點、y 向下）─────────────
        static readonly Color ReelBg = Hex(0xF3EBDD);
        static readonly Color ReelDisc = Hex(0xFFFCF4);
        static readonly Color ReelBase = Hex(0xE9DCC2);
        static readonly Color PaperPattern = new Color(0.53f, 0.41f, 0.28f, 0.16f);
        static readonly Color PaperRibbon = Hex(0xC95A50);
        static readonly Color EggSilhouette = new Color(120f / 255f, 100f / 255f, 70f / 255f, 0.22f); // 空窗的蛋剪影
        static readonly Color InkSoft = Hex(0x8A7A66);
        static readonly Color Dash = Hex(0xC9BBA4);
        static readonly Color DashText = Hex(0xA89880);
        static readonly Color TrackColor = Hex(0xE6DAC6);
        static readonly Color WinEdge = new Color(0.533f, 0.514f, 0.494f, 1f); // 1px rgba(40,30,20,.55) 疊在白盤上
        static readonly Vector2 ReelCenter = new Vector2(195f, 590f);
        const float ReelRadius = 240f, WinR = 170f, WinSize = 88f, WinCorner = 22f, NameR = 112f;
        const float KnobRadius = 55f;  // 圓心附近 110 直徑：按住繞圈、點一下進去
        const float HoleSize = 40f;
        static readonly float PaperEdgeY = ReelCenter.y;
        const float BaseTop = 662f;
        const float PaperNotchHalfWidth = 70f, PaperNotchDepth = 34f;
        // 寵物和投影拍立得 2026-12-08 使用者要求放大（設計 120×112、152×176，周邊太空），約 1.25～1.33 倍
        const float PetLeft = 14f, PetTop = 210f, PetW = 160f, PetH = 150f;
        const float ProjLeft = 186f, ProjTop = 138f, ProjW = 190f, ProjH = 220f, ProjPhoto = 168f, ProjPad = 11f;
        const float EggW = 120f, EggH = 136f;
        const float BubbleLeft = 94f, BubbleTop = 164f, BubbleH = 32f; // 寵物放大後往上 8

        class ReelWin
        {
            public RectTransform root;
            public Image gold, darkTop, fill;
            public RawImage photo;
            public Image icon; // 沒照片的房間放寵物頭像；空窗放蛋剪影
            public Image red;
            public RectTransform addMark, emptyMark;
            public RectTransform badge;
            public Image badgeBg;
            public TMP_Text badgeText;
            public TMP_Text name;
            public int k = int.MinValue;
            public bool selected;
        }

        RectTransform _wheel;
        readonly ReelWin[] _wins = new ReelWin[RoomReelRules.Windows];
        RectTransform _tri;
        TMP_Text _year, _date, _wrapTitle;
        float _rotShown;           // 畫面上的角度（往目標 -sel×45 慢慢轉）
        bool _spinPending;
        float _spinT = -1f;

        // 拖曳（圓盤上繞圈轉）
        bool _reelDown;
        float? _reelRef;
        bool _reelMoved;
        Vector2 _reelDownAt;

        // 寵物
        RectTransform _petHost;
        Image _petRed;             // 快餓死：寵物周圍紅光（寵物圖的紅色剪影放大一點墊在後面）
        float _petAlpha = 1f;      // 寵物圖本身的透明度（蛋剪影是淡的），淡入時乘上去
        RectTransform _addCircle;  // 「＋ 新增」或空窗：虛線圓＋
        float _petT;

        // 留言對話框
        RectTransform _bubble;
        CanvasGroup _bubbleGroup;
        Image _bubbleAvBg;
        TMP_Text _bubbleIni, _bubbleText;
        AvatarPhoto _bubbleAvatar;
        float _bubbleT;

        // 投影的拍立得
        RectTransform _proj;
        CanvasGroup _projGroup;
        Image _projPaper, _projPattern;
        RawImage _projPhoto;
        UIPolygon _beam;
        RectTransform _beamRt;
        Texture2D _projSquare, _projShown;
        string _projKey;
        float _projT;
        readonly Dictionary<string, BlockPet.Polaroid.PolaroidStyle> _styles = new Dictionary<string, BlockPet.Polaroid.PolaroidStyle>();

        static Sprite s_vGradient;

        // ─── 建立 ─────────────────────────────────────────────────────

        void BuildReelBackground()
        {
            var bg = Stretch(_root, "Background").gameObject.AddComponent<Image>();
            bg.color = ReelBg;
            bg.raycastTarget = true; // 擋住後面的營地
        }

        void BuildReel()
        {
            // 圓盤（淡陰影 0 -4 20）
            _wheel = PlaceC(_bottom, "Wheel", ReelCenter.x, ReelCenter.y, 0f, 0f);
            var discHost = PlaceC(_wheel, "DiscHost", 0f, 0f, ReelRadius * 2f, ReelRadius * 2f);
            UIShapes.AddShadow(discHost, new Color(90f / 255f, 70f / 255f, 40f / 255f, 0.14f), ReelRadius, 20f, -4f);
            var disc = UIShapes.AddRounded(PlaceC(discHost, "Disc", ReelRadius, ReelRadius, ReelRadius * 2f, ReelRadius * 2f).gameObject, ReelDisc, ReelRadius);
            disc.raycastTarget = false;

            for (int w = 0; w < _wins.Length; w++) _wins[w] = BuildWindow(w);

            // 年、月日上下排列，固定不跟著轉（粗體 26、深咖啡）
            _year = Label(_bottom, 0, 488, DesignW, 34, "", 26, Ink, TextAlignmentOptions.Center);
            _year.characterSpacing = 8f;
            _year.enableWordWrapping = false;

            // 指著最上面那扇窗的金色小三角（上下輕晃）
            _tri = Place(_bottom, "Pointer", ReelCenter.x - 11f, 348f, 22f, 16f);
            var triEdge = AddGraphic<UIPolygon>(Place(_tri, "Edge", 0, 0, 22, 16));
            triEdge.SetPoints(new Vector2(0, 0), new Vector2(22, 0), new Vector2(11, 16));
            triEdge.color = YellowEdge;
            triEdge.raycastTarget = false;
            var triFill = AddGraphic<UIPolygon>(Place(_tri, "Fill", 0, 0, 22, 16));
            triFill.SetPoints(new Vector2(3, 2), new Vector2(19, 2), new Vector2(11, 12.5f));
            triFill.color = Yellow;
            triFill.raycastTarget = false;

            // 包裝紙上緣切過圓盤中心，底部標題維持原有位置。
            var baseRt = Place(_bottom, "WrappingPaper", 0, PaperEdgeY, DesignW, DesignH - PaperEdgeY + 400f);
            UIShapes.AddShadow(baseRt, new Color(90f / 255f, 70f / 255f, 40f / 255f, 0.12f), 0f, 12f, -4f);
            var baseImg = Place(baseRt, "Fill", 0, 0, DesignW, DesignH - PaperEdgeY + 400f).gameObject.AddComponent<Image>();
            baseImg.color = ReelBase;
            baseImg.raycastTarget = false;
            BuildWrappingPaperPattern(baseRt);
            var band = Place(baseRt, "PaperBand", 0, BaseTop - PaperEdgeY, DesignW, DesignH - BaseTop + 400f);
            BuildWrappingPaperBand(band);

            var notch = Place(_bottom, "WrappingPaperNotch",
                ReelCenter.x - PaperNotchHalfWidth, PaperEdgeY,
                PaperNotchHalfWidth * 2f, PaperNotchDepth);
            var notchGraphic = AddGraphic<UIPolygon>(notch);
            const int notchSegments = 24;
            var notchPoints = new Vector2[notchSegments + 2];
            notchPoints[0] = Vector2.zero;
            notchPoints[1] = new Vector2(PaperNotchHalfWidth * 2f, 0f);
            for (int i = 1; i <= notchSegments; i++)
            {
                float angle = i / (float)notchSegments * Mathf.PI;
                notchPoints[i + 1] = new Vector2(
                    PaperNotchHalfWidth * (1f + Mathf.Cos(angle)),
                    PaperNotchDepth * Mathf.Sin(angle) * Mathf.Sin(angle));
            }
            notchGraphic.SetPoints(notchPoints);
            notchGraphic.color = ReelBg;
            notchGraphic.raycastTarget = false;

            // 圓心與日期放在紙張上層，保持完整可見。
            var hub = PlaceC(_bottom, "HubForeground", ReelCenter.x, ReelCenter.y, HoleSize, HoleSize);
            var hubFill = UIShapes.AddRounded(hub.gameObject, ReelBg, HoleSize / 2f);
            hubFill.raycastTarget = false;
            hub.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var hubShade = Place(hub, "Shade", 0, 0, HoleSize, 12).gameObject.AddComponent<Image>();
            hubShade.sprite = VGradient();
            hubShade.color = new Color(60f / 255f, 45f / 255f, 25f / 255f, 0.45f);
            hubShade.raycastTarget = false;
            UIShapes.AddThinRing(PlaceC(_bottom, "HubForegroundEdge", ReelCenter.x, ReelCenter.y, HoleSize, HoleSize).gameObject,
                new Color(60f / 255f, 45f / 255f, 25f / 255f, 0.15f), HoleSize / 2f);

            _date = Label(_bottom, 0, 526, DesignW, 34, "", 26, Ink, TextAlignmentOptions.Center);
            _date.characterSpacing = 8f;
            _date.enableWordWrapping = false;

            // 接收按下／拖曳／點擊（圓盤露出來的範圍）
            var hit = Place(_bottom, "ReelHit", 0, ReelCenter.y - ReelRadius, DesignW, PaperEdgeY - (ReelCenter.y - ReelRadius));
            var hitImg = hit.gameObject.AddComponent<Image>();
            hitImg.color = new Color(1, 1, 1, 0);
            var input = hit.gameObject.AddComponent<RoomRingInput>();
            input.owner = this;
            input.offset = new Vector2(0f, ReelCenter.y - ReelRadius);
        }

        void BuildWrappingPaperPattern(RectTransform paper)
        {
            var marks = new[]
            {
                new Vector4(76, 16, 18, -18), new Vector4(112, 62, 20, 12), new Vector4(294, 28, 18, 18),
                new Vector4(24, 126, 20, 14), new Vector4(350, 158, 18, -12), new Vector4(68, 226, 18, 20),
                new Vector4(350, 278, 20, -16), new Vector4(18, 326, 18, 12)
            };
            for (int i = 0; i < marks.Length; i++)
            {
                Vector4 mark = marks[i];
                if (i % 2 == 0) AddPaperPaw(paper, mark.x, mark.y, mark.z, mark.w);
                else AddPaperTent(paper, mark.x, mark.y, mark.z, mark.w);
            }
        }

        void BuildWrappingPaperBand(RectTransform paper)
        {
            _wrapTitle = Label(paper, 18f, 5f, DesignW - 36f, 27f, "", 19f, Ink, TextAlignmentOptions.Center);
            _wrapTitle.enableWordWrapping = false;
            _wrapTitle.overflowMode = TextOverflowModes.Ellipsis;
            _wrapTitle.richText = false;
            RefreshWrappingPaperTitle();

            AddPaperRule(paper, 108f, 34f, 174f);
            var number = Label(paper, 0f, 39f, DesignW, 17f, "Reel No. 1", 11f, InkSoft, TextAlignmentOptions.Center);
            number.enableWordWrapping = false;
            AddPaperRule(paper, 138f, 61f, 114f);

            const float tileSize = 13f, ribbonTop = 78f;
            int columns = Mathf.CeilToInt(DesignW / tileSize);
            for (int row = 0; row < 2; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    float left = column * tileSize;
                    float width = Mathf.Min(tileSize, DesignW - left);
                    var tile = Place(paper, "RibbonTile", left, ribbonTop + row * tileSize, width, tileSize);
                    var image = tile.gameObject.AddComponent<Image>();
                    image.color = (row + column) % 2 == 0 ? PaperRibbon : ReelDisc;
                    image.raycastTarget = false;
                }
            }
        }

        void AddPaperRule(RectTransform parent, float left, float top, float width)
        {
            var rule = Place(parent, "PaperRule", left, top, width, 1f).gameObject.AddComponent<Image>();
            rule.color = new Color(PaperPattern.r, PaperPattern.g, PaperPattern.b, 0.65f);
            rule.raycastTarget = false;
        }

        void AddPaperPaw(RectTransform parent, float left, float top, float size, float angle)
        {
            var paw = PlaceC(parent, "PawPattern", left + size / 2f, top + size / 2f, size, size);
            paw.localRotation = Quaternion.Euler(0f, 0f, angle);
            AddPaperOval(paw, "Pad", size * 0.28f, size * 0.43f, size * 0.48f, size * 0.43f, size * 0.2f);
            AddPaperOval(paw, "Toe", size * 0.05f, size * 0.22f, size * 0.27f, size * 0.31f, size * 0.13f);
            AddPaperOval(paw, "Toe", size * 0.31f, size * 0.02f, size * 0.27f, size * 0.31f, size * 0.13f);
            AddPaperOval(paw, "Toe", size * 0.61f, size * 0.10f, size * 0.27f, size * 0.31f, size * 0.13f);
            AddPaperOval(paw, "Toe", size * 0.72f, size * 0.38f, size * 0.27f, size * 0.31f, size * 0.13f);
        }

        void AddPaperTent(RectTransform parent, float left, float top, float size, float angle)
        {
            var tent = PlaceC(parent, "TentPattern", left + size / 2f, top + size * 0.4f, size, size * 0.8f);
            tent.localRotation = Quaternion.Euler(0f, 0f, angle);
            var graphic = AddGraphic<UIPolygon>(tent);
            graphic.SetPoints(new Vector2(0f, size * 0.8f), new Vector2(size / 2f, 0f), new Vector2(size, size * 0.8f));
            graphic.color = PaperPattern;
            graphic.raycastTarget = false;
        }

        void AddPaperOval(RectTransform parent, string name, float left, float top, float width, float height, float radius)
        {
            var image = UIShapes.AddRounded(Place(parent, name, left, top, width, height).gameObject, PaperPattern, radius);
            image.raycastTarget = false;
        }

        void RefreshWrappingPaperTitle()
        {
            if (_wrapTitle == null) return;
            var displayName = FirebaseManager.Instance != null
                ? FirebaseManager.Instance.GetDisplayName()
                : "Guest";
            string title = displayName + " 專屬回憶轉盤";
            if (_wrapTitle.text != title) _wrapTitle.text = title;
        }

        ReelWin BuildWindow(int w)
        {
            float a = w * RoomReelRules.Step * Mathf.Deg2Rad;
            var win = new ReelWin();
            // 窗的中心在半徑 170；整扇跟著角度轉（像轉盤上挖的洞）
            var slot = PlaceC(_wheel, "Window" + w, WinR * Mathf.Sin(a), -WinR * Mathf.Cos(a), WinSize, WinSize);
            slot.localRotation = Quaternion.Euler(0f, 0f, -w * RoomReelRules.Step);
            win.root = slot;

            // 選中：外面一圈金框 3px
            win.gold = UIShapes.AddRounded(PlaceC(slot, "Gold", WinSize / 2f, WinSize / 2f, WinSize + 6f, WinSize + 6f).gameObject, Yellow, WinCorner + 3f);
            win.gold.raycastTarget = false;
            // 紙卡切口：下緣外側一道白色亮線；沒選中的上緣外側一條淡咖啡細線
            var white = UIShapes.AddRounded(PlaceC(slot, "WhiteLine", WinSize / 2f, WinSize / 2f + 1f, WinSize, WinSize).gameObject, new Color(1f, 1f, 1f, 0.9f), WinCorner);
            white.raycastTarget = false;
            win.darkTop = UIShapes.AddRounded(PlaceC(slot, "DarkTop", WinSize / 2f, WinSize / 2f - 1f, WinSize, WinSize).gameObject, new Color(120f / 255f, 100f / 255f, 70f / 255f, 0.25f), WinCorner);
            win.darkTop.raycastTarget = false;
            // 1px 深色細邊
            UIShapes.AddRounded(PlaceC(slot, "Edge", WinSize / 2f, WinSize / 2f, WinSize, WinSize).gameObject, WinEdge, WinCorner).raycastTarget = false;

            // 洞裡：米色底＋半透明照片＋紅色＋上緣內陰影
            var hole = PlaceC(slot, "Hole", WinSize / 2f, WinSize / 2f, WinSize - 2f, WinSize - 2f);
            win.fill = UIShapes.AddRounded(hole.gameObject, ReelBg, WinCorner - 1f);
            win.fill.raycastTarget = false;
            hole.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            win.photo = Stretch(hole, "Photo").gameObject.AddComponent<RawImage>();
            win.photo.raycastTarget = false;
            win.icon = PlaceC(hole, "Icon", (WinSize - 2f) / 2f, (WinSize - 2f) / 2f + 2f, WinSize * 0.68f, WinSize * 0.68f).gameObject.AddComponent<Image>();
            win.icon.preserveAspect = true;
            win.icon.raycastTarget = false;
            win.red = Stretch(hole, "Hungry").gameObject.AddComponent<Image>();
            win.red.color = HungryRed;
            win.red.raycastTarget = false;
            var shade = Place(hole, "Shade", 0, 0, WinSize - 2f, 9f).gameObject.AddComponent<Image>();
            shade.sprite = VGradient();
            shade.color = new Color(0f, 0f, 0f, 0.55f);
            shade.raycastTarget = false;

            // 新增：虛線框＋「+」；空窗：只有虛線框
            win.addMark = PlaceC(slot, "Add", WinSize / 2f, WinSize / 2f, WinSize - 12f, WinSize - 12f);
            UIShapes.AddThinRing(win.addMark.gameObject, Dash, 16f);
            var plus = Label(win.addMark, 0, -2, WinSize - 12f, WinSize - 12f, "+", 30, DashText, TextAlignmentOptions.Center);
            plus.enableWordWrapping = false;
            win.emptyMark = PlaceC(slot, "Empty", WinSize / 2f, WinSize / 2f, WinSize - 12f, WinSize - 12f);
            UIShapes.AddThinRing(win.emptyMark.gameObject, new Color(Dash.r, Dash.g, Dash.b, 0.6f), 16f);

            // 右上角標籤（NEW／快餓死了／可進化…）
            win.badge = Place(slot, "Badge", WinSize - 4f - 30f, 4f, 30f, 16f);
            UIShapes.AddShadow(win.badge, new Color(0f, 0f, 0f, 0.2f), 8f, 3f, 1f);
            win.badgeBg = UIShapes.AddRounded(Place(win.badge, "Fill", 0, 0, 0, 0).gameObject, Coral, 8f);
            StretchIn(win.badgeBg.rectTransform);
            win.badgeBg.raycastTarget = false;
            win.badgeText = Label(win.badge, 0, 0, 0, 0, "", 10, Color.white, TextAlignmentOptions.Center);
            StretchIn(win.badgeText.rectTransform);
            win.badgeText.enableWordWrapping = false;

            // 窗下方（往圓心）印寵物名字
            win.name = Label(_wheel, 0, 0, 110f, 16f, "", 11, InkSoft, TextAlignmentOptions.Center);
            var nrt = win.name.rectTransform;
            nrt.pivot = new Vector2(0.5f, 0.5f);
            nrt.anchoredPosition = new Vector2(NameR * Mathf.Sin(a), NameR * Mathf.Cos(a));
            nrt.localRotation = Quaternion.Euler(0f, 0f, -w * RoomReelRules.Step);
            win.name.enableWordWrapping = false;
            win.name.overflowMode = TextOverflowModes.Ellipsis;
            return win;
        }

        void BuildReelPet()
        {
            _petHost = Place(_top, "Pet", PetLeft, PetTop, PetW, PetH);
            // 寵物腳下的陰影 2026-12-07 使用者決定全部拿掉
            _petRed = Place(_petHost, "HungryGlow", 0, 0, PetW, PetH).gameObject.AddComponent<Image>();
            _petRed.preserveAspect = true;
            _petRed.raycastTarget = false;
            _petRed.color = new Color(235f / 255f, 50f / 255f, 35f / 255f, 0.7f);
            _pet = Place(_petHost, "Sprite", 0, 0, PetW, PetH);
            _petImage = _pet.gameObject.AddComponent<Image>();
            _petImage.preserveAspect = true;
            _petImage.raycastTarget = false;
            _addCircle = DashedCircle(_petHost, (PetW - 100f) / 2f, (PetH - 100f) / 2f, 100f);
        }

        /// <summary>虛線圓＋「+」（新增空間時寵物的位置）：邊 3 虛線 #C9BBA4、「+」40 #A89880。</summary>
        RectTransform DashedCircle(RectTransform parent, float left, float top, float size)
        {
            var rt = Place(parent, "AddCircle", left, top, size, size);
            int dashes = 16;
            float seg = 360f / dashes;
            for (int i = 0; i < dashes; i++)
            {
                var dash = AddGraphic<RingSectorGraphic>(Place(rt, "Dash", 0, 0, size, size));
                dash.center = new Vector2(size / 2f, size / 2f);
                dash.r1 = size / 2f - 3f;
                dash.r2 = size / 2f;
                dash.color = Dash;
                dash.raycastTarget = false;
                dash.Set(i * seg, i * seg + seg * 0.6f, 0f);
            }
            var plus = Label(rt, 0, -2, size, size, "+", 40, DashText, TextAlignmentOptions.Center);
            plus.enableWordWrapping = false;
            return rt;
        }

        void BuildBubble()
        {
            _bubble = Place(_top, "Bubble", BubbleLeft, BubbleTop, 120f, BubbleH);
            _bubble.pivot = new Vector2(0.5f, 1f);
            _bubbleGroup = _bubble.gameObject.AddComponent<CanvasGroup>();
            _bubbleGroup.blocksRaycasts = false;
            UIShapes.AddShadow(_bubble, new Color(90f / 255f, 70f / 255f, 40f / 255f, 0.15f), 16f, 10f, 3f);
            var tail = Place(_bubble, "Tail", 0, 0, 12f, 12f);
            tail.anchorMin = tail.anchorMax = new Vector2(0.5f, 0f);
            tail.pivot = new Vector2(0.5f, 0.5f);
            tail.anchoredPosition = Vector2.zero;
            tail.localRotation = Quaternion.Euler(0f, 0f, 45f);
            tail.gameObject.AddComponent<Image>().color = ReelDisc;
            var fill = UIShapes.AddRounded(Place(_bubble, "Fill", 0, 0, 0, 0).gameObject, ReelDisc, BubbleH / 2f);
            StretchIn(fill.rectTransform);
            fill.raycastTarget = false;
            var av = Place(_bubble, "Avatar", 4f, 4f, 24f, 24f);
            _bubbleAvBg = UIShapes.AddRounded(av.gameObject, InkSoft, 12f);
            _bubbleAvBg.raycastTarget = false;
            _bubbleIni = Label(_bubble, 4f, 4f, 24f, 24f, "", 11, Color.white, TextAlignmentOptions.Center);
            _bubbleIni.enableWordWrapping = false;
            _bubbleAvatar = AvatarPhoto.Attach(av, null);
            _bubbleText = Label(_bubble, 34f, 0f, 200f, BubbleH, "", 12, Ink, TextAlignmentOptions.Left);
            _bubbleText.enableWordWrapping = false;
            _bubble.gameObject.SetActive(false);
        }

        void BuildProjector()
        {
            // 光束：從最上面那扇窗往上打到拍立得（跨上下兩塊版面，每幀照實際位置畫）
            _beamRt = Stretch(_root, "Beam");
            _beamRt.SetSiblingIndex(_top.GetSiblingIndex()); // 在上半版面（拍立得）後面
            _beam = AddGraphic<UIPolygon>(_beamRt);
            _beam.raycastTarget = false;
            var c = new Color(1f, 233f / 255f, 168f / 255f, 1f);
            _beam.colors = new[] { new Color(c.r, c.g, c.b, 0.55f), new Color(c.r, c.g, c.b, 0.55f), new Color(c.r, c.g, c.b, 0.08f), new Color(c.r, c.g, c.b, 0.08f) };

            _proj = PlaceC(_top, "Projector", ProjLeft + ProjW / 2f, ProjTop + ProjH / 2f, ProjW, ProjH);
            _proj.localRotation = Quaternion.Euler(0f, 0f, -3f); // 右傾 3°
            _projGroup = _proj.gameObject.AddComponent<CanvasGroup>();
            _projGroup.blocksRaycasts = false;
            // 淡黃光暈：0 0 0 2px rgba(255,236,170,.5)、0 6px 22px rgba(255,214,120,.55)
            UIShapes.AddShadow(_proj, new Color(1f, 214f / 255f, 120f / 255f, 0.55f), 3f, 22f, 6f);
            var ring = UIShapes.AddRounded(PlaceC(_proj, "GlowRing", ProjW / 2f, ProjH / 2f, ProjW + 4f, ProjH + 4f).gameObject,
                new Color(1f, 236f / 255f, 170f / 255f, 0.5f), 5f);
            ring.raycastTarget = false;
            _projPaper = UIShapes.AddRounded(Place(_proj, "Paper", 0, 0, ProjW, ProjH).gameObject, Color.white, 3f);
            _projPaper.raycastTarget = false;
            _projPattern = Place(_proj, "Pattern", 0, 0, ProjW, ProjH).gameObject.AddComponent<Image>();
            _projPattern.type = Image.Type.Tiled;
            _projPattern.pixelsPerUnitMultiplier = BlockPet.Polaroid.PolaroidRules.CardW / ProjW; // 花樣跟拍立得上一樣密
            _projPattern.raycastTarget = false;
            _projPattern.enabled = false;
            _projPhoto = Place(_proj, "Photo", ProjPad, ProjPad, ProjPhoto, ProjPhoto).gameObject.AddComponent<RawImage>();
            _projPhoto.raycastTarget = false;
            _proj.gameObject.SetActive(false);
            _beamRt.gameObject.SetActive(false);
        }

        // ─── 每幀 ─────────────────────────────────────────────────────

        void UpdateReel(float dt)
        {
            RefreshWrappingPaperTitle();

            float target = -_sel * RoomReelRules.Step;
            _rotShown = Mathf.Abs(_rotShown - target) < 0.01f ? target : Mathf.Lerp(_rotShown, target, 1f - Mathf.Exp(-dt * 9f));
            float spin = 0f;
            if (_spinT >= 0f)
            {
                _spinT += dt / RoomReelRules.SpinSeconds;
                spin = RoomReelRules.SpinOffset(_spinT);
                if (_spinT >= 1f) _spinT = -1f;
            }
            float shown = _rotShown + spin;
            _wheel.localRotation = Quaternion.Euler(0f, 0f, -shown);

            int selW = RoomReelRules.Mod(_sel, RoomReelRules.Windows);
            for (int w = 0; w < _wins.Length; w++)
            {
                var win = _wins[w];
                int k = RoomReelRules.NearestK(w, _sel);
                bool selected = w == selW;
                if (k != win.k || selected != win.selected) FillWindow(win, ItemAt(k), selected, k);
            }

            // 金色小三角上下輕晃（1.4 秒、4px）
            float bob = 4f * (0.5f - 0.5f * Mathf.Cos(Time.unscaledTime / 1.4f * Mathf.PI * 2f));
            _tri.anchoredPosition = new Vector2(ReelCenter.x - 11f, -(348f + bob));

            var now = DateTime.Now;
            string y = now.Year.ToString(), date = now.ToString("MMdd");
            if (_year.text != y) _year.text = y;
            if (_date.text != date) _date.text = date;

            AnimateReelPet(dt);
            AnimateBubble(dt);
            AnimateProjector(dt);
        }

        void FillWindow(ReelWin win, Item item, bool selected, int k)
        {
            win.k = k;
            win.selected = selected;
            bool add = item.kind == Kind.Add, empty = item.kind == Kind.Nest;
            bool room = item.kind == Kind.Room || item.kind == Kind.Join;
            win.gold.enabled = selected;
            win.darkTop.enabled = !selected;
            win.fill.color = add ? ReelDisc : ReelBg;
            Texture tex = room ? item.photo : null;
            win.photo.texture = tex;
            win.photo.enabled = tex != null;
            if (tex != null)
            {
                win.photo.uvRect = AspectFill(tex.width, tex.height);
                // 2026-12-08 使用者決定：窗裡的照片不加濾鏡，原色、不透明（設計 5.8 原本是半透明 0.78、快餓死降飽和）
                win.photo.color = Color.white;
            }
            // 2026-12-08 使用者決定：房間還沒有照片 → 放寵物（或蛋）頭像；空窗 → 淡淡的蛋剪影（點了開新增空間）
            Sprite icon = room && tex == null ? PetSprite(item) : (empty ? BlockPet.UI.PetBreedArt.Egg() : null);
            win.icon.sprite = icon;
            win.icon.enabled = icon != null;
            if (icon != null) win.icon.color = empty ? EggSilhouette : Color.white;
            win.red.enabled = item.Hungry;
            win.addMark.gameObject.SetActive(add);
            win.emptyMark.gameObject.SetActive(empty);

            string badge = BadgeOf(item, out var bg, out var fg, out _);
            if (!room) badge = null;
            win.badge.gameObject.SetActive(badge != null);
            if (badge != null)
            {
                win.badgeText.text = badge;
                win.badgeText.color = fg;
                win.badgeBg.color = bg;
                float bw = win.badgeText.GetPreferredValues(badge).x + 12f;
                SetSize(win.badge, bw, 16f, WinSize - 4f - bw, 4f);
            }
            win.name.text = add ? "＋ 新增" : (room ? item.name ?? "" : "");
        }

        /// <summary>照片置中裁成正方形（object-fit: cover）。</summary>
        static Rect AspectFill(float w, float h)
        {
            if (w <= 0f || h <= 0f) return new Rect(0, 0, 1, 1);
            if (w > h) { float u = h / w; return new Rect((1f - u) / 2f, 0f, u, 1f); }
            float v = w / h;
            return new Rect(0f, (1f - v) / 2f, 1f, v);
        }

        // ─── 選中的房間 ───────────────────────────────────────────────

        void ShowSelected()
        {
            _shownSel = _sel;
            var item = ItemAt(_sel);
            bool isNew = item.kind == Kind.Add || item.kind == Kind.Nest;

            // 左上資訊
            _place.text = isNew ? (item.kind == Kind.Nest ? "空位" : "新的空間") : (item.place ?? "");
            float pw = _place.GetPreferredValues(_place.text).x;
            SetSize(_place.rectTransform, pw + 4f, 18f, 0f, 0f);
            string badge = BadgeOf(item, out var bg, out var fg, out var edge);
            if (isNew) badge = null;
            _infoBadge.gameObject.SetActive(badge != null);
            if (badge != null)
            {
                _infoBadgeText.text = badge;
                _infoBadgeText.color = fg;
                _infoBadgeBg.color = bg;
                _infoBadgeEdge.color = edge;
                float bw = _infoBadgeText.GetPreferredValues(badge).x + 16f;
                SetSize(_infoBadge, bw, 18f, pw + 8f, 0f);
            }
            _name.text = isNew ? "新增空間" : item.name;
            _ageChip.gameObject.SetActive(false); // 新版資訊區沒有年紀膠囊

            _heartsRow.gameObject.SetActive(!isNew);
            if (!isNew) SetHearts(item.hearts < 0f ? (config != null ? config.maxHearts : 5) : item.hearts);
            SetWant(isNew || item.egg ? null : WantOf(item));
            _evoRow.gameObject.SetActive(!isNew && item.energy != null);
            if (!isNew && item.energy != null) SetEvo(item.energy);
            _newText.gameObject.SetActive(isNew);
            _newText.text = item.kind == Kind.Nest ? "還可以再養一隻：用一顆自己的蛋，或加入朋友的空間" : "用一顆自己的蛋開新空間，或用邀請碼加入朋友的空間";
            _infoTime = 0f;

            // 寵物：換房間淡入；新增／空窗是虛線圓＋
            // 「＋ 新增」放虛線圓＋；空窗放大大的蛋剪影（2026-12-08 使用者決定）
            bool nest = item.kind == Kind.Nest;
            _addCircle.gameObject.SetActive(isNew && !nest);
            var sprite = nest ? BlockPet.UI.PetBreedArt.Egg() : (isNew ? null : PetSprite(item));
            _petImage.sprite = sprite;
            _petImage.enabled = sprite != null;
            bool egg = nest || (!isNew && item.egg);
            float pw2 = egg ? EggW : PetW, ph2 = egg ? EggH : PetH;
            SetSize(_pet, pw2, ph2, (PetW - pw2) / 2f, PetH - ph2);
            _petImage.color = nest ? EggSilhouette : (item.Hungry ? new Color(0.86f, 0.84f, 0.82f) : Color.white);
            _petAlpha = _petImage.color.a;
            _petRed.sprite = sprite;
            _petRed.enabled = sprite != null && item.Hungry;
            _petT = 0f;

            ShowBubble(isNew ? null : item.roomId);
            ShowProjector(isNew ? null : item);
            UpdateHint();
        }

        void AnimateReelPet(float dt)
        {
            _petT += dt;
            var item = ItemAt(_sel);
            float fade = Mathf.Clamp01(_petT / 0.35f);
            fade = 1f - (1f - fade) * (1f - fade);
            float s = Mathf.Lerp(0.92f, 1f, fade);
            _petHost.localScale = new Vector3(s, s, 1f);
            var g = _petImage.color;
            _petImage.color = new Color(g.r, g.g, g.b, fade * _petAlpha);
            bool bob = (item.kind == Kind.Room || item.kind == Kind.Join) && !item.Hungry && !item.egg;
            float y = bob && _petT > 0.35f ? 6f * (0.5f - 0.5f * Mathf.Cos((_petT - 0.35f) / 2.4f * Mathf.PI * 2f)) : 0f;
            _pet.anchoredPosition = new Vector2(_pet.anchoredPosition.x, -(PetH - _pet.sizeDelta.y) - y);
            // 蛋：左右搖晃 ±6°
            _pet.localRotation = item.egg && item.kind == Kind.Room
                ? Quaternion.Euler(0f, 0f, 6f * Mathf.Sin(Time.unscaledTime / 2.4f * Mathf.PI * 2f))
                : Quaternion.identity;
            if (_petRed.enabled)
            {
                var rt = _petRed.rectTransform;
                rt.sizeDelta = _pet.sizeDelta * 1.08f;
                rt.anchoredPosition = _pet.anchoredPosition + new Vector2(-_pet.sizeDelta.x * 0.04f, _pet.sizeDelta.y * 0.04f);
                rt.localRotation = _pet.localRotation;
            }
        }

        // ─── 留言對話框 ───────────────────────────────────────────────

        string _bubbleRoom;

        void ShowBubble(string roomId)
        {
            if (roomId == _bubbleRoom) return;
            _bubbleRoom = roomId;
            _bubble.gameObject.SetActive(false);
            if (string.IsNullOrEmpty(roomId)) return;
            if (_chatCache.TryGetValue(roomId, out var cached)) { SetBubble(cached); return; }
            var fb = FirebaseManager.Instance;
            if (fb == null) return;
            fb.GetRecentChat(roomId, 1, list =>
            {
                if (this == null) return;
                if (list == null) { if (_bubbleRoom == roomId) _bubbleRoom = null; return; } // 讀失敗不快取，下次再讀
                _chatCache[roomId] = list;
                if (_bubbleRoom == roomId) SetBubble(list);
            });
        }

        /// <summary>只放最新一則（頭像＋文字）；沒有留言就不顯示。2026-12-08 使用者決定不放「＋N」。</summary>
        void SetBubble(List<ChatMessage> list)
        {
            if (list == null || list.Count == 0) { _bubble.gameObject.SetActive(false); return; }
            var m = list[list.Count - 1];
            string me = FirebaseManager.Instance != null ? FirebaseManager.Instance.GetUserId() : null;
            bool mine = !string.IsNullOrEmpty(me) && m.senderId == me;
            string who = !string.IsNullOrEmpty(m.displayName) ? m.displayName : m.userName;
            _bubbleIni.text = mine ? "我" : (string.IsNullOrEmpty(who) ? "?" : who.Substring(0, 1));
            _bubbleAvBg.color = mine ? Orange : DanColors[Mathf.Abs((who ?? "").GetHashCode()) % DanColors.Length];
            _bubbleAvatar?.SetUser(m.senderId);
            string text = (m.message ?? "").Replace("\n", " ").Replace("\r", "");
            if (text.Length > 12) text = text.Substring(0, 12) + "…";
            _bubbleText.text = text;
            float w = 34f + _bubbleText.GetPreferredValues(text).x + 12f;
            _bubbleText.rectTransform.sizeDelta = new Vector2(w - 34f, BubbleH);
            _bubble.sizeDelta = new Vector2(w, BubbleH);
            // 以寵物中間為準放在頭上（設計稿 left 94 是短留言的位置），不超出畫面左邊
            float left = Mathf.Max(8f, BubbleLeft);
            _bubble.anchoredPosition = new Vector2(left + w / 2f, -BubbleTop);
            _bubble.gameObject.SetActive(true);
            _bubbleT = 0f;
        }

        void AnimateBubble(float dt)
        {
            if (!_bubble.gameObject.activeSelf) return;
            _bubbleT += dt;
            float k = Mathf.Clamp01(_bubbleT / 0.35f);
            k = 1f - (1f - k) * (1f - k);
            _bubbleGroup.alpha = k;
            _bubble.localScale = Vector3.one * Mathf.Lerp(0.9f, 1f, k);
        }

        // ─── 投影的拍立得 ─────────────────────────────────────────────

        void ShowProjector(Item item)
        {
            var meta = item != null && !item.egg && (item.kind == Kind.Room || item.kind == Kind.Join)
                ? LatestMeta(item.roomId)
                : null;
            string key = meta != null ? item.roomId + "/" + meta.fileName : null;
            if (key == _projKey && key != null) { ApplyProjector(item); return; }
            _projKey = key;
            DropProjectorTextures();
            if (meta == null) { _proj.gameObject.SetActive(false); _beamRt.gameObject.SetActive(false); return; }

            _projSquare = BlockPet.UI.Polaroid.PolaroidPhoto.LoadSquare(meta, ScreenPx(ProjPhoto)); // 螢幕實際像素，避免放大變糊
            if (_projSquare == null) { _proj.gameObject.SetActive(false); _beamRt.gameObject.SetActive(false); return; }
            _proj.gameObject.SetActive(true);
            _beamRt.gameObject.SetActive(true);
            _projT = 0f;
            ApplyProjector(item);

            string roomId = item.roomId, file = meta.fileName;
            if (_styles.ContainsKey(key)) return;
            var fb = FirebaseManager.Instance;
            fb?.GetPolaroidStyleIn(roomId, file, style =>
            {
                if (this == null) return;
                _styles[roomId + "/" + file] = style;
                if (_projKey == roomId + "/" + file) ApplyProjector(ItemAt(_sel));
            });
        }

        /// <summary>照那張照片的裝飾顯示：改過畫框就用那個畫框；有濾鏡就套；沒改過白框原色。快餓死降飽和。</summary>
        void ApplyProjector(Item item)
        {
            if (_projSquare == null || _projKey == null) return;
            _styles.TryGetValue(_projKey, out var style);
            bool edited = BlockPet.Polaroid.PolaroidRules.FrameEdited(style);
            var f = BlockPet.Polaroid.PolaroidRules.Frame(edited ? style.frame : null);
            _projPaper.color = edited ? f.bg : Color.white;
            var skin = edited && f.tile != null ? BlockPet.UI.Polaroid.PolaroidSkin.Load() : null;
            var tile = skin != null ? skin.FrameTile(f.tile) : null;
            _projPattern.sprite = tile;
            _projPattern.enabled = tile != null;

            // 2026-12-08 使用者決定：投影的照片不套濾鏡、快餓死也不變暗，原色（畫框照舊）
            if (_projShown != null && _projShown != _projSquare) Destroy(_projShown);
            _projShown = _projSquare;
            _projPhoto.texture = _projShown;
            _projPhoto.color = Color.white;
        }

        void DropProjectorTextures()
        {
            if (_projShown != null && _projShown != _projSquare) Destroy(_projShown);
            if (_projSquare != null) Destroy(_projSquare);
            _projShown = _projSquare = null;
            if (_projPhoto != null) _projPhoto.texture = null;
        }

        void AnimateProjector(float dt)
        {
            if (!_proj.gameObject.activeSelf) return;
            _projT += dt;
            float k = Mathf.Clamp01(_projT / 0.35f);
            k = 1f - (1f - k) * (1f - k);
            _projGroup.alpha = k;
            _projPhoto.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.92f, 1f, k);

            // 光束：最上面那扇窗上緣 (188～202, 370) → 拍立得下緣（左右各內縮一點），換成整個畫面的座標
            var root = _beamRt;
            Vector2 A(RectTransform from, float x, float y)
            {
                var world = from.TransformPoint(new Vector3(x - from.rect.width * from.pivot.x, from.rect.height * (1f - from.pivot.y) - y, 0f));
                var local = (Vector2)root.InverseTransformPoint(world);
                var r = root.rect;
                return new Vector2(local.x - r.xMin, r.yMax - local.y);
            }
            _beam.SetPoints(A(_bottom, 188f, 370f), A(_bottom, 202f, 370f), A(_top, ProjLeft + ProjW - 12f, ProjTop + ProjH + 2f), A(_top, ProjLeft + 14f, ProjTop + ProjH + 2f));
            _beam.color = new Color(1f, 1f, 1f, k);
        }

        /// <summary>這個房間最新一張照片的資料（手機上的，太久沒進的營地可能是舊的）。</summary>
        /// <summary>設計座標的長度在這台手機螢幕上是幾個像素（畫面照寬度縮放）。</summary>
        static int ScreenPx(float design) => Mathf.Clamp(Mathf.CeilToInt(design * Screen.width / DesignW), 64, 1024);

        static PhotoMeta LatestMeta(string roomId)
        {
            var photos = SaveManager.Instance != null && !string.IsNullOrEmpty(roomId) ? SaveManager.Instance.GetPhotosForRoom(roomId) : null;
            if (photos == null) return null;
            var ticks = new long[photos.Count];
            for (int i = 0; i < photos.Count; i++)
                if (photos[i] != null && !string.IsNullOrEmpty(photos[i].fileName)
                    && DateTime.TryParse(photos[i].timestamp, out var takenAt))
                    ticks[i] = takenAt.Ticks;

            int latest = RoomReelRules.LatestPhotoIndex(ticks);
            if (latest >= 0) return photos[latest];

            // Legacy metadata without a parseable timestamp: preserve the prior newest-entry fallback.
            for (int i = photos.Count - 1; i >= 0; i--)
                if (photos[i] != null && !string.IsNullOrEmpty(photos[i].fileName)) return photos[i];
            return null;
        }

        /// <summary>最新照片的時間（開場停在哪一間用）；沒有回 0。</summary>
        static long LatestTicks(string roomId)
        {
            var m = LatestMeta(roomId);
            return m != null && DateTime.TryParse(m.timestamp, out var t) ? t.Ticks : 0L;
        }

        // ─── 操作 ─────────────────────────────────────────────────────

        internal void OnRingDown(Vector2 design)
        {
            if (_entering) return;
            _reelDown = true;
            _reelMoved = false;
            _reelRef = null;
            _reelDownAt = design;
        }

        internal void OnRingDrag(Vector2 design)
        {
            if (!_reelDown) return;
            if ((design - _reelDownAt).sqrMagnitude > 64f) _reelMoved = true;
            var d = design - ReelCenter;
            if (d.magnitude < 12f) return; // 太靠近圓心，角度不準
            float a = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg; // 畫面座標 y 向下：順時針為正
            if (_reelRef == null) { _reelRef = a; return; }
            int steps = RoomReelRules.StepsForDrag(Mathf.DeltaAngle(_reelRef.Value, a));
            if (steps == 0) return;
            _sel += steps;
            _reelRef = a;
            _reelMoved = true;
            _spinT = -1f; // 手動轉就停掉開場動畫
            Haptics.Light();
        }

        internal void OnRingUp(Vector2 design, bool click)
        {
            if (!_reelDown) return;
            _reelDown = false;
            if (!click || _reelMoved || _entering || _busy || !isActiveAndEnabled) return;
            float r = (design - ReelCenter).magnitude;
            if (r <= KnobRadius) { _spinT = -1f; Enter(); return; } // 點一下圓心＝進去

            // 點窗：轉到那一格（點已經選中的那扇＝進去）
            float shown = _rotShown + (_spinT >= 0f ? RoomReelRules.SpinOffset(_spinT) : 0f);
            for (int w = 0; w < _wins.Length; w++)
            {
                float ang = (w * RoomReelRules.Step + shown) * Mathf.Deg2Rad;
                var c = ReelCenter + new Vector2(WinR * Mathf.Sin(ang), -WinR * Mathf.Cos(ang));
                if ((design - c).magnitude > WinSize / 2f + 4f) continue;
                int k = RoomReelRules.NearestK(w, _sel);
                _spinT = -1f;
                if (k == _sel) { Enter(); return; }
                _sel = k;
                Haptics.Light();
                return;
            }
        }

        // ─── 小工具 ───────────────────────────────────────────────────

        /// <summary>以中心 (cx, cy) 擺放（設計座標，y 向下），旋轉、縮放以中心。</summary>
        static RectTransform PlaceC(Transform parent, string name, float cx, float cy, float w, float h)
        {
            var rt = Place(parent, name, 0, 0, w, h);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(cx, -cy);
            return rt;
        }

        /// <summary>上深下透明的漸層（窗和孔洞上緣的內陰影）。</summary>
        static Sprite VGradient()
        {
            if (s_vGradient != null) return s_vGradient;
            const int h = 16;
            var tex = new Texture2D(1, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            for (int y = 0; y < h; y++)
            {
                float t = y / (h - 1f); // 0＝最下面
                tex.SetPixel(0, y, new Color(1f, 1f, 1f, t * t));
            }
            tex.Apply();
            s_vGradient = Sprite.Create(tex, new Rect(0, 0, 1, h), new Vector2(0.5f, 0.5f), 100f);
            return s_vGradient;
        }
    }
}
