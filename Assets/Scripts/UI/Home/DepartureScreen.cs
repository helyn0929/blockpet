using System;
using System.Collections.Generic;
using BlockPet.Feed;
using BlockPet.Hand;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlockPet.UI.Home
{
    /// <summary>
    /// 送寵物出發（原「畢業」，設計文件 5.18 ②；設計稿 artifact「送寵物出發」頁 Grad，2026-12-04）的畫面：
    /// 蛋籃空的（GradEmpty）、營地上挑蛋（GradPick）、送行卡（GradWaiting，發起人）、寵物的信（GradVote，其他成員）、
    /// 再陪一陣子（GradRejected）、出發送別（GradFarewell）。空間資訊的冒險卡在 RoomInfoScreenController，
    /// 轉盤標籤在 RoomRingController，聊天系統訊息在 ChatScreenController。
    /// 背包、蛋籃、腳印章、信封先用程式畫的示意圖（設計稿也是示意），正式美術之後替換。
    /// 蛋只寫名字，不說會孵出什麼（5.24 ①-2）。
    /// </summary>
    public class DepartureScreen : MonoBehaviour
    {
        const float DesignW = 390f;
        static readonly Color Ink = Hex(0x3A2E22), Paper = Hex(0xFFF8EC), Letter = Hex(0xFFFAEE), Card = Hex(0xFFFCF4);
        static readonly Color Yellow = Hex(0xF6C945), YellowEdge = Hex(0xD9A92C), Muted = Hex(0x6B5D4E), Muted2 = Hex(0x8A6A4E);
        static readonly Color Red = Hex(0xC2452B), Beige = Hex(0xF2E9D8), Dashed = Hex(0xC9BB9F), Coral = Hex(0xE86B4F);
        static readonly Color Basket = Hex(0xC9935A), BasketLine = Hex(0x8A5A2E), Tape = new Color(246f / 255f, 201f / 255f, 69f / 255f, 0.75f);
        static readonly Color[] StampInks = { Hex(0xC2452B), Hex(0x6F8FE0), Hex(0x6FA45F), Hex(0xD77A1E), Hex(0x8E6BC4) };

        enum View { None, Empty, Pick, Waiting, Vote, Rejected, Farewell }

        static DepartureScreen _instance;

        /// <summary>畫面開著（首頁的泡泡、其他彈出先不要出來）。</summary>
        public static bool IsOpen => _instance != null && _instance._view != View.None;

        /// <summary>畫面上自己畫了寵物：營地上的寵物先藏起來（CampEggView 用），免得出現兩隻。</summary>
        public static bool HidesCampPet => _instance != null && (_instance._view == View.Empty || _instance._view == View.Pick
            || _instance._view == View.Rejected || _instance._view == View.Farewell);

        View _view;
        RectTransform _root, _design, _content;
        TMP_FontAsset _font;
        float _screenH, _lastW, _lastH, _t, _closeAt;
        int _pick;
        FirebaseManager.DepartureRecord _farewell;
        string _rejectText;
        readonly List<(RectTransform rt, string kind, float phase)> _anims = new List<(RectTransform, string, float)>();

        // ─── 入口 ──────────────────────────────────────────────────

        public static void ShowEmpty() => Get().Open(View.Empty);
        public static void ShowPick() { var s = Get(); s._pick = 0; s.Open(View.Pick); }
        public static void ShowWaiting() => Get().Open(View.Waiting);
        public static void ShowVote() => Get().Open(View.Vote);
        public static void ShowRejected(string text) { var s = Get(); s._rejectText = text; s.Open(View.Rejected); s._closeAt = 3.5f; }
        public static void ShowFarewell(FirebaseManager.DepartureRecord r) { var s = Get(); s._farewell = r; s.Open(View.Farewell); }
        public static void Close() { if (_instance != null) _instance.Open(View.None); }

        static DepartureScreen Get()
        {
            if (_instance == null)
            {
                var go = new GameObject("DepartureScreen (runtime)", typeof(RectTransform));
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<DepartureScreen>();
            }
            return _instance;
        }

        void Awake()
        {
            _font = BlockPet.UI.Decorate.DecorateSkin.Load()?.font;
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 15; // 開蛋畫面（14）之上
            gameObject.AddComponent<GraphicRaycaster>();
            _root = (RectTransform)transform;
            _design = NewRect(_root, "Design");
            _design.anchorMin = _design.anchorMax = new Vector2(0.5f, 1f);
            _design.pivot = new Vector2(0.5f, 1f);
            FirebaseManager.OnDepartureChanged += OnDataChanged;
            FirebaseManager.OnBasketChanged += OnDataChanged;
            gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            FirebaseManager.OnDepartureChanged -= OnDataChanged;
            FirebaseManager.OnBasketChanged -= OnDataChanged;
        }

        void OnDataChanged()
        {
            if (_view == View.None) return;
            var fb = FirebaseManager.Instance;
            // 請求不見了（出發、取消）：送行卡、信關掉；DepartureFlow 會接著播送別或取消
            if ((_view == View.Waiting || _view == View.Vote) && (fb == null || fb.CurrentDeparture == null)) { Open(View.None); return; }
            if (_view == View.Pick && fb != null && fb.BasketCount == 0) { Open(View.Empty); return; }
            Rebuild();
        }

        void Open(View v)
        {
            _view = v;
            _t = 0f;
            _closeAt = 0f;
            gameObject.SetActive(v != View.None);
            if (v != View.None) Rebuild();
        }

        void Update()
        {
            if (_view == View.None) return;
            _t += Time.unscaledDeltaTime;
            float w = _root.rect.width, h = _root.rect.height;
            if (!Mathf.Approximately(w, _lastW) || !Mathf.Approximately(h, _lastH)) Rebuild();
            if (_closeAt > 0f && _t >= _closeAt) { Open(View.None); return; }
            Animate();
        }

        // ─── 版面 ──────────────────────────────────────────────────

        void Rebuild()
        {
            _lastW = _root.rect.width;
            _lastH = _root.rect.height;
            float k = _lastW > 0f ? _lastW / DesignW : 1f;
            _screenH = k > 0f ? _lastH / k : 772f;
            _design.localScale = Vector3.one * k;
            _design.sizeDelta = new Vector2(DesignW, _screenH);
            if (_content != null) Destroy(_content.gameObject);
            _anims.Clear();
            _bases.Clear();
            _content = Place(_design, "View", 0, 0, DesignW, _screenH);
            switch (_view)
            {
                case View.Empty: BuildEmpty(); break;
                case View.Pick: BuildPick(); break;
                case View.Waiting: BuildWaiting(); break;
                case View.Vote: BuildVote(); break;
                case View.Rejected: BuildRejected(); break;
                case View.Farewell: BuildFarewell(); break;
            }
            Animate();
        }

        static string PetName()
        {
            var fb = FirebaseManager.Instance;
            string n = fb != null ? fb.CurrentPetName : null;
            return string.IsNullOrEmpty(n) ? (fb != null ? PetBreeds.Name(fb.CurrentBreed) : "寵物") : n;
        }

        // ─── 2 蛋籃是空的 ──────────────────────────────────────────

        void BuildEmpty()
        {
            Blocker(_content, 0f, Close);
            CampPet(_content, 70, 380, "bob", backpack: true);
            Say(_content, 40, 300, "蛋籃空空的…要先幫我挑一個弟弟妹妹！");
            BasketArt(_content, 196, 418, 120, 70, empty: true);

            var sheet = BottomSheet(_content, 20, 34, out float y);
            y = Text(sheet, y, $"先挑一顆蛋，{PetName()} 才放心出發", 20, Ink, bold: false);
            y = Text(sheet, y + 10f, "蛋籃裡還沒有蛋。去商店用金幣買一顆，牠就會把蛋留給大家照顧。", 13, Muted, bold: true);
            y = YellowButton(sheet, y + 10f, "去商店挑蛋", () => { Close(); BlockPet.UI.Market.MarketScreenController.OpenAt("egg_forest"); });
            y = TextButton(sheet, y + 10f, "再陪牠玩一下", Muted, Close);
            FinishSheet(sheet, y, 34);
        }

        // ─── 3 挑蛋 ───────────────────────────────────────────────

        void BuildPick()
        {
            var fb = FirebaseManager.Instance;
            var basket = fb != null ? fb.Basket : (IReadOnlyList<FirebaseManager.BasketEgg>)new List<FirebaseManager.BasketEgg>();
            if (basket.Count == 0) { _view = View.Empty; BuildEmpty(); return; }
            _pick = Mathf.Clamp(_pick, 0, basket.Count - 1);

            Blocker(_content, 0f, Close);
            Shadowed(_content, 0, 40, DesignW, 34, "挑一顆蛋留給大家", 26);
            Shadowed(_content, 0, 76, DesignW, 18, "牠出發後，這顆蛋就是營地的新寶寶", 13);
            CampPet(_content, 40, 220, "bob", backpack: true);

            // 蛋籃 330 × 120（left 30, top 360 起，蛋在籃子上面）
            var area = Place(_content, "Basket", 30, 360, 330, 190);
            BasketArt(area, 0, 70, 330, 120, empty: false);
            int n = Mathf.Min(basket.Count, 5);
            float eggW = n <= 3 ? 78f : 60f, gap = n <= 3 ? 22f : 8f;
            float total = n * eggW + (n - 1) * gap, x0 = (330f - total) / 2f;
            for (int i = 0; i < n; i++)
            {
                int idx = i;
                bool on = i == _pick;
                var egg = Place(area, "Egg" + i, x0 + i * (eggW + gap), on ? 0f : 22f, eggW, eggW * 96f / 78f);
                if (on)
                {
                    var glow = Place(egg, "Glow", -6, -2, eggW + 12f, eggW * 96f / 78f + 8f);
                    UIShapes.AddRounded(glow.gameObject, new Color(1f, 0.886f, 0.47f, 0.55f), (eggW + 12f) / 2f).raycastTarget = false;
                    _anims.Add((glow, "glow", 0f));
                }
                var body = Place(egg, "Body", 0, 0, eggW, eggW * 96f / 78f);
                body.pivot = new Vector2(0.5f, 0.05f);
                body.anchoredPosition = new Vector2(eggW / 2f, -eggW * 96f / 78f * 0.95f);
                EggArt(body, basket[i].egg);
                if (on) _anims.Add((body, "shake", 0f));
                var hit = egg.gameObject.AddComponent<Image>();
                hit.color = new Color(0, 0, 0, 0);
                egg.gameObject.AddComponent<Button>().onClick.AddListener(() => { _pick = idx; Rebuild(); });
            }
            if (basket.Count > n)
                Label(area, 0, 172, 330, 16, $"還有 {basket.Count - n} 顆", 12, Paper, TextAlignmentOptions.Center);

            var chosen = basket[_pick];
            var sheet = BottomSheet(_content, 20, 30, out float y);
            var row = Place(sheet, "NameRow", 16, y, DesignW - 72f, 26);
            Label(row, 0, 0, 200, 26, FirebaseManager.EggName(chosen.egg), 20, Ink, TextAlignmentOptions.Left);
            Label(row, 0, 6, DesignW - 72f, 18, BoughtBy(chosen), 12, Muted2, TextAlignmentOptions.Right);
            y += 26f;
            y = Text(sheet, y + 10f, $"發起後大家會收到 {PetName()} 的信，一起在送行卡上蓋章。24 小時沒回應就算同意。", 12, Muted, bold: true);
            y = YellowButton(sheet, y + 10f, "就是這顆！準備出發", () => StartWith(chosen));
            FinishSheet(sheet, y, 30);
        }

        static string BoughtBy(FirebaseManager.BasketEgg e)
        {
            if (e.legacy || e.at <= 0) return "之前買的";
            var fb = FirebaseManager.Instance;
            string who = fb != null && e.by == fb.GetUserId() ? "我" : (string.IsNullOrEmpty(e.byName) ? "家人" : e.byName);
            var d = DateTimeOffset.FromUnixTimeMilliseconds(e.at).LocalDateTime;
            return $"{who}買的・{d:M/dd}";
        }

        void StartWith(FirebaseManager.BasketEgg egg)
        {
            var fb = FirebaseManager.Instance;
            if (fb == null) return;
            string pet = PetName();
            fb.StartDeparture(egg, pet, (ok, why) =>
            {
                if (ok) { ShowWaiting(); return; }
                if (why == "exists") ShowWaiting(); // 別人剛好先發起
                else Close();
            });
        }

        // ─── 4 送行卡（發起人；別人已蓋章後也是看這張） ─────────────────

        void BuildWaiting()
        {
            var fb = FirebaseManager.Instance;
            var req = fb != null ? fb.CurrentDeparture : null;
            if (req == null) { Open(View.None); return; }
            string me = fb.GetUserId();
            Dim(_content, Close);

            var card = NoteCard(_content, 22, 70, DesignW - 44f, out float y);
            var head = Place(card, "Head", 18, y, DesignW - 80f, 64);
            Avatar(head, 0, 0, 64, PetBreedArt.Current());
            Label(head, 76, 6, 260, 30, $"{req.petName} 的送行卡", 22, Ink, TextAlignmentOptions.Left);
            string starter = req.by == me ? "你" : NameOf(req.by);
            var started = DateTimeOffset.FromUnixTimeMilliseconds(req.at).LocalDateTime;
            Label(head, 76, 36, 260, 18, $"留下{FirebaseManager.EggName(req.egg)}・{starter}在 {started:M/dd} 發起", 12, Muted2, TextAlignmentOptions.Left);
            y += 64f + 12f;

            // 腳印章：3 欄
            var members = fb.DepartureMembers;
            var stamps = new List<(string name, string sub, bool done, Color ink)>();
            int inkIdx = 0;
            if (members == null) stamps.Add((req.by == me ? "我" : NameOf(req.by), "寄出信的人", true, StampInks[0]));
            else
            {
                foreach (var m in members)
                {
                    string nm = m.uid == me ? "我" : m.Label;
                    if (m.uid == req.by) { stamps.Insert(0, (nm, "寄出信的人", true, StampInks[0])); continue; }
                    bool yes = req.votes.TryGetValue(m.uid, out var v) && v == GraduationRules.Yes;
                    bool joined = req.waitFrom.ContainsKey(m.uid);
                    string sub = yes ? "已蓋章" : joined ? "剛加入・24 小時" : "還沒蓋章";
                    stamps.Add((nm, sub, yes, StampInks[1 + (inkIdx++ % (StampInks.Length - 1))]));
                }
            }
            float colW = (DesignW - 80f) / 3f;
            for (int i = 0; i < stamps.Count; i++)
            {
                var s = stamps[i];
                var cell = Place(card, "Stamp" + i, 18 + (i % 3) * colW, y + (i / 3) * 104f, colW, 98);
                Stamp(cell, (colW - 62f) / 2f, 0, s.done, s.ink);
                Label(cell, 0, 66, colW, 18, s.name, 13, Ink, TextAlignmentOptions.Center);
                Label(cell, 0, 84, colW, 14, s.sub, 10, Muted2, TextAlignmentOptions.Center);
            }
            y += Mathf.Max(1, (stamps.Count + 2) / 3) * 104f + 6f;

            long left = GraduationRules.RemainingMs(req, fb.MemberIds(), fb.ServerNowMs);
            var timer = Place(card, "Timer", 18, y, DesignW - 80f, 46);
            UIShapes.AddRounded(timer.gameObject, Beige, 14).raycastTarget = false;
            var sun = Place(timer, "Sun", 12, 10, 26, 26);
            UIShapes.AddRounded(sun.gameObject, Yellow, 13).raycastTarget = false;
            _anims.Add((sun, "pulse", 0f));
            string hours = left > 0 ? $"還有 {Mathf.Max(1, Mathf.CeilToInt(left / 3600000f))} 小時，沒蓋章的人時間到就算同意" : "大家都同意了，馬上出發！";
            var tt = Label(timer, 46, 0, DesignW - 80f - 58f, 46, hours, 12, Muted, TextAlignmentOptions.Left);
            tt.fontStyle = FontStyles.Bold;
            tt.enableWordWrapping = true;
            y += 46f + 12f;
            Label(card, 0, y, DesignW - 44f, 16, $"等待中照常可以餵 {req.petName}", 11, Muted2, TextAlignmentOptions.Center);
            y += 16f + 18f;
            FinishNote(card, y);

            if (req.by == me)
            {
                var cancel = Place(_content, "Cancel", (DesignW - 240f) / 2f, _screenH - 40f - 46f, 240, 46);
                UIShapes.AddShadow(cancel, new Color(0, 0, 0, 0.25f), 23, 12, 4);
                var bg = UIShapes.AddRounded(Place(cancel, "Fill", 0, 0, 240, 46).gameObject, new Color(1f, 0.973f, 0.925f, 0.92f), 23);
                Label(cancel, 0, 0, 240, 46, "我改變主意了，取消出發", 14, Red, TextAlignmentOptions.Center);
                var b = cancel.gameObject.AddComponent<Button>();
                b.targetGraphic = bg;
                b.onClick.AddListener(() => fb.CancelDeparture(ok => { if (ok) Close(); }));
            }
        }

        static string NameOf(string uid)
        {
            var fb = FirebaseManager.Instance;
            if (fb?.DepartureMembers != null) foreach (var m in fb.DepartureMembers) if (m.uid == uid) return m.Label;
            return "家人";
        }

        // ─── 5 寵物的信（其他成員） ──────────────────────────────────

        void BuildVote()
        {
            var fb = FirebaseManager.Instance;
            var req = fb != null ? fb.CurrentDeparture : null;
            if (req == null) { Open(View.None); return; }
            Dim(_content, Close);

            var card = NoteCard(_content, 24, 96, DesignW - 48f, out float y, tape: false);
            Envelope(card, (DesignW - 48f) / 2f - 22f, -18f);
            y += 8f;
            string eggName = FirebaseManager.EggName(req.egg);
            var body = Label(card, 18, y, DesignW - 84f, 120,
                $"給大家：\n我長大了，想出發去看看外面的世界！我把<color=#D77A1E><b>{eggName}</b></color>留給你們，要好好照顧牠喔。", 19, Ink, TextAlignmentOptions.TopLeft);
            body.richText = true;
            body.enableWordWrapping = true;
            body.lineSpacing = 18f;
            float bh = Mathf.Ceil(body.GetPreferredValues(body.text, DesignW - 84f, 0f).y);
            body.rectTransform.sizeDelta = new Vector2(DesignW - 84f, bh);
            y += bh + 12f;

            var sign = Place(card, "Sign", 18, y, DesignW - 84f, 44);
            Label(sign, 0, 0, DesignW - 84f - 52f, 44, $"— {req.petName}", 16, Muted, TextAlignmentOptions.Right);
            Avatar(sign, DesignW - 84f - 44f, 0, 44, PetBreedArt.Current());
            y += 44f + 12f;

            var yes = new List<string>();
            foreach (var kv in req.votes) if (kv.Value == GraduationRules.Yes) yes.Add(NameOf(kv.Key));
            long left = GraduationRules.RemainingMs(req, fb.MemberIds(), fb.ServerNowMs);
            string info = $"{NameOf(req.by)}幫牠寄出這封信" + (yes.Count > 0 ? $"・{string.Join("、", yes)}已經蓋章" : "")
                        + (left > 0 ? $"・還有 {Mathf.Max(1, Mathf.CeilToInt(left / 3600000f))} 小時" : "");
            y = Text(card, y, info, 12, Muted2, bold: true, padX: 18f);
            y = YellowButton(card, y + 12f, "蓋章，送牠出發", () => fb.VoteDeparture(true, ok => { if (ok) Close(); }), padX: 18f);
            y = OutlineButton(card, y + 12f, "再陪我一陣子", () => fb.VoteDeparture(false, ok => { if (ok) Close(); }), padX: 18f);
            y = Text(card, y + 12f, "按「再陪我一陣子」，這次出發就會取消", 11, Muted2, bold: true, padX: 18f, center: true);
            FinishNote(card, y + 18f);
        }

        // ─── 6 再陪一陣子（取消） ──────────────────────────────────

        void BuildRejected()
        {
            var toast = Place(_content, "Toast", 24, 70, DesignW - 48f, 60);
            UIShapes.AddRounded(toast.gameObject, Ink, 16).raycastTarget = false;
            var t = Label(toast, 16, 12, DesignW - 80f, 40,
                (_rejectText ?? "這次不出發了") + "\n<color=#FFFFFFBF><size=12>想出發時可以再寄一次信</size></color>", 13, Color.white, TextAlignmentOptions.Center);
            t.richText = true;
            t.enableWordWrapping = true;
            t.fontStyle = FontStyles.Bold;
            float th = Mathf.Ceil(t.GetPreferredValues(t.text, DesignW - 80f, 0f).y);
            t.rectTransform.sizeDelta = new Vector2(DesignW - 80f, th);
            toast.sizeDelta = new Vector2(DesignW - 48f, th + 24f);
            CampPet(_content, 128, 330, "hop", backpack: false);
            Say(_content, 110, 250, "耶！還可以一起玩！");
            Sparkle(_content, 118, 300, 22);
            Sparkle(_content, 262, 280, 18);
        }

        // ─── 7 出發送別 ─────────────────────────────────────────────

        void BuildFarewell()
        {
            var r = _farewell;
            if (r == null) { Open(View.None); return; }
            Blocker(_content, 0f, null);
            Shadowed(_content, 0, 56, DesignW, 36, $"{r.petName} 出發去冒險了！", 28);
            int days = GraduationRules.DaysTogether(r.bornAt, r.at);
            Shadowed(_content, 0, 96, DesignW, 18, days > 0 ? $"謝謝大家陪牠長大 {days} 天" : "謝謝大家陪牠長大", 13);

            // 留下的蛋（搖、發光）
            var shadow = Place(_content, "EggShadow", 100, 360, 120, 26);
            UIShapes.AddRounded(shadow.gameObject, new Color(0, 0, 0, 0.25f), 13).raycastTarget = false;
            var glow = Place(_content, "EggGlow", 106, 256, 108, 128);
            UIShapes.AddRounded(glow.gameObject, new Color(1f, 0.886f, 0.47f, 0.55f), 54).raycastTarget = false;
            _anims.Add((glow, "glow", 0f));
            var egg = Place(_content, "Egg", 112, 262, 96, 116);
            egg.pivot = new Vector2(0.5f, 0.05f);
            egg.anchoredPosition = new Vector2(112f + 48f, -(262f + 116f * 0.95f));
            EggArt(egg, r.egg);
            _anims.Add((egg, "shake", 0f));

            // 寵物揹著背包往右走、說再見
            var pet = CampPet(_content, 250, 300, "walk", backpack: true, sprite: PetBreedArt.For(r.breed));
            Say(_content, 150, 220, "掰掰～謝謝大家！");

            var sheet = BottomSheet(_content, 20, 30, out float y);
            y = Text(sheet, y, $"牠留下了{FirebaseManager.EggName(r.egg)}", 20, Ink, bold: false);
            y = Text(sheet, y + 10f, $"誰先餵一張照片，蛋就會孵出來。{r.petName} 收進圖鑑的歷代寵物了。", 13, Muted, bold: true);
            y = YellowButton(sheet, y + 10f, "拍一張給新寶寶", () =>
            {
                Close();
                FindObjectOfType<CameraUIManager>(true)?.OpenCameraFromHand();
            });
            FinishSheet(sheet, y, 30);
        }

        // ─── 動畫 ──────────────────────────────────────────────────

        void Animate()
        {
            foreach (var (rt, kind, phase) in _anims)
            {
                if (rt == null) continue;
                float t = _t + phase;
                switch (kind)
                {
                    case "bob": rt.localPosition = BaseOf(rt) + new Vector3(0f, Mathf.Sin(t * Mathf.PI * 2f / 2.4f) * 6f, 0f); break;
                    case "hop":
                    {
                        float u = (t % 1f);
                        float hgt = u < 0.3f ? Mathf.Sin(u / 0.3f * Mathf.PI / 2f) * 26f : u < 0.6f ? Mathf.Cos((u - 0.3f) / 0.3f * Mathf.PI / 2f) * 26f
                                  : u < 0.75f ? Mathf.Sin((u - 0.6f) / 0.15f * Mathf.PI / 2f) * 10f : Mathf.Cos((u - 0.75f) / 0.25f * Mathf.PI / 2f) * 10f;
                        rt.localPosition = BaseOf(rt) + new Vector3(0f, hgt, 0f);
                        break;
                    }
                    case "walk":
                        rt.localPosition = BaseOf(rt) + new Vector3(Mathf.Sin(t * Mathf.PI * 2f / 0.8f) * 3f + 3f, 0f, 0f);
                        rt.localRotation = Quaternion.Euler(0f, 0f, -Mathf.Sin(t * Mathf.PI * 2f / 0.8f) * 4f);
                        break;
                    case "shake":
                    {
                        float u = (t % 1.6f) / 1.6f;
                        float a = u < 0.2f ? -8f * (u / 0.2f) : u < 0.4f ? Mathf.Lerp(-8f, 8f, (u - 0.2f) / 0.2f)
                                : u < 0.6f ? Mathf.Lerp(8f, -4f, (u - 0.4f) / 0.2f) : u < 0.8f ? Mathf.Lerp(-4f, 4f, (u - 0.6f) / 0.2f) : Mathf.Lerp(4f, 0f, (u - 0.8f) / 0.2f);
                        rt.localRotation = Quaternion.Euler(0f, 0f, -a);
                        break;
                    }
                    case "glow":
                    case "pulse":
                    {
                        var img = rt.GetComponent<Graphic>();
                        if (img != null) { var c = img.color; c.a = kind == "glow" ? 0.4f + 0.3f * (0.5f + 0.5f * Mathf.Sin(t * Mathf.PI)) : 0.75f + 0.25f * Mathf.Sin(t * 2f); img.color = c; }
                        break;
                    }
                }
            }
        }

        readonly Dictionary<RectTransform, Vector3> _bases = new Dictionary<RectTransform, Vector3>();
        Vector3 BaseOf(RectTransform rt)
        {
            if (!_bases.TryGetValue(rt, out var p)) { p = rt.localPosition; _bases[rt] = p; }
            return p;
        }

        // ─── 零件 ──────────────────────────────────────────────────

        /// <summary>擋住後面的營地（透明；點了 onClick）。</summary>
        void Blocker(RectTransform parent, float alpha, Action onClick)
        {
            var rt = Place(parent, "Blocker", 0, 0, DesignW, _screenH);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = new Color(20f / 255f, 24f / 255f, 14f / 255f, alpha);
            if (onClick != null) rt.gameObject.AddComponent<Button>().onClick.AddListener(() => onClick());
        }

        void Dim(RectTransform parent, Action onClick) => Blocker(parent, 0.42f, onClick);

        RectTransform CampPet(RectTransform parent, float x, float y, string anim, bool backpack, Sprite sprite = null)
        {
            var rt = Place(parent, "Pet", x, y, 134, 116);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite != null ? sprite : PetBreedArt.Current();
            img.preserveAspect = true;
            img.raycastTarget = false;
            img.enabled = img.sprite != null;
            if (backpack) Backpack(rt, -16, 40, 46);
            _anims.Add((rt, anim, 0f));
            return rt;
        }

        /// <summary>背包示意（設計稿的紅色小背包）：紅底圓角、提把、黃色口袋。</summary>
        static void Backpack(RectTransform parent, float x, float y, float w)
        {
            float h = w * 34f / 30f, k = w / 30f;
            var bag = Place(parent, "Backpack", x, y, w, h);
            var handle = Place(bag, "Handle", 9 * k, 0, 12 * k, 8 * k);
            UIShapes.AddRounded(handle.gameObject, Ink, 4 * k).raycastTarget = false;
            UIShapes.AddRounded(Place(handle, "Hole", 1.6f * k, 1.6f * k, 8.8f * k, 8 * k).gameObject, new Color(0, 0, 0, 0), 3 * k);
            UIShapes.AddRounded(Place(bag, "Edge", 3 * k - 0.8f, 6 * k - 0.8f, 24 * k + 1.6f, 26 * k + 1.6f).gameObject, Ink, 8 * k + 0.8f).raycastTarget = false;
            UIShapes.AddRounded(Place(bag, "Body", 3 * k, 6 * k, 24 * k, 26 * k).gameObject, Coral, 8 * k).raycastTarget = false;
            UIShapes.AddRounded(Place(bag, "PocketEdge", 8 * k - 0.7f, 17 * k - 0.7f, 14 * k + 1.4f, 8 * k + 1.4f).gameObject, Ink, 3 * k).raycastTarget = false;
            UIShapes.AddRounded(Place(bag, "Pocket", 8 * k, 17 * k, 14 * k, 8 * k).gameObject, Yellow, 3 * k).raycastTarget = false;
        }

        void Say(RectTransform parent, float x, float y, string text)
        {
            var rt = Place(parent, "Say", x, y, 230, 44);
            UIShapes.AddShadow(rt, new Color(0, 0, 0, 0.22f), 16, 14, 4);
            var bg = Place(rt, "Bg", 0, 0, 230, 44);
            UIShapes.AddRounded(bg.gameObject, Paper, 16).raycastTarget = false;
            var tail = Place(rt, "Tail", 30, 36, 16, 16);
            tail.localRotation = Quaternion.Euler(0, 0, 45f);
            UIShapes.AddRounded(tail.gameObject, Paper, 2).raycastTarget = false;
            var t = Label(rt, 14, 10, 202, 24, text, 14, Ink, TextAlignmentOptions.TopLeft);
            t.fontStyle = FontStyles.Bold;
            t.enableWordWrapping = true;
            var pref = t.GetPreferredValues(text, 202f, 0f);
            float tw = Mathf.Min(202f, Mathf.Ceil(pref.x) + 1f), th = Mathf.Ceil(pref.y);
            t.rectTransform.sizeDelta = new Vector2(tw, th);
            rt.sizeDelta = new Vector2(tw + 28f, th + 20f);
            bg.sizeDelta = rt.sizeDelta;
            tail.anchoredPosition = new Vector2(30f, -(th + 20f) + 8f);
        }

        /// <summary>蛋籃示意：梯形籃身（用圓角近似）＋橫紋；empty＝小的空籃子。</summary>
        static void BasketArt(RectTransform parent, float x, float y, float w, float h, bool empty)
        {
            var rt = Place(parent, "BasketArt", x, y, w, h);
            float top = h * (20f / 70f);
            var handle = Place(rt, "Handle", w * 0.17f, 0, w * 0.66f, top * 1.6f);
            UIShapes.AddRounded(handle.gameObject, Ink, top).raycastTarget = false;
            UIShapes.AddRounded(Place(handle, "Hole", 3, 3, w * 0.66f - 6f, top * 1.6f).gameObject, new Color(0, 0, 0, 0), top - 3f);
            UIShapes.AddRounded(Place(rt, "Edge", w * 0.06f - 2f, top - 2f, w * 0.88f + 4f, h - top + 2f).gameObject, Ink, 10).raycastTarget = false;
            UIShapes.AddRounded(Place(rt, "Body", w * 0.06f, top, w * 0.88f, h - top - 2f).gameObject, Basket, 8).raycastTarget = false;
            for (int i = 1; i <= 2; i++)
            {
                var line = Place(rt, "Weave" + i, w * 0.1f, top + (h - top) * i / 3f, w * 0.8f, 2).gameObject.AddComponent<Image>();
                line.color = BasketLine;
                line.raycastTarget = false;
            }
        }

        /// <summary>蛋：寵物蛋圖＋依蛋的種類一條彩色鋸齒帶（只用顏色分蛋，不說品種）。</summary>
        static void EggArt(RectTransform parent, string eggType)
        {
            float w = parent.sizeDelta.x, h = parent.sizeDelta.y;
            var img = Place(parent, "Egg", 0, 0, w, h).gameObject.AddComponent<Image>();
            img.sprite = PetBreedArt.Egg();
            img.preserveAspect = true;
            img.raycastTarget = false;
            if (img.sprite == null) { img.enabled = false; UIShapes.AddRounded(Place(parent, "Fallback", 0, 0, w, h).gameObject, Card, w / 2f).raycastTarget = false; }
            Color zig = eggType == "egg_forest" ? Hex(0x6FA45F) : eggType == "egg_city" ? Hex(0xB07A45) : Hex(0xF29A3A);
            var band = Place(parent, "Band", w * 0.2f, h * 0.55f, w * 0.6f, Mathf.Max(4f, h * 0.06f));
            UIShapes.AddRounded(band.gameObject, zig, h * 0.03f).raycastTarget = false;
        }

        /// <summary>腳印章：蓋了＝彩色圓圈＋腳印（歪 12°）；還沒＝虛線框＋「?」。</summary>
        static void Stamp(RectTransform parent, float x, float y, bool done, Color ink)
        {
            var rt = Place(parent, "Stamp", x, y, 62, 62);
            if (!done)
            {
                for (int i = 0; i < 12; i++)
                {
                    float a = i * Mathf.PI * 2f / 12f;
                    var dash = Place(rt, "Dash" + i, 31f + Mathf.Cos(a) * 29f - 4f, 31f - Mathf.Sin(a) * 29f - 1f, 8, 2);
                    dash.localRotation = Quaternion.Euler(0, 0, a * Mathf.Rad2Deg + 90f);
                    var d = dash.gameObject.AddComponent<Image>();
                    d.color = Dashed;
                    d.raycastTarget = false;
                }
                LabelS(rt, 0, 0, 62, 62, "?", 20, Dashed, TextAlignmentOptions.Center);
                return;
            }
            var paw = Place(rt, "Paw", 6, 6, 50, 50);
            paw.localRotation = Quaternion.Euler(0, 0, 12f);
            UIShapes.AddRounded(paw.gameObject, ink, 25).raycastTarget = false;
            UIShapes.AddRounded(Place(paw, "Inner", 2.5f, 2.5f, 45, 45).gameObject, Letter, 22.5f).raycastTarget = false;
            UIShapes.AddRounded(Place(paw, "Pad", 16, 23, 18, 15).gameObject, ink, 7.5f).raycastTarget = false;
            float[][] toes = { new[] { 9f, 14f }, new[] { 16f, 9f }, new[] { 26f, 9f }, new[] { 33f, 14f } };
            foreach (var p in toes) UIShapes.AddRounded(Place(paw, "Toe", p[0], p[1], 8, 8).gameObject, ink, 4).raycastTarget = false;
        }

        /// <summary>信封示意（信的上方中間）。</summary>
        static void Envelope(RectTransform parent, float x, float y)
        {
            var rt = Place(parent, "Envelope", x, y, 44, 30);
            UIShapes.AddRounded(rt.gameObject, Ink, 5).raycastTarget = false;
            UIShapes.AddRounded(Place(rt, "Paper", 1.6f, 1.6f, 40.8f, 26.8f).gameObject, Hex(0xFCE7A6), 4).raycastTarget = false;
            var flap = Place(rt, "Flap", 12, -6, 20, 20);
            flap.localRotation = Quaternion.Euler(0, 0, 45f);
            UIShapes.AddRounded(flap.gameObject, Coral, 3).raycastTarget = false;
        }

        static void Sparkle(RectTransform parent, float x, float y, float size) =>
            LabelS(parent, x, y, size + 6f, size + 6f, "✦", size, Yellow, TextAlignmentOptions.Center);

        void Avatar(RectTransform parent, float x, float y, float size, Sprite pet)
        {
            var rt = Place(parent, "Avatar", x, y, size, size);
            UIShapes.AddRounded(rt.gameObject, Hex(0xFCE7A6), size / 2f).raycastTarget = false;
            var img = Place(rt, "Pet", size * 0.06f, size * 0.12f, size * 0.88f, size * 0.76f).gameObject.AddComponent<Image>();
            img.sprite = pet;
            img.preserveAspect = true;
            img.raycastTarget = false;
            img.enabled = pet != null;
        }

        /// <summary>白字＋陰影（營地上方的標題）。</summary>
        void Shadowed(RectTransform parent, float x, float y, float w, float h, string text, float size)
        {
            var sh = Label(parent, x + 0f, y + 2f, w, h, text, size, new Color(0, 0, 0, 0.45f), TextAlignmentOptions.Center);
            sh.enableWordWrapping = false;
            var t = Label(parent, x, y, w, h, text, size, Paper, TextAlignmentOptions.Center);
            t.enableWordWrapping = false;
            if (size < 20f) { sh.fontStyle = t.fontStyle = FontStyles.Bold; }
        }

        RectTransform BottomSheet(RectTransform parent, float side, float bottom, out float y)
        {
            var rt = Place(parent, "Sheet", side, 0, DesignW - side * 2f, 100);
            UIShapes.AddShadow(rt, new Color(0, 0, 0, 0.3f), 22, 24, 8);
            var bg = Place(rt, "Bg", 0, 0, DesignW - side * 2f, 100);
            UIShapes.AddRounded(bg.gameObject, Paper, 22);
            y = 16f;
            return rt;
        }

        void FinishSheet(RectTransform sheet, float y, float bottom)
        {
            float h = y + 16f;
            sheet.sizeDelta = new Vector2(sheet.sizeDelta.x, h);
            sheet.Find("Bg").GetComponent<RectTransform>().sizeDelta = sheet.sizeDelta;
            sheet.anchoredPosition = new Vector2(sheet.anchoredPosition.x, -(_screenH - bottom - h));
        }

        /// <summary>便條紙卡片（送行卡、信）：#FFFAEE、圓角 10、歪 −1°、橫線；tape＝上面黃色紙膠帶。</summary>
        static RectTransform NoteCard(RectTransform parent, float x, float y, float w, out float innerY, bool tape = true)
        {
            var rt = Place(parent, "Note", x, y, w, 200);
            rt.localRotation = Quaternion.Euler(0, 0, 1f);
            UIShapes.AddShadow(rt, new Color(0, 0, 0, 0.35f), 10, 36, 14);
            var bg = Place(rt, "Bg", 0, 0, w, 200);
            UIShapes.AddRounded(bg.gameObject, Letter, 10);
            bg.gameObject.AddComponent<Button>(); // 點卡片不要關掉
            if (tape)
            {
                var t = Place(rt, "Tape", w / 2f - 45f, -12f, 90, 24);
                t.localRotation = Quaternion.Euler(0, 0, -3f);
                t.gameObject.AddComponent<Image>().color = Tape;
            }
            innerY = tape ? 22f : 26f;
            return rt;
        }

        static void FinishNote(RectTransform card, float y)
        {
            card.sizeDelta = new Vector2(card.sizeDelta.x, y);
            var bg = (RectTransform)card.Find("Bg");
            bg.sizeDelta = card.sizeDelta;
            // 橫線（每 28）
            for (float ly = 27f; ly < y - 8f; ly += 28f)
            {
                var line = Place(bg, "Rule", 0, ly, card.sizeDelta.x, 1).gameObject.AddComponent<Image>();
                line.color = Hex(0xF1E6CF);
                line.raycastTarget = false;
            }
        }

        float Text(RectTransform parent, float y, string text, float size, Color color, bool bold, float padX = 16f, bool center = false)
        {
            float w = parent.sizeDelta.x - padX * 2f;
            var t = Label(parent, padX, y, w, 20, text, size, color, center ? TextAlignmentOptions.Top : TextAlignmentOptions.TopLeft);
            t.enableWordWrapping = true;
            if (bold) t.fontStyle = FontStyles.Bold;
            t.lineSpacing = size >= 16f ? 0f : 12f;
            float h = Mathf.Ceil(t.GetPreferredValues(text, w, 0f).y);
            t.rectTransform.sizeDelta = new Vector2(w, h);
            return y + h;
        }

        float YellowButton(RectTransform parent, float y, string text, Action onClick, float padX = 16f)
        {
            float w = parent.sizeDelta.x - padX * 2f;
            var rt = Place(parent, "Button", padX, y, w, 56);
            UIShapes.AddRounded(Place(rt, "Edge", 0, 4, w, 52).gameObject, YellowEdge, 16).raycastTarget = false;
            var bg = UIShapes.AddRounded(Place(rt, "Fill", 0, 0, w, 52).gameObject, Yellow, 16);
            var t = Label(rt, 0, 0, w, 52, text, 16, Ink, TextAlignmentOptions.Center);
            t.fontStyle = FontStyles.Bold;
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.onClick.AddListener(() => onClick());
            return y + 56f;
        }

        float OutlineButton(RectTransform parent, float y, string text, Action onClick, float padX = 16f)
        {
            float w = parent.sizeDelta.x - padX * 2f;
            var rt = Place(parent, "Outline", padX, y, w, 46);
            UIShapes.AddRounded(rt.gameObject, Dashed, 15).raycastTarget = false;
            var bg = UIShapes.AddRounded(Place(rt, "Fill", 2, 2, w - 4f, 42).gameObject, Letter, 13);
            var t = Label(rt, 0, 0, w, 46, text, 15, Muted, TextAlignmentOptions.Center);
            t.fontStyle = FontStyles.Bold;
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.onClick.AddListener(() => onClick());
            return y + 46f;
        }

        float TextButton(RectTransform parent, float y, string text, Color color, Action onClick)
        {
            float w = parent.sizeDelta.x;
            var rt = Place(parent, "TextButton", 0, y, w, 44);
            var hit = rt.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            var t = Label(rt, 0, 0, w, 44, text, 14, color, TextAlignmentOptions.Center);
            t.fontStyle = FontStyles.Bold;
            rt.gameObject.AddComponent<Button>().onClick.AddListener(() => onClick());
            return y + 44f;
        }

        TMP_Text Label(RectTransform parent, float x, float y, float w, float h, string text, float size, Color color, TextAlignmentOptions align)
        {
            var t = LabelS(parent, x, y, w, h, text, size, color, align);
            if (_font != null) t.font = _font;
            return t;
        }

        static TMP_Text LabelS(RectTransform parent, float x, float y, float w, float h, string text, float size, Color color, TextAlignmentOptions align)
        {
            var rt = Place(parent, "Text", x, y, w, h);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            var f = _instance != null ? _instance._font : null;
            if (f != null) t.font = f;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            t.richText = false;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            return t;
        }

        static RectTransform NewRect(Transform parent, string name)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        static RectTransform Place(Transform parent, string name, float left, float top, float w, float h)
        {
            var rt = NewRect(parent, name);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(left, -top);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
    }
}
