using BlockPet.Hand;
using BlockPet.Polaroid;
using BlockPet.Travel;
using BlockPet.UI.Polaroid;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlockPet.UI.Travel
{
    // 旅行設定（設計文件 5.21 ⑥-5、⑥-1，2026-12-07）：
    // - 地圖右上「抽好友」左邊一顆小圓鈕（郵票圖示：粉紅鋸齒邊、奶油底、小山＋太陽、微微歪）。
    // - 下方面板「旅行設定」：
    //   1. 營地明信片：縮圖（右下黃色鉛筆，點了打開拍立得重新裝飾，按「設成營地明信片」就換成裝飾後的版本）＋「換一張」＋小字「被帶走 N 次・只有你們看得到」。
    //   2. 郵戳：預覽（圓框、外圈營地名、中間線條頭像、下面日期）＋圖案狗頭／魚頭＋6 色（預設郵戳紅）。
    // - 營地任一成員都能改，整個營地共用；已經寄出／帶走的不會變（郵戳跟著那張圖或那筆紀錄固定）。
    public partial class TravelScreen
    {
        const float SettingsH = 410f;
        static readonly Color StampPink = Hex(0xF28FA6);

        RectTransform _settingsLayer;
        Texture2D _settingsTex;
        string _settingsTexFile;
        bool _settingsSubscribed;

        // ─── 地圖右上的圓鈕 ────────────────────────────────────────────

        /// <summary>「抽好友」左邊的旅行設定鈕（drawX＝抽好友按鈕的左邊）。</summary>
        void BuildSettingsButton(float drawX)
        {
            const float s = 37f;
            var btn = Place(_header, "TravelSettings", drawX - 8f - s, 19, s, s);
            UIShapes.AddRounded(Place(btn, "Edge", 0, 3, s, s - 3f).gameObject, Hex(0xE3D6BE), s / 2f).raycastTarget = false;
            var fill = UIShapes.AddRounded(Place(btn, "Fill", 0, 0, s, s - 3f).gameObject, Cream, s / 2f);
            StampIcon(btn, (s - 20f) / 2f, (s - 3f - 22f) / 2f, 20f, 22f);
            Button(btn, fill, OpenTravelSettings);
        }

        /// <summary>小郵票圖示：粉紅鋸齒邊（邊上一圈奶油色小圓點）、奶油底、小山＋太陽，轉 −8°。</summary>
        void StampIcon(RectTransform parent, float x, float y, float w, float h)
        {
            var root = Place(parent, "StampIcon", x, y, w, h);
            root.pivot = new Vector2(0.5f, 0.5f);
            root.anchoredPosition = new Vector2(x + w / 2f, -(y + h / 2f));
            root.localRotation = Quaternion.Euler(0f, 0f, 8f); // 微微歪
            UIShapes.AddRounded(root.gameObject, StampPink, 2f).raycastTarget = false;
            // 鋸齒：沿四邊放奶油色小圓點，看起來像郵票的齒孔
            const float dot = 3.2f;
            for (float px = 2f; px <= w - 2f; px += 4f)
            {
                Dot(root, px - dot / 2f, -dot / 2f, dot);
                Dot(root, px - dot / 2f, h - dot / 2f, dot);
            }
            for (float py = 2f; py <= h - 2f; py += 4f)
            {
                Dot(root, -dot / 2f, py - dot / 2f, dot);
                Dot(root, w - dot / 2f, py - dot / 2f, dot);
            }
            var inner = Place(root, "Inner", 3.5f, 3.5f, w - 7f, h - 7f);
            inner.gameObject.AddComponent<Image>().color = Cream;
            inner.gameObject.GetComponent<Image>().raycastTarget = false;
            inner.gameObject.AddComponent<RectMask2D>();
            float iw = w - 7f, ih = h - 7f;
            // 太陽
            UIShapes.AddRounded(Place(inner, "Sun", iw - 6.5f, 2.5f, 4.5f, 4.5f).gameObject, Yellow, 2.25f).raycastTarget = false;
            // 小山：轉 45° 的方塊，只露出上半（被 RectMask2D 切掉下面）
            Mountain(inner, iw * 0.38f, ih, iw * 0.62f, Hex(0x8FBF6E));
            Mountain(inner, iw * 0.72f, ih, iw * 0.42f, Hex(0x6BAA55));
        }

        void Dot(RectTransform parent, float x, float y, float size) =>
            UIShapes.AddRounded(Place(parent, "Tooth", x, y, size, size).gameObject, Cream, size / 2f).raycastTarget = false;

        void Mountain(RectTransform parent, float cx, float baseY, float width, Color color)
        {
            float side = width / Mathf.Sqrt(2f);
            var m = Place(parent, "Mountain", cx - side / 2f, baseY - side / 2f, side, side);
            m.pivot = new Vector2(0.5f, 0.5f);
            m.anchoredPosition = new Vector2(cx, -baseY);
            m.localRotation = Quaternion.Euler(0f, 0f, 45f);
            var img = m.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
        }

        // ─── 面板 ──────────────────────────────────────────────────────

        void OpenTravelSettings()
        {
            var fb = FirebaseManager.Instance;
            if (_capture || fb == null || string.IsNullOrEmpty(fb.RoomId)) return;
            if (!_settingsSubscribed) { FirebaseManager.OnTravelSettingsChanged += OnTravelSettingsData; _settingsSubscribed = true; }
            CloseSheet();
            BuildTravelSettings();
        }

        void CloseTravelSettings()
        {
            if (_settingsLayer != null) Destroy(_settingsLayer.gameObject);
            _settingsLayer = null;
        }

        void OnTravelSettingsData()
        {
            if (this == null || _settingsLayer == null) return;
            BuildTravelSettings();
        }

        void BuildTravelSettings()
        {
            var fb = FirebaseManager.Instance;
            if (fb == null) return;
            if (_settingsLayer != null) Destroy(_settingsLayer.gameObject);
            _settingsLayer = Stretch(_root, "TravelSettings");
            _settingsLayer.SetAsLastSibling();
            var dim = _settingsLayer.gameObject.AddComponent<Image>();
            dim.color = new Color(Dim.r, Dim.g, Dim.b, 0.45f);
            var db = _settingsLayer.gameObject.AddComponent<Button>();
            db.transition = Selectable.Transition.None;
            db.onClick.AddListener(CloseTravelSettings);

            float k = _root.rect.width / DesignW;
            float bottom = BottomInsetDesign();
            var panel = new GameObject("Panel", typeof(RectTransform)).GetComponent<RectTransform>();
            panel.SetParent(_settingsLayer, false);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0f);
            panel.pivot = new Vector2(0.5f, 0f);
            panel.sizeDelta = new Vector2(DesignW, SettingsH + bottom);
            panel.localScale = Vector3.one * k;
            var bg = Stretch(panel, "Bg");
            UIShapes.AddShadow(bg, new Color(0f, 0f, 0f, 0.25f), 26, 30, -10);
            SkinImage(Stretch(bg, "Fill"), _pc?.sheet, Paper, 26, true).raycastTarget = true;
            SkinImage(Place(panel, "Handle", (DesignW - 40f) / 2f, 10, 40, 5), _pc?.handle, Line, 2.5f, false);

            var t = Label(panel, 18, 24, 260, 30, "旅行設定", 21, Ink);
            t.alignment = TextAlignmentOptions.Left;
            var close = Place(panel, "Close", DesignW - 18f - 44f, 20, 44, 44);
            var cImg = UIShapes.AddRounded(close.gameObject, Beige, 22);
            Label(close, 0, 0, 44, 44, "×", 20, Ink);
            Button(close, cImg, CloseTravelSettings);

            BuildCampPostcardRow(panel, fb, 66f);
            BuildStampRow(panel, fb, 236f);
        }

        // ─── 1. 營地明信片 ──────────────────────────────────────────────

        void BuildCampPostcardRow(RectTransform panel, FirebaseManager fb, float y)
        {
            var head = Label(panel, 18, y, 200, 20, "營地明信片", 14, Ink);
            head.alignment = TextAlignmentOptions.Left;
            var info = fb.CampPostcard;
            const float tw = 96f;
            float th = tw * PolaroidRules.CardH / PolaroidRules.CardW;
            var thumb = Place(panel, "Thumb", 18, y + 28f, tw, th);
            UIShapes.AddShadow(thumb, new Color(0f, 0f, 0f, 0.18f), 3, 8, 3);
            var raw = Stretch(thumb, "Img").gameObject.AddComponent<RawImage>();
            raw.color = Beige;
            raw.raycastTarget = true;
            if (info == null)
            {
                Label(thumb, 0, th / 2f - 10f, tw, 20, "還沒設", 12, SubText);
            }
            else
            {
                if (_settingsTex != null && _settingsTexFile == info.fileName + info.at) { raw.texture = _settingsTex; raw.color = Color.white; }
                else
                {
                    string key = info.fileName + info.at;
                    fb.LoadCampPostcardJpg(fb.RoomId, jpg =>
                    {
                        if (raw == null || jpg == null) return;
                        if (_settingsTex != null) Destroy(_settingsTex);
                        _settingsTex = new Texture2D(2, 2, TextureFormat.RGB24, false);
                        if (!_settingsTex.LoadImage(jpg)) return;
                        _settingsTexFile = key;
                        raw.texture = _settingsTex;
                        raw.color = Color.white;
                    });
                }
                // 右下黃色鉛筆：點縮圖打開拍立得重新裝飾
                var pencil = Place(thumb, "Pencil", tw - 20f, th - 20f, 26, 26);
                UIShapes.AddRounded(pencil.gameObject, Yellow, 13).raycastTarget = false;
                Label(pencil, 0, 0, 26, 26, "✎", 14, Ink);
            }
            var tb = thumb.gameObject.AddComponent<Button>();
            tb.targetGraphic = raw;
            tb.onClick.AddListener(() => { if (fb.CampPostcard != null) EditCampPostcard(); else OpenPickCampPostcard(); });

            float rx = 18f + tw + 18f;
            const float bw = 120f;
            var change = Place(panel, "Change", rx, y + 34f, bw, 42);
            var chImg = SkinImage(change, _pc?.btnNo, Color.white, 14, true);
            Label(change, 0, 0, bw, 42, info == null ? "選一張" : "換一張", 14, Ink);
            Button(change, chImg, OpenPickCampPostcard);
            var note = Label(panel, rx, y + 84f, DesignW - rx - 18f, 36,
                info == null ? "給來玩的寵物帶回去・有人臉的不能選" : $"被帶走 {fb.CampPostcardTaken} 次・只有你們看得到", 11, SubText);
            note.alignment = TextAlignmentOptions.TopLeft;
            note.enableWordWrapping = true;
        }

        /// <summary>點營地明信片縮圖：打開拍立得重新裝飾，按「設成營地明信片」就換成裝飾後的版本（⑥-1）。</summary>
        void EditCampPostcard()
        {
            var fb = FirebaseManager.Instance;
            var info = fb?.CampPostcard;
            if (info == null) return;
            var meta = CampPhotosNewestFirst().Find(m => m.fileName == info.fileName);
            if (meta == null) { ShowToast("找不到這張照片，換一張吧"); return; }
            CloseTravelSettings();
            PolaroidScreen.OpenForSend(meta, "設成營地明信片", (jpg, caption) =>
            {
                if (this == null) return;
                SaveCampPostcard(meta.fileName, jpg);
            });
        }

        void OpenPickCampPostcard()
        {
            var fb = FirebaseManager.Instance;
            if (_capture || fb == null) return;
            CloseTravelSettings();
            _pickFriend = null;
            _pickFriendIdx = -1;
            _pickMode = PickMode.CampPostcard;
            CloseSheet();
            BuildPick();
            _polaroids = null;
            fb.GetAllPolaroids(map =>
            {
                if (this == null || _pickLayer == null) return;
                _polaroids = map;
                BuildPickGrid();
            });
        }

        /// <summary>選照片面板選好了（營地明信片模式）：裝飾過的用裝飾後的版本，沒裝飾過的直接設成白邊拍立得。</summary>
        void PickCampPostcard(PhotoMeta meta, bool decorated)
        {
            PolaroidStyle style = null;
            System.Collections.Generic.List<PolaroidSticker> stickers = null;
            if (decorated && _polaroids != null && _polaroids.TryGetValue(PolaroidRules.PhotoKey(meta.fileName), out var d)) { style = d.style; stickers = d.stickers; }
            byte[] jpg = null;
            try { jpg = PolaroidScreen.RenderPostcard(meta, style, stickers); }
            catch (System.Exception e) { Debug.LogWarning("[Postcard] 畫營地明信片失敗：" + e.Message); }
            if (jpg == null) { ShowToast("讀不到這張照片"); return; }
            ClosePick();
            SaveCampPostcard(meta.fileName, jpg);
        }

        void SaveCampPostcard(string fileName, byte[] jpg)
        {
            var fb = FirebaseManager.Instance;
            if (fb == null) return;
            fb.SetCampPostcard(fileName, jpg, ok =>
            {
                if (this == null) return;
                ShowToast(ok ? "營地明信片換好了！" : "沒有存成功，等一下再試");
                if (ok) OpenTravelSettings();
            });
        }

        // ─── 2. 郵戳 ───────────────────────────────────────────────────

        void BuildStampRow(RectTransform panel, FirebaseManager fb, float y)
        {
            var head = Label(panel, 18, y, 200, 20, "郵戳", 14, Ink);
            head.alignment = TextAlignmentOptions.Left;
            string art = fb.StampArt, color = fb.StampColor;
            // 預覽
            var holder = Place(panel, "Preview", 18, y + 28f, 104, 104);
            UIShapes.AddRounded(holder.gameObject, Cream, 14).raycastTarget = false;
            PostcardArt.CampStamp(holder, _pc, _skin != null ? _skin.font : null, 6, 6, 92, art, color, CampName(),
                                  PostcardRules.PostmarkDate(fb.ServerNowMs));

            // 圖案：狗頭／魚頭
            float x0 = 18f + 104f + 18f;
            var artLabel = Label(panel, x0, y + 28f, 60, 18, "圖案", 11, SubText);
            artLabel.alignment = TextAlignmentOptions.Left;
            string[] arts = { PostcardRules.StampDog, PostcardRules.StampFish };
            for (int i = 0; i < arts.Length; i++)
            {
                string a = arts[i];
                var b = Place(panel, "Art_" + a, x0 + i * 52f, y + 48f, 44, 44);
                bool on = a == art;
                var bImg = UIShapes.AddRounded(b.gameObject, on ? Hex(0xFFF1C9) : Beige, 12);
                if (on) UIShapes.AddRing(Stretch(b, "On").gameObject, Yellow, 12);
                var sprite = _pc != null ? _pc.StampArt(a) : null;
                if (sprite != null)
                {
                    var ic = Place(b, "Icon", 7, 7, 30, 30).gameObject.AddComponent<Image>();
                    ic.sprite = sprite;
                    ic.preserveAspect = true;
                    ic.color = PostcardArt.StampColor(color);
                    ic.raycastTarget = false;
                }
                else Label(b, 0, 0, 44, 44, a == PostcardRules.StampFish ? "魚" : "狗", 14, Ink);
                Button(b, bImg, () => fb.SetStamp(a, fb.StampColor));
            }

            // 顏色：6 色
            var colLabel = Label(panel, x0, y + 98f, 60, 18, "顏色", 11, SubText);
            colLabel.alignment = TextAlignmentOptions.Left;
            for (int i = 0; i < PostcardRules.StampColors.Length; i++)
            {
                string c = PostcardRules.StampColors[i];
                const float d = 28f;
                var b = Place(panel, "Color_" + i, x0 + i * (d + 9f), y + 118f, d, d);
                var bImg = UIShapes.AddRounded(b.gameObject, PostcardArt.StampColor(c), d / 2f);
                bImg.raycastTarget = true;
                if (c == color)
                {
                    var ring = Place(b, "On", -4, -4, d + 8f, d + 8f);
                    UIShapes.AddRing(ring.gameObject, Ink, (d + 8f) / 2f);
                }
                Button(b, bImg, () => fb.SetStamp(fb.StampArt, c));
            }

            var note = Label(panel, 18, y + 146f, DesignW - 36f, 16, "營地成員都能改・已經寄出、被帶走的明信片不會變", 11, SubText);
            note.alignment = TextAlignmentOptions.Left;
        }

        void OnDestroySettings()
        {
            if (_settingsSubscribed) FirebaseManager.OnTravelSettingsChanged -= OnTravelSettingsData;
            _settingsSubscribed = false;
            if (_settingsTex != null) Destroy(_settingsTex);
        }
    }
}
