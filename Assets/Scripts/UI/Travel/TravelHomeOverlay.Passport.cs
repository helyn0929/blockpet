using System;
using System.Collections;
using System.Collections.Generic;
using BlockPet.Data;
using BlockPet.Hand;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlockPet.UI.Travel
{
    /// <summary>
    /// 首頁的護照圖示（2026-12-08 使用者決定，設計文件還沒有）：
    /// - 第一次收到明信片後出現在右下（聊天鈕上方），可以像最新照片貼紙一樣拖曳，位置記在手機上；點了打開護照。
    /// - 按「收進護照」時明信片縮小飛進這個圖示，右上數字 +1（收進護照、還沒打開護照看過的張數）；打開護照就歸零。
    /// 規則在 <see cref="PassportBadgeRules"/>。
    /// </summary>
    public partial class TravelHomeOverlay
    {
        const string PrefsPassportViewed = "BlockPet.Passport.Viewed.";
        const string PrefsPassportPos = "BlockPet.Home.PassportPos";
        const float PassW = 60f, PassH = 68f;
        static readonly Vector2 PassDefault = new Vector2(316f, 556f); // 設計座標（底部對齊的 390 × 772）：聊天鈕上方
        static readonly Color PassBlue = Hex(0x3F5BA8);
        static readonly Color PassGold = Hex(0xFFE9A8);
        static readonly Color Coral = Hex(0xE86B4F);

        RectTransform _passFrame, _pass, _passBadge;
        TMP_Text _passBadgeText;
        Vector2 _passPos, _passDragFrom;
        bool _passDragging, _passFlying;
        int _passShown = -1;     // 圖示上現在顯示的數字（飛進去那一刻才更新）
        float _passPopT = -1f;

        void BuildPassport()
        {
            // 底部對齊的設計座標框（和首頁底部按鈕一樣跟著螢幕底部）
            _passFrame = new GameObject("PassportFrame", typeof(RectTransform)).GetComponent<RectTransform>();
            _passFrame.SetParent(_root, false);
            _passFrame.anchorMin = _passFrame.anchorMax = new Vector2(0.5f, 0f);
            _passFrame.pivot = new Vector2(0.5f, 0f);
            _passFrame.sizeDelta = new Vector2(DesignW, 772f);

            _pass = Place(_passFrame, "Passport", PassDefault.x, PassDefault.y, PassW, PassH);
            UIShapes.AddShadow(_pass, new Color(0f, 0f, 0f, 0.3f), 14, 14, 6);
            var body = Stretch(_pass, "Body");
            Image img;
            if (_skin != null && _skin.passportButton != null)
            {
                img = body.gameObject.AddComponent<Image>();
                img.sprite = _skin.passportButton;
                img.type = Image.Type.Sliced;
            }
            else img = UIShapes.AddRounded(body.gameObject, PassBlue, 14);
            Label(_pass, 0, 40, PassW, 18, "護照", 12, PassGold, TextAlignmentOptions.Center);
            var btn = _pass.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(OnPassportClicked);

            // 右上紅色數字（白邊）
            _passBadge = Place(_pass, "Badge", PassW - 16f, -8f, 24f, 24f);
            UIShapes.AddRounded(_passBadge.gameObject, Color.white, 12).raycastTarget = false;
            var fill = UIShapes.AddRounded(Stretch(_passBadge, "Fill").gameObject, Coral, 10);
            fill.rectTransform.offsetMin = new Vector2(2f, 2f);
            fill.rectTransform.offsetMax = new Vector2(-2f, -2f);
            fill.raycastTarget = false;
            _passBadgeText = Label(_passBadge, 0, 0, 24f, 24f, "", 12, Color.white, TextAlignmentOptions.Center);

            // 拖曳：像最新照片貼紙一樣，放開記住位置（拖過就不算點擊）
            var drag = _pass.gameObject.AddComponent<LatestCardDrag>();
            drag.space = _passFrame;
            drag.canDrag = () => !_passFlying;
            drag.onBegin = () => { _passDragging = true; _passDragFrom = _passPos; };
            drag.onDrag = d => SetPassportPos(_passDragFrom + d);
            drag.onEnd = (d, v) => { _passDragging = false; SetPassportPos(_passDragFrom + d); SavePassportPos(); };

            LoadPassportPos();
            _pass.gameObject.SetActive(false);
        }

        /// <summary>每格：有明信片才出現；佈置時、彈窗開著時藏起來；數字照「收進護照、還沒看過」。</summary>
        void UpdatePassport(FirebaseManager fb)
        {
            if (_pass == null) return;
            float k = _root.rect.width / DesignW;
            _passFrame.localScale = Vector3.one * k;

            var collected = CollectedIds(fb);
            bool show = _passFlying || (PassportBadgeRules.Unlocked(collected.Count)
                        && !BlockPet.UI.TopBar.DecorModeSettings.IsDecorating && !_backLayer.gameObject.activeSelf);
            if (_pass.gameObject.activeSelf != show) _pass.gameObject.SetActive(show);
            if (!show) return;

            if (!_passFlying)
            {
                int unread = PassportBadgeRules.Unread(collected, Viewed(fb));
                if (unread != _passShown) SetPassportBadge(unread);
            }
            if (_passPopT >= 0f)
            {
                // 飛進去：圖示彈一下（1.25 → 1，0.3 秒）
                _passPopT += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(_passPopT / 0.3f);
                _pass.localScale = Vector3.one * Mathf.Lerp(1.25f, 1f, 1f - (1f - t) * (1f - t));
                if (t >= 1f) _passPopT = -1f;
            }
        }

        void SetPassportBadge(int unread)
        {
            _passShown = unread;
            string s = PassportBadgeRules.Label(unread);
            _passBadge.gameObject.SetActive(s.Length > 0);
            _passBadgeText.text = s;
            float w = Mathf.Max(24f, TextWidth(_passBadgeText, s) + 12f);
            _passBadge.sizeDelta = new Vector2(w, 24f);
            _passBadge.anchoredPosition = new Vector2(PassW - w + 8f, 8f);
            _passBadgeText.rectTransform.sizeDelta = new Vector2(w, 24f);
        }

        void OnPassportClicked()
        {
            if (_passDragging || _passFlying || _backLayer.gameObject.activeSelf) return;
            MarkPassportViewed();
            TravelScreen.OpenPassport();
        }

        /// <summary>打開護照（首頁圖示或地圖左下的護照）：全部算看過，數字歸零。</summary>
        public static void MarkPassportViewed()
        {
            var fb = FirebaseManager.Instance;
            if (fb == null || string.IsNullOrEmpty(fb.RoomId)) return;
            var ids = new List<string>();
            foreach (var p in fb.PassportPostcards()) if (p != null && !string.IsNullOrEmpty(p.id)) ids.Add(p.id);
            if (ids.Count > 300) ids.RemoveRange(300, ids.Count - 300); // 新的在前，留最新的
            PlayerPrefs.SetString(PrefsPassportViewed + fb.RoomId + "." + fb.GetUserId(), string.Join(",", ids));
            PlayerPrefs.Save();
        }

        HashSet<string> Viewed(FirebaseManager fb) =>
            new HashSet<string>(PlayerPrefs.GetString(PrefsPassportViewed + fb.RoomId + "." + fb.GetUserId(), "")
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));

        /// <summary>已經收進護照的：按過「收進護照」的，加上太久以前、不會再彈出來的。</summary>
        List<string> CollectedIds(FirebaseManager fb)
        {
            var list = new List<string>();
            long now = fb.ServerNowMs;
            foreach (var p in fb.PassportPostcards())
            {
                if (p == null || string.IsNullOrEmpty(p.id)) continue;
                if (Seen(fb, p.id) || now - p.visibleAt > PopupMaxAgeMs) list.Add(p.id);
            }
            return list;
        }

        // ─── 收進護照：明信片縮小飛進圖示 ──────────────────────────────

        /// <summary>按「收進護照」：彈窗收掉，明信片從原地縮小飛進右下的護照圖示（0.55 秒），到了數字 +1、圖示彈一下。</summary>
        void FlyIntoPassport(RectTransform card)
        {
            if (card == null || _pass == null) { _backLayer.gameObject.SetActive(false); return; }
            card.SetParent(_root, true); // 保留畫面上的位置和大小
            card.SetAsLastSibling();
            _backLayer.gameObject.SetActive(false);
            _passFlying = true;
            _pass.gameObject.SetActive(true); // 第一張也要有地方飛
            if (_passShown < 0) SetPassportBadge(0);
            StartCoroutine(FlyRoutine(card));
        }

        IEnumerator FlyRoutine(RectTransform card)
        {
            Vector3 from = card.position;
            Vector3 scale0 = card.localScale;
            Quaternion rot0 = card.localRotation;
            const float dur = 0.55f;
            float t = 0f;
            while (t < 1f && card != null)
            {
                t += Time.unscaledDeltaTime / dur;
                float e = Mathf.Clamp01(t);
                e = e * e * (3f - 2f * e); // 先慢後快再收
                Vector3 to = _pass.TransformPoint(_pass.rect.center);
                // 稍微往上拋的弧線
                var p = Vector3.Lerp(from, to, e);
                p.y += Mathf.Sin(e * Mathf.PI) * 60f * (_root.rect.width / DesignW);
                card.position = p;
                card.localScale = scale0 * Mathf.Lerp(1f, 0.12f, e);
                card.localRotation = Quaternion.Slerp(rot0, Quaternion.identity, e);
                yield return null;
            }
            if (card != null) Destroy(card.gameObject);
            _passFlying = false;
            var fb = FirebaseManager.Instance;
            if (fb != null && !string.IsNullOrEmpty(fb.RoomId)) SetPassportBadge(PassportBadgeRules.Unread(CollectedIds(fb), Viewed(fb)));
            _passPopT = 0f;
            Haptics.Light();
        }

        // ─── 位置 ─────────────────────────────────────────────────────

        void SetPassportPos(Vector2 p)
        {
            // 整個留在畫面裡：上面避開狀態欄，下面避開底部三顆按鈕
            float k = _root.rect.width / DesignW;
            float visibleH = k > 0f ? _root.rect.height / k : 772f;
            float top = 772f - visibleH + 120f;
            float bottom = 772f - PassH - 96f;
            p = new Vector2(Mathf.Clamp(p.x, 4f, DesignW - PassW - 4f), Mathf.Clamp(p.y, Mathf.Min(top, bottom), bottom));
            _passPos = p;
            _pass.anchoredPosition = new Vector2(p.x, -p.y);
        }

        void LoadPassportPos()
        {
            var parts = PlayerPrefs.GetString(PrefsPassportPos, "").Split(',');
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var p = PassDefault;
            if (parts.Length == 2
                && float.TryParse(parts[0], System.Globalization.NumberStyles.Float, inv, out float x)
                && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, inv, out float y))
                p = new Vector2(x, y);
            _passPos = p;
            _pass.anchoredPosition = new Vector2(p.x, -p.y);
        }

        void SavePassportPos()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            PlayerPrefs.SetString(PrefsPassportPos, _passPos.x.ToString("0.#", inv) + "," + _passPos.y.ToString("0.#", inv));
            PlayerPrefs.Save();
        }
    }
}
