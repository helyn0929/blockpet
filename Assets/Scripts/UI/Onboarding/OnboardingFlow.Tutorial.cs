using System.Collections;
using BlockPet.Hand;
using BlockPet.Onboarding;
using BlockPet.UI.Home;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlockPet.UI.Onboarding
{
    /// <summary>⑥ 拍照孵蛋、⑦ 等孵化、⑨⑩ 教學遮罩、⑪ 撕拍立得、⑫ 教學完成、⑬ 邀請朋友。</summary>
    public partial class OnboardingFlow
    {
        static readonly Color MaskColor = new Color(20 / 255f, 20 / 255f, 10 / 255f, 0.68f);
        static readonly Color Dim = new Color(30 / 255f, 40 / 255f, 20 / 255f, 0.35f);

        CameraUIManager _camUI;
        RectTransform _camActions, _camAlbumPill;
        bool _camDenied;
        bool _hatchWithoutCamera; // 沒給相機、改用範例照片或相簿照片孵的：孵完提醒開相機權限
        bool _albumDenied;

        void LateUpdate()
        {
            LiftForKeyboard();
            if (_step == OnbStep.Camera) CameraStepTick();
            if (_tut != null) TutorialTick();
        }

        // ─── ⑥ 拍照孵蛋 ───────────────────────────────────────────

        void ShowCamera()
        {
            Save(OnbStep.Camera);
            _step = OnbStep.Camera;
            HatchScreen.OnboardingMode = true;
            var s = NewScreen(null); // 透明：相機畫面、首頁都看得到

            // 提示卡：「拍一張照片給蛋」
            var tip = Place(s, "Tip", 30, 92, W - 60, 70);
            Round(tip, new Color(1f, 252 / 255f, 244 / 255f, 0.95f), 18).raycastTarget = true;
            var egg = Picture(tip, "Egg", PetBreedArt.Egg(), 16, 14, 38, 42);
            egg.gameObject.AddComponent<OnbAnim>().Wobble(6f, 1.6f);
            Text(Place(tip, "Title", 66, 12, W - 60 - 82, 26), "拍一張照片給蛋", 18, Ink, TextAlignmentOptions.Left);
            Text(Place(tip, "Sub", 66, 38, W - 60 - 82, 20), "拍什麼都可以，蛋就會孵出來！", 12, Muted, TextAlignmentOptions.Left);

            // 相機開著時：提示卡下面一顆「從相簿選一張」（設計稿在快門左邊，那裡現在是翻轉鏡頭鈕）
            _camAlbumPill = Place(s, "AlbumPill", (W - 150) / 2f, 172, 150, 36);
            Secondary(_camAlbumPill, "從相簿選一張", Color.white, Ink, 13, PickFromAlbum);

            // 相機沒開（關掉了、不給權限）：下方兩顆；不給權限時「打開相機」換成「用範例照片孵蛋」（2026-12-10 使用者決定）
            _camActions = PlaceBottom(s, "Actions", 0, 110, W, 150);
            var denied = Place(_camActions, "Denied", 40, 0, W - 80, 24);
            Round(denied, new Color(0, 0, 0, 0.45f), 12);
            Text(denied, "沒有相機權限，先用範例照片孵蛋吧", 13, Color.white);
            Primary(Place(_camActions, "Open", 22, 30, W - 44, 54), "打開相機", () => StartCoroutine(OpenCamera()));
            Primary(Place(_camActions, "Demo", 22, 30, W - 44, 54), "用範例照片孵蛋", HatchWithDemo);
            Secondary(Place(_camActions, "Album", 22, 96, W - 44, 48), "從相簿選一張", Color.white, Ink, 14, PickFromAlbum);

            StartCoroutine(OpenCamera());
        }

        /// <summary>這時才請相機權限（規格 ⑥）；給了就打開現有相機，拍下那張不啟動冷卻、存一份到相機膠卷。</summary>
        IEnumerator OpenCamera()
        {
            yield return Application.RequestUserAuthorization(UserAuthorization.WebCam);
            if (!Application.HasUserAuthorization(UserAuthorization.WebCam))
            {
                _camDenied = true;
                yield break;
            }
            _camDenied = false;
            if (_camUI == null) _camUI = FindObjectOfType<CameraUIManager>(true);
            OnboardingHooks.ExpectHatchPhoto(true);
            _camUI?.OpenCameraFromHand();
        }

        void CameraStepTick()
        {
            if (HatchScreen.IsOpen) { WaitForHatch(); return; } // 開蛋畫面出來了：讓開
            if (_screen == null || _camActions == null) return;
            if (_camUI == null) _camUI = FindObjectOfType<CameraUIManager>(true);
            bool cameraOpen = _camUI != null && _camUI.CurrentMode != UIMode.Home;
            _camActions.gameObject.SetActive(!cameraOpen);
            _camActions.Find("Open")?.gameObject.SetActive(!_camDenied);
            _camActions.Find("Demo")?.gameObject.SetActive(_camDenied);
            _camActions.Find("Denied")?.gameObject.SetActive(_camDenied);
            _camAlbumPill.gameObject.SetActive(cameraOpen);
        }

        /// <summary>不給相機（或想用舊照片）：從相簿選一張，一樣算第一次餵食、一樣孵化。</summary>
        void PickFromAlbum()
        {
            NativeGallery.GetImageFromGallery(path =>
            {
                if (string.IsNullOrEmpty(path) || this == null) return;
                Texture2D tex = null;
                try { tex = NativeGallery.LoadImageAtPath(path, 1024, false, false); }
                catch (System.Exception e) { Debug.LogWarning("[Onboarding] 讀相簿照片失敗：" + e.Message); }
                if (tex == null) return;
                FeedHatchPhoto(tex);
            }, "選一張照片給蛋");
        }

        /// <summary>不給相機：用範例照片孵蛋（2026-12-10 使用者決定），孵完提醒開相機權限。</summary>
        void HatchWithDemo() => FeedHatchPhoto(OnbDemoPhotos.Make(0));

        /// <summary>相簿或範例照片：一樣算第一次餵食、一樣孵化。</summary>
        void FeedHatchPhoto(Texture2D tex)
        {
            OnboardingHooks.ExpectHatchPhoto(false); // 相簿那張本來就在手機裡、範例照片不用存；這條路也不啟動冷卻
            _hatchWithoutCamera = _camDenied;
            if (_camUI == null) _camUI = FindObjectOfType<CameraUIManager>(true);
            _camUI?.CloseCamera();
            var feed = FindObjectOfType<FeedController>(true);
            if (feed != null) feed.FeedWithPhoto(tex);
            else Debug.LogWarning("[Onboarding] 找不到 FeedController，照片沒有餵出去");
        }

        // ─── ⑦ 孵化 ───────────────────────────────────────────────

        /// <summary>照現有開蛋流程（HatchScreen＋TapReveal 敲 20 下）；這裡只讓開、等「幫牠取名字」。</summary>
        void WaitForHatch()
        {
            _step = OnbStep.Hatch;
            HatchScreen.OnboardingMode = true;
            ClearScreen();
        }

        void OnHatchClosed()
        {
            if (_step != OnbStep.Hatch && _step != OnbStep.Camera) return;
            HatchScreen.OnboardingMode = false;
            if (OnboardingRules.RemindPermission(_hatchWithoutCamera, _camDenied))
            {
                _hatchWithoutCamera = false;
                ShowPermissionReminder("沒有相機權限", OnboardingRules.CameraPermissionText(PetName()), ShowPetName);
            }
            else ShowPetName();
        }

        /// <summary>用範例照片餵完之後的提醒：去設定打開權限，或之後再說；兩個都接著走下一步。</summary>
        void ShowPermissionReminder(string title, string body, System.Action next)
        {
            var s = NewScreen(new Color(30 / 255f, 40 / 255f, 20 / 255f, 0.55f));
            var card = Place(s, "Card", 30, 230, W - 60, 270);
            Round(card, Panel, 26).raycastTarget = true;
            card.gameObject.AddComponent<OnbAnim>().Pop(0.35f);
            float cw = W - 60;
            Text(Place(card, "Title", 22, 26, cw - 44, 32), title, 22, Ink);
            Text(Place(card, "Body", 22, 66, cw - 44, 44), body, 14, Ink);
            Text(Place(card, "Note", 22, 112, cw - 44, 20), "之後也可以在手機的設定裡打開", 12, Muted);
            Primary(Place(card, "Settings", 22, 146, cw - 44, 52), "去設定打開", () =>
            {
                PhotoLibrary.OpenSettings();
                next();
            });
            var later = Place(card, "Later", 22, 208, cw - 44, 40);
            later.gameObject.AddComponent<Image>().color = new Color(0, 0, 0, 0);
            Text(later, "之後再說", 14, Muted);
            later.gameObject.AddComponent<Button>().onClick.AddListener(() => next());
        }

        // ─── ⑨⑩ 教學遮罩 ─────────────────────────────────────────

        sealed class Tut
        {
            public OnbStep step;
            public HandController hand;
            public RectTransform root, hole, ring, finger, bubble, dots;
            public Image[] blockers;
            public TMP_Text title, body, note;
            public RectTransform noteLine;
            public float fedAt = -1f;
            public bool demo; // 手牌是範例照片
        }

        Tut _tut;

        void StartTutorial(OnbStep step)
        {
            Save(step);
            _step = step;
            var hand = FindObjectOfType<HandController>();
            if (hand == null) { Debug.LogWarning("[Onboarding] 找不到手牌，跳過教學"); ShowDone(); return; }


            NewScreen(null);
            var t = new Tut { step = step, hand = hand, root = _screen, blockers = new Image[4] };
            for (int i = 0; i < 4; i++)
            {
                var b = NewRect(t.root, "Block" + i);
                b.anchorMin = b.anchorMax = new Vector2(0.5f, 0.5f);
                b.pivot = Vector2.zero;
                t.blockers[i] = b.gameObject.AddComponent<Image>();
                t.blockers[i].color = MaskColor;
                t.blockers[i].raycastTarget = true; // 除了洞以外都不能按
            }
            t.hole = NewRect(t.root, "Hole");
            t.hole.anchorMin = t.hole.anchorMax = new Vector2(0.5f, 0.5f);
            var holeImg = t.hole.gameObject.AddComponent<RawImage>();
            holeImg.texture = HoleTexture();
            holeImg.color = MaskColor;
            holeImg.raycastTarget = false; // 洞裡點得到下面的寵物、手牌

            t.ring = NewRect(t.root, "Ring");
            t.ring.anchorMin = t.ring.anchorMax = new Vector2(0.5f, 0.5f);
            t.ring.sizeDelta = new Vector2(60, 60);
            BlockPet.Hand.UIShapes.AddRing(t.ring.gameObject, Color.white, 30);
            t.ring.gameObject.AddComponent<OnbAnim>().Pulse(1.6f, 1.2f);

            t.finger = NewRect(t.root, "Finger");
            t.finger.anchorMin = t.finger.anchorMax = new Vector2(0.5f, 0.5f);
            t.finger.sizeDelta = new Vector2(30, 30);
            Round(t.finger, Color.white, 15);
            Round(Place(t.finger, "Dot", 8, 8, 14, 14), Yellow, 7);
            t.finger.gameObject.AddComponent<OnbAnim>().Tap(14f, 1.2f);

            var safe = _screen.Find("Safe") as RectTransform;
            safe.SetAsLastSibling();
            t.bubble = NewRect(t.root, "Bubble");
            t.bubble.anchorMin = t.bubble.anchorMax = new Vector2(0.5f, 0.5f);
            t.bubble.pivot = new Vector2(0.5f, 1f); // 上緣中間
            t.bubble.sizeDelta = new Vector2(W - 80, 150);
            Round(t.bubble, Panel, 20).raycastTarget = true;
            t.title = Text(Place(t.bubble, "Title", 18, 14, W - 116, 28), "", 21, Ink);
            t.body = Text(Place(t.bubble, "Body", 18, 44, W - 116, 22), "", 14, Ink);
            t.noteLine = Place(t.bubble, "Line", 18, 76, W - 116, 1);
            t.noteLine.gameObject.AddComponent<Image>().color = Line;
            t.note = Text(Place(t.bubble, "Note", 18, 84, W - 116, 52), "", 12, Muted);

            t.dots = Place(safe, "Dots", 0, 28, W, 8);
            int n = OnboardingRules.TutorialDots(_joined);
            for (int i = 0; i < n; i++) Place(t.dots, "Dot" + i, 0, 0, 8, 8);

            hand.OnFeedRequested += OnTutorialFeed;
            _tut = t;
            SetTutStep(step);
            StartCoroutine(CheckAlbum(t));
        }

        /// <summary>教學①之前要拿到相簿權限（規格第 4 節）；沒給、或相簿沒照片，手牌換成範例照片（2026-12-10 使用者決定）。</summary>
        IEnumerator CheckAlbum(Tut t)
        {
            bool done = false;
            PhotoLibrary.Instance.FetchRecent(5, 7, (a, _) => { _albumDenied = a == PhotoAccess.Denied; done = true; });
            for (float w = 0f; !done && w < 10f; w += Time.unscaledDeltaTime) yield return null;
            if (_tut != t || t.hand == null) yield break;
            t.hand.Refresh(); // 剛給權限：讓手牌讀一次
            for (float w = 0f; t.hand != null && t.hand.TutorialLoading && w < 10f; w += Time.unscaledDeltaTime) yield return null;
            if (_tut != t || t.hand == null) yield break;
            if (!OnboardingRules.UseDemoPhotos(_albumDenied, t.hand.PhotoCount)) yield break;
            t.demo = true;
            t.hand.TutorialUseDemoPhotos(OnbDemoPhotos.MakeAll());
            if (t.step == OnbStep.Feed) SetTutStep(OnbStep.Feed); // 換說明文字
        }

        void StopTutorial()
        {
            if (_tut == null) return;
            if (_tut.hand != null)
            {
                _tut.hand.OnFeedRequested -= OnTutorialFeed;
                _tut.hand.TutorialClearDemoPhotos(); // 剩下的範例照片收掉，之後不能拿來餵
            }
            _tut = null;
        }

        void SetTutStep(OnbStep step)
        {
            var t = _tut;
            t.step = step;
            _step = step;
            Save(step);
            string pet = PetName();
            if (step == OnbStep.TapPet)
            {
                t.title.text = $"{pet} 餓了！";
                t.body.text = "點牠一下，看看牠想吃什麼";
                t.note.text = "除了拍新照片，也可以點牠，\n從相簿最新的 5 張照片挑一張餵牠";
            }
            else if (t.demo)
            {
                t.title.text = "先用範例照片試試看";
                t.body.text = $"點一張，就送給 {pet} 吃";
                t.note.text = "";
            }
            else
            {
                t.title.text = "這是你相簿最新的 5 張照片";
                t.body.text = $"點一張，就送給 {pet} 吃";
                t.note.text = "";
            }
            bool note = t.note.text.Length > 0;
            t.noteLine.gameObject.SetActive(note);
            t.bubble.sizeDelta = new Vector2(t.bubble.sizeDelta.x, note ? 150 : 80);

            int active = OnboardingRules.TutorialIndex(step);
            int n = t.dots.childCount;
            float x = (W - (22 + (n - 1) * 8 + (n - 1) * 6)) / 2f;
            for (int i = 0; i < n; i++)
            {
                var d = (RectTransform)t.dots.GetChild(i);
                var img = d.GetComponent<Image>();
                if (img != null) DestroyImmediate(img);
                bool on = i == active;
                d.sizeDelta = new Vector2(on ? 22 : 8, 8);
                d.anchoredPosition = new Vector2(x, 0);
                Round(d, on ? Yellow : new Color(1, 1, 1, 0.6f), 4);
                x += d.sizeDelta.x + 6;
            }
        }

        void OnTutorialFeed(HandPhoto photo, Texture2D tex)
        {
            if (_tut == null || _tut.step != OnbStep.Feed) return;
            _tut.fedAt = Time.unscaledTime; // 先讓大家看寵物吃、愛心金幣變化，再往下
        }

        void TutorialTick()
        {
            var t = _tut;
            if (t.hand == null) { StopTutorial(); return; }

            if (t.fedAt > 0f)
            {
                // 送出後：遮罩淡掉（還是擋著），看寵物反應 2.5 秒
                float a = Mathf.Clamp01(1f - (Time.unscaledTime - t.fedAt) / 0.4f);
                foreach (var b in t.blockers) b.color = new Color(MaskColor.r, MaskColor.g, MaskColor.b, MaskColor.a * a);
                t.hole.gameObject.SetActive(false);
                t.ring.gameObject.SetActive(false);
                t.finger.gameObject.SetActive(false);
                t.bubble.gameObject.SetActive(false);
                if (Time.unscaledTime - t.fedAt > 2.5f)
                {
                    bool remind = OnboardingRules.RemindPermission(t.demo, _albumDenied);
                    StopTutorial();
                    System.Action next = OnboardingRules.Next(OnbStep.Feed, _joined) == OnbStep.Clean ? ShowClean : ShowDone;
                    if (remind) ShowPermissionReminder("沒有相簿權限", OnboardingRules.AlbumPermissionText(PetName()), next);
                    else next();
                }
                return;
            }

            RectTransform target, point;
            float pad;
            if (t.step == OnbStep.TapPet)
            {
                if (t.hand.IsDealt) { SetTutStep(OnbStep.Feed); return; } // ① 點了寵物、手牌出來了
                target = point = t.hand.TutorialPetRect;
                pad = 16f;
            }
            else
            {
                var raised = t.hand.TutorialRaisedRect;
                target = raised != null ? raised : t.hand.TutorialHandArea;
                point = raised != null && t.hand.TutorialFeedButton != null ? t.hand.TutorialFeedButton : target;
                pad = 8f;
            }
            if (!LocalRect(target, out var r)) return;
            r.xMin -= pad; r.yMin -= pad; r.xMax += pad; r.yMax += pad;
            LayoutMask(t, r);
            if (LocalRect(point, out var pr))
            {
                t.ring.anchoredPosition = pr.center;
                t.finger.anchoredPosition = pr.center + new Vector2(28f, -28f);
            }

            // 泡泡放在洞的上面（上面放不下就放下面）；y 是泡泡上緣，畫面中心為 0
            float limit = t.root.rect.height / 2f - SafeTop() - 56f;
            float top = r.yMax + 24f + t.bubble.sizeDelta.y;
            if (top > limit) top = r.yMin - 24f;
            t.bubble.anchoredPosition = new Vector2(0f, top);
        }

        /// <summary>四塊暗色擋住洞以外的地方，洞本身是一張中間透明的圖。</summary>
        void LayoutMask(Tut t, UnityEngine.Rect r)
        {
            var size = t.root.rect.size;
            float l = -size.x / 2f - 50f, rr = size.x / 2f + 50f, b = -size.y / 2f - 50f, tp = size.y / 2f + 50f;
            Set(t.blockers[0], l, b, r.xMin, tp);           // 左
            Set(t.blockers[1], r.xMax, b, rr, tp);          // 右
            Set(t.blockers[2], r.xMin, b, r.xMax, r.yMin);  // 下
            Set(t.blockers[3], r.xMin, r.yMax, r.xMax, tp); // 上
            t.hole.anchoredPosition = r.center;
            t.hole.sizeDelta = r.size;
            t.hole.gameObject.SetActive(true);

            static void Set(Image img, float x0, float y0, float x1, float y1)
            {
                var rt = img.rectTransform;
                rt.anchoredPosition = new Vector2(x0, y0);
                rt.sizeDelta = new Vector2(Mathf.Max(0f, x1 - x0), Mathf.Max(0f, y1 - y0));
            }
        }

        /// <summary>別的 Canvas 上的 RectTransform → 這個畫面（中心為原點）的座標。</summary>
        bool LocalRect(RectTransform target, out UnityEngine.Rect r)
        {
            r = default;
            if (target == null || !target.gameObject.activeInHierarchy || _tut == null) return false;
            var canvas = target.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.rootCanvas.worldCamera : null;
            var corners = new Vector3[4];
            target.GetWorldCorners(corners);
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            foreach (var c in corners)
            {
                Vector2 sp = RectTransformUtility.WorldToScreenPoint(cam, c);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(_tut.root, sp, null, out var lp);
                min = Vector2.Min(min, lp);
                max = Vector2.Max(max, lp);
            }
            r = UnityEngine.Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return r.width > 1f && r.height > 1f;
        }

        /// <summary>瀏海高度（設計座標）。</summary>
        static float SafeTop() => (Screen.height - Screen.safeArea.yMax) * W / Mathf.Max(1, Screen.width);

        static Texture2D _holeTex;

        /// <summary>白色、中間一個柔邊透明橢圓（顏色由 RawImage.color 給）。</summary>
        static Texture2D HoleTexture()
        {
            if (_holeTex != null) return _holeTex;
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    px[y * n + x] = new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, (d - 0.92f) / 0.08f));
                }
            tex.SetPixels(px);
            tex.Apply();
            _holeTex = tex;
            return tex;
        }

        // ─── ⑪ 撕掉朋友的照片（示範，不寫資料庫）────────────────

        static readonly Vector3[] DemoSpots = { new Vector3(18, 128, -8), new Vector3(236, 146, 6), new Vector3(56, 292, 5), new Vector3(240, 330, -10), new Vector3(26, 470, -4) };
        static readonly Color[] DemoTints = { Hex(0xF7D6C4), Hex(0xCFE6C8), Hex(0xC9DDF2), Hex(0xF3E3A8), Hex(0xE4D2EE) };

        void ShowClean()
        {
            Save(OnbStep.Clean);
            _step = OnbStep.Clean;
            var s = NewScreen(Dim);
            var demo = new CleanDemo();

            var dots = Place(s, "Dots", 0, 28, W, 8);
            float x = (W - (22 + 2 * 8 + 2 * 6)) / 2f;
            for (int i = 0; i < OnboardingRules.TutorialDots(false); i++)
            {
                bool on = i == OnboardingRules.TutorialIndex(OnbStep.Clean);
                Round(Place(dots, "Dot" + i, x, 0, on ? 22 : 8, 8), on ? Yellow : new Color(1, 1, 1, 0.6f), 4);
                x += (on ? 22 : 8) + 6;
            }

            var bubble = PlaceBottom(s, "Bubble", 30, 96, W - 60, 110);
            Round(bubble, Panel, 20).raycastTarget = true;
            var title = Text(Place(bubble, "Title", 16, 14, W - 92, 28), "朋友發的照片貼在營地上", 20, Ink);
            var body = Text(Place(bubble, "Body", 16, 46, W - 92, 20), "變成一張張拍立得，看過了就點一下撕掉", 13, Ink);
            var left = Text(Place(bubble, "Left", 16, 74, W - 92, 20), OnboardingRules.CleanLeft(demo.Left), 12, Muted);
            var next = Primary(PlaceBottom(s, "Next", 30, 30, W - 60, 48), "下一步", ShowDone);
            next.button.gameObject.SetActive(false);

            RectTransform ring = null;
            var cards = new RectTransform[DemoSpots.Length];
            for (int i = 0; i < DemoSpots.Length; i++)
            {
                int idx = i;
                var spot = DemoSpots[i];
                var c = Place(s, "Polaroid" + i, spot.x, spot.y, 120, 140);
                c.pivot = new Vector2(0.5f, 0.5f);
                c.anchoredPosition += new Vector2(60, -70);
                c.localRotation = Quaternion.Euler(0, 0, -spot.z);
                BlockPet.Hand.UIShapes.AddShadow(c, new Color(0, 0, 0, 0.25f), 3, 6, 3);
                var paper = Round(Place(c, "Paper", 0, 0, 120, 140), Hex(0xFFFCF4), 3);
                paper.raycastTarget = true;
                Round(Place(c, "Photo", 7, 7, 106, 106), DemoTints[i], 2);
                cards[i] = c;
                var btn = c.gameObject.AddComponent<Button>();
                btn.targetGraphic = paper;
                btn.onClick.AddListener(() =>
                {
                    if (!demo.Tear(idx)) return;
                    btn.interactable = false;
                    StartCoroutine(Peel(c));
                    left.text = OnboardingRules.CleanLeft(demo.Left);
                    if (!demo.Finished) { PointAt(); return; }
                    if (ring != null) ring.gameObject.SetActive(false);
                    title.text = "乾淨了！";
                    title.color = Green;
                    body.text = "營地又變乾淨了";
                    left.text = "";
                    next.button.gameObject.SetActive(true);
                });
            }

            ring = Place(s, "Ring", 0, 0, 60, 60);
            ring.pivot = new Vector2(0.5f, 0.5f);
            BlockPet.Hand.UIShapes.AddRing(ring.gameObject, Color.white, 30);
            ring.gameObject.AddComponent<OnbAnim>().Pulse(1.6f, 1.2f);
            void PointAt()
            {
                // 指著還沒撕的第一張（設計稿從第 3 張開始指）
                int[] order = { 2, 0, 1, 3, 4 };
                foreach (int i in order)
                    if (cards[i] != null && cards[i].GetComponent<Button>().interactable) { ring.anchoredPosition = cards[i].anchoredPosition; return; }
            }
            PointAt();
        }

        /// <summary>撕掉：往上翻、轉一下、淡出（0.45 秒，同 5.25 ④ 的感覺）。</summary>
        IEnumerator Peel(RectTransform c)
        {
            var g = c.gameObject.AddComponent<CanvasGroup>();
            g.blocksRaycasts = false;
            Vector2 p0 = c.anchoredPosition;
            float r0 = c.localEulerAngles.z;
            for (float t = 0f; t < 0.45f; t += Time.unscaledDeltaTime)
            {
                if (c == null) yield break;
                float k = t / 0.45f;
                c.anchoredPosition = p0 + new Vector2(30f * k, 60f * k);
                c.localRotation = Quaternion.Euler(0, 0, r0 + 25f * k);
                c.localScale = Vector3.one * (1f - 0.25f * k);
                g.alpha = 1f - k;
                yield return null;
            }
            if (c != null) Destroy(c.gameObject);
        }

        // ─── ⑫ 教學完成 ───────────────────────────────────────────

        void ShowDone()
        {
            _step = OnbStep.Done;
            var s = NewScreen(new Color(30 / 255f, 40 / 255f, 20 / 255f, 0.55f));
            string pet = PetName();
            var card = Place(s, "Card", 30, 200, W - 60, 330);
            Round(card, Panel, 26).raycastTarget = true;
            card.gameObject.AddComponent<OnbAnim>().Pop(0.35f);
            float cw = W - 60;
            var check = Place(card, "Check", (cw - 64) / 2f, 24, 64, 64);
            Round(check, Yellow, 32);
            Text(check, "✓", 34, Ink);
            Text(Place(card, "Title", 22, 102, cw - 44, 34), "教學完成！", 26, Ink);
            Text(Place(card, "Body", 22, 144, cw - 44, 44), $"以後 {pet} 餓了，\n就點牠、送一張照片給牠吃。", 14, Ink);
            Text(Place(card, "Note", 22, 196, cw - 44, 20), "大家送的照片，會變成營地裡的拍立得", 12, Muted);
            Primary(Place(card, "OK", 22, 240, cw - 44, 54), "好！", () =>
            {
                Finish();
                // 通知權限：專案還沒有推播（寄明信片 2026-11-08 也是先做 App 內通知），先不問「寵物餓了要通知你嗎？」
                if (OnboardingRules.Next(OnbStep.Done, _joined) == OnbStep.Invite) ShowInvite();
                else GoHome();
            });
        }

        // ─── ⑬ 邀請朋友 ───────────────────────────────────────────

        void ShowInvite()
        {
            _step = OnbStep.Invite;
            var fb = FirebaseManager.Instance;
            string code = fb != null ? fb.RoomId : "";
            string pet = PetName();
            NewScreen(new Color(30 / 255f, 40 / 255f, 20 / 255f, 0.5f));

            float safeBottom = Screen.safeArea.yMin * W / Mathf.Max(1, Screen.width);
            var sheet = PlaceBottom(_screen, "Sheet", 0, -30, W, 380 + safeBottom + 30);
            Round(sheet, Panel, 28).raycastTarget = true;
            var c = Place(sheet, "Content", 22, 26, W - 44, 340);
            float cw = W - 44;
            Text(Place(c, "Title", 0, 0, cw, 32), $"邀朋友一起養 {pet}", 24, Ink);
            Text(Place(c, "Sub", 0, 38, cw, 20), $"人越多，照片越多，{pet} 越開心", 13, Muted);

            const float gap = 8f;
            float box = (cw - gap * (OnboardingRules.CodeLength - 1)) / OnboardingRules.CodeLength;
            for (int i = 0; i < OnboardingRules.CodeLength; i++)
            {
                var b = Place(c, "Code" + i, i * (box + gap), 74, box, 52);
                Round(b, Line, 12);
                Round(Place(b, "Fill", 1.5f, 1.5f, box - 3, 49), Color.white, 11);
                Text(b, i < code.Length ? code[i].ToString() : "", 24, Ink);
            }

            string share = $"一起來 PicPals 養 {pet}！\n打開 PicPals，選「我有朋友的邀請碼」，輸入：{code}";
            TMP_Text copyLabel = null;
            Primary(Place(c, "Share", 0, 146, cw, 54), "分享邀請碼", () =>
            {
                if (!ShareText.Send(share)) { GUIUtility.systemCopyBuffer = share; if (copyLabel != null) copyLabel.text = "這台裝置不能分享，已複製"; }
            });
            var copy = Place(c, "Copy", 0, 212, cw, 48);
            Secondary(copy, "複製邀請碼", Color.white, Ink, 14, () =>
            {
                GUIUtility.systemCopyBuffer = code;
                if (copyLabel != null) copyLabel.text = "已複製！";
            });
            copyLabel = copy.GetComponentInChildren<TMP_Text>();
            var later = Place(c, "Later", 0, 272, cw, 36);
            var hit = later.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            Text(later, "之後再說", 14, Muted);
            later.gameObject.AddComponent<Button>().onClick.AddListener(GoHome);
        }
    }
}
