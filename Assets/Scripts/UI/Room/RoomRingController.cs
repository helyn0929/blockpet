using System;
using System.Linq;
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
    public partial class RoomRingController : MonoBehaviour
    {
        const float DesignW = 390f;
        const float DesignH = 772f;
        // 轉盤的版面數值在 RoomRingController.Reel.cs（2026-12-08 半圓幻燈片轉盤）
        const float NameH = 52f;   // 34 號字：框要夠高，不然 Ellipsis 判定放不下一行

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
        // 快死了變紅（2026-12-08）：格子照片疊 rgba(235,50,35,0.45)，選中的大格 0.4
        static readonly Color HungryRed = new Color(235f / 255f, 50f / 255f, 35f / 255f, 0.45f);
        static readonly Color BigHungryRed = new Color(235f / 255f, 50f / 255f, 35f / 255f, 0.4f);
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
            public int newCount;         // 「新 N」：別人餵的、我還沒看的照片（2026-12-08）
            public bool Ready => kind == Kind.Room && !egg && string.IsNullOrEmpty(look) && energy != null && energy.Sum() >= 99.5f; // 進化過的不再「可進化」
            public bool Hungry => kind == Kind.Room && hearts >= 0f && hearts <= LowHearts;
            public static float LowHearts = 1f;
        }

        // 版面
        Canvas _canvas;
        RectTransform _root;
        RectTransform _top;
        RectTransform _bottom;
        float _lastWidth = -1f;
        Rect _lastSafe;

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
        RectTransform _want;     // 愛心右邊「想吃 美食」膠囊（5.8 ③，2026-12-08 加回）
        Image _wantBg;
        TMP_Text _wantText;
        RectTransform _evoRow;
        RectTransform _evoFill;
        readonly List<Image> _evoSegs = new List<Image>();
        TMP_Text _evoText;
        TMP_Text _newText;
        float _infoTime;

        // 寵物
        RectTransform _pet;
        Image _petImage;

        // 留言（寵物頭上的對話框只放最新一則；彈幕 2026-12-08 拿掉）
        readonly Dictionary<string, List<ChatMessage>> _chatCache = new Dictionary<string, List<ChatMessage>>();
        static readonly Color[] DanColors = { Hex(0xE88AA8), Hex(0x6F8FE0), Hex(0x6FA45F), Hex(0xD78AD0), Hex(0xF29A3A) };

        TMP_Text _hint;
        AvatarPhoto _meAvatar;
        string _toast;
        float _toastUntil;

        // 進去的過場
        RectTransform _enterLayer;
        CanvasGroup _enterGroup;
        TMP_Text _enterText;
        bool _entering;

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
            FirebaseManager.OnRoomChanged += Reload;
            FirebaseManager.OnRoomMetaChanged += Reload;
            FirebaseManager.OnLoginSuccess += OnLogin;
            SaveManager.OnSaveDataChanged += OnSaveDataChanged;
            ClearPhotoCache();
            StartRoomsListener();
            CloseSheet(instant: true);
            ResetEntering();
            _profiles.Clear(); // 每次打開重讀營地卡（別人可能進化、換了主角或底圖）
            _styles.Clear();   // 拍立得裝飾也重讀
            _projKey = null;
            _bubbleRoom = null;
            _spinPending = true; // 一打開轉一圈多（5.8）
            Reload();
            if (!string.IsNullOrEmpty(PendingToast)) { Toast(PendingToast, 4f); PendingToast = null; }
            if (!string.IsNullOrEmpty(PendingInviteCode))
            {
                string code = PendingInviteCode;
                PendingInviteCode = null;
                OpenSheet(); // 查不到時原因寫在面板上
                LookupInvite(code);
            }
        }

        void OnDisable()
        {
            FirebaseManager.OnRoomChanged -= Reload;
            FirebaseManager.OnRoomMetaChanged -= Reload;
            FirebaseManager.OnLoginSuccess -= OnLogin;
            SaveManager.OnSaveDataChanged -= OnSaveDataChanged;
            StopRoomsListener();
            if (_canvas != null) _canvas.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            StopRoomsListener();
            ClearPhotoCache();
            DropProjectorTextures();
            if (_canvas != null) Destroy(_canvas.gameObject);
        }

        void OnSaveDataChanged()
        {
            ClearPhotoCache();
            foreach (var item in _items)
                if (item.kind == Kind.Room || item.kind == Kind.Join)
                    item.photo = item.egg ? null : PhotoFor(item.roomId);
            _shownSel = int.MinValue;
            foreach (var w in _wins) if (w != null) w.k = int.MinValue;
        }

        void ClearPhotoCache()
        {
            foreach (var texture in _photos.Values)
                if (texture != null) Destroy(texture);
            _photos.Clear();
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

            if (_sel != _shownSel) ShowSelected();
            UpdateReel(dt);

            // 資訊淡入（eIn 0.3s：往上 8px）
            _infoTime += dt;
            float k = Mathf.Clamp01(_infoTime / 0.3f);
            k = 1f - (1f - k) * (1f - k);
            _infoGroup.alpha = k;
            _info.anchoredPosition = new Vector2(20f, -22f - 8f * (1f - k));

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
            _bubbleRoom = null;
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
                bool egg = isCurrent && fb != null && fb.HasRoomPetState
                    ? fb.IsEgg
                    : BlockPet.Feed.EggRules.IsEgg(r.egg);
                var item = new Item
                {
                    kind = Kind.Room,
                    roomId = r.roomId,
                    // 寵物名字（空間資訊可改）；沒有就沿用空間名稱
                    name = !string.IsNullOrEmpty(pet) ? pet : (string.IsNullOrEmpty(room) ? r.roomId : room),
                    place = string.IsNullOrEmpty(room) ? r.roomId : room,
                    petIndex = isCurrent && fb != null && fb.HasRoomPetState ? fb.CurrentBreed : r.petIndex,
                    egg = egg,
                    bornAt = r.bornAt,
                    hearts = hearts,
                    energy = EnergyOf(r, isCurrent),
                    photo = egg ? null : PhotoFor(r.roomId),
                    newCount = NewCountFor(r.roomId),
                    createdAt = r.createdAt,
                };
                FillLook(item, isCurrent);
                used.Add(r.roomId);
                _items.Add(item);
            }
            // 預覽中的邀請空間：已經是自己的空間就不用再預覽
            if (_joinPreview != null && !used.Contains(_joinPreview.roomId)) _items.Add(_joinPreview);
            else _joinPreview = null;
            // 「＋ 新增」和空窗不放進 _items：轉盤的排法（新增在背面）在 ItemAt／RoomReelRules

            // 釋放已經不在轉盤上的照片
            var drop = new List<string>();
            foreach (var kv in _photos) if (!used.Contains(kv.Key)) drop.Add(kv.Key);
            foreach (var id in drop) { if (_photos[id] != null) Destroy(_photos[id]); _photos.Remove(id); }

            int n = _items.Count;
            int idx = keepId != null ? _items.FindIndex(i => i.roomId == keepId) : -1;
            int pos = idx >= 0 ? BlockPet.Data.RoomReelRules.PositionOf(idx, n)
                    : keepKind == Kind.Add ? BlockPet.Data.RoomReelRules.AddPos(n) : 0;
            if (_spinPending && fb != null && !string.IsNullOrEmpty(fb.GetUserId()))
            {
                // 一打開：轉一圈多停在最新有照片的房間（5.8 操作；動畫就是教學）
                _spinPending = false;
                var ticks = new List<long>();
                foreach (var it in _items) ticks.Add(it.kind == Kind.Room && !it.egg ? LatestTicks(it.roomId) : 0L);
                int cur = Mathf.Max(0, _items.FindIndex(i => i.roomId == current));
                int target = n > 0 ? BlockPet.Data.RoomReelRules.SpinTarget(ticks, cur) : -1;
                pos = target >= 0 ? BlockPet.Data.RoomReelRules.PositionOf(target, n) : BlockPet.Data.RoomReelRules.AddPos(n);
                _sel = pos;
                _rotShown = -_sel * BlockPet.Data.RoomReelRules.Step;
                _spinT = 0f;
            }
            else SelectPos(pos, snap: _shownSel == int.MinValue);
            _shownSel = int.MinValue; // 資料變了，重畫資訊與轉盤
            foreach (var w in _wins) if (w != null) w.k = int.MinValue;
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
                foreach (var w in _wins) if (w != null) w.k = int.MinValue;
            });
        }

        /// <summary>其他空間的愛心：與 FirebaseManager.GetRoomHeartsNow 相同算法（伺服器時間、每 5 小時掉半顆）；舊資料還沒搬移的當 5 顆。</summary>
        static float HeartsNow(FirebaseManager.RoomSummary r)
        {
            if (r.heartsAt <= 0) return BlockPet.Feed.PetHearts.Max;
            long now = FirebaseManager.Instance != null ? FirebaseManager.Instance.ServerNowMs : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            return BlockPet.Feed.PetHearts.At(r.hearts, r.heartsAt, now);
        }

        /// <summary>「新 N」：這個空間別人餵的、比我上次看相簿還新的照片（相簿看過的時間記在手機上）。</summary>
        static int NewCountFor(string roomId)
        {
            var photos = SaveManager.Instance != null ? SaveManager.Instance.GetPhotosForRoom(roomId) : null;
            if (photos == null) return 0;
            string raw = PlayerPrefs.GetString("BlockPet.AlbumSeen." + roomId, "");
            DateTime? seen = DateTime.TryParse(raw, out var t) ? t : (DateTime?)null;
            var fb = FirebaseManager.Instance;
            string me = fb != null ? fb.GetUserId() : null;
            var list = new List<(DateTime, bool)>();
            foreach (var p in photos)
            {
                if (p == null || !DateTime.TryParse(p.timestamp, out var pt)) continue;
                list.Add((pt, !string.IsNullOrEmpty(me) && p.takerUserId == me));
            }
            return BlockPet.Data.RoomRingRules.NewCount(list, seen);
        }

        /// <summary>這個空間的寵物現在想吃什麼：目前空間和狀態欄一樣，其他空間用同一套時段規則算。</summary>
        static string WantOf(Item item)
        {
            if (item.kind != Kind.Room && item.kind != Kind.Join) return null;
            var fb = FirebaseManager.Instance;
            if (fb != null && item.roomId == fb.RoomId) return BlockPet.Feed.TodayWant.Current();
            if (string.IsNullOrEmpty(item.roomId)) return null;
            long now = fb != null ? fb.ServerNowMs : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            return BlockPet.Feed.WantSchedule.At(item.roomId, item.petIndex, now);
        }

        void SetWant(string category)
        {
            _want.gameObject.SetActive(!string.IsNullOrEmpty(category));
            if (string.IsNullOrEmpty(category)) return;
            string prefix = config != null ? config.wantPrefix : "想吃 ";
            _wantText.text = prefix + category;
            if (config != null)
            {
                var c = config.WantColor(category);
                _wantBg.color = c.bg;
                _wantText.color = c.fg;
            }
            float w = _wantText.GetPreferredValues(_wantText.text).x + 16f;
            _want.sizeDelta = new Vector2(w, 18f);
        }

        Texture2D PhotoFor(string roomId)
        {
            if (_photos.TryGetValue(roomId, out var tex)) return tex;
            // 縮成窗戶在螢幕上的實際像素大小的正方形（原本整張原圖放進 88 的窗，GPU 用 mipmap 縮會糊、也很吃記憶體）
            var meta = LatestMeta(roomId);
            tex = meta != null ? BlockPet.UI.Polaroid.PolaroidPhoto.LoadSquare(meta, ScreenPx(WinSize)) : null;
            _photos[roomId] = tex;
            return tex;
        }

        static readonly Item AddItem = new Item { kind = Kind.Add, name = "＋ 新增" };
        static readonly Item EmptyItem = new Item { kind = Kind.Nest, name = "", place = "空位" };

        /// <summary>轉盤第 k 格（可以一直轉）：房間、「＋ 新增」（背面）或空窗，排法見 RoomReelRules。</summary>
        Item ItemAt(int k)
        {
            int e = BlockPet.Data.RoomReelRules.EntryAt(k, _items.Count);
            if (e == BlockPet.Data.RoomReelRules.Add) return AddItem;
            if (e == BlockPet.Data.RoomReelRules.Empty) return EmptyItem;
            return _items[e];
        }

        static int Mod(int k, int n) => ((k % n) + n) % n;

        /// <summary>轉到第 pos 格（0～一圈格數−1）；走最近的那一圈，不會整圈繞回去。</summary>
        void SelectPos(int pos, bool snap)
        {
            _sel = BlockPet.Data.RoomReelRules.Nearest(_sel, pos, _items.Count);
            if (snap) _rotShown = -_sel * BlockPet.Data.RoomReelRules.Step;
        }

        // ─── 轉盤 ──────────────────────────────────────────────────────

        readonly List<(RingSectorGraphic g, float da)> _bigShadows = new List<(RingSectorGraphic, float)>();
        RingSectorGraphic _bigStroke, _bigRed;

        static string BadgeOf(Item item, out Color bg, out Color fg, out Color edge)
        {
            // 優先順序（5.8 ⑧）：快餓死了 > 可進化 > 邀請 > 新蛋 > NEW（半圓轉盤 2026-12-08：NEW 不寫數字）
            bg = Coral; fg = Color.white; edge = CoralEdge;
            if (item.Hungry) return "快餓死了";
            if (item.Ready) { bg = Yellow; fg = Ink; edge = YellowEdge; return "可進化"; }
            if (item.kind == Kind.Join) { bg = Blue; edge = BlueEdge; return "邀請"; }
            if (item.kind == Kind.Room && item.egg) { bg = Yellow; fg = Ink; edge = YellowEdge; return "新蛋"; }
            if (item.kind == Kind.Room && item.newCount > 0) return "NEW";
            return null;
        }

        // ─── 選中的空間 ────────────────────────────────────────────────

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
            const float barW = EvoBarW;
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
            _evoText.color = ready ? YellowEdge : InkSoft;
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

        // ─── 進去 ──────────────────────────────────────────────────────

        void ResetEntering()
        {
            _reelDown = false;
            _entering = false;
            if (_enterLayer != null) _enterLayer.gameObject.SetActive(false);
        }

        /// <summary>點圓心（或已選中的窗）：寵物、邀請 → 過場後進去；新增／空窗 → 滑出新增空間面板。</summary>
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
                    Toast(BlockPet.Onboarding.OnboardingRules.JoinErrorText(err));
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
            // 前三個自建空間免費，之後每間 1,000 金幣；每間都附隨機蛋。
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
            LookupInvite(code);
        }

        /// <summary>
        /// 點邀請網址（picpals://invite?code=，設計文件 5.30 ⑥）：下次打開轉盤時照「輸入邀請碼」一樣查，
        /// 查到就把那個營地放進轉盤當營地預覽；已經是成員就轉到那一格。由 DeepLinkRouter 設。
        /// </summary>
        public static string PendingInviteCode;

        /// <summary>查邀請碼：自己的營地 → 轉到那一格；查到 → 營地預覽（加入的那一格）；查不到、蛋還沒開 → 面板顯示原因。</summary>
        void LookupInvite(string code)
        {
            var fb = FirebaseManager.Instance;
            if (fb == null || _busy) return;

            int mine = _items.FindIndex(i => i.kind == Kind.Room && i.roomId == code);
            if (mine >= 0)
            {
                CloseSheet();
                SelectPos(BlockPet.Data.RoomReelRules.PositionOf(mine, _items.Count), snap: false);
                return;
            }

            _busy = true;
            JoinHint("查詢中…", false);
            fb.GetRoomMeta(code, meta =>
            {
                _busy = false;
                if (this == null) return;
                if (meta == null) { JoinHint("找不到這個邀請碼", true); return; }
                // 主角還是蛋的營地不能加入，停在輸入邀請碼（2026-12-10 新手導覽第三版定案，所有入口一樣）
                if (meta.ownerUserId != fb.GetUserId() && !BlockPet.Onboarding.OnboardingRules.JoinAllowed(meta.egg))
                {
                    _busy = true;
                    fb.GetNickname(meta.ownerUserId, owner =>
                    {
                        _busy = false;
                        if (this == null) return;
                        JoinHint(BlockPet.Onboarding.OnboardingRules.EggNotHatched(owner), true);
                    });
                    return;
                }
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
            if (_createSub != null) _createSub.text = "正在確認免費空間名額…";
            var fb = FirebaseManager.Instance;
            if (fb == null)
            {
                if (_createSub != null) _createSub.text = "無法查詢空間名額，請稍後再試";
                return;
            }
            fb.GetOwnedRoomCount((ownedCount, error) =>
            {
                if (this == null || _createSub == null) return;
                if (!string.IsNullOrEmpty(error))
                {
                    _createSub.text = error;
                    return;
                }
                _createSub.text = BlockPet.Feed.PetRosterRules.HasFreeRoomSlot(ownedCount)
                    ? $"免費建立，還有 {BlockPet.Feed.PetRosterRules.FreeRoomSlotsRemaining(ownedCount)} 間免費空間"
                    : $"建立空間需要 {BlockPet.Feed.PetRosterRules.ExtraRoomPrice:N0} 金幣（附免費蛋）";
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
            _enterText.rectTransform.parent.localScale = Vector3.one * k;
        }

        const float SheetContentH = 322f;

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

            // 背景：純米色 #F3EBDD（2026-12-08 半圓轉盤；不用營地模糊圖）
            BuildReelBackground();

            _bottom = DesignRoot("Bottom", top: false);
            _top = DesignRoot("Top", top: true);

            BuildReel();
            BuildProjector();
            BuildReelPet();
            BuildBubble();
            BuildHeader();
            BuildInfo();
            BuildHint();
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

        /// <summary>自訂 Graphic 要先有 CanvasRenderer，否則不會畫，GraphicRaycaster 也會每幀丟例外。</summary>
        static T AddGraphic<T>(RectTransform rt) where T : Graphic
        {
            if (rt.GetComponent<CanvasRenderer>() == null) rt.gameObject.AddComponent<CanvasRenderer>();
            return rt.gameObject.AddComponent<T>();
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

        const float EvoBarW = 160f;

        void BuildInfo()
        {
            _info = Place(_top, "Info", 20, 22, 300, 120); // 2026-12-08 半圓轉盤：深咖啡字、不加陰影
            _infoGroup = _info.gameObject.AddComponent<CanvasGroup>();
            _infoGroup.blocksRaycasts = false;

            _place = Label(_info, 0, 0, 200, 18, "", 12, InkSoft, TextAlignmentOptions.Left);
            _place.enableWordWrapping = false;
            _infoBadge = Place(_info, "Badge", 0, 0, 40, 18);
            _infoBadgeEdge = UIShapes.AddRounded(Place(_infoBadge, "Edge", 0, 2, 0, 0).gameObject, CoralEdge, 8);
            StretchIn(_infoBadgeEdge.rectTransform, 0, 2, 0, -2);
            _infoBadgeBg = UIShapes.AddRounded(Place(_infoBadge, "Fill", 0, 0, 0, 0).gameObject, Coral, 8);
            StretchIn(_infoBadgeBg.rectTransform);
            _infoBadgeText = Label(_infoBadge, 0, 0, 0, 0, "", 11, Color.white, TextAlignmentOptions.Center);
            StretchIn(_infoBadgeText.rectTransform);
            _infoBadge.gameObject.AddComponent<PulseScale>();

            // 寵物名 34（設計稿 Huninn；專案沒有這個字型，先用手牌字型）
            _name = Label(_info, 0, 16, 300, NameH, "", 34, Ink, TextAlignmentOptions.Left);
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

            _heartsRow = Place(_info, "Hearts", 0, 67, 95, 16);
            for (int i = 0; i < _hearts.Length; i++)
            {
                _hearts[i] = Place(_heartsRow, "Heart", i * 19f, 0, 17, 16).gameObject.AddComponent<Image>();
                _hearts[i].preserveAspect = true;
                _hearts[i].raycastTarget = false;
            }

            _want = Place(_info, "Want", 103, 66, 60, 18);
            _wantBg = UIShapes.AddRounded(_want.gameObject, Color.white, 9);
            _wantBg.raycastTarget = false;
            _wantText = Label(_want, 0, 0, 0, 0, "", 11, Ink, TextAlignmentOptions.Center);
            StretchIn(_wantText.rectTransform);
            _wantText.enableWordWrapping = false;

            _evoRow = Place(_info, "Evo", 0, 90, 220, 16);
            var track = Place(_evoRow, "Track", 0, 4, EvoBarW, 8);
            UIShapes.AddRounded(track.gameObject, TrackColor, 4).raycastTarget = false;
            track.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            _evoFill = Place(track, "Fill", 0, 0, 0, 8);
            var seg = Place(_evoFill, "Seg", 0, 0, 0, 8).gameObject.AddComponent<Image>();
            seg.raycastTarget = false;
            _evoSegs.Add(seg);
            _evoText = Label(_evoRow, EvoBarW + 8f, 0, 60, 16, "", 11, InkSoft, TextAlignmentOptions.Left);
            _evoText.enableWordWrapping = false;

            _newText = Label(_info, 0, 67, 280, 40, "", 13, InkSoft, TextAlignmentOptions.TopLeft);
        }

        /// <summary>短暫的結果／錯誤訊息（例：加入失敗、已建立）。平常不顯示操作提示（10-31）。</summary>
        void BuildHint()
        {
            // 半圓轉盤（2026-12-08）：訊息放在資訊區下面、寵物和拍立得上方
            _hint = Label(_top, 20, 114, 190, 36, "", 12, Ink, TextAlignmentOptions.TopLeft);
            _hint.enableWordWrapping = false;
        }

        /// <summary>進去的過場只淡入文字，不覆蓋畫面。</summary>
        void BuildEnterLayer()
        {
            _enterLayer = Stretch(_root, "Entering");
            _enterGroup = _enterLayer.gameObject.AddComponent<CanvasGroup>();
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

        static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
    }
}
