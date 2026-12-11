using System.Collections.Generic;
using BlockPet.Hand;
using BlockPet.Travel;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlockPet.UI.Travel
{
    /// <summary>
    /// 營地明信片被帶走的首頁小橫幅（2026-12-08 使用者決定）：
    /// 別的營地的寵物帶走我們的營地明信片 → 首頁上方滑下一條「○○ 營地的寵物帶走了你的明信片」，幾秒後自己收起；
    /// 同時好幾個合成一條「○○ 等 N 個營地…」。營地每個成員各看一次（記在手機上）。
    /// 點橫幅打開小卡片：每一筆國家、營地名、寵物名字、多久以前；下面「好」。
    /// 太久以前（和明信片一樣 3 天）的不補通知；資料是 Rooms/{營地}/campPostcardTaken。
    /// </summary>
    public partial class TravelHomeOverlay
    {
        const string PrefsSeenTaken = "BlockPet.Postcard.TakenSeen.";
        const float BannerSlide = 0.3f, BannerStay = 4f;
        const int CardMaxRows = 5;

        RectTransform _banner, _takenLayer;
        float _bannerT = -1f;
        readonly List<FirebaseManager.CampTakenRecord> _bannerRecords = new List<FirebaseManager.CampTakenRecord>();

        string TakenSeenKey(FirebaseManager fb) => PrefsSeenTaken + fb.RoomId + "." + fb.GetUserId();

        void UpdateTakenBanner(FirebaseManager fb)
        {
            if (_banner != null) { AnimateBanner(); return; }
            if (_takenLayer != null || _backLayer.gameObject.activeSelf || !IsHome()) return;
            var all = fb.CampTakenList;
            if (all == null || all.Count == 0) return;

            string key = TakenSeenKey(fb);
            var seen = new List<string>(PlayerPrefs.GetString(key, "").Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries));
            long now = fb.ServerNowMs;
            var fresh = new List<FirebaseManager.CampTakenRecord>();
            foreach (var r in all)
                if (r != null && !string.IsNullOrEmpty(r.trip) && now - r.at <= PopupMaxAgeMs && !seen.Contains(r.trip)) fresh.Add(r);
            if (fresh.Count == 0) return;

            // 一跳出來就算看過（每個成員各看一次）
            foreach (var r in fresh) seen.Add(r.trip);
            if (seen.Count > 200) seen.RemoveRange(0, seen.Count - 200);
            PlayerPrefs.SetString(key, string.Join(",", seen));
            PlayerPrefs.Save();
            foreach (var r in fresh) fb.FriendProfile(r.from); // 先開始讀名字、國家、寵物（點開卡片時用）
            ShowBanner(fb, fresh);
        }

        void ShowBanner(FirebaseManager fb, List<FirebaseManager.CampTakenRecord> records)
        {
            _bannerRecords.Clear();
            _bannerRecords.AddRange(records);
            float k = _root.rect.width / DesignW;
            _banner = Design(_root, "TakenBanner");
            _banner.localScale = Vector3.one * k;
            _banner.sizeDelta = new Vector2(DesignW, 64f);
            _banner.gameObject.AddComponent<CanvasGroup>().alpha = 0f;

            var bar = Place(_banner, "Bar", 16, 8, DesignW - 32f, 48);
            UIShapes.AddShadow(bar, new Color(0f, 0f, 0f, 0.18f), 4, 16, 6);
            var bg = UIShapes.AddRounded(Stretch(bar, "Bg").gameObject, Paper, 16);
            bg.raycastTarget = true;
            UIShapes.AddRounded(Place(bar, "Dot", 14, 16, 16, 16).gameObject, Yellow, 8).raycastTarget = false;
            string first = CampName(fb, records[0].from);
            string text = records.Count == 1
                ? $"{first} 營地的寵物帶走了你的明信片"
                : $"{first} 等 {records.Count} 個營地的寵物帶走了你的明信片";
            var t = Label(bar, 38, 0, DesignW - 32f - 52f, 48, text, 14, Ink, TextAlignmentOptions.Left);
            t.overflowMode = TextOverflowModes.Ellipsis;
            var b = bar.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.onClick.AddListener(() => { CloseBanner(); ShowTakenCard(); });
            _bannerT = 0f;
            AnimateBanner();
        }

        void AnimateBanner()
        {
            if (_banner == null) return;
            _bannerT += Time.unscaledDeltaTime;
            float total = BannerSlide * 2f + BannerStay;
            if (_bannerT >= total) { CloseBanner(); return; }
            float down = Mathf.Clamp01(_bannerT / BannerSlide), up = Mathf.Clamp01((total - _bannerT) / BannerSlide);
            float e = Mathf.SmoothStep(0f, 1f, Mathf.Min(down, up));
            float k = _banner.localScale.x;
            // 在狀態欄下方淡入、往下滑一點，不經過狀態欄（2026-12-08 使用者：不要遮住狀態欄）
            float below = BarBottom();
            _banner.anchoredPosition = new Vector2(0f, Mathf.Lerp(-below + 12f * k, -below, e));
            var g = _banner.GetComponent<CanvasGroup>();
            if (g != null) g.alpha = e;
        }

        /// <summary>狀態欄下緣離畫面頂端多遠（畫布單位）；狀態欄沒顯示時用安全區域下面一點。</summary>
        float BarBottom()
        {
            float sc = _canvas.scaleFactor > 0f ? _canvas.scaleFactor : 1f;
            if (PetWalkArea.TopScreenY.HasValue) return Mathf.Max(0f, (Screen.height - PetWalkArea.TopScreenY.Value) / sc);
            return TopInset() + 64f * (_root.rect.width / DesignW);
        }

        void CloseBanner()
        {
            if (_banner != null) Destroy(_banner.gameObject);
            _banner = null;
            _bannerT = -1f;
        }

        /// <summary>點橫幅：小卡片列出是誰帶走的。</summary>
        void ShowTakenCard()
        {
            var fb = FirebaseManager.Instance;
            if (fb == null || _bannerRecords.Count == 0) return;
            _takenLayer = Stretch(_root, "TakenCard");
            var dim = _takenLayer.gameObject.AddComponent<Image>();
            dim.color = Dim;
            var close = _takenLayer.gameObject.AddComponent<Button>();
            close.targetGraphic = dim;
            close.onClick.AddListener(CloseTakenCard);

            float k = _root.rect.width / DesignW;
            var design = Design(_takenLayer, "Design");
            design.localScale = Vector3.one * k;
            design.anchoredPosition = new Vector2(0f, -TopInset());

            int rows = Mathf.Min(CardMaxRows, _bannerRecords.Count);
            const float RowH = 56f, W = 320f;
            float h = 64f + rows * RowH + (_bannerRecords.Count > rows ? 22f : 0f) + 16f + 53f + 20f;
            float x = (DesignW - W) / 2f, top = Mathf.Max(120f, (640f - h) / 2f);
            var card = Place(design, "Card", x, top, W, h);
            UIShapes.AddShadow(card, new Color(0f, 0f, 0f, 0.3f), 4, 24, 10);
            UIShapes.AddRounded(Stretch(card, "Bg").gameObject, Paper, 20).raycastTarget = true; // 點卡片不會關

            Label(card, 0, 22, W, 26, "誰帶走了你的明信片", 17, Ink, TextAlignmentOptions.Center);
            long now = fb.ServerNowMs;
            float y = 64f;
            for (int i = 0; i < rows; i++)
            {
                var r = _bannerRecords[i];
                var p = fb.FriendProfile(r.from);
                string country = p != null ? PostcardRules.CountryName(p.country) : "";
                string camp = CampName(fb, r.from);
                var nameT = Label(card, 22, y + 5.5f, W - 44f, 23, (country.Length > 0 ? country + "  " : "") + camp, 15, Ink, TextAlignmentOptions.Left);
                nameT.overflowMode = TextOverflowModes.Ellipsis;
                string pet = p != null && !string.IsNullOrEmpty(p.pet) ? p.pet + "・" : "";
                Label(card, 22, y + 30f, W - 44f, 18, pet + Ago(now - r.at), 12, SubText, TextAlignmentOptions.Left);
                if (i < rows - 1) UIShapes.AddRounded(Place(card, "Line", 22, y + RowH - 1f, W - 44f, 1).gameObject, new Color(Ink.r, Ink.g, Ink.b, 0.08f), 0).raycastTarget = false;
                y += RowH;
            }
            if (_bannerRecords.Count > rows)
            {
                Label(card, 0, y, W, 20, $"還有 {_bannerRecords.Count - rows} 個營地", 12, SubText, TextAlignmentOptions.Center);
                y += 22f;
            }
            Btn(card, (W - 266f) / 2f, y + 16f, 266f, true, "好", CloseTakenCard);
        }

        void CloseTakenCard()
        {
            if (_takenLayer != null) Destroy(_takenLayer.gameObject);
            _takenLayer = null;
        }

        static string CampName(FirebaseManager fb, string roomId)
        {
            string n = fb != null ? fb.CampDisplayName(roomId) : "";
            return string.IsNullOrEmpty(n) ? "好友" : n;
        }

        static string Ago(long ms)
        {
            long min = System.Math.Max(0L, ms) / 60000L;
            if (min < 1) return "剛剛";
            if (min < 60) return $"{min} 分鐘前";
            if (min < 24 * 60) return $"{min / 60} 小時前";
            return $"{min / (24 * 60)} 天前";
        }
    }
}
