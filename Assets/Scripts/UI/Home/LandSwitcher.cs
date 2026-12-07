using System.Collections;
using System.Collections.Generic;
using BlockPet.Decoration;
using BlockPet.Feed;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BlockPet.UI.Home
{
    /// <summary>
    /// 看別塊地（設計文件 5.18 ⓪「看別塊地」，2026-12-07）：
    /// - 營地兩側簡單的白色箭頭（線條 3、#FFFCF4＋淡陰影，沒有底、沒有頭像，按的範圍 44 × 44，y 約 500），按了換到那塊地；也可以左右滑動。下方不放小點。
    /// - 換地＝DecorationManager.SetViewLand（那塊地的背景、家具）；主角只在第 1 塊地（別塊地時藏起來、不能點）；
    ///   別塊地上的寵物是陪伴（CompanionPet：只遊蕩、點了沒反應）。
    /// - 只有一塊地時不出現；佈置中、出牌中、進化或開蛋畫面時藏起來。
    /// 換地時整個營地畫面滑過去（2026-12-07 使用者決定：用滑的，不用淡入淡出）：舊的地和新的地各拍一張營地相機的畫面，左右推過去。執行時自動建立。
    /// </summary>
    public class LandSwitcher : MonoBehaviour
    {
        const float DesignW = 390f, DesignH = 844f;
        const float ArrowY = 500f, Hit = 44f, Side = 6f;
        const int HiddenLayer = 31; // 主角在別塊地時放到這一層（主相機不畫），不動它的 SpriteRenderer（出門寄明信片也會開關那個）
        static readonly Color ArrowColor = new Color(1f, 252f / 255f, 244f / 255f);

        static LandSwitcher _instance;
        Canvas _canvas;
        RectTransform _root, _left, _right;
        CanvasGroup _group;
        RectTransform _slide;
        RawImage _shotOld, _shotNew;
        RenderTexture _rtOld, _rtNew;
        bool _sliding;
        PageManager _pages;
        CameraUIManager _cameraUI;
        BlockPet.Hand.HandController _hand;
        CompanionPet _companion;
        readonly Dictionary<Transform, int> _savedLayers = new Dictionary<Transform, int>();
        bool _petHidden;
        Vector2? _pressPos;
        float _pressAt;

        /// <summary>現在看的是不是第 1 塊地（主角在的地）。</summary>
        public static bool ViewingMainLand => DecorationManager.Instance == null || DecorationManager.Instance.ViewingMainLand;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (_instance != null) return;
            var go = new GameObject("LandSwitcher (runtime)", typeof(RectTransform));
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<LandSwitcher>();
        }

        /// <summary>換到某塊地（例如叫寵物出來之後去看牠）。</summary>
        public static void Show(string landId) => _instance?.Go(landId);

        void Awake()
        {
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 6; // 營地之上、首頁旅行彈出（12）和各種全頁畫面之下
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(DesignW, DesignH);
            scaler.matchWidthOrHeight = 0f;
            gameObject.AddComponent<GraphicRaycaster>();
            _root = (RectTransform)transform;
            _group = gameObject.AddComponent<CanvasGroup>();

            // 滑動用的兩張營地畫面（平常關著）
            var slideGo = new GameObject("Slide", typeof(RectTransform));
            _slide = (RectTransform)slideGo.transform;
            _slide.SetParent(_root, false);
            _slide.anchorMin = Vector2.zero; _slide.anchorMax = Vector2.one;
            _slide.offsetMin = _slide.offsetMax = Vector2.zero;
            _shotOld = Shot("Old");
            _shotNew = Shot("New");
            slideGo.SetActive(false);

            _left = BuildArrow("Left", -1);
            _right = BuildArrow("Right", 1);
        }

        void OnEnable()
        {
            FirebaseManager.OnRosterChanged += RefreshCompanion;
        }

        void OnDisable()
        {
            FirebaseManager.OnRosterChanged -= RefreshCompanion;
        }

        DecorationManager _hookedDm;

        void Hook()
        {
            var dm = DecorationManager.Instance;
            if (dm == _hookedDm) return;
            if (_hookedDm != null) _hookedDm.OnViewLandChanged -= OnLandChanged;
            _hookedDm = dm;
            if (dm != null) dm.OnViewLandChanged += OnLandChanged;
        }

        /// <summary>白色線條箭頭（「‹」「›」兩條線）＋淡陰影；按的範圍 44 × 44。dir -1 左、+1 右。</summary>
        RectTransform BuildArrow(string name, int dir)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(_root, false);
            rt.anchorMin = rt.anchorMax = new Vector2(dir < 0 ? 0f : 1f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(Hit, Hit);
            rt.anchoredPosition = new Vector2(dir < 0 ? Side + Hit / 2f : -Side - Hit / 2f, -ArrowY);
            var hit = go.AddComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0.001f); // 透明，只用來接點擊
            var btn = go.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => Step(dir));
            // 陰影（往下 1.5、淡黑），再畫白線
            DrawChevron(rt, dir, new Vector2(0f, -1.5f), new Color(0.1f, 0.08f, 0.05f, 0.28f), 4.5f);
            DrawChevron(rt, dir, Vector2.zero, ArrowColor, 3f);
            return rt;
        }

        static void DrawChevron(RectTransform parent, int dir, Vector2 offset, Color color, float thick)
        {
            const float len = 13f;
            for (int k = 0; k < 2; k++)
            {
                var go = new GameObject("Stroke", typeof(RectTransform));
                var rt = (RectTransform)go.transform;
                rt.SetParent(parent, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(len, thick);
                // 兩條線在箭頭尖端相接：右箭頭「›」尖端朝右
                float ang = k == 0 ? 45f : -45f;
                float sx = dir > 0 ? 1f : -1f;
                rt.localRotation = Quaternion.Euler(0f, 0f, sx * ang * -1f);
                float dx = -sx * (len * 0.3536f) + sx * 2f;
                float dy = (k == 0 ? 1f : -1f) * len * 0.3536f;
                rt.anchoredPosition = offset + new Vector2(dx, dy);
                var img = BlockPet.Hand.UIShapes.AddRounded(go, color, thick / 2f);
                img.raycastTarget = false;
            }
        }

        bool IsHome()
        {
            if (_pages == null) _pages = FindObjectOfType<PageManager>(true);
            if (_cameraUI == null) _cameraUI = FindObjectOfType<CameraUIManager>(true);
            return (_cameraUI == null || _cameraUI.CurrentMode == UIMode.Home) && _pages != null && _pages.IsHomePageActive;
        }

        void Update()
        {
            Hook();
            var fb = FirebaseManager.Instance;
            var dm = DecorationManager.Instance;
            var lands = fb != null ? fb.Lands : null;
            int count = lands != null ? lands.Count : 1;
            int index = 0;
            if (lands != null && dm != null) for (int i = 0; i < lands.Count; i++) if (lands[i].id == dm.ViewLand) index = i;

            // 看的地不見了（換營地、資料還沒到）：回第 1 塊地
            if (dm != null && !dm.ViewingMainLand && (lands == null || !ContainsLand(lands, dm.ViewLand)) && fb != null && fb.RosterReady)
                dm.SetViewLand(PetRosterRules.MainLand);

            if (_hand == null) _hand = FindObjectOfType<BlockPet.Hand.HandController>();
            bool busy = BlockPet.UI.TopBar.DecorModeSettings.IsDecorating || (_hand != null && _hand.IsDealt)
                        || EvolutionFlow.Playing || HatchScreen.IsOpen || BlockPet.UI.Common.PetDialog.IsOpen;
            bool show = IsHome() && count > 1 && !busy;
            _group.alpha = IsHome() ? 1f : 0f;
            _left.gameObject.SetActive(show && PetRosterRules.Step(index, count, -1) >= 0);
            _right.gameObject.SetActive(show && PetRosterRules.Step(index, count, 1) >= 0);

            if (show && !_sliding) PollSwipe(index, count);
            else _pressPos = null;
            ApplyMainPetVisibility();
        }

        static bool ContainsLand(IReadOnlyList<FirebaseManager.LandInfo> lands, string id)
        {
            foreach (var l in lands) if (l.id == id) return true;
            return false;
        }

        void Step(int dir)
        {
            var fb = FirebaseManager.Instance;
            var dm = DecorationManager.Instance;
            if (fb == null || dm == null) return;
            var lands = fb.Lands;
            int index = 0;
            for (int i = 0; i < lands.Count; i++) if (lands[i].id == dm.ViewLand) index = i;
            int next = PetRosterRules.Step(index, lands.Count, dir);
            if (next >= 0) Go(lands[next].id);
        }

        RawImage Shot(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(_slide, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var img = go.AddComponent<RawImage>();
            img.raycastTarget = true; // 滑動中擋住點擊
            return img;
        }

        void Go(string landId)
        {
            var dm = DecorationManager.Instance;
            var fb = FirebaseManager.Instance;
            if (dm == null || fb == null || string.IsNullOrEmpty(landId) || landId == dm.ViewLand || _sliding) return;
            int from = 0, to = 0;
            var lands = fb.Lands;
            for (int i = 0; i < lands.Count; i++)
            {
                if (lands[i].id == dm.ViewLand) from = i;
                if (lands[i].id == landId) to = i;
            }
            var cam = Camera.main;
            if (cam == null || !isActiveAndEnabled) { dm.SetViewLand(landId); return; }
            StartCoroutine(SlideTo(landId, to >= from ? 1 : -1, cam));
        }

        const float SlideTime = 0.32f;

        /// <summary>拍舊的地 → 換地 → 等一格（新的家具、寵物擺好）拍新的地 → 兩張一起推過去。dir +1：新的地從右邊進來。</summary>
        IEnumerator SlideTo(string landId, int dir, Camera cam)
        {
            _sliding = true;
            _rtOld = Capture(cam, _rtOld);
            _shotOld.texture = _rtOld;
            _shotOld.rectTransform.anchoredPosition = Vector2.zero;
            _shotNew.gameObject.SetActive(false);
            _slide.gameObject.SetActive(true);

            DecorationManager.Instance?.SetViewLand(landId);
            yield return null; // 主角藏起來、陪伴寵物換好
            if (cam == null) cam = Camera.main;
            if (cam != null)
            {
                _rtNew = Capture(cam, _rtNew);
                _shotNew.texture = _rtNew;
                _shotNew.gameObject.SetActive(true);
            }

            float w = _root.rect.width;
            for (float t = 0f; t < SlideTime; t += Time.unscaledDeltaTime)
            {
                float e = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / SlideTime), 3f);
                _shotOld.rectTransform.anchoredPosition = new Vector2(-dir * w * e, 0f);
                _shotNew.rectTransform.anchoredPosition = new Vector2(dir * w * (1f - e), 0f);
                yield return null;
            }
            _slide.gameObject.SetActive(false);
            _sliding = false;
        }

        static RenderTexture Capture(Camera cam, RenderTexture rt)
        {
            int w = Mathf.Max(1, Screen.width), h = Mathf.Max(1, Screen.height);
            if (rt == null || rt.width != w || rt.height != h)
            {
                if (rt != null) rt.Release();
                rt = new RenderTexture(w, h, 24);
            }
            var old = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = old;
            return rt;
        }

        void OnDestroy()
        {
            if (_rtOld != null) _rtOld.Release();
            if (_rtNew != null) _rtNew.Release();
        }

        /// <summary>左右滑動換地：從營地空白處（不是按鈕、貼紙）開始，0.6 秒內水平滑超過 60（設計座標）。</summary>
        void PollSwipe(int index, int count)
        {
            bool down = Input.GetMouseButtonDown(0), up = Input.GetMouseButtonUp(0);
            float k = _root.rect.width > 0f ? Screen.width / _root.rect.width : 1f;
            if (down)
            {
                int pid = Input.touchCount > 0 ? Input.GetTouch(0).fingerId : -1;
                bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(pid);
                _pressPos = overUi ? (Vector2?)null : (Vector2)Input.mousePosition;
                _pressAt = Time.unscaledTime;
            }
            if (up && _pressPos.HasValue)
            {
                Vector2 d = ((Vector2)Input.mousePosition - _pressPos.Value) / Mathf.Max(0.01f, k);
                _pressPos = null;
                if (Time.unscaledTime - _pressAt > 0.6f) return;
                int dir = PetRosterRules.SwipeDir(d.x, d.y, 60f);
                if (dir != 0) Step(dir);
            }
        }

        void OnLandChanged()
        {
            RefreshCompanion();
            ApplyMainPetVisibility();
        }

        /// <summary>主角只在第 1 塊地：別塊地時把寵物（含蛋、穿搭）放到主相機不畫的層。</summary>
        void ApplyMainPetVisibility()
        {
            var pet = AIController.Instance;
            var cam = Camera.main;
            if (cam != null && (cam.cullingMask & (1 << HiddenLayer)) != 0) cam.cullingMask &= ~(1 << HiddenLayer);
            bool hide = !ViewingMainLand;
            if (pet == null) { _petHidden = false; _savedLayers.Clear(); return; }
            if (hide)
            {
                // 每格都檢查：蛋、穿搭這些子物件可能之後才建立
                foreach (var t in pet.GetComponentsInChildren<Transform>(true))
                {
                    if (t.gameObject.layer == HiddenLayer) continue;
                    _savedLayers[t] = t.gameObject.layer;
                    t.gameObject.layer = HiddenLayer;
                }
                _petHidden = true;
            }
            else if (_petHidden)
            {
                foreach (var kv in _savedLayers) if (kv.Key != null) kv.Key.gameObject.layer = kv.Value;
                _savedLayers.Clear();
                _petHidden = false;
            }
        }

        /// <summary>別塊地上的陪伴寵物（第 1 塊地不放：那是主角）。</summary>
        void RefreshCompanion()
        {
            var fb = FirebaseManager.Instance;
            var dm = DecorationManager.Instance;
            FirebaseManager.PetInfo pet = null;
            if (fb != null && dm != null && !dm.ViewingMainLand) pet = fb.PetOnLand(dm.ViewLand);
            if (pet == null || pet.IsEgg)
            {
                if (_companion != null) Destroy(_companion.gameObject);
                _companion = null;
                return;
            }
            if (_companion == null)
            {
                var go = new GameObject("CompanionPet");
                _companion = go.AddComponent<CompanionPet>();
            }
            _companion.Set(pet);
        }
    }

    /// <summary>
    /// 陪伴寵物（設計 5.18 ⓪：其他地上的寵物只是在自己那塊地上遊蕩，照家具愛好走去互動；不會餓、不會死、點了沒反應）。
    /// 長相照品種＋進化的型（PetBreedArt）；大小、圖層跟主角一樣。
    /// </summary>
    public class CompanionPet : MonoBehaviour
    {
        const float Speed = 0.9f;
        SpriteRenderer _sr;
        FirebaseManager.PetInfo _pet;
        Vector3? _target;
        float _waitUntil;
        string _visitItem;
        readonly System.Random _rnd = new System.Random();
        readonly Dictionary<string, float> _lastVisit = new Dictionary<string, float>();

        public void Set(FirebaseManager.PetInfo pet)
        {
            _pet = pet;
            if (_sr == null) _sr = gameObject.AddComponent<SpriteRenderer>();
            _sr.sprite = PetBreedArt.ForLook(pet.breed, pet.evolution?.type);
            var main = AIController.Instance;
            var mainSr = main != null ? main.GetComponent<SpriteRenderer>() : null;
            if (mainSr != null) _sr.sortingLayerID = mainSr.sortingLayerID;
            transform.localScale = main != null ? main.transform.lossyScale : Vector3.one;
            if (_target == null) transform.position = RandomSpot() ?? Vector3.zero;
        }

        Vector3? RandomSpot()
        {
            var grid = DecorationManager.Instance != null ? DecorationManager.Instance.Grid : null;
            if (grid == null || grid.cells == null || grid.cells.Count == 0) return null;
            var blocked = new HashSet<BlockPet.Decoration.Cell>(grid.blocked ?? new List<BlockPet.Decoration.Cell>());
            for (int tries = 0; tries < 12; tries++)
            {
                var c = grid.cells[_rnd.Next(grid.cells.Count)];
                if (!blocked.Contains(c)) return grid.CellCenterWorld(c);
            }
            return grid.CellCenterWorld(grid.cells[0]);
        }

        void Update()
        {
            if (_sr == null || _pet == null) return;
            _sr.sortingOrder = AIController.SortOrderForY(transform.position.y) + AIController.AboveFurniture;
            if (BlockPet.UI.TopBar.DecorModeSettings.IsDecorating) return; // 佈置時站著不動
            if (_target.HasValue)
            {
                var p = transform.position;
                var to = _target.Value;
                if (Mathf.Abs(to.x - p.x) > 0.01f) _sr.flipX = to.x < p.x;
                transform.position = Vector3.MoveTowards(p, to, Speed * Time.deltaTime);
                if ((transform.position - to).sqrMagnitude < 0.0004f)
                {
                    _target = null;
                    _waitUntil = Time.time + Random.Range(2.5f, 5.5f);
                    if (_visitItem != null) { PetHop.Play(gameObject, 1); _lastVisit[_visitItem] = Time.time; _visitItem = null; _waitUntil += 2f; }
                }
                return;
            }
            if (Time.time < _waitUntil) return;
            PickNext();
        }

        void PickNext()
        {
            var dm = DecorationManager.Instance;
            if (dm == null) return;
            var like = FurnitureLikeRules.PickVisit(PetFurnitureVisits.LikesFor(_pet), id => dm.CountOnCamp(id) > 0, _lastVisit, Time.time,
                                                    PetFurnitureVisits.Table, _rnd);
            if (like != null)
                foreach (var kv in dm.Spawned)
                {
                    var o = kv.Value;
                    if (o == null || !o.HasGrid || o.ItemId != like.item) continue;
                    var item = dm.Database.GetById(o.ItemId);
                    var spot = item != null && dm.Grid != null ? DecorationLayout.FootWorld(item, o.Anchor, dm.Grid) : o.transform.position;
                    _target = spot + new Vector3(0f, -0.3f, 0f);
                    _visitItem = like.item;
                    return;
                }
            _target = RandomSpot();
        }
    }
}
