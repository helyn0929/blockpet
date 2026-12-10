using System.Collections;
using System.Collections.Generic;
using BlockPet.Hand;
using BlockPet.Polaroid;
using BlockPet.UI.Album;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlockPet.UI.Polaroid
{
    /// <summary>
    /// 拍立得分割畫面的下方面板（設計文件 5.26 ②③④，2026-11-07 晚上改版）：(14, 497) 362 × 199。
    /// 只有裝飾頁：「貼紙／畫框／濾鏡」小分頁＋工具區（在工具區上滑是捲動）＋短滑動條。另外是提示、下載與分享。
    /// 2026-12-10 使用者決定：寵物頁（縮小的營地、愛心、進化條、寵物跳／歪頭）拿掉，和設計 5.26 的兩頁不同；
    /// 頁數小點、左右滑換頁、卡片右下的編輯鈕一起拿掉。
    /// </summary>
    public partial class PolaroidScreen
    {
        enum Tab { Stickers, Frames, Filters }

        const float PanelX = 14f, PanelY = 497f, PanelW = 362f, PanelH = 199f;
        const float TrayTop = 52f, Cell = 52f, Gap = 8f, TrayPad = 12f;
        const float ThumbW = 84f, ThumbH = 72f;

        static readonly Color CellBg = PUI.Hex(0xF4ECDD);

        Tab _tab;
        RectTransform _panel, _decoPage;

        // 裝飾頁
        readonly RectTransform[] _tabs = new RectTransform[3];
        readonly Image[] _tabBgs = new Image[3];
        readonly TMP_Text[] _tabTexts = new TMP_Text[3];
        TMP_Text _tabNote;
        RectTransform _trayView, _trayContent, _scrollTrack, _scrollThumb;
        ScrollRect _trayScroll;
        CanvasGroup _trayGroup;
        bool _exporting;

        // 提示：深色小標（「只有小美能換畫框」）、存好的 toast
        RectTransform _hint, _toast;
        TMP_Text _hintText, _toastText;
        CanvasGroup _hintGroup, _toastGroup;
        Image _toastCheck;
        float _hintUntil, _toastUntil;

        static readonly string[] TabNames = { "貼紙", "畫框", "濾鏡" };

        // ─── 面板、換頁 ────────────────────────────────────────────────

        void BuildPanel()
        {
            _panel = PUI.Place(_design, "Panel", PanelX, PanelY, PanelW, PanelH);
            PUI.Hit(_panel);
            _panel.gameObject.AddComponent<RectMask2D>().softness = Vector2Int.zero;
            _decoPage = PUI.Place(_panel, "Deco", 0, 0, PanelW, PanelH);
            BuildDecoPage(_decoPage);
        }

        void UpdatePanel(float dt)
        {
            // 滑動條小點跟著捲動比例在 0～26 移動
            bool scrollable = _trayContent.sizeDelta.x > PanelW + 1f;
            _scrollTrack.gameObject.SetActive(scrollable);
            if (scrollable)
                _scrollThumb.anchoredPosition = new Vector2(26f * Mathf.Clamp01(_trayScroll.horizontalNormalizedPosition), 0f);

            _hintGroup.alpha = Mathf.MoveTowards(_hintGroup.alpha, Time.unscaledTime < _hintUntil ? 1f : 0f, dt / 0.15f);
            _toastGroup.alpha = Mathf.MoveTowards(_toastGroup.alpha, Time.unscaledTime < _toastUntil ? 1f : 0f, dt / 0.2f);
        }

        static Rect ChatAspectFill(float texW, float texH, float boxW, float boxH) =>
            BlockPet.UI.Chat.ChatScreenController.AspectFill(texW, texH, boxW, boxH);

        // ─── 裝飾頁 ────────────────────────────────────────────────────

        void BuildDecoPage(RectTransform page)
        {
            PUI.Fill(PUI.Stretch(page, "Bg"), _skin?.panelMask, true, Cream, 20).color = Cream;

            // 小分頁 (10, 8)：高 28、圓角 14、內距 0 12、13 Black
            float x = 10f;
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                var t = PUI.Place(page, "Tab" + TabNames[i], x, 8, 60, 28);
                _tabBgs[i] = PUI.Fill(PUI.Stretch(t, "Bg"), _skin?.dtabOff, true, Cream, 14);
                _tabTexts[i] = PUI.Label(_font, t, 12, 0, 40, 28, TabNames[i], 13, Sub, TextAlignmentOptions.Center);
                float tw = Mathf.Ceil(_tabTexts[i].GetPreferredValues(TabNames[i]).x);
                _tabTexts[i].rectTransform.sizeDelta = new Vector2(tw, 28f);
                t.sizeDelta = new Vector2(tw + 24f, 28f);
                PUI.MakeButton(t.gameObject, _tabBgs[i], () => { _tab = (Tab)k; BuildTray(true); });
                _tabs[i] = t;
                x += tw + 24f + 6f;
            }
            _tabNote = PUI.Label(_font, page, x + 2f, 8, PanelW - x - 12f, 28, "", 11, Note, TextAlignmentOptions.Left);

            // 工具區：左右滑（ScrollRect 自己吃掉拖曳，不會換頁）
            _trayView = PUI.Place(page, "Tray", 0, TrayTop - 4f, PanelW, PanelH - TrayTop - 12f);
            _trayView.gameObject.AddComponent<RectMask2D>();
            PUI.Hit(_trayView);
            _trayGroup = _trayView.gameObject.AddComponent<CanvasGroup>();
            _trayContent = PUI.Place(_trayView, "Content", 0, 0, PanelW, _trayView.sizeDelta.y);
            _trayScroll = _trayView.gameObject.AddComponent<ScrollRect>();
            _trayScroll.content = _trayContent;
            _trayScroll.viewport = _trayView;
            _trayScroll.vertical = false;
            _trayScroll.movementType = ScrollRect.MovementType.Elastic;
            _trayScroll.scrollSensitivity = 20f;

            // 最下方置中短滑動條：軌道 44 × 4、小點 18 × 4 在 0～26 移動（下 6）
            _scrollTrack = PUI.Place(page, "ScrollTrack", PanelW / 2f - 22f, PanelH - 6f - 4f, 44, 4);
            PUI.Fill(_scrollTrack, _skin?.scrollTrack, false, new Color(Ink.r, Ink.g, Ink.b, 0.12f), 2).raycastTarget = false;
            _scrollThumb = PUI.Place(_scrollTrack, "Thumb", 0, 0, 18, 4);
            PUI.Fill(_scrollThumb, _skin?.scrollThumb, false, new Color(Ink.r, Ink.g, Ink.b, 0.45f), 2).raycastTarget = false;
        }

        void RefreshTabs()
        {
            for (int i = 0; i < 3; i++)
            {
                bool on = (int)_tab == i;
                var sp = on ? _skin?.dtabOn : _skin?.dtabOff;
                if (sp != null) { _tabBgs[i].sprite = sp; _tabBgs[i].color = Color.white; }
                else _tabBgs[i].color = on ? Ink : new Color(Cream.r, Cream.g, Cream.b, 0.9f);
                _tabTexts[i].color = on ? PUI.Hex(0xFFF8EC) : Sub;
            }
            if (_tab == Tab.Stickers) _tabNote.text = $"還能貼 {PolaroidRules.StickersLeft(_stickers, Me)} 個";
            else _tabNote.text = "大家都會看到";
        }

        /// <summary>重建工具區；resetScroll＝回到最左邊（換分頁、換張時）。</summary>
        void BuildTray(bool resetScroll = false)
        {
            if (_trayContent == null) return;
            float keep = _trayScroll != null ? _trayScroll.horizontalNormalizedPosition : 0f;
            for (int i = _trayContent.childCount - 1; i >= 0; i--) Kill(_trayContent.GetChild(i).gameObject);
            RefreshTabs();
            _trayGroup.alpha = 1f;
            float w;
            switch (_tab)
            {
                case Tab.Frames: w = BuildFrameCells(); break;
                case Tab.Filters: w = BuildFilterCells(); break;
                default: w = BuildStickerCells(); break;
            }
            _trayContent.sizeDelta = new Vector2(Mathf.Max(PanelW, w), _trayContent.sizeDelta.y);
            _trayScroll.horizontalNormalizedPosition = resetScroll ? 0f : keep;
        }

        /// <summary>貼紙：兩排、每格 52（圓角 14、間距 8）；上排寵物貼紙（底 #FCEFC8），下排手畫貼紙（底 #F4ECDD）。貼滿整排變淡 40%。</summary>
        float BuildStickerCells()
        {
            bool full = !PolaroidRules.CanAddSticker(_stickers, Me);
            _trayGroup.alpha = full ? 0.4f : 1f;
            int cols = PolaroidRules.Tray.Length / 2;
            for (int i = 0; i < PolaroidRules.Tray.Length; i++)
            {
                string kind = PolaroidRules.Tray[i];
                bool pet = PolaroidRules.IsPetSticker(kind);
                int row = i / cols, col = i % cols;
                var c = PUI.Place(_trayContent, "Cell", TrayPad + col * (Cell + Gap), 4f + row * (Cell + Gap), Cell, Cell);
                var bg = PUI.Fill(PUI.Stretch(c, "Bg"), pet ? _skin?.cellPet : _skin?.cellAlt, true, pet ? PUI.Hex(0xFCEFC8) : CellBg, 14);
                var art = PolaroidStickerArt.Create(c, kind, pet ? 44f : 36f, _skin, out _);
                art.anchoredPosition = new Vector2((Cell - art.sizeDelta.x) / 2f, -(Cell - art.sizeDelta.y) / 2f);
                PUI.MakeButton(c.gameObject, bg, () => AddSticker(kind));
            }
            return TrayPad + cols * Cell + (cols - 1) * Gap + TrayPad;
        }

        /// <summary>畫框：10 種，兩排、格子 52（底 #F4ECDD）；小拍立得預覽 25 × 30＋名字 9 Black；選到外框 3 #F6C945。營地成員都能換。</summary>
        float BuildFrameCells()
        {
            bool owner = CanFrameFilter;
            int cols = (PolaroidRules.Frames.Length + 1) / 2;
            string cur = PolaroidRules.Frame(_style.frame).key;
            for (int i = 0; i < PolaroidRules.Frames.Length; i++)
            {
                var f = PolaroidRules.Frames[i];
                int row = i / cols, col = i % cols;
                var c = PUI.Place(_trayContent, "Frame_" + f.key, TrayPad + col * (Cell + Gap), 4f + row * (Cell + Gap), Cell, Cell);
                c.gameObject.AddComponent<CanvasGroup>().alpha = owner ? 1f : 0.5f;
                var bg = PUI.Fill(PUI.Stretch(c, "Bg"), _skin?.cellAlt, true, CellBg, 14);
                var mini = PUI.Place(c, "Mini", (Cell - 25f) / 2f, 5, 25, 30);
                var mb = mini.gameObject.AddComponent<Image>();
                mb.color = f.bg;
                mb.raycastTarget = false;
                var tile = _skin != null && f.tile != null ? _skin.FrameTile(f.tile) : null;
                if (tile != null)
                {
                    var ti = PUI.Stretch(mini, "Pattern").gameObject.AddComponent<Image>();
                    ti.sprite = tile; ti.type = Image.Type.Tiled; ti.raycastTarget = false;
                    ti.pixelsPerUnitMultiplier = 2f; // 縮小的花樣
                }
                var ph = PUI.Place(mini, "Photo", 2.5f, 2.5f, 20, 20).gameObject.AddComponent<Image>();
                ph.color = PUI.Hex(0xC9BFAF);
                ph.raycastTarget = false;
                if (mb.color.grayscale > 0.95f && tile == null) UIShapes.AddThinRing(PUI.Stretch(mini, "Edge").gameObject, PUI.Hex(0xE2D6C0), 1).raycastTarget = false;
                PUI.Label(_font, c, 0, 36, Cell, 14, f.name, 9, Ink, TextAlignmentOptions.Center);
                if (f.key == cur) Ring(c, Cell, Cell, 14f);
                string key = f.key;
                PUI.MakeButton(c.gameObject, bg, () => PickFrame(key));
            }
            return TrayPad + cols * Cell + (cols - 1) * Gap + TrayPad;
        }

        /// <summary>濾鏡：3 種，一排 84 × 72（用這張照片套濾鏡、圓角 13）＋名字 11 Black；選到外框 3 #F6C945；再點一次取消。</summary>
        float BuildFilterCells()
        {
            bool owner = CanFrameFilter;
            string cur = _style.filter;
            for (int i = 0; i < PolaroidRules.Filters.Length; i++)
            {
                var f = PolaroidRules.Filters[i];
                var c = PUI.Place(_trayContent, "Filter_" + f.key, TrayPad + i * (ThumbW + Gap), 56f - TrayTop + 4f, ThumbW, ThumbH + 20f);
                c.gameObject.AddComponent<CanvasGroup>().alpha = owner ? 1f : 0.5f;
                var holder = PUI.Place(c, "Thumb", 0, 0, ThumbW, ThumbH);
                var mask = UIShapes.AddRounded(holder.gameObject, PUI.Hex(0xE9E2D6), 13);
                holder.gameObject.AddComponent<Mask>().showMaskGraphic = true;
                var raw = PUI.Stretch(holder, "Img").gameObject.AddComponent<RawImage>();
                raw.raycastTarget = false;
                raw.texture = _filterThumbs.TryGetValue(f.key, out var tex) ? tex : null;
                raw.enabled = raw.texture != null;
                FisheyeImage.Set(raw, raw.enabled && Current != null && Current.fisheye);
                if (tex != null) raw.uvRect = ChatAspectFill(tex.width, tex.height, ThumbW, ThumbH);
                var name = PUI.Label(_font, c, -6, ThumbH + 4f, ThumbW + 12f, 16, f.name, 11, Ink, TextAlignmentOptions.Center);
                name.overflowMode = TextOverflowModes.Overflow;
                if (f.key == cur) Ring(c, ThumbW, ThumbH, 13f);
                string key = f.key;
                PUI.MakeButton(c.gameObject, mask, () => PickFilter(key));
            }
            return TrayPad + PolaroidRules.Filters.Length * (ThumbW + Gap) - Gap + TrayPad;
        }

        /// <summary>選到的外框 3 #F6C945（外擴 3）。</summary>
        void Ring(RectTransform cell, float w, float h, float radius)
        {
            var r = PUI.Place(cell, "Ring", -3, -3, w + 6f, h + 6f);
            if (_skin != null && _skin.cellRing != null)
            {
                var img = r.gameObject.AddComponent<Image>();
                img.sprite = _skin.cellRing; img.type = Image.Type.Sliced; img.raycastTarget = false;
            }
            else UIShapes.AddRing(r.gameObject, Yellow, radius + 3f).raycastTarget = false;
        }

        void PickFrame(string key)
        {
            if (!CanFrameFilter) { ShowLocked("畫框"); return; }
            var m = Current;
            if (m == null || _style.frame == key) return;
            _style.frame = key;
            ApplyStyle();
            BuildTray();
            FirebaseManager.Instance?.SetPolaroidStyle(m.fileName, Copy(_style));
        }

        /// <summary>點濾鏡：換成這個；再點一次已選的就取消（回到沒有濾鏡）。</summary>
        void PickFilter(string key)
        {
            if (!CanFrameFilter) { ShowLocked("濾鏡"); return; }
            var m = Current;
            if (m == null) return;
            _style.filter = PolaroidRules.ToggleFilter(_style.filter, key);
            RefreshFiltered();
            ApplyStyle();
            BuildTray();
            FirebaseManager.Instance?.SetPolaroidStyle(m.fileName, Copy(_style));
        }

        void ShowLocked(string what) => ShowHint($"登入後才能換{what}", 1.6f);

        /// <summary>畫框、濾鏡：營地成員都能換（2026-11-08 使用者決定）。</summary>
        bool CanFrameFilter => Current != null && PolaroidRules.CanFrameFilter(Me);

        // ─── 提示 ──────────────────────────────────────────────────────

        void BuildToasts()
        {
            // 深色小標（面板中間）
            _hint = PUI.Place(_design, "Hint", 0, PanelY + 90f, 160, 30);
            _hintGroup = _hint.gameObject.AddComponent<CanvasGroup>();
            _hintGroup.alpha = 0f;
            _hintGroup.blocksRaycasts = false;
            PUI.Fill(PUI.Stretch(_hint, "Bg"), _skin?.tagDark, true, new Color(Ink.r, Ink.g, Ink.b, 0.9f), 10).raycastTarget = false;
            _hintText = PUI.Label(_font, _hint, 12, 0, 136, 30, "", 13, PUI.Hex(0xFFF8EC), TextAlignmentOptions.Center);

            // 「✓ 已存到手機相簿」：y 250，內距 11 18，15 Black 白
            _toast = PUI.Place(_design, "Toast", 0, 250, 220, 44);
            _toastGroup = _toast.gameObject.AddComponent<CanvasGroup>();
            _toastGroup.alpha = 0f;
            _toastGroup.blocksRaycasts = false;
            PUI.Fill(PUI.Stretch(_toast, "Bg"), _skin?.toast, true, new Color(Ink.r, Ink.g, Ink.b, 0.9f), 18).raycastTarget = false;
            _toastCheck = PUI.Icon(_toast, _skin?.iconCheck, 18, 13, 18, Color.white);
            _toastText = PUI.Label(_font, _toast, 18, 0, 180, 44, "", 15, Color.white, TextAlignmentOptions.Left);
        }

        void ShowHint(string text, float seconds)
        {
            _hintText.text = text;
            float tw = Mathf.Ceil(_hintText.GetPreferredValues(text).x);
            _hintText.rectTransform.sizeDelta = new Vector2(tw, 30f);
            _hint.sizeDelta = new Vector2(tw + 24f, 30f);
            _hint.anchoredPosition = new Vector2((DesignW - tw - 24f) / 2f, _hint.anchoredPosition.y);
            _hintUntil = Time.unscaledTime + seconds;
        }

        void ShowToast(string text, bool check)
        {
            _toastText.text = text;
            _toastCheck.enabled = check && _toastCheck.sprite != null;
            float iconW = _toastCheck.enabled ? 18f + 6f : 0f;
            float tw = Mathf.Ceil(_toastText.GetPreferredValues(text).x);
            _toastText.rectTransform.anchoredPosition = new Vector2(18f + iconW, 0f);
            _toastText.rectTransform.sizeDelta = new Vector2(tw, 44f);
            float w = 18f + iconW + tw + 18f;
            _toast.sizeDelta = new Vector2(w, 44f);
            _toast.anchoredPosition = new Vector2((DesignW - w) / 2f, -250f);
            _toastUntil = Time.unscaledTime + 2.6f;
        }

        // ─── 下載、分享 ────────────────────────────────────────────────

        void Export(bool share)
        {
            if (_exporting || Current == null) return;
            if (_filtered == null) { ShowToast("照片還在讀取，等一下再試", false); return; }
            Deselect();
            StartCoroutine(ExportRoutine(share));
        }

        IEnumerator ExportRoutine(bool share)
        {
            _exporting = true;
            yield return null;
            byte[] jpg = null;
            try { jpg = PolaroidExport.Render(_filtered, _style, _stickers, _skin, _font, PhotoTime(Current), Current.fisheye); }
            catch (System.Exception e) { Debug.LogWarning("[Polaroid] 畫下載圖失敗：" + e.Message); }
            System.Action<bool, string> done = (ok, msg) =>
            {
                _exporting = false;
                if (ok && !share) { _flashT = 0f; _flash.enabled = true; }
                if (!string.IsNullOrEmpty(msg)) ShowToast(msg, ok && !share);
            };
            if (share) PhotoExport.ShareImage(jpg, done);
            else PhotoExport.SaveImage(jpg, done);
        }
    }
}
