using System;
using System.Collections;
using BlockPet.Onboarding;
using BlockPet.UI.Home;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlockPet.UI.Onboarding
{
    /// <summary>
    /// 新手導覽（docs/design/blockpet-onboarding-spec.md）：執行時自己建立的全螢幕畫面，蓋在遊戲上面（sortingOrder 30）。
    /// - 沒登入 → 開場、綁帳號（取代舊的登入畫面；登出後回綁帳號）。
    /// - 登入後 <see cref="LoginUIHandler"/> 的分流交給 <see cref="RouteAfterLogin"/>：新帳號、做到一半 → 導覽；舊玩家、做完 → 轉盤。
    /// - 規則都在 <see cref="OnboardingRules"/>（有單元測試）；這裡只有畫面和串接。
    /// 版面照設計稿「新手導覽」（390 寬的設計座標，CanvasScaler 以寬度縮放）。
    /// </summary>
    public partial class OnboardingFlow : MonoBehaviour
    {
        public static OnboardingFlow Instance { get; private set; }

        // ─── 顏色（規格第 6 節、設計稿）──────────────────────────────
        static readonly Color Bg = Hex(0xF5EBD9);
        static readonly Color Ink = Hex(0x3A2E22);
        static readonly Color Muted = Hex(0x6B5D4E);
        static readonly Color Yellow = Hex(0xF6C945);
        static readonly Color YellowEdge = Hex(0xD9A92C);
        static readonly Color Disabled = Hex(0xE6DCC9);
        static readonly Color Line = Hex(0xE2D6BF);
        static readonly Color Panel = Hex(0xFFF8EC);
        static readonly Color Halo = new Color(0xFC / 255f, 0xE7 / 255f, 0xA6 / 255f, 0.7f);
        static readonly Color Blue = Hex(0x2F5BC0);
        static readonly Color Red = Hex(0xC2452B);
        static readonly Color Green = Hex(0x4F8F45);

        const float W = 390f;
        const string PrefsDone = "PicPals.Onb.Done.";

        readonly IOnboardingStore _store = new RtdbOnboardingStore();
        OnboardingProgress _progress;
        bool _joined;
        OnbStep _step = OnbStep.Home;
        PageManager _pages;
        Action _carousel;

        Canvas _canvas;
        RectTransform _root, _screen;
        TMP_FontAsset _font;
        bool _routing;

        // ─── 啟動 ──────────────────────────────────────────────────

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("OnboardingFlow (runtime)", typeof(RectTransform));
            DontDestroyOnLoad(go);
            go.AddComponent<OnboardingFlow>();
        }

        void Awake()
        {
            Instance = this;
            _font = BlockPet.UI.Decorate.DecorateSkin.Load()?.font;
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // 選空間轉盤（RoomRingController）之上、商店（32）和登入畫面（40）之下。
            // 不能和轉盤一樣是 30：同排序時 Unity 畫圖和點擊判斷的上下順序不一定一致，
            // 導覽畫面會被轉盤蓋住看不見、卻擋住所有點擊（2026-12-10）。
            _canvas.sortingOrder = 31;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(W, 772f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0f; // 以寬度縮放：設計座標永遠 390 寬
            gameObject.AddComponent<GraphicRaycaster>();
            _root = (RectTransform)transform;

            FirebaseManager.OnLoginSuccess += OnLoginResult;
            FirebaseManager.OnLoginCanceled += OnLoginCanceled;
            HatchScreen.OnClosed += OnHatchClosed;
        }

        void OnDestroy()
        {
            FirebaseManager.OnLoginSuccess -= OnLoginResult;
            FirebaseManager.OnLoginCanceled -= OnLoginCanceled;
            HatchScreen.OnClosed -= OnHatchClosed;
            if (Instance == this) Instance = null;
        }

        void Start() => StartCoroutine(LaunchCheck());

        /// <summary>開 App 沒有登入 → 開場（規格：由新手導覽開場取代登入畫面）。</summary>
        IEnumerator LaunchCheck()
        {
            float until = Time.realtimeSinceStartup + 15f;
            while (Time.realtimeSinceStartup < until && (FirebaseManager.Instance == null || !FirebaseManager.Instance.AuthReady))
                yield return null;
            var fb = FirebaseManager.Instance;
            if (fb == null || !fb.AuthReady) yield break;
            yield return new WaitForSecondsRealtime(0.5f); // 自動登入還原的寬限
            if (!string.IsNullOrEmpty(fb.GetUserId()) || _screen != null) yield break;
            // 登出過 → 登入註冊畫面；這支手機沒登出過（第一次下載）→ 開場（2026-12-10 使用者決定）
            if (fb.UserSignedOut) ShowLogin();
            else ShowIntro();
        }

        // ─── 對外 ──────────────────────────────────────────────────

        /// <summary>登出過的人：收掉導覽畫面，打開「帳號登入／註冊」（2026-12-10 使用者決定，取代導覽的「先登入」頁）。</summary>
        public void ShowLogin()
        {
            CloseAll();
            BlockPet.UI.Auth.AuthScreenController.OpenAfterSignOut();
        }

        /// <summary>
        /// 登入後的分流（<see cref="LoginUIHandler"/> 呼叫）：做完導覽、舊玩家 → carousel（原本的路線）；其他 → 導覽。
        /// 讀不到進度（沒網路）時走原本的路線，不卡住。
        /// </summary>
        public void RouteAfterLogin(PageManager pages, Action carousel)
        {
            _pages = pages;
            _carousel = carousel;
            var fb = FirebaseManager.Instance;
            string uid = fb != null ? fb.GetUserId() : null;
            if (string.IsNullOrEmpty(uid) || PlayerPrefs.GetInt(PrefsDone + uid, 0) == 1)
            {
                CloseAll();
                carousel?.Invoke();
                return;
            }
            if (_routing) return;
            _routing = true;
            if (_screen != null) ShowBusy("讀取中…");
            _store.Load((ok, hasRooms, p) =>
            {
                _routing = false;
                if (!ok)
                {
                    Debug.LogWarning("[Onboarding] 讀不到導覽進度，照原本的路線進轉盤");
                    CloseAll();
                    carousel?.Invoke();
                    return;
                }
                if (OnboardingRules.Route(hasRooms, p) == LaunchRoute.Carousel)
                {
                    if (OnboardingRules.RememberSkip(hasRooms, p)) MarkDoneLocally(); // 舊玩家沒有進度紀錄也記住，下次不用等網路
                    CloseAll();
                    carousel?.Invoke();
                    return;
                }
                _progress = p ?? new OnboardingProgress();
                _joined = OnboardingRules.IsJoinPath(_progress);
                Begin(OnboardingRules.StartStep(_progress));
            });
        }

        // ─── 流程 ──────────────────────────────────────────────────

        void Begin(OnbStep step)
        {
            _pages?.EndLaunchWait();
            switch (step)
            {
                case OnbStep.Profile: ShowProfile(); break;
                case OnbStep.Start: ShowStart(); break;
                case OnbStep.Camera:
                case OnbStep.PetName:
                case OnbStep.TapPet:
                    if (string.IsNullOrEmpty(_progress?.roomId)) { ShowStart(); break; } // 進度壞了：從開始方式重來（不會多建營地：沒有 roomId）
                    EnterRoom(_progress.roomId);
                    if (step == OnbStep.Camera) StartCoroutine(ResumeCamera());
                    else if (step == OnbStep.PetName) StartCoroutine(AfterHomeShown(ShowPetName));
                    else StartCoroutine(AfterHomeShown(() => StartTutorial(OnbStep.TapPet)));
                    break;
                default: ShowProfile(); break;
            }
        }

        /// <summary>回到「拍照孵蛋」存檔點：看營地現在是蛋、敲到一半、還是已經孵好。</summary>
        IEnumerator ResumeCamera()
        {
            ShowBusy("讀取營地…");
            var fb = FirebaseManager.Instance;
            float until = Time.realtimeSinceStartup + 6f;
            while (fb != null && !fb.PetStateLoaded && Time.realtimeSinceStartup < until) yield return null;
            bool egg = fb == null || !fb.PetStateLoaded || fb.IsEgg;
            bool pending = fb != null && HatchScreen.TryGetPending(fb.RoomId, out _);
            switch (OnboardingRules.ResumeCamera(egg, pending))
            {
                case OnbStep.Camera: ShowCamera(); break;
                case OnbStep.Hatch: WaitForHatch(); break; // 開蛋畫面由 EggHatchFlow 的補播叫出來
                default: ShowPetName(); break;
            }
        }

        /// <summary>首頁出現、寵物狀態讀到後才做（教學、取名面板要看得到首頁）。</summary>
        IEnumerator AfterHomeShown(Action then)
        {
            ShowBusy("讀取營地…");
            var fb = FirebaseManager.Instance;
            float until = Time.realtimeSinceStartup + 6f;
            while (fb != null && !fb.PetStateLoaded && Time.realtimeSinceStartup < until) yield return null;
            yield return new WaitForSecondsRealtime(0.4f);
            then?.Invoke();
        }

        void EnterRoom(string roomId)
        {
            var fb = FirebaseManager.Instance;
            if (fb == null) return;
            fb.SetRoomId(roomId);
            FindObjectOfType<LoginUIHandler>(true)?.EnterMainGame();
            if (_pages == null) _pages = FindObjectOfType<PageManager>(true);
            _pages?.EndLaunchWait();
            _pages?.ShowHomePage();
        }

        /// <summary>存檔點（規格第 4 節）。</summary>
        void Save(OnbStep step)
        {
            _step = step;
            if (_progress == null) _progress = new OnboardingProgress();
            string s = OnboardingRules.SavedStep(step, _joined);
            if (s == null || (s == _progress.step && !_progress.done)) return;
            _progress.step = s;
            _progress.done = false;
            _store.Save(_progress, null);
        }

        void Finish()
        {
            var fb = FirebaseManager.Instance;
            _progress = OnboardingProgress.Finished(fb != null ? fb.RoomId : _progress?.roomId);
            _store.Save(_progress, ok => { if (!ok) Debug.LogWarning("[Onboarding] 教學完成沒寫進資料庫"); });
            MarkDoneLocally();
        }

        void MarkDoneLocally()
        {
            string uid = FirebaseManager.Instance != null ? FirebaseManager.Instance.GetUserId() : null;
            if (string.IsNullOrEmpty(uid)) return;
            PlayerPrefs.SetInt(PrefsDone + uid, 1);
            PlayerPrefs.Save();
        }

        void GoHome()
        {
            CloseAll();
            _step = OnbStep.Home;
            if (_pages == null) _pages = FindObjectOfType<PageManager>(true);
            _pages?.ShowHomePage();
        }

        void CloseAll()
        {
            HatchScreen.OnboardingMode = false;
            OnboardingHooks.ExpectHatchPhoto(false);
            StopTutorial();
            ClearScreen();
            _step = OnbStep.Home;
        }

        // ─── 畫面容器 ──────────────────────────────────────────────

        void ClearScreen()
        {
            if (_screen != null) Destroy(_screen.gameObject);
            _screen = null;
        }

        /// <summary>換一個新畫面；回傳安全區域（扣掉瀏海、Home 條）裡的容器。bg 是 null＝透明、不擋點擊。</summary>
        RectTransform NewScreen(Color? bg)
        {
            StopTutorial();
            ClearScreen();
            _screen = NewRect(_root, "Screen");
            Stretch(_screen);
            if (bg.HasValue)
            {
                var img = _screen.gameObject.AddComponent<Image>();
                img.color = bg.Value;
                img.raycastTarget = true; // 擋住後面的遊戲
            }
            var safe = NewRect(_screen, "Safe");
            Stretch(safe);
            float k = W / Mathf.Max(1, Screen.width);
            var sa = Screen.safeArea;
            safe.offsetMax = new Vector2(0f, -(Screen.height - sa.yMax) * k);
            safe.offsetMin = new Vector2(0f, sa.yMin * k);
            return safe;
        }

        void ShowBusy(string text)
        {
            var s = NewScreen(Bg);
            Text(Place(s, "Busy", 0, 320, W, 30), text, 15, Muted);
        }

        // ─── UI 小工具（設計座標：左上角為原點，y 往下）────────────

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);

        static RectTransform NewRect(Transform parent, string name)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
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

        /// <summary>貼著下緣擺（bottom＝離下緣多遠）。</summary>
        static RectTransform PlaceBottom(Transform parent, string name, float left, float bottom, float w, float h)
        {
            var rt = NewRect(parent, name);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(left, bottom);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        TMP_Text Text(RectTransform parent, string value, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Center, bool wrap = true)
        {
            var rt = NewRect(parent, "Text");
            Stretch(rt);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (_font != null) t.font = _font;
            t.text = value;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.enableWordWrapping = wrap;
            t.raycastTarget = false;
            return t;
        }

        static Image Round(RectTransform rt, Color color, float radius)
        {
            var img = BlockPet.Hand.UIShapes.AddRounded(rt.gameObject, color, radius);
            img.raycastTarget = false;
            return img;
        }

        static Image Picture(Transform parent, string name, Sprite sprite, float left, float top, float w, float h)
        {
            var rt = Place(parent, name, left, top, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
            img.enabled = sprite != null;
            return img;
        }

        /// <summary>主按鈕：黃底、下面一條深黃陰影；不能按時米灰、沒有陰影。</summary>
        sealed class MainButton
        {
            public Button button;
            public Image fill, edge;
            public TMP_Text label;

            public void SetReady(bool on)
            {
                button.interactable = on;
                fill.color = on ? Yellow : Disabled;
                edge.enabled = on;
                label.color = on ? Ink : new Color(Muted.r, Muted.g, Muted.b, 0.7f);
            }
        }

        MainButton Primary(RectTransform rt, string label, Action onClick, float radius = 16f)
        {
            float w = rt.sizeDelta.x, h = rt.sizeDelta.y;
            var b = new MainButton();
            b.edge = Round(Place(rt, "Edge", 0, 3, w, h), YellowEdge, radius);
            b.fill = Round(Place(rt, "Fill", 0, 0, w, h), Yellow, radius);
            b.fill.raycastTarget = true;
            b.label = Text(Place(rt, "Label", 0, 0, w, h), label, 16, Ink);
            b.button = rt.gameObject.AddComponent<Button>();
            b.button.targetGraphic = b.fill;
            b.button.transition = Selectable.Transition.None;
            b.button.onClick.AddListener(() => onClick?.Invoke());
            return b;
        }

        /// <summary>頁面底部的主按鈕（左右 22、離下緣 26、高 54）。</summary>
        MainButton BottomButton(RectTransform safe, string label, Action onClick) =>
            Primary(PlaceBottom(safe, "Primary", 22, 26, W - 44, 54), label, onClick);

        /// <summary>白底、細邊的次要按鈕。</summary>
        Button Secondary(RectTransform rt, string label, Color fillColor, Color textColor, float size, Action onClick)
        {
            float w = rt.sizeDelta.x, h = rt.sizeDelta.y;
            if (fillColor == Color.white) Round(Place(rt, "Line", 0, 0, w, h), Line, 16);
            var fill = Round(Place(rt, "Fill", fillColor == Color.white ? 1.5f : 0, fillColor == Color.white ? 1.5f : 0,
                fillColor == Color.white ? w - 3 : w, fillColor == Color.white ? h - 3 : h), fillColor, 15);
            fill.raycastTarget = true;
            Text(Place(rt, "Label", 0, 0, w, h), label, size, textColor);
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = fill;
            b.onClick.AddListener(() => onClick?.Invoke());
            return b;
        }

        void BackButton(RectTransform safe, Action onBack)
        {
            var rt = Place(safe, "Back", 12, 14, 44, 44);
            var hit = rt.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            Text(rt, "‹", 34, Ink);
            rt.gameObject.AddComponent<Button>().onClick.AddListener(() => onBack?.Invoke());
        }

        TMP_Text Title(RectTransform safe, string text, float top, float size = 26f) =>
            Text(Place(safe, "Title", 22, top, W - 44, size + 14), text, size, Ink);

        /// <summary>白底輸入框（邊 #E2D6BF、圓角 14）。</summary>
        TMP_InputField Input(RectTransform parent, float left, float top, float w, float h, string placeholder,
            int limit, float size, TextAlignmentOptions align, out Image border)
        {
            var rt = Place(parent, "Input", left, top, w, h);
            rt.gameObject.SetActive(false); // 先設好欄位再啟用
            border = Round(rt, Line, 14);
            var inner = Round(Place(rt, "Fill", 1.5f, 1.5f, w - 3, h - 3), Color.white, 13);
            inner.raycastTarget = true;
            var area = Place(rt, "Text Area", 14, 0, w - 28, h);
            area.gameObject.AddComponent<RectMask2D>();
            var ph = Text(area, placeholder, size, new Color(Muted.r, Muted.g, Muted.b, 0.45f), align, false);
            var text = Text(area, "", size, Ink, align, false);
            var input = rt.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = inner;
            input.textViewport = area;
            input.textComponent = text;
            input.placeholder = ph;
            input.characterLimit = limit;
            if (_font != null) input.fontAsset = _font;
            input.pointSize = size;
            rt.gameObject.SetActive(true);
            return input;
        }
    }
}
