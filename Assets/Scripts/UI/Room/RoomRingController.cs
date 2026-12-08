using System;
using System.Collections.Generic;
using BlockPet.Hand;
using BlockPet.UI.TopBar;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BlockPet.UI.Room
{
    /// <summary>
    /// 選擇寵物空間（設計稿「選擇寵物空間」E 角落轉盤，RoomsRing*.dc.html）：
    /// （設計文件 5.8；2026-10-31 改：轉盤加大、中心按鈕改搖桿、沒照片的格子放場景圖）
    /// - 右下四分之一環：每格一個空間（最近照片當底圖；沒有照片放營地場景圖＋小寵物），點格子或拖曳轉動，選中的格子轉到中間放大、金框。
    /// - 左上：選中空間的名稱＋幾天大、愛心、進化條與寵物；肚子餓（愛心 ≤ TopBarConfig.lowHeartsThreshold）顯示紅色提醒。
    /// - 寵物右邊：這個空間最新幾則聊天，像彈幕一樣由右往左飄過。
    /// - 轉盤中心的搖桿：繞圈轉動換寵物（每 45° 一隻），往左上方（轉盤）推到位再放開就進去；
    ///   轉到「＋ 新增」或空位時是「新增」，打開新增空間面板（建立新空間／邀請碼加入）。換寵物、進去時輕震動。
    /// - 輸入邀請碼後先在轉盤上預覽朋友的空間（藍色「邀請」），按「加入」才真的加入。
    /// 介面在執行時以 390×772 設計座標建立：上半（標題、資訊、寵物）貼齊安全區頂端，轉盤與按鈕貼齊畫面底部，依螢幕寬度等比縮放。
    /// 由「BlockPet/Build Room Ring」掛到 RoomPage，並關掉舊的 UI Toolkit 選房頁（RoomUIController）。
    /// </summary>
    public class RoomRingController : MonoBehaviour
    {
        const float DesignW = 390f;
        const float DesignH = 772f;
        static readonly Vector2 Center = new Vector2(390f, 772f);
        const float R1 = 196f, R2 = 410f, Mid = 225f, SegGap = 0.8f, WindowHalf = 45f;
        // 選中的格子放大：角度寬＝每格 × 1.51、半徑 190～436（往內外各凸出一截）
        const float BigR1 = R1 - 6f, BigR2 = R2 + 26f, BigScale = 0.755f;
        const int SlotCount = 11;
        // 設計稿 E-7 是 4 格以上每格 22.5°（窗內看到 4 格，兩端會切到一小條）；
        // 2026-11-26 使用者決定：窗內固定 3 格＝選中的＋左右各一個，每格 30°、不留兩端的縫。
        // 不到 3 格補「可以再養一隻」的空位。
        const int VisibleItems = 3;
        const float FullStep = 90f / VisibleItems;
        const int MinItems = 3;
        const float NameH = 64f;   // 38 號字行高 56.25：框至少要這麼高
        float Step = FullStep;
        float BigHalf => Step * BigScale;

        static readonly Color Ink = Hex(0x3A2E22);
        static readonly Color Cream = Hex(0xFFFCF4);
        static readonly Color Paper = Hex(0xFFF8EC);
        static readonly Color Yellow = Hex(0xF6C945);
        static readonly Color YellowEdge = Hex(0xD9A92C);
        static readonly Color Orange = Hex(0xF2B33D);
        static readonly Color Coral = Hex(0xE86B4F);
        static readonly Color CoralEdge = Hex(0xB44A33);
        static readonly Color Blue = Hex(0x6F8FE0);
        static readonly Color BlueEdge = Hex(0x4F6FC4);
        static readonly Color Grass = Hex(0x8FA868);
        static readonly Color Beige = Hex(0xF2E9D8);
        static readonly Color Line = Hex(0xE2D6C0);
        static readonly Color Muted = Hex(0x6B5D4E);
        static readonly Color EggTile = Hex(0xFCE7A6);
        /// <summary>下次打開轉盤時要顯示的訊息（例如被移出空間，2026-12-08）。</summary>
        public static string PendingToast;

        static readonly Color PlainCamp = Hex(0xFFF8EC); // 還是蛋的營地底色（和首頁一樣）
        static readonly Color HungryText = Hex(0xFFB4A2);
        static readonly Color ReadyText = Hex(0xFFD45C);
        // 沒選中的格子蓋一層 rgba(30,40,20,.28)；用乘色近似
        static readonly Color Dim = new Color(0.75f, 0.76f, 0.74f, 1f);

        [Header("Style")]
        [Tooltip("字型與標籤陰影材質沿用手牌（BlockPet/Build Room Ring 會自動接上）")]
        [SerializeField] HandSkin skin;
        [Tooltip("愛心圖、進化條顏色沿用頂部狀態欄")]
        [SerializeField] TopBarConfig config;
        [Tooltip("背景：營地圖，執行時縮小模糊")]
        [SerializeField] Texture background;
        [SerializeField] Sprite[] petSprites;
        [SerializeField] int sortingOrder = 30;

        [Header("Data")]
        [Tooltip("新建立空間的預設名字（設計稿 E-4：新蛋）")]
        [SerializeField] string newRoomName = "新蛋";
        [SerializeField] int inviteCodeLength = 6;

        [Header("Links")]
        [SerializeField] PageManager pageManager;

        enum Kind { Room, Add, Nest, Join }

        class Item
        {
            public Kind kind;
            public string roomId;
            public string name;       // 寵物名字（沒取名時用空間名稱）
            public string place;      // 空間名稱
            public int petIndex;
            public bool egg;             // 新空間的蛋還沒開（2026-11-15）
            public string look;          // 主角的進化型（evolved／extreme／rainbow；null＝還沒進化）：牧羊犬顏色跟著換（2026-12-08）
            public string scene;         // 第 1 塊地的底圖（沒照片的格子用；2026-12-08）
            public long bornAt;          // 主角孵化時間（伺服器毫秒）；0＝用營地建立時間
            public float hearts = -1f;   // < 0：不知道
            public float[] energy;       // 進化條各類別色段（0～100）；null：不顯示（新增、空位）
            public string createdAt;     // 空間建立時間（算「幾天大」）
            public Texture2D photo;
            public bool Hungry => kind == Kind.Room && hearts >= 0f && hearts <= LowHearts;
            public static float LowHearts = 1f;
        }

        class Slot
        {
            public RingSectorGraphic sector;
            public RectTransform label;
            public CanvasGroup labelGroup;
            public Image tagBg;
            public TMP_Text tag;
            public RectTransform badge;
            public Image badgeBg;
            public Image badgeEdge;
            public TMP_Text badgeText;
            public Image pet;          // 沒照片的空間：格子中間的小寵物
            public RectTransform plus; // 「＋ 新增」和空位：白色虛線圓＋
            public int k = int.MinValue;
            public float rot = float.NaN;
            public bool selected;
        }

        // 版面
        Canvas _canvas;
        RectTransform _root;
        RectTransform _top;
        RectTransform _bottom;
        RawImage _bg;
        RenderTexture _blurred;
        float _lastWidth = -1f;
        Rect _lastSafe;

        // 轉盤
        readonly Slot[] _slots = new Slot[SlotCount];
        RingSectorGraphic _hit;
        RingSectorGraphic _big;
        RectTransform _bigLabel;
        TMP_Text _bigLabelText;

        // 左側資訊
        RectTransform _info;
        CanvasGroup _infoGroup;
        TMP_Text _place;
        RectTransform _infoBadge;
        Image _infoBadgeBg, _infoBadgeEdge;
        TMP_Text _infoBadgeText;
        TMP_Text _name;
        RectTransform _ageChip;
        TMP_Text _ageText;
        RectTransform _heartsRow;
        readonly Image[] _hearts = new Image[5];
        RectTransform _evoRow;
        RectTransform _evoFill;
        readonly List<Image> _evoSegs = new List<Image>();
        TMP_Text _evoText;
        TMP_Text _newText;
        float _infoTime;

        // 寵物
        RectTransform _pet;
        Image _petImage;

        // 留言彈幕
        class DanPill
        {
            public RectTransform rt;
            public float width, lane, duration, delay;
        }
        RectTransform _dan;
        readonly List<DanPill> _danPills = new List<DanPill>();
        readonly Dictionary<string, List<ChatMessage>> _chatCache = new Dictionary<string, List<ChatMessage>>();
        string _danRoomId;
        const float DanW = 190f, DanH = 188f;
        static readonly float[] DanLanes = { 0f, 40f, 80f, 120f, 160f };
        static readonly Color[] DanColors = { Hex(0xE88AA8), Hex(0x6F8FE0), Hex(0x6FA45F), Hex(0xD78AD0), Hex(0xF29A3A) };

        TMP_Text _hint;
        AvatarPhoto _meAvatar;
        string _toast;
        float _toastUntil;

        // 大圓鈕
        // 搖桿（5.8 ⑥）
        RectTransform _joyKnob, _joyNotch, _joyArrow;
        Image _joyArrowL, _joyArrowR, _joyGlow;
        TMP_Text _joyText;
        Vector2 _joyPos;            // 搖桿頭離中心的位移（設計座標，y 向下）
        bool _joyActive, _joyReady;
        float? _joyRefAngle;
        RectTransform _enterLayer;
        CanvasGroup _enterGroup;
        TMP_Text _enterText;
        bool _entering;
        const float JoyMax = 26f, JoyTurnRadius = 14f, JoyTurnStep = 45f, JoyPushRadius = 22f;

        // 新增空間面板
        RectTransform _sheetLayer;
        CanvasGroup _sheetGroup;
        RectTransform _sheet;
        TMP_InputField _codeInput;
        TMP_Text _joinHint;
        bool _sheetOpen;
        float _sheetT;

        // 狀態
        readonly List<Item> _items = new List<Item>();
        readonly Dictionary<string, Texture2D> _photos = new Dictionary<string, Texture2D>();
        Item _joinPreview;
        int _sel;
        int _shownSel = int.MinValue;
        float _rot;
        bool _dragging;
        bool _dragMoved;
        float _dragLastAngle;
        string _pendingSelectId;
        bool _busy;
        Firebase.Database.DatabaseReference _userRoomsRef;

        // ─── Lifecycle ─────────────────────────────────────────────────

        void Awake()
        {
            if (pageManager == null) pageManager = FindObjectOfType<PageManager>(true);
            if (config != null) Item.LowHearts = config.lowHeartsThreshold;
            Build();
        }

        void OnEnable()
        {
            if (_canvas != null) _canvas.gameObject.SetActive(true);
            MakeBlurredBackground();
            FirebaseManager.OnRoomChanged += Reload;
            FirebaseManager.OnRoomMetaChanged += Reload;
            FirebaseManager.OnLoginSuccess += OnLogin;
            StartRoomsListener();
            CloseSheet(instant: true);
            ResetJoystick();
            _profiles.Clear(); // 每次打開重讀營地卡（別人可能進化、換了主角或底圖）
            Reload();
            if (!string.IsNullOrEmpty(PendingToast)) { Toast(PendingToast, 4f); PendingToast = null; }
        }

        void OnDisable()
        {
            FirebaseManager.OnRoomChanged -= Reload;
            FirebaseManager.OnRoomMetaChanged -= Reload;
            FirebaseManager.OnLoginSuccess -= OnLogin;
            StopRoomsListener();
            if (_canvas != null) _canvas.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            StopRoomsListener();
            foreach (var t in _photos.Values) if (t != null) Destroy(t);
            _photos.Clear();
            if (_blurred != null) { _blurred.Release(); Destroy(_blurred); }
            if (_canvas != null) Destroy(_canvas.gameObject);
        }

        void OnLogin(bool ok)
        {
            if (!ok) return;
            StartRoomsListener();
            Reload();
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            Relayout();

            if (!_dragging)
            {
                float target = -_sel * Step;
                _rot = Mathf.Abs(_rot - target) < 0.01f ? target : Mathf.Lerp(_rot, target, 1f - Mathf.Exp(-dt * 11f));
            }
            LayoutRing();

            if (_sel != _shownSel) ShowSelected();

            // 資訊淡入（eIn 0.3s：往上 8px）
            _infoTime += dt;
            float k = Mathf.Clamp01(_infoTime / 0.3f);
            k = 1f - (1f - k) * (1f - k);
            _infoGroup.alpha = k;
            _info.anchoredPosition = new Vector2(18f, -22f - 8f * (1f - k));

            AnimatePet();
            AnimateJoystick(dt);
            AnimateDan();
            AnimateSheet(dt);

            if (_toast != null && Time.unscaledTime > _toastUntil) { _toast = null; UpdateHint(); }
        }

        // ─── 資料 ──────────────────────────────────────────────────────

        void StartRoomsListener()
        {
            if (_userRoomsRef != null) return;
            var fb = FirebaseManager.Instance;
            if (fb == null) return;
            _userRoomsRef = fb.GetUserRoomsRef();
            if (_userRoomsRef != null) _userRoomsRef.ValueChanged += OnRoomsChanged;
        }

        void StopRoomsListener()
        {
            if (_userRoomsRef != null) _userRoomsRef.ValueChanged -= OnRoomsChanged;
            _userRoomsRef = null;
        }

        void OnRoomsChanged(object sender, Firebase.Database.ValueChangedEventArgs args)
        {
            if (args?.DatabaseError != null) return;
            Reload();
        }

        void Reload()
        {
            _meAvatar?.SetUser(FirebaseManager.Instance != null ? FirebaseManager.Instance.GetUserId() : null);
            _chatCache.Clear();
            _danRoomId = null;
            var fb = FirebaseManager.Instance;
            if (fb == null) { ApplyRooms(new List<FirebaseManager.RoomSummary>()); return; }
            fb.GetMyRoomSummaries(list =>
            {
                if (this == null) return;
                list ??= new List<FirebaseManager.RoomSummary>();
                string current = fb.RoomId;
                if (!string.IsNullOrEmpty(current) && !list.Exists(r => r.roomId == current))
                    list.Insert(0, new FirebaseManager.RoomSummary { roomId = current, name = current });
                ApplyRooms(list);
            });
        }

        // 別的營地的營地卡（主角進化型、底圖）：每次打開轉盤重讀一次
        readonly Dictionary<string, BlockPet.Travel.CampProfile> _profiles = new Dictionary<string, BlockPet.Travel.CampProfile>();
        readonly HashSet<string> _profilesLoading = new HashSet<string>();
        readonly Dictionary<string, Texture> _sceneTex = new Dictionary<string, Texture>();

        void ApplyRooms(List<FirebaseManager.RoomSummary> rooms)
        {
            var fb = FirebaseManager.Instance;
            string current = fb != null ? fb.RoomId : "";
            // 重新整理後停在原本選的格子（新增／空位用種類找回）；第一次載入選目前的空間
            string keepId = current;
            Kind keepKind = Kind.Room;
            if (_pendingSelectId != null) keepId = _pendingSelectId;
            else if (_items.Count > 0)
            {
                var was = ItemAt(_sel);
                keepId = was.roomId;
                keepKind = was.kind;
            }
            _pendingSelectId = null;

            var health = FindObjectOfType<PetHealthManager>(true);

            var used = new HashSet<string>();
            _items.Clear();
            foreach (var r in rooms)
            {
                if (r == null || string.IsNullOrEmpty(r.roomId)) continue;
                bool isCurrent = r.roomId == current;
                // 目前空間用即時的名字（空間資訊剛改名也會馬上更新）
                string room = isCurrent && fb?.CurrentRoomName != null ? fb.CurrentRoomName : r.name;
                string pet = isCurrent && fb?.CurrentPetName != null ? fb.CurrentPetName : r.petName;
                float hearts = isCurrent && health != null ? health.Hearts : HeartsNow(r);
                var item = new Item
                {
                    kind = Kind.Room,
                    roomId = r.roomId,
                    // 寵物名字（空間資訊可改）；沒有就沿用空間名稱
                    name = !string.IsNullOrEmpty(pet) ? pet : (string.IsNullOrEmpty(room) ? r.roomId : room),
                    place = string.IsNullOrEmpty(room) ? r.roomId : room,
                    petIndex = isCurrent && fb != null && fb.HasRoomPetState ? fb.CurrentBreed : r.petIndex,
                    egg = isCurrent && fb != null && fb.HasRoomPetState ? fb.IsEgg : BlockPet.Feed.EggRules.IsEgg(r.egg),
                    bornAt = r.bornAt,
                    hearts = hearts,
                    energy = EnergyOf(r, isCurrent),
                    photo = PhotoFor(r.roomId),
                    createdAt = r.createdAt,
                };
                FillLook(item, isCurrent);
                used.Add(r.roomId);
                _items.Add(item);
            }
            // 預覽中的邀請空間：已經是自己的空間就不用再預覽
            if (_joinPreview != null && !used.Contains(_joinPreview.roomId)) _items.Add(_joinPreview);
            else _joinPreview = null;
            _items.Add(new Item { kind = Kind.Add, name = "＋ 新增" });
            while (_items.Count < MinItems) _items.Add(new Item { kind = Kind.Nest, name = "可以再養一隻", place = "空位" });
            ApplyStep();

            // 釋放已經不在轉盤上的照片
            var drop = new List<string>();
            foreach (var kv in _photos) if (!used.Contains(kv.Key)) drop.Add(kv.Key);
            foreach (var id in drop) { if (_photos[id] != null) Destroy(_photos[id]); _photos.Remove(id); }

            int idx = keepId != null ? _items.FindIndex(i => i.roomId == keepId) : -1;
            if (idx < 0) idx = _items.FindIndex(i => i.kind == keepKind && i.kind != Kind.Room);
            if (idx < 0) idx = 0;
            SelectIndex(idx, snap: _shownSel == int.MinValue);
            _shownSel = int.MinValue; // 資料變了，重畫資訊與轉盤
            foreach (var s in _slots) s.k = int.MinValue;
        }

        /// <summary>
        /// 主角的樣子和底圖：目前營地用即時資料；別的營地讀營地卡（CampProfiles，有人進過那個營地才會更新），
        /// 營地卡是別的品種（主角剛換）或舊版就不套進化型，底圖用品種預設。
        /// </summary>
        void FillLook(Item item, bool isCurrent)
        {
            var fb = FirebaseManager.Instance;
            if (isCurrent && fb != null && fb.HasRoomPetState)
            {
                var dm = BlockPet.Decoration.DecorationManager.Instance;
                item.look = fb.CurrentEvolution != null ? fb.CurrentEvolution.type : null;
                item.scene = dm != null ? dm.MainSceneId : BlockPet.Feed.PetBreeds.DefaultScene(item.petIndex);
                return;
            }
            item.scene = BlockPet.Feed.PetBreeds.DefaultScene(item.petIndex);
            if (_profiles.TryGetValue(item.roomId, out var p))
            {
                if (p != null && p.v >= 2)
                {
                    if (p.petIndex == item.petIndex && !string.IsNullOrEmpty(p.look)) item.look = p.look;
                    if (!string.IsNullOrEmpty(p.scene)) item.scene = p.scene;
                }
                return;
            }
            if (fb == null || !_profilesLoading.Add(item.roomId)) return;
            string id = item.roomId;
            fb.LoadCampProfile(id, got =>
            {
                if (this == null) return;
                _profilesLoading.Remove(id);
                _profiles[id] = got;
                foreach (var it in _items) if (it.kind == Kind.Room && it.roomId == id) FillLook(it, false);
                _shownSel = int.MinValue; // 重畫資訊與轉盤
                foreach (var sl in _slots) sl.k = int.MinValue;
            });
        }

        /// <summary>其他空間的愛心：與 FirebaseManager.GetRoomHeartsNow 相同算法（伺服器時間、每 5 小時掉半顆）；舊資料還沒搬移的當 5 顆。</summary>
        static float HeartsNow(FirebaseManager.RoomSummary r)
        {
            if (r.heartsAt <= 0) return BlockPet.Feed.PetHearts.Max;
            long now = FirebaseManager.Instance != null ? FirebaseManager.Instance.ServerNowMs : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            return BlockPet.Feed.PetHearts.At(r.hearts, r.heartsAt, now);
        }

        Texture2D PhotoFor(string roomId)
        {
            if (_photos.TryGetValue(roomId, out var tex)) return tex;
            tex = SaveManager.Instance != null ? SaveManager.Instance.GetLatestPhotoTextureForRoom(roomId) : null;
            _photos[roomId] = tex;
            return tex;
        }

        Item ItemAt(int k) => _items.Count == 0 ? new Item { kind = Kind.Add } : _items[Mod(k, _items.Count)];

        static int Mod(int k, int n) => ((k % n) + n) % n;

        /// <summary>選第 index 個項目；轉最近的那一圈，不會整圈繞回去。</summary>
        void SelectIndex(int index, bool snap)
        {
            int n = Mathf.Max(1, _items.Count);
            int k = _sel + Mod(index - _sel, n);
            if (k - _sel > n / 2) k -= n;
            _sel = k;
            if (snap) _rot = -_sel * Step;
        }

        // ─── 轉盤 ──────────────────────────────────────────────────────

        readonly List<(RingSectorGraphic g, float da)> _bigShadows = new List<(RingSectorGraphic, float)>();
        RingSectorGraphic _bigStroke;

        /// <summary>依項目數決定每格角度（E-7），角度變了就重畫中間金框、轉盤停回選中的格子。</summary>
        void ApplyStep()
        {
            int n = Mathf.Max(1, _items.Count);
            float step = 90f / Mathf.Min(n, VisibleItems);
            if (Mathf.Approximately(step, Step)) return;
            Step = step;
            _rot = -_sel * Step;
            foreach (var (g, da) in _bigShadows) g.Set(Mid - BigHalf - da, Mid + BigHalf + da, 0f);
            _big?.Set(Mid - BigHalf, Mid + BigHalf, 0f);
            _bigStroke?.Set(Mid - BigHalf, Mid + BigHalf, 0f);
            foreach (var sl in _slots) sl.k = int.MinValue;
        }

        void LayoutRing()
        {
            int centerK = Mathf.RoundToInt(-_rot / Step);
            float clipMin = Mid - WindowHalf, clipMax = Mid + WindowHalf;
            for (int j = 0; j < SlotCount; j++)
            {
                var s = _slots[j];
                int k = centerK + j - SlotCount / 2;
                var item = ItemAt(k);
                bool selected = k == _sel;
                bool changed = k != s.k || selected != s.selected;
                if (changed)
                {
                    s.k = k;
                    s.selected = selected;
                    s.sector.SetTexture(TextureFor(item));
                    s.sector.color = SectorColor(item, selected);
                    SetSlotLabel(s, item, selected);
                }
                if (changed || !Mathf.Approximately(s.rot, _rot))
                {
                    s.rot = _rot;
                    float a = Mid + k * Step;
                    s.sector.clipMin = clipMin;
                    s.sector.clipMax = clipMax;
                    s.sector.Set(a - Step / 2f + SegGap, a + Step / 2f - SegGap, _rot);

                    float at = a + _rot;
                    var p = Pt((R1 + R2) / 2f, at);
                    s.label.anchoredPosition = new Vector2(p.x, -p.y);
                    float edge = Mathf.Clamp01((WindowHalf - Mathf.Abs(at - Mid) - 2f) / 6f);
                    s.labelGroup.alpha = selected ? 0f : edge;
                }
            }
            _hit.clipMin = clipMin;
            _hit.clipMax = clipMax;
        }

        static Color SectorColor(Item item, bool selected)
        {
            Color c;
            if (item.kind == Kind.Room || item.kind == Kind.Join)
                c = item.photo == null && item.egg ? PlainCamp // 還是蛋、沒照片：素色底
                  : item.Hungry ? new Color(0.82f, 0.8f, 0.78f, 1f) : Color.white; // 照片或場景圖
            else if (item.kind == Kind.Add) c = new Color(1f, 0.973f, 0.925f, 0.35f);
            else if (item.kind == Kind.Nest) c = new Color(1f, 0.973f, 0.925f, 0.2f);
            else c = Grass;
            if (!selected) c = new Color(c.r * Dim.r, c.g * Dim.g, c.b * Dim.b, c.a);
            return c;
        }

        void SetSlotLabel(Slot s, Item item, bool selected)
        {
            bool add = item.kind == Kind.Add || item.kind == Kind.Nest;
            s.tag.text = item.name ?? "";
            s.tag.color = add ? Ink : Paper;
            s.tagBg.color = add ? new Color(1f, 0.973f, 0.925f, 0.92f) : Ink;
            string badge = BadgeOf(item, out var bg, out var fg, out var edge);
            bool hasBadge = !string.IsNullOrEmpty(badge) && !selected;
            // 沒照片的空間：小寵物 50 × 43；新增／空位：虛線圓 44（設計稿 10-31）
            bool showPet = !selected && item.photo == null && (item.kind == Kind.Room || item.kind == Kind.Join);
            bool showPlus = !selected && add;
            if (showPet) s.pet.sprite = PetSprite(item);
            s.pet.gameObject.SetActive(showPet && s.pet.sprite != null);
            s.plus.gameObject.SetActive(showPlus);
            float iconH = s.pet.gameObject.activeSelf ? 43f : (showPlus ? 44f : 0f);

            // 圖示＋名字＋徽章整組以格子中心置中（gap 3）
            float total = (iconH > 0f ? iconH + 3f : 0f) + 20f + (hasBadge ? 3f + 16f : 0f);
            float top = -total / 2f;
            if (s.pet.gameObject.activeSelf) SetSize(s.pet.rectTransform, 50f, 43f, -25f, top);
            if (showPlus) SetSize(s.plus, 44f, 44f, -22f, top);
            if (iconH > 0f) top += iconH + 3f;
            float w = s.tag.GetPreferredValues(s.tag.text).x + 18f;
            SetSize(s.tagBg.rectTransform, w, 20f, -w / 2f, top);

            s.badge.gameObject.SetActive(hasBadge);
            if (hasBadge)
            {
                s.badgeText.text = badge;
                s.badgeText.color = fg;
                s.badgeBg.color = bg;
                s.badgeEdge.color = edge;
                float bw = s.badgeText.GetPreferredValues(badge).x + 12f;
                SetSize(s.badge, bw, 16f, -bw / 2f, top + 23f);
            }
        }

        static string BadgeOf(Item item, out Color bg, out Color fg, out Color edge)
        {
            bg = Coral; fg = Color.white; edge = CoralEdge;
            if (item.kind == Kind.Join) { bg = Blue; edge = BlueEdge; return "邀請"; }
            if (item.Hungry) return "肚子餓";
            return null;
        }

        // ─── 選中的空間 ────────────────────────────────────────────────

        void ShowSelected()
        {
            _shownSel = _sel;
            var item = ItemAt(_sel);
            bool isNew = item.kind == Kind.Add || item.kind == Kind.Nest;
            bool isJoin = item.kind == Kind.Join;

            // 中間的大格子
            _big.SetTexture(isNew ? null : TextureFor(item));
            _big.color = isNew ? new Color(1f, 0.973f, 0.925f, 0.85f)
                : item.photo == null && item.egg ? PlainCamp
                : (item.Hungry ? new Color(0.82f, 0.8f, 0.78f) : Color.white);
            _bigLabelText.text = isNew ? "＋ 新增" : item.name;
            float lw = _bigLabelText.GetPreferredValues(_bigLabelText.text).x + 22f;
            SetSize((RectTransform)_bigLabelText.transform.parent, lw, 22f, -lw / 2f, -11f);

            // 左側資訊
            _place.text = isNew ? (item.kind == Kind.Nest ? "空位" : "新的空間") : (item.place ?? "");
            float pw = _place.GetPreferredValues(_place.text).x;
            SetSize(_place.rectTransform, pw + 4f, 18f, 0f, 0f);
            string badge = BadgeOf(item, out var bg, out var fg, out var edge);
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
            string age = isNew ? null : item.egg ? "還沒孵化" : AgeText(item.bornAt, item.createdAt); // 新蛋（5.8）
            _ageChip.gameObject.SetActive(age != null);
            if (age != null)
            {
                _ageText.text = age;
                float nw = Mathf.Min(_name.GetPreferredValues(_name.text).x, 200f);
                float aw = _ageText.GetPreferredValues(age).x + 15f;
                // 名字框不縮窄（字型還沒產生字形時量到的寬度可能是 0，縮窄會被省略號吃掉）
                _name.rectTransform.sizeDelta = new Vector2(200f, NameH);
                // 名字右邊、對齊基線（設計稿 translateY(-4)）
                SetSize(_ageChip, aw, 22f, nw + 8f, 24f + 12f);
            }
            else _name.rectTransform.sizeDelta = new Vector2(290f, NameH);
            ShowComments(isNew ? null : item.roomId);

            _heartsRow.gameObject.SetActive(!isNew);
            if (!isNew) SetHearts(item.hearts < 0f ? (config != null ? config.maxHearts : 5) : item.hearts);
            _evoRow.gameObject.SetActive(!isNew && item.energy != null);
            if (!isNew && item.energy != null) SetEvo(item.energy);
            _newText.gameObject.SetActive(isNew);
            _newText.text = item.kind == Kind.Nest ? "還可以再養一隻：孵一顆蛋，或加入朋友的空間" : "孵一顆新蛋，或用邀請碼加入朋友的空間";
            _infoTime = 0f;

            // 寵物：新增／空位顯示淡淡的剪影；肚子餓變灰、不跳
            _petImage.sprite = PetSprite(item);
            _petImage.enabled = _petImage.sprite != null;
            _petImage.color = isNew ? new Color(1f, 1f, 1f, 0.35f) : (item.Hungry ? new Color(0.78f, 0.78f, 0.76f) : Color.white);

            _joyText.text = isNew ? "新增" : (isJoin ? "加入" : "進去");
            UpdateHint();
        }

        /// <summary>格子底圖：空間的最新照片；沒有照片時用營地場景圖（5.8 ⑤，10-31）。新增／空位沒有底圖。</summary>
        Texture TextureFor(Item item)
        {
            if (item.kind != Kind.Room && item.kind != Kind.Join) return null;
            if (item.photo != null) return item.photo;
            if (item.egg) return null; // 還是蛋：營地是素色底（2026-11-15），格子也用素色
            return SceneTexture(item.scene);
        }

        /// <summary>底圖代碼 → 底圖（CampGrid 的背景）；找不到或在圖集裡（不是整張）就用預設的森林。</summary>
        Texture SceneTexture(string scene)
        {
            if (string.IsNullOrEmpty(scene)) return background;
            if (_sceneTex.TryGetValue(scene, out var tex)) return tex != null ? tex : background;
            var grid = BlockPet.Decoration.CampGrid.Load(scene);
            var sp = grid != null ? grid.background : null;
            tex = sp != null && sp.texture != null && Mathf.Approximately(sp.rect.width, sp.texture.width)
                  && Mathf.Approximately(sp.rect.height, sp.texture.height) ? sp.texture : null;
            _sceneTex[scene] = tex;
            return tex != null ? tex : background;
        }

        /// <summary>轉盤上的寵物：還是蛋的空間顯示蛋（5.8 E-4）。</summary>
        Sprite PetSprite(Item item) => item.egg && BlockPet.UI.PetBreedArt.Egg() != null ? BlockPet.UI.PetBreedArt.Egg() : PetSprite(item.petIndex, item.look);

        Sprite PetSprite(int index, string look = null)
        {
            var breed = BlockPet.UI.PetBreedArt.ForLook(index, look); // 品種圖（2026-11-15）＋進化型的顏色（2026-12-08）
            if (breed != null) return breed;
            if (petSprites == null || petSprites.Length == 0) return null;
            return petSprites[Mathf.Abs(index) % petSprites.Length];
        }

        void SetHearts(float value)
        {
            float v = Mathf.Round(value * 2f) / 2f;
            for (int i = 0; i < _hearts.Length; i++)
            {
                float fill = Mathf.Clamp01(v - i);
                var img = _hearts[i];
                if (config != null && config.heartFull != null)
                {
                    img.sprite = fill >= 1f ? config.heartFull : (fill >= 0.5f ? config.heartHalf : config.heartEmpty);
                    img.color = Color.white;
                }
                else img.color = fill >= 0.5f ? Hex(0xF06B5B) : new Color(1f, 0.973f, 0.925f, 0.55f);
            }
        }

        /// <summary>進化條：依照片類別分色（與首頁狀態欄同色），加起來就是進度。</summary>
        void SetEvo(float[] energy)
        {
            const float barW = 150f;
            float total = 0f;
            foreach (var e in energy) total += e;
            total = Mathf.Clamp(total, 0f, 100f);
            _evoFill.sizeDelta = new Vector2(barW * total / 100f, 8f);
            while (_evoSegs.Count < energy.Length)
            {
                var seg = Place(_evoFill, "Seg", 0, 0, 0, 8).gameObject.AddComponent<Image>();
                seg.raycastTarget = false;
                _evoSegs.Add(seg);
            }
            float x = 0f;
            for (int i = 0; i < _evoSegs.Count; i++)
            {
                float w = i < energy.Length ? barW * Mathf.Clamp01(energy[i] / 100f) : 0f;
                var rt = _evoSegs[i].rectTransform;
                rt.anchoredPosition = new Vector2(x, 0f);
                rt.sizeDelta = new Vector2(w, 8f);
                _evoSegs[i].color = config != null && i < config.segments.Count ? config.segments[i].color : Hex(0xF29A3A);
                x += w;
            }
            bool ready = total >= 100f;
            _evoText.text = ready ? "可進化！" : "進化 " + Mathf.FloorToInt(total) + "%";
            _evoText.color = ready ? ReadyText : Color.white;
        }

        /// <summary>空間的進化能量：目前空間用記憶體裡的相簿，其他空間讀那個空間的存檔（save_{id}.json）。</summary>
        float[] EnergyOf(FirebaseManager.RoomSummary r, bool isCurrent)
        {
            var cats = new List<string>();
            if (config != null) foreach (var seg in config.segments) cats.Add(seg.category);
            if (cats.Count == 0) cats.AddRange(BlockPet.Feed.PetPreferences.Categories);
            var pets = PetCollectionManager.Instance;
            if (isCurrent && pets != null) return pets.EnergyByCategory(cats);
            var photos = SaveManager.Instance != null ? SaveManager.Instance.GetPhotosForRoom(r.roomId) : null;
            return PetCollectionManager.EnergyForPet(photos, r.petId, r.startingPhotoCount, cats); // 只算主角的照片（和首頁一樣）
        }

        void UpdateHint()
        {
            // 整頁不放操作提示（10-31）；只在有錯誤或結果訊息時短暫顯示
            _hint.text = _toast ?? "";
        }

        void Toast(string message, float seconds = 3f)
        {
            _toast = message;
            _toastUntil = Time.unscaledTime + seconds;
            UpdateHint();
        }

        void AnimatePet()
        {
            var item = ItemAt(_sel);
            bool bob = item.kind == Kind.Room && !item.Hungry || item.kind == Kind.Join;
            float y = bob ? -8f * (0.5f - 0.5f * Mathf.Cos(Time.unscaledTime / 2.4f * Mathf.PI * 2f)) : 0f;
            _pet.anchoredPosition = new Vector2(6f, -y);
        }

        /// <summary>「42 天大」；建立當天是「第 1 天」；沒有建立時間就不顯示。</summary>
        /// <summary>主角幾天大：有孵化時間用孵化時間（換過主角、蛋籃孵的），舊寵物用營地建立時間。</summary>
        static string AgeText(long bornAt, string createdAt)
        {
            DateTime created;
            if (bornAt > 0) created = DateTimeOffset.FromUnixTimeMilliseconds(bornAt).UtcDateTime;
            else if (string.IsNullOrEmpty(createdAt) || !DateTime.TryParse(createdAt, out created)) return null;
            int days = (int)(DateTime.Now - created.ToLocalTime()).TotalDays;
            if (days < 0) days = 0;
            return days == 0 ? "第 1 天" : days + " 天大";
        }

        // ─── 留言彈幕 ──────────────────────────────────────────────────

        void BuildDan()
        {
            // 寵物右邊 190×188，左邊 28px 淡出；最多 5 條軌道
            _dan = Place(_top, "Comments", 200, 150, DanW, DanH);
            var mask = _dan.gameObject.AddComponent<RectMask2D>();
            mask.softness = new Vector2Int(28, 0);
        }

        void ShowComments(string roomId)
        {
            if (roomId == _danRoomId) return;
            _danRoomId = roomId;
            ClearDan();
            if (string.IsNullOrEmpty(roomId)) return;

            if (_chatCache.TryGetValue(roomId, out var cached)) { BuildDanPills(cached); return; }
            var fb = FirebaseManager.Instance;
            if (fb == null) return;
            fb.GetRecentChat(roomId, 5, list =>
            {
                if (this == null) return;
                if (list == null)
                {
                    // 還沒登入或查詢失敗：不快取，下次轉回這格（或登入後 Reload）再查
                    if (_danRoomId == roomId) _danRoomId = null;
                    return;
                }
                _chatCache[roomId] = list;
                if (_danRoomId == roomId) BuildDanPills(list);
            });
        }

        void ClearDan()
        {
            foreach (var p in _danPills) if (p.rt != null) Destroy(p.rt.gameObject);
            _danPills.Clear();
        }

        void BuildDanPills(List<ChatMessage> messages)
        {
            ClearDan();
            if (messages == null || messages.Count == 0) return;
            string me = FirebaseManager.Instance != null ? FirebaseManager.Instance.GetUserId() : null;
            int n = messages.Count;
            for (int i = 0; i < n; i++)
            {
                var m = messages[i];
                bool mine = !string.IsNullOrEmpty(me) && m.senderId == me;
                string who = !string.IsNullOrEmpty(m.displayName) ? m.displayName : m.userName;
                string ini = mine ? "我" : (string.IsNullOrEmpty(who) ? "?" : who.Substring(0, 1));
                Color bg = mine ? Orange : DanColors[Mathf.Abs((who ?? "").GetHashCode()) % DanColors.Length];
                string text = m.message.Replace("\n", " ").Replace("\r", "");
                if (text.Length > 14) text = text.Substring(0, 14) + "…";

                var rt = Place(_dan, "Pill", DanW, 0, 60, 30);
                UIShapes.AddShadow(rt, new Color(30f / 255f, 40f / 255f, 20f / 255f, 0.2f), 15, 8, 3);
                UIShapes.AddRounded(Place(rt, "Fill", 0, 0, 0, 0).gameObject, new Color(1f, 0.988f, 0.957f, 0.88f), 15).raycastTarget = false;
                StretchIn((RectTransform)rt.GetChild(1));
                var av = Place(rt, "Avatar", 3, 3, 24, 24);
                UIShapes.AddRounded(av.gameObject, bg, 12).raycastTarget = false;
                var iniText = Label(rt, 3, 3, 24, 24, ini, 11, Color.white, TextAlignmentOptions.Center);
                iniText.enableWordWrapping = false;
                AvatarPhoto.Attach(av, m.senderId);
                var t = Label(rt, 33, 0, 200, 30, text, 12, Ink, TextAlignmentOptions.Left);
                t.enableWordWrapping = false;
                float w = 33f + t.GetPreferredValues(text).x + 11f;
                rt.sizeDelta = new Vector2(w, 30f);

                // 設計稿：每則 9／10.5／12 秒飄過，錯開起點，軌道 0～160
                float dur = 9f + (i % 3) * 1.5f;
                _danPills.Add(new DanPill
                {
                    rt = rt, width = w, lane = DanLanes[i % DanLanes.Length], duration = dur,
                    delay = -(i * dur / Mathf.Max(n, 1)) - (i % 2) * 1.3f,
                });
            }
            AnimateDan();
        }

        void AnimateDan()
        {
            float now = Time.unscaledTime;
            foreach (var p in _danPills)
            {
                float f = Mathf.Repeat((now - p.delay) / p.duration, 1f);
                float x = DanW - (DanW + p.width) * f;
                p.rt.anchoredPosition = new Vector2(x, -p.lane);
            }
        }

        // ─── 操作 ──────────────────────────────────────────────────────

        internal void OnRingDown(Vector2 design)
        {
            _dragging = true;
            _dragMoved = false;
            _dragLastAngle = _hit.AngleOf(design);
        }

        internal void OnRingDrag(Vector2 design)
        {
            if (!_dragging) return;
            float a = _hit.AngleOf(design);
            float d = Mathf.DeltaAngle(_dragLastAngle, a);
            _dragLastAngle = a;
            if (Mathf.Abs(d) > 0.01f) _dragMoved = true;
            _rot += d;
            _sel = Mathf.RoundToInt(-_rot / Step);
        }

        internal void OnRingUp(Vector2 design, bool click)
        {
            if (!_dragging) return;
            _dragging = false;
            if (click && !_dragMoved)
            {
                // 點到哪一格就轉到那一格，並直接進去（2026-11-06 使用者決定：點格子和推搖桿都能進去；
                // 設計文件 5.8 原本是點格子只換寵物）
                float a = _hit.AngleOf(design);
                _sel = Mathf.RoundToInt((a - Mid - _rot) / Step);
                if (!_entering && !_busy && isActiveAndEnabled) Enter();
            }
            else _sel = Mathf.RoundToInt(-_rot / Step);
        }

        // ─── 搖桿 ──────────────────────────────────────────────────────

        void ResetJoystick()
        {
            _joyActive = _joyReady = false;
            _joyRefAngle = null;
            _joyPos = Vector2.zero;
            _entering = false;
            if (_enterLayer != null) _enterLayer.gameObject.SetActive(false);
        }

        /// <summary>手指位移 v（設計座標，y 向下）：搖桿頭最多離中心 26；離中心 14 以上繞圈每 45° 換一隻；往左上 185°～265° 推到 22 以上算推到位。</summary>
        void JoyMove(Vector2 v)
        {
            float d = v.magnitude;
            _joyPos = d > JoyMax ? v / d * JoyMax : v;
            float a = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
            if (a < 0f) a += 360f;
            bool ready = d >= JoyPushRadius && a >= 185f && a <= 265f;

            if (d >= JoyTurnRadius)
            {
                if (_joyRefAngle == null) _joyRefAngle = a;
                float delta = Mathf.DeltaAngle(_joyRefAngle.Value, a);
                if (Mathf.Abs(delta) >= JoyTurnStep)
                {
                    // 畫面座標 y 向下：delta > 0 是順時針 → 轉盤也順時針轉到上一隻
                    _sel += delta > 0f ? -1 : 1;
                    _joyRefAngle = a;
                    ready = false;
                    Haptics.Light();
                }
            }
            if (ready && !_joyReady) Haptics.Medium();
            _joyReady = ready;
        }

        void JoyUp()
        {
            bool go = _joyReady && _joyActive && isActiveAndEnabled;
            _joyActive = _joyReady = false;
            _joyRefAngle = null;
            if (go) Enter();
        }

        /// <summary>推到位放開：寵物、邀請 → 過場後進去；新增／空位 → 滑出新增空間面板。</summary>
        void Enter()
        {
            var item = ItemAt(_sel);
            if (item.kind != Kind.Room && item.kind != Kind.Join) { OpenSheet(); return; }
            Haptics.Medium();
            _entering = true;
            _enterText.text = (item.kind == Kind.Join ? "加入 " : "進去 ") + item.name + " 的空間…";
            _enterGroup.alpha = 0f;
            _enterLayer.gameObject.SetActive(true);
            StartCoroutine(EnterAfterFade());
        }

        System.Collections.IEnumerator EnterAfterFade()
        {
            float t = 0f;
            while (t < 0.25f)
            {
                t += Time.unscaledDeltaTime;
                _enterGroup.alpha = Mathf.Clamp01(t / 0.25f);
                yield return null;
            }
            yield return new WaitForSecondsRealtime(0.35f);
            OnCta();
            // 進不去（例：加入失敗）就收起過場；成功的話頁面已經換掉，OnEnable 會重設
            yield return new WaitForSecondsRealtime(1.5f);
            if (this != null && isActiveAndEnabled) { _entering = false; _enterLayer.gameObject.SetActive(false); }
        }

        void AnimateJoystick(float dt)
        {
            if (_joyKnob == null) return;
            // 放開後 0.2 秒彈回中心
            if (!_joyActive) _joyPos = Vector2.MoveTowards(_joyPos, Vector2.zero, dt * JoyMax / 0.2f);
            _joyKnob.anchoredPosition = new Vector2(56f + _joyPos.x, -56f - _joyPos.y);
            if (_joyPos.sqrMagnitude > 1f)
                _joyNotch.localRotation = Quaternion.Euler(0f, 0f, -(Mathf.Atan2(_joyPos.y, _joyPos.x) * Mathf.Rad2Deg + 90f));
            _joyGlow.enabled = _joyReady;

            // 箭頭：推到位變金色；平常 1.6 秒放大縮小提示（按住時不動）
            var col = _joyReady ? Yellow : Cream;
            _joyArrowL.color = _joyArrowR.color = col;
            float pulse = _joyActive ? 1f : 1f + 0.18f * (0.5f - 0.5f * Mathf.Cos(Time.unscaledTime / 1.6f * Mathf.PI * 2f));
            _joyArrow.localScale = Vector3.one * pulse;
        }

        void OnCta()
        {
            if (_busy) return;
            var item = ItemAt(_sel);
            switch (item.kind)
            {
                case Kind.Room: EnterRoom(item.roomId); break;
                case Kind.Join: JoinPreview(item); break;
                default: OpenSheet(); break;
            }
        }

        void EnterRoom(string roomId)
        {
            var fb = FirebaseManager.Instance;
            if (fb == null) return;
            if (string.IsNullOrEmpty(fb.GetUserId())) { Toast("還沒登入，請重新登入"); return; }
            fb.SetRoomId(roomId);
            fb.JoinRoom(roomId, (ok, err) =>
            {
                if (!ok) Debug.LogWarning("[RoomRing] JoinRoom failed: " + err);
            });
            EnterGameAndGoHome();
        }

        void JoinPreview(Item item)
        {
            var fb = FirebaseManager.Instance;
            if (fb == null) return;
            _busy = true;
            // JoinRoom 會先確認房間存在；成功才切換，避免 SetRoomId 自動建出空房間
            fb.JoinRoom(item.roomId, (ok, err) =>
            {
                _busy = false;
                if (this == null) return;
                if (!ok)
                {
                    Debug.LogWarning("[RoomRing] JoinRoom failed: " + err);
                    Toast("加入失敗，請再試一次");
                    return;
                }
                _joinPreview = null;
                fb.SetRoomId(item.roomId);
                EnterGameAndGoHome();
            });
        }

        void EnterGameAndGoHome()
        {
            FindObjectOfType<LoginUIHandler>(true)?.EnterMainGame();
            if (pageManager == null) pageManager = FindObjectOfType<PageManager>(true);
            pageManager?.ShowHomePage();
        }

        void OnSettings()
        {
            if (pageManager == null) pageManager = FindObjectOfType<PageManager>(true);
            pageManager?.ShowSettingsPage();
        }

        void OnCreate()
        {
            var fb = FirebaseManager.Instance;
            if (fb == null || _busy) return;
            string code = GenerateCode(inviteCodeLength);
            _busy = true;
            // 先寫好 meta／petState／members 再顯示，避免出現沒有 meta 的半成品房間
            // 第一個空間送免費蛋，之後用自己蛋籃的蛋（2026-12-07，NewRoomFlow）
            NewRoomFlow.Create(code, newRoomName, (ok, err) =>
            {
                _busy = false;
                if (this == null) return;
                if (!ok)
                {
                    if (err == null) return; // 取消、或去商店買蛋
                    Debug.LogWarning("[RoomRing] CreateRoom failed: " + err);
                    _joinHint.text = err.Length < 30 ? err : "建立失敗，請再試一次";
                    _joinHint.color = Coral;
                    return;
                }
                GUIUtility.systemCopyBuffer = code;
                CloseSheet();
                _pendingSelectId = code;
                Reload();
                Toast("已建立！邀請碼 " + code + " 已複製", 4f);
            });
        }

        void OnJoinCode()
        {
            var fb = FirebaseManager.Instance;
            if (fb == null || _busy) return;
            string code = (_codeInput.text ?? "").Trim().ToUpperInvariant();
            if (code.Length == 0) { JoinHint("請輸入邀請碼", true); return; }

            int mine = _items.FindIndex(i => i.kind == Kind.Room && i.roomId == code);
            if (mine >= 0)
            {
                CloseSheet();
                SelectIndex(mine, snap: false);
                return;
            }

            _busy = true;
            JoinHint("查詢中…", false);
            fb.GetRoomMeta(code, meta =>
            {
                _busy = false;
                if (this == null) return;
                if (meta == null) { JoinHint("找不到這個邀請碼", true); return; }
                _joinPreview = new Item
                {
                    kind = Kind.Join,
                    roomId = code,
                    name = !string.IsNullOrEmpty(meta.petName) ? meta.petName : (string.IsNullOrEmpty(meta.name) ? code : meta.name),
                    place = string.IsNullOrEmpty(meta.name) ? code : meta.name,
                    createdAt = meta.createdAt,
                };
                _codeInput.text = "";
                CloseSheet();
                _pendingSelectId = code;
                Reload();
            });
        }

        void JoinHint(string text, bool error)
        {
            _joinHint.text = text;
            _joinHint.color = error ? Coral : Muted;
        }

        static string GenerateCode(int len)
        {
            const string alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789"; // 不用 0/O/1/I
            len = Mathf.Clamp(len, 4, 12);
            var chars = new char[len];
            for (int i = 0; i < len; i++) chars[i] = alphabet[UnityEngine.Random.Range(0, alphabet.Length)];
            return new string(chars);
        }

        // ─── 新增空間面板 ──────────────────────────────────────────────

        void OpenSheet()
        {
            _sheetOpen = true;
            _sheetLayer.gameObject.SetActive(true);
            JoinHint("輸入朋友給你的 " + inviteCodeLength + " 碼邀請碼", false);
            // 第一個空間送免費蛋；之後用自己蛋籃的蛋（2026-12-07，設計 5.24 ⑦）
            FirebaseManager.Instance?.CheckFreeFirstEgg(free =>
            {
                if (this == null || _createSub == null) return;
                _createSub.text = free ? "送你一顆免費的蛋，邀家人朋友一起養" : "用一顆自己蛋籃裡的蛋開新空間";
            });
        }

        TMP_Text _createSub;

        void CloseSheet(bool instant = false)
        {
            _sheetOpen = false;
            if (instant && _sheetLayer != null)
            {
                _sheetT = 0f;
                _sheetLayer.gameObject.SetActive(false);
            }
        }

        void AnimateSheet(float dt)
        {
            if (!_sheetLayer.gameObject.activeSelf) return;
            _sheetT = Mathf.MoveTowards(_sheetT, _sheetOpen ? 1f : 0f, dt / 0.3f);
            float e = 1f - Mathf.Pow(1f - _sheetT, 3f);
            _sheetGroup.alpha = e;
            _sheetGroup.blocksRaycasts = _sheetOpen;
            _sheet.anchoredPosition = new Vector2(0f, -(1f - e) * _sheet.rect.height * _sheet.localScale.y);
            if (!_sheetOpen && _sheetT <= 0f) _sheetLayer.gameObject.SetActive(false);
        }

        // ─── 版面 ──────────────────────────────────────────────────────

        void Relayout()
        {
            float w = _root.rect.width;
            var safe = Screen.safeArea;
            if (w <= 0f || (Mathf.Approximately(w, _lastWidth) && safe == _lastSafe)) return;
            _lastWidth = w;
            _lastSafe = safe;
            float k = w / DesignW;
            float scale = _canvas.rootCanvas.scaleFactor;
            float px = scale > 0f ? 1f / scale : 1f;
            float topInset = (Screen.height - safe.yMax) * px;
            float bottomInset = safe.yMin * px;

            _top.localScale = _bottom.localScale = Vector3.one * k;
            _top.anchoredPosition = new Vector2(0f, -topInset);
            _bottom.anchoredPosition = Vector2.zero;
            _sheet.localScale = Vector3.one * k;
            // 面板內容 322 + 底部留白 26，再加上 Home 指示條的安全區
            _sheet.sizeDelta = new Vector2(DesignW, SheetContentH + 26f + bottomInset / k);
            _ctaRoot.anchoredPosition = new Vector2(0f, bottomInset / k);
            _enterText.rectTransform.parent.localScale = Vector3.one * k;
        }

        const float SheetContentH = 322f;
        RectTransform _ctaRoot;

        void Build()
        {
            var go = new GameObject("RoomRing (runtime)", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.overrideSorting = true;
            _canvas.sortingOrder = sortingOrder;
            go.AddComponent<GraphicRaycaster>();
            _root = (RectTransform)go.transform;
            StretchIn(_root);

            // 背景：營地圖模糊＋一層暗綠
            var bgBase = Stretch(_root, "Background");
            bgBase.gameObject.AddComponent<Image>().color = Grass;
            _bg = Stretch(_root, "BackgroundPhoto").gameObject.AddComponent<RawImage>();
            _bg.raycastTarget = false;
            _bg.gameObject.AddComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            var tint = Stretch(_root, "Tint").gameObject.AddComponent<Image>();
            tint.color = new Color(40f / 255f, 52f / 255f, 30f / 255f, 0.2f);
            tint.raycastTarget = false;

            _bottom = DesignRoot("Bottom", top: false);
            _top = DesignRoot("Top", top: true);

            // 寵物背後柔光（轉盤後面的暗圈 10-31 拿掉）
            var glow = Place(_top, "PetGlow", -16, 168, 240, 240);
            UIShapes.AddShadow(glow, new Color(1f, 0.973f, 0.925f, 0.45f), 120, 50, 0);
            UIShapes.AddRounded(Place(glow, "Disc", 0, 0, 240, 240).gameObject, new Color(1f, 0.973f, 0.925f, 0.42f), 120).raycastTarget = false;

            BuildRing();
            BuildPet();
            BuildDan();
            BuildHeader();
            BuildInfo();
            BuildHint();
            BuildJoystick();
            BuildEnterLayer();
            BuildSheet();
            Relayout();
        }

        RectTransform DesignRoot(string name, bool top)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(_root, false);
            float y = top ? 1f : 0f;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, y);
            rt.pivot = new Vector2(0.5f, y);
            rt.sizeDelta = new Vector2(DesignW, DesignH);
            rt.anchoredPosition = Vector2.zero;
            return rt;
        }

        void BuildRing()
        {
            var ring = Place(_bottom, "Ring", 0, 0, DesignW, DesignH);
            for (int j = 0; j < SlotCount; j++)
            {
                var s = new Slot();
                s.sector = Sector(ring, "Segment" + j, R1, R2);
                s.sector.raycastTarget = false;
                _slots[j] = s;
            }
            // 格子標籤（名字＋徽章）畫在格子上面
            var labels = Place(ring, "Labels", 0, 0, DesignW, DesignH);
            foreach (var s in _slots)
            {
                s.label = Place(labels, "Label", 0, 0, 0, 0);
                s.labelGroup = s.label.gameObject.AddComponent<CanvasGroup>();
                s.labelGroup.blocksRaycasts = false;
                var tagRt = Place(s.label, "Tag", 0, 0, 40, 20);
                s.tagBg = UIShapes.AddRounded(tagRt.gameObject, Ink, 10);
                s.tag = Label(tagRt, 0, 0, 0, 0, "", 12, Paper, TextAlignmentOptions.Center);
                StretchIn(s.tag.rectTransform);
                s.badge = Place(s.label, "Badge", 0, 0, 30, 16);
                s.badgeEdge = UIShapes.AddRounded(Place(s.badge, "Edge", 0, 2, 0, 0).gameObject, CoralEdge, 8);
                StretchIn(s.badgeEdge.rectTransform, 0, 2, 0, -2);
                s.badgeBg = UIShapes.AddRounded(Place(s.badge, "Fill", 0, 0, 0, 0).gameObject, Coral, 8);
                StretchIn(s.badgeBg.rectTransform);
                s.badgeText = Label(s.badge, 0, 0, 0, 0, "", 10, Color.white, TextAlignmentOptions.Center);
                StretchIn(s.badgeText.rectTransform);

                s.pet = Place(s.label, "Pet", 0, 0, 50, 43).gameObject.AddComponent<Image>();
                s.pet.preserveAspect = true;
                s.pet.raycastTarget = false;
                // 寵物圖的陰影 2026-12-07 使用者決定拿掉
                s.plus = BuildPlusCircle(s.label);
            }

            // 接收點擊／拖曳的透明扇形（只在轉盤視窗內）
            _hit = Sector(_bottom, "RingHit", R1, R2);
            _hit.color = new Color(1, 1, 1, 0);
            _hit.clipMin = Mid - WindowHalf;
            _hit.clipMax = Mid + WindowHalf;
            _hit.Set(-9999f, 9999f, 0f);
            var input = _hit.gameObject.AddComponent<RoomRingInput>();
            input.owner = this;

            // 視窗外框
            var window = Sector(_bottom, "WindowStroke", R1, R2);
            window.stroke = 4f;
            window.color = Cream;
            window.raycastTarget = false;
            window.Set(Mid - WindowHalf, Mid + WindowHalf, 0f);

            // 中間的大格子：陰影、照片、金框、指針
            for (int i = 3; i >= 1; i--)
            {
                var sh = Sector(_bottom, "BigShadow", BigR1 - i * 2f, BigR2 + i * 2f);
                sh.center = Center + new Vector2(0f, 8f);
                sh.color = new Color(0f, 0f, 0f, 0.12f);
                sh.raycastTarget = false;
                float da = i * 2f / BigR1 * Mathf.Rad2Deg;
                sh.Set(Mid - BigHalf - da, Mid + BigHalf + da, 0f);
                _bigShadows.Add((sh, da));
            }
            _big = Sector(_bottom, "Big", BigR1, BigR2);
            _big.raycastTarget = false;
            _big.Set(Mid - BigHalf, Mid + BigHalf, 0f);
            var bigStroke = _bigStroke = Sector(_bottom, "BigStroke", BigR1, BigR2);
            bigStroke.stroke = 5f;
            bigStroke.color = Yellow;
            bigStroke.raycastTarget = false;
            bigStroke.Set(Mid - BigHalf, Mid + BigHalf, 0f);

            // 選中格子內側的金色指示三角 10-31 拿掉

            var lab = Pt(BigR2 - 24f, Mid);
            var labRoot = Place(_bottom, "BigLabel", lab.x, lab.y, 0, 0);
            _bigLabel = labRoot;
            var pill = Place(labRoot, "Pill", 0, 0, 60, 22);
            UIShapes.AddShadow(pill, new Color(0, 0, 0, 0.3f), 11, 8, 3);
            UIShapes.AddRounded(Place(pill, "Edge", 0, 2, 0, 0).gameObject, YellowEdge, 11);
            StretchIn((RectTransform)pill.GetChild(1), 0, 2, 0, -2);
            StretchIn(UIShapes.AddRounded(Place(pill, "Fill", 0, 0, 0, 0).gameObject, Yellow, 11).rectTransform);
            _bigLabelText = Label(pill, 0, 0, 0, 0, "", 13, Ink, TextAlignmentOptions.Center);
            StretchIn(_bigLabelText.rectTransform);
        }

        /// <summary>自訂 Graphic 要先有 CanvasRenderer，否則不會畫，GraphicRaycaster 也會每幀丟例外。</summary>
        static T AddGraphic<T>(RectTransform rt) where T : Graphic
        {
            if (rt.GetComponent<CanvasRenderer>() == null) rt.gameObject.AddComponent<CanvasRenderer>();
            return rt.gameObject.AddComponent<T>();
        }

        RingSectorGraphic Sector(RectTransform parent, string name, float r1, float r2)
        {
            var g = AddGraphic<RingSectorGraphic>(Place(parent, name, 0, 0, DesignW, DesignH));
            g.center = Center;
            g.r1 = r1;
            g.r2 = r2;
            return g;
        }

        void BuildPet()
        {
            var host = Place(_top, "Pet", 4, 170, 200, 200);
            // 寵物腳下的陰影 2026-12-07 使用者決定全部拿掉
            _pet = Place(host, "Sprite", 6, 0, 192, 180);
            _petImage = _pet.gameObject.AddComponent<Image>();
            _petImage.preserveAspect = true;
            _petImage.raycastTarget = false;
        }

        void BuildHeader()
        {
            var btn = Place(_top, "Me", DesignW - 14 - 44, 20, 44, 44);
            UIShapes.AddShadow(btn, new Color(30f / 255f, 40f / 255f, 20f / 255f, 0.3f), 22, 10, 4);
            var ring = UIShapes.AddRounded(Place(btn, "Border", 0, 0, 44, 44).gameObject, Paper, 22);
            var fillRt = Place(btn, "Fill", 2.5f, 2.5f, 39, 39);
            var fill = UIShapes.AddRounded(fillRt.gameObject, Orange, 19.5f);
            fill.raycastTarget = false;
            Label(btn, 0, 0, 44, 44, "我", 15, Color.white, TextAlignmentOptions.Center);
            // 自己的頭貼（設定裡換了會馬上更新）；還沒登入時 Reload 再補上 uid
            _meAvatar = AvatarPhoto.Attach(fillRt, FirebaseManager.Instance != null ? FirebaseManager.Instance.GetUserId() : null);
            var b = btn.gameObject.AddComponent<Button>();
            b.targetGraphic = ring;
            b.onClick.AddListener(OnSettings);
        }

        void BuildInfo()
        {
            _info = Place(_top, "Info", 18, 22, 290, 120);
            _infoGroup = _info.gameObject.AddComponent<CanvasGroup>();
            _infoGroup.blocksRaycasts = false;

            _place = Label(_info, 0, 0, 200, 18, "", 12, Color.white, TextAlignmentOptions.Left, onScene: true);
            _place.enableWordWrapping = false;
            _infoBadge = Place(_info, "Badge", 0, 0, 40, 18);
            _infoBadgeEdge = UIShapes.AddRounded(Place(_infoBadge, "Edge", 0, 2, 0, 0).gameObject, CoralEdge, 8);
            StretchIn(_infoBadgeEdge.rectTransform, 0, 2, 0, -2);
            _infoBadgeBg = UIShapes.AddRounded(Place(_infoBadge, "Fill", 0, 0, 0, 0).gameObject, Coral, 8);
            StretchIn(_infoBadgeBg.rectTransform);
            _infoBadgeText = Label(_infoBadge, 0, 0, 0, 0, "", 11, Color.white, TextAlignmentOptions.Center);
            StretchIn(_infoBadgeText.rectTransform);
            _infoBadge.gameObject.AddComponent<PulseScale>();

            // 38 號字的行高比 42 高：框要夠高，不然 Ellipsis 判定放不下一行，整行都不畫
            _name = Label(_info, 0, 13, 290, NameH, "", 38, Color.white, TextAlignmentOptions.Left, onScene: true);
            _name.enableWordWrapping = false;
            _name.overflowMode = TextOverflowModes.Ellipsis;

            // 幾天大：半透明米白膠囊、白框（設計稿用營火小圖示，這裡先只放字）
            _ageChip = Place(_info, "Age", 0, 36, 60, 22);
            UIShapes.AddRounded(_ageChip.gameObject, new Color(1f, 1f, 1f, 0.6f), 11).raycastTarget = false;
            var ageFill = UIShapes.AddRounded(Place(_ageChip, "Fill", 0, 0, 0, 0).gameObject, new Color(1f, 0.973f, 0.925f, 0.28f), 10);
            ageFill.raycastTarget = false;
            StretchIn(ageFill.rectTransform, 1, 1, 1, 1);
            _ageText = Label(_ageChip, 0, 0, 0, 0, "", 12, Color.white, TextAlignmentOptions.Center, onScene: true);
            StretchIn(_ageText.rectTransform);
            _ageText.enableWordWrapping = false;

            _heartsRow = Place(_info, "Hearts", 0, 72, 95, 16);
            for (int i = 0; i < _hearts.Length; i++)
            {
                _hearts[i] = Place(_heartsRow, "Heart", i * 19f, 0, 17, 16).gameObject.AddComponent<Image>();
                _hearts[i].preserveAspect = true;
                _hearts[i].raycastTarget = false;
            }

            _evoRow = Place(_info, "Evo", 0, 96, 210, 16);
            var track = Place(_evoRow, "Track", 0, 4, 150, 8);
            UIShapes.AddRounded(track.gameObject, new Color(1f, 1f, 1f, 0.45f), 4).raycastTarget = false;
            track.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            _evoFill = Place(track, "Fill", 0, 0, 0, 8);
            var seg = Place(_evoFill, "Seg", 0, 0, 0, 8).gameObject.AddComponent<Image>();
            seg.raycastTarget = false;
            _evoSegs.Add(seg);
            _evoText = Label(_evoRow, 158, 0, 60, 16, "", 11, Color.white, TextAlignmentOptions.Left, onScene: true);
            _evoText.enableWordWrapping = false;

            _newText = Label(_info, 0, 72, 260, 40, "", 13, Color.white, TextAlignmentOptions.TopLeft, onScene: true);
        }

        /// <summary>短暫的結果／錯誤訊息（例：加入失敗、已建立）。平常不顯示操作提示（10-31）。</summary>
        void BuildHint()
        {
            _hint = Label(_top, 16, 388, 300, 18, "", 12, Color.white, TextAlignmentOptions.Left, onScene: true);
            _hint.enableWordWrapping = false;
        }

        /// <summary>白色虛線圓 44＋「+」（新增、空位格子用）：邊 2.5 虛線、底白 30%。</summary>
        RectTransform BuildPlusCircle(RectTransform parent)
        {
            var rt = Place(parent, "Plus", 0, 0, 44, 44);
            UIShapes.AddRounded(rt.gameObject, new Color(1f, 0.973f, 0.925f, 0.3f), 22).raycastTarget = false;
            for (int i = 0; i < 12; i++)
            {
                var dash = AddGraphic<RingSectorGraphic>(Place(rt, "Dash", 0, 0, 44, 44));
                dash.center = new Vector2(22f, 22f);
                dash.r1 = 22f - 2.5f;
                dash.r2 = 22f;
                dash.color = new Color(1f, 0.988f, 0.957f, 0.95f);
                dash.raycastTarget = false;
                dash.Set(i * 30f, i * 30f + 18f, 0f);
            }
            var plus = Label(rt, 0, -1, 44, 44, "+", 24, Color.white, TextAlignmentOptions.Center, onScene: true);
            plus.enableWordWrapping = false;
            return rt;
        }

        /// <summary>
        /// 搖桿（5.8 ⑥）：底座 (270, 652) 112 圓（邊 4 奶油色、深色半透明底、虛線圓 84），左上推進去箭頭；
        /// 金色搖桿頭 66（邊 3、下緣 0 4 0 #D9A92C、刻痕跟著推的方向轉），中間「進去／新增／加入」14。
        /// </summary>
        void BuildJoystick()
        {
            _ctaRoot = Place(_bottom, "CtaRoot", 0, 0, DesignW, DesignH);
            var b = Place(_ctaRoot, "Joystick", 270, 652, RoomJoystick.Size, RoomJoystick.Size);
            UIShapes.AddShadow(b, new Color(0, 0, 0, 0.35f), 56, 20, 10);
            var border = UIShapes.AddRounded(Place(b, "Border", 0, 0, 112, 112).gameObject, Cream, 56);
            UIShapes.AddRounded(Place(b, "Fill", 4, 4, 104, 104).gameObject, new Color(27f / 255f, 23f / 255f, 18f / 255f, 0.42f), 52).raycastTarget = false;
            UIShapes.AddRounded(Place(b, "Inner", 4, 4, 104, 104).gameObject, new Color(0f, 0f, 0f, 0.12f), 52).raycastTarget = false;
            for (int i = 0; i < 24; i++)
            {
                var dash = AddGraphic<RingSectorGraphic>(Place(b, "Dash", 14, 14, 84, 84));
                dash.center = new Vector2(42f, 42f);
                dash.r1 = 40f;
                dash.r2 = 42f;
                dash.color = new Color(1f, 0.988f, 0.957f, 0.45f);
                dash.raycastTarget = false;
                dash.Set(i * 15f, i * 15f + 8f, 0f);
            }

            // 推進去箭頭：底座左上 (16, 16) 22，朝左上（轉盤）；兩條線組成的「^」轉 −45°
            _joyArrow = Place(b, "Arrow", 16, 16, 22, 22);
            _joyArrow.pivot = new Vector2(0.5f, 0.5f);
            _joyArrow.anchoredPosition = new Vector2(16f + 11f, -(16f + 11f));
            _joyArrow.localRotation = Quaternion.Euler(0f, 0f, 45f);
            _joyArrowL = ArrowStroke(_joyArrow, 45f);
            _joyArrowR = ArrowStroke(_joyArrow, -45f);

            // 搖桿頭
            _joyKnob = Place(b, "Knob", 0, 0, 66, 66);
            _joyKnob.pivot = new Vector2(0.5f, 0.5f);
            _joyGlow = UIShapes.AddShadow(_joyKnob, new Color(246f / 255f, 201f / 255f, 69f / 255f, 0.95f), 33, 22, 0);
            _joyGlow.enabled = false;
            UIShapes.AddShadow(_joyKnob, new Color(0, 0, 0, 0.35f), 33, 14, 8);
            UIShapes.AddRounded(Place(_joyKnob, "Edge", 0, 4, 66, 66).gameObject, YellowEdge, 33).raycastTarget = false;
            UIShapes.AddRounded(Place(_joyKnob, "Border", 0, 0, 66, 66).gameObject, Cream, 33).raycastTarget = false;
            UIShapes.AddRounded(Place(_joyKnob, "Fill", 3, 3, 60, 60).gameObject, Yellow, 30).raycastTarget = false;
            // 球體亮面（左上）與暗面（右下）近似 radial-gradient #FFE68A → #F6C945 → #E2B232
            UIShapes.AddRounded(Place(_joyKnob, "Shade", 15, 15, 48, 48).gameObject, new Color(226f / 255f, 178f / 255f, 50f / 255f, 0.55f), 24).raycastTarget = false;
            UIShapes.AddRounded(Place(_joyKnob, "Body", 3, 3, 52, 52).gameObject, Yellow, 26).raycastTarget = false;
            UIShapes.AddRounded(Place(_joyKnob, "Light", 10, 8, 30, 26).gameObject, new Color(1f, 230f / 255f, 138f / 255f, 0.85f), 14).raycastTarget = false;
            // 刻痕：跟著推的方向轉
            _joyNotch = Place(_joyKnob, "Notch", 0, 0, 66, 66);
            _joyNotch.pivot = new Vector2(0.5f, 0.5f);
            _joyNotch.anchoredPosition = new Vector2(33f, -33f);
            var notch = Place(_joyNotch, "Mark", 31, 3, 4, 8).gameObject.AddComponent<Image>();
            notch.color = new Color(140f / 255f, 100f / 255f, 20f / 255f, 0.6f);
            notch.raycastTarget = false;
            _joyText = Label(_joyKnob, 0, 0, 66, 66, "進去", 14, Ink, TextAlignmentOptions.Center);
            _joyText.enableWordWrapping = false;

            var joy = b.gameObject.AddComponent<RoomJoystick>();
            border.raycastTarget = true;
            joy.onDown = v => { if (_busy || _entering || _sheetOpen) return; _joyActive = true; _joyRefAngle = null; JoyMove(v); };
            joy.onMove = v => { if (_joyActive) JoyMove(v); };
            joy.onUp = JoyUp;
            ResetJoystick();
        }

        Image ArrowStroke(RectTransform parent, float angle)
        {
            // 「^」的一邊（設計稿 24 單位的 M5 15l7-7 7 7、粗 3.2，縮到 22）：從頂點 (11, 7.3) 往下斜，長 9.1、粗 2.9
            var rt = Place(parent, "Stroke", 0, 0, 9.1f, 2.9f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(11f, -7.3f);
            rt.localRotation = Quaternion.Euler(0f, 0f, -90f + angle);
            var img = UIShapes.AddRounded(rt.gameObject, Cream, 1.45f);
            img.raycastTarget = false;
            img.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.4f);
            return img;
        }

        /// <summary>進去的過場：畫面淡成奶油色，中間「進去 BowBow 的空間…」。</summary>
        void BuildEnterLayer()
        {
            _enterLayer = Stretch(_root, "Entering");
            _enterGroup = _enterLayer.gameObject.AddComponent<CanvasGroup>();
            _enterLayer.gameObject.AddComponent<Image>().color = new Color(1f, 0.973f, 0.925f, 0.85f);
            var center = new GameObject("Text", typeof(RectTransform)).GetComponent<RectTransform>();
            center.SetParent(_enterLayer, false);
            center.anchorMin = center.anchorMax = center.pivot = new Vector2(0.5f, 0.5f);
            center.sizeDelta = new Vector2(DesignW, 60f);
            _enterText = Label(center, 0, 0, DesignW, 60, "", 22, Ink, TextAlignmentOptions.Center);
            _enterText.enableWordWrapping = false;
            _enterLayer.gameObject.SetActive(false);
        }

        void BuildSheet()
        {
            _sheetLayer = Stretch(_root, "SheetLayer");
            _sheetGroup = _sheetLayer.gameObject.AddComponent<CanvasGroup>();
            var dim = Stretch(_sheetLayer, "Dim").gameObject.AddComponent<Image>();
            dim.color = new Color(20f / 255f, 24f / 255f, 14f / 255f, 0.45f);
            dim.gameObject.AddComponent<Button>().onClick.AddListener(() => CloseSheet());

            var go = new GameObject("Sheet", typeof(RectTransform));
            _sheet = (RectTransform)go.transform;
            _sheet.SetParent(_sheetLayer, false);
            _sheet.anchorMin = _sheet.anchorMax = new Vector2(0.5f, 0f);
            _sheet.pivot = new Vector2(0.5f, 0f);
            _sheet.sizeDelta = new Vector2(DesignW, SheetContentH + 26f);

            // 面板底色撐滿整個面板、往下多 30 藏住下方圓角；底色會擋住點擊，不會穿到暗色背景
            var panel = Place(_sheet, "Panel", 0, 0, 0, 0);
            StretchIn(panel, 0, 0, 0, -30);
            UIShapes.AddShadow(panel, new Color(0, 0, 0, 0.25f), 26, 30, -10);
            StretchIn(UIShapes.AddRounded(Place(panel, "Fill", 0, 0, 0, 0).gameObject, Paper, 26).rectTransform);
            UIShapes.AddRounded(Place(_sheet, "Handle", 175, 12, 40, 5).gameObject, Line, 2.5f).raycastTarget = false;

            Label(_sheet, 18, 39, 200, 28, "新增空間", 21, Ink, TextAlignmentOptions.Left);
            var close = Place(_sheet, "Close", DesignW - 18 - 44, 31, 44, 44);
            var closeBg = UIShapes.AddRounded(close.gameObject, Beige, 22);
            foreach (float z in new[] { 45f, -45f })
            {
                var bar = Place(close, "X", 22 - 6.5f, 22 - 1.2f, 13, 2.4f);
                bar.pivot = new Vector2(0.5f, 0.5f);
                bar.anchoredPosition = new Vector2(22f, -22f);
                bar.localRotation = Quaternion.Euler(0, 0, z);
                var img = bar.gameObject.AddComponent<Image>();
                img.color = Ink;
                img.raycastTarget = false;
            }
            var cb = close.gameObject.AddComponent<Button>();
            cb.targetGraphic = closeBg;
            cb.onClick.AddListener(() => CloseSheet());

            // 建立新空間
            var egg = Place(_sheet, "Create", 18, 89, 354, 88);
            UIShapes.AddShadow(egg, new Color(30f / 255f, 30f / 255f, 20f / 255f, 0.12f), 18, 12, 4);
            var eggBg = UIShapes.AddRounded(Place(egg, "Fill", 0, 0, 354, 88).gameObject, Cream, 18);
            var tile = Place(egg, "Tile", 12, 12, 64, 64);
            UIShapes.AddRounded(tile.gameObject, EggTile, 16).raycastTarget = false;
            UIShapes.AddRounded(Place(tile, "EggLine", 16, 9, 32, 38).gameObject, Ink, 16).raycastTarget = false;
            UIShapes.AddRounded(Place(tile, "Egg", 18.2f, 11.2f, 27.6f, 33.6f).gameObject, Cream, 13.8f).raycastTarget = false;
            UIShapes.AddRounded(Place(tile, "DotG", 24, 34, 4, 4).gameObject, Hex(0x6FA45F), 2).raycastTarget = false;
            UIShapes.AddRounded(Place(tile, "DotB", 33, 36, 4, 4).gameObject, Blue, 2).raycastTarget = false;
            UIShapes.AddRounded(Place(tile, "Band", 21, 26, 22, 3).gameObject, Hex(0xF29A3A), 1.5f).raycastTarget = false;
            Label(egg, 88, 24, 230, 20, "建立新空間", 15, Ink, TextAlignmentOptions.Left);
            _createSub = Label(egg, 88, 47, 230, 16, "孵一顆蛋，邀家人朋友一起養", 11, Muted, TextAlignmentOptions.Left);
            Label(egg, 322, 34, 20, 20, ">", 16, Ink, TextAlignmentOptions.Center);
            var eb = egg.gameObject.AddComponent<Button>();
            eb.targetGraphic = eggBg;
            eb.onClick.AddListener(OnCreate);

            // 用邀請碼加入
            var join = Place(_sheet, "Join", 18, 191, 354, 131);
            UIShapes.AddShadow(join, new Color(30f / 255f, 30f / 255f, 20f / 255f, 0.12f), 18, 12, 4);
            UIShapes.AddRounded(Place(join, "Fill", 0, 0, 354, 131).gameObject, Cream, 18).raycastTarget = false;
            Label(join, 12, 12, 300, 20, "用邀請碼加入", 15, Ink, TextAlignmentOptions.Left);
            _joinHint = Label(join, 12, 40, 320, 16, "", 11, Muted, TextAlignmentOptions.Left);
            _codeInput = BuildInput(join, 12, 64, 250, 44);
            var go2 = Place(join, "JoinButton", 270, 64, 72, 44);
            UIShapes.AddRounded(Place(go2, "Edge", 0, 3, 72, 44).gameObject, YellowEdge, 13).raycastTarget = false;
            var jbBg = UIShapes.AddRounded(Place(go2, "Fill", 0, 0, 72, 44).gameObject, Yellow, 13);
            Label(go2, 0, 0, 72, 44, "加入", 14, Ink, TextAlignmentOptions.Center);
            var jb = go2.gameObject.AddComponent<Button>();
            jb.targetGraphic = jbBg;
            jb.onClick.AddListener(OnJoinCode);

            _sheetLayer.gameObject.SetActive(false);
        }

        TMP_InputField BuildInput(RectTransform parent, float x, float y, float w, float h)
        {
            var rt = Place(parent, "CodeInput", x, y, w, h);
            rt.gameObject.SetActive(false); // 先設定好 TMP_InputField 的欄位再啟用
            UIShapes.AddRounded(rt.gameObject, Line, 13);
            var inner = UIShapes.AddRounded(Place(rt, "Fill", 2, 2, w - 4, h - 4).gameObject, Color.white, 11);

            var area = Place(rt, "Text Area", 12, 0, w - 24, h);
            area.gameObject.AddComponent<RectMask2D>();
            var placeholder = Label(area, 0, 0, w - 24, h, "例如 PAW123", 15, new Color(Muted.r, Muted.g, Muted.b, 0.5f), TextAlignmentOptions.Left);
            var text = Label(area, 0, 0, w - 24, h, "", 15, Ink, TextAlignmentOptions.Left);
            text.characterSpacing = 8f;
            placeholder.enableWordWrapping = text.enableWordWrapping = false;

            var input = rt.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = inner;
            input.textViewport = area;
            input.textComponent = text;
            input.placeholder = placeholder;
            input.characterLimit = inviteCodeLength;
            input.contentType = TMP_InputField.ContentType.Alphanumeric;
            input.onValidateInput = (s, i, c) => char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : '\0';
            input.onSubmit.AddListener(_ => OnJoinCode());
            var f = Font();
            if (f != null) input.fontAsset = f;
            rt.gameObject.SetActive(true);
            return input;
        }

        /// <summary>營地圖縮小成 48px 寬再放大，當作 blur(10px)。</summary>
        void MakeBlurredBackground()
        {
            if (background == null || _bg == null) return;
            if (_blurred == null || !_blurred.IsCreated())
            {
                int w = 48, h = Mathf.Max(1, Mathf.RoundToInt(48f * background.height / Mathf.Max(1, background.width)));
                var mid = RenderTexture.GetTemporary(192, Mathf.Max(1, h * 4), 0);
                mid.filterMode = FilterMode.Bilinear;
                Graphics.Blit(background, mid);
                if (_blurred == null)
                {
                    _blurred = new RenderTexture(w, h, 0) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                }
                Graphics.Blit(mid, _blurred);
                RenderTexture.ReleaseTemporary(mid);
            }
            _bg.texture = _blurred;
            _bg.GetComponent<AspectRatioFitter>().aspectRatio = (float)background.width / Mathf.Max(1, background.height);
        }

        // ─── UI helpers（與 HandController 相同的設計座標寫法）─────────

        TMP_FontAsset Font() => skin != null ? skin.font : null;

        TMP_Text Label(RectTransform parent, float left, float top, float w, float h, string value, float size,
                       Color color, TextAlignmentOptions align, bool onScene = false)
        {
            var rt = Place(parent, "Text", left, top, w, h);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            var f = Font();
            if (f != null) t.font = f;
            t.text = value;
            t.fontSize = size;
            t.color = color;
            // Noto Sans TC Black 本身就是粗體；只有退回其他字型時才加粗
            t.fontStyle = f != null ? FontStyles.Normal : FontStyles.Bold;
            t.alignment = align;
            t.raycastTarget = false;
            t.enableWordWrapping = true;
            if (onScene && skin != null && skin.labelShadowMaterial != null) t.fontSharedMaterial = skin.labelShadowMaterial;
            return t;
        }

        static RectTransform Place(Transform parent, string name, float left, float top, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(left, -top);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        static RectTransform Stretch(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            StretchIn(rt);
            return rt;
        }

        static void StretchIn(RectTransform rt, float l = 0, float t = 0, float r = 0, float b = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b);
            rt.offsetMax = new Vector2(-r, -t);
        }

        /// <summary>以左上角 (x, y) 擺放、設定大小（設計座標，y 向下）。</summary>
        static void SetSize(RectTransform rt, float w, float h, float x, float y)
        {
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x, -y);
        }

        static Vector2 Pt(float r, float deg)
        {
            float a = deg * Mathf.Deg2Rad;
            return new Vector2(Center.x + r * Mathf.Cos(a), Center.y + r * Mathf.Sin(a));
        }

        static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
    }
}
