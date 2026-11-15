using System;
using System.Collections.Generic;
using UnityEngine;
using Firebase.Database;

namespace BlockPet.Decoration
{
    public class DecorationManager : MonoBehaviour
    {
        public static DecorationManager Instance;

        // ─── Inspector ─────────────────────────────────────────────────

        [Header("References")]
        [SerializeField] DecorationDatabase database;
        [Tooltip("Prefab with SpriteRenderer + DecorationObject")]
        [SerializeField] GameObject decorationObjectPrefab;
        [SerializeField] Transform decorationContainer;

        // ─── State ─────────────────────────────────────────────────────

        DatabaseReference _decorRef;
        DatabaseReference _editingByRef;
        string _localUserId;
        string _roomId = "";

        readonly Dictionary<string, DecorationObject> _spawned = new Dictionary<string, DecorationObject>();
        readonly Queue<Action> _mainQueue = new Queue<Action>();

        bool _isListening;
        bool _isEditLockHeld;
        public bool IsEditLockHeld => _isEditLockHeld;
        public bool IsListening => _isListening;
        /// <summary>目前空間擺了幾件裝飾（商店顯示「營地空位」用）。</summary>
        public int PlacedCount => _spawned.Count;
        /// <summary>目前空間的家具（decorId → 物件）。</summary>
        public IReadOnlyDictionary<string, DecorationObject> Spawned => _spawned;
        public DecorationDatabase Database => database;

        /// <summary>這個營地的格子表（設計文件 5.28；Resources/Camp/CampGrid_{SceneId}）。</summary>
        public CampGrid Grid
        {
            get
            {
                if (_grid == null) _grid = CampGrid.Load(SceneId) ?? CampGrid.Load(PetDefaultScene()) ?? CampGrid.Load(CampSceneRules.Default);
                return _grid;
            }
        }
        CampGrid _grid;

        /// <summary>
        /// 營地背景（2026-11-15 使用者決定：佈置裡的「環境」分類換，營地大家看到一樣）。
        /// 存在 Rooms/{room}/campScene；沒存過＝森林。背景圖在格子表的 background（CampBackground 換圖）。
        /// </summary>
        public string SceneId { get; private set; } = CampSceneRules.Default;
        /// <summary>背景換了（格子表跟著換）。</summary>
        public event Action OnSceneChanged;
        DatabaseReference _sceneRef;

        /// <summary>家具擺好、移動、收回時（佈置畫面重算格子用）。</summary>
        public event Action OnLayoutChanged;

        /// <summary>Fired right after a brand-new decoration is instantiated and Init()'d (not on position updates).</summary>
        public event Action<DecorationObject, DecorationItem> OnDecorationSpawned;
        /// <summary>Fired right before a decoration's GameObject is destroyed locally (deleted by anyone in the room).</summary>
        public event Action<string> OnDecorationRemoved;

        // ─── Lifecycle ─────────────────────────────────────────────────

        void Awake()
        {
            if (Instance != null) { Destroy(gameObject); return; }
            Instance = this;
        }

        void Start()
        {
            // Firebase 初始化是非同步的，訂閱登入成功事件確保 roomId 拿到後再開始監聽
            FirebaseManager.OnLoginSuccess += OnFirebaseReady;
            // 切換房間時跟著換監聽，並清掉上一個房間的家具
            FirebaseManager.OnRoomChanged += OnRoomChanged;
            // 品種決定背景（魚住水族館）：寵物狀態載入或開蛋後重新選背景（2026-11-15）
            FirebaseManager.OnPetStateApplied += ReapplyScene;

            // 若已登入（重新進主頁）直接啟動
            string roomId = FirebaseManager.Instance?.RoomId ?? "";
            if (!string.IsNullOrEmpty(roomId))
                StartListening(roomId);
        }

        void OnFirebaseReady(bool success)
        {
            if (!success) return;
            string roomId = FirebaseManager.Instance?.RoomId ?? "";
            if (!string.IsNullOrEmpty(roomId) && !_isListening)
                StartListening(roomId);
        }

        void OnRoomChanged()
        {
            string roomId = FirebaseManager.Instance?.RoomId ?? "";
            if (string.IsNullOrEmpty(roomId))
            {
                ReleaseEditLock();
                StopListening();
                ClearSpawned();
                _roomId = "";
                return;
            }
            StartListening(roomId);
        }

        void Update()
        {
            lock (_mainQueue)
                while (_mainQueue.Count > 0) _mainQueue.Dequeue()?.Invoke();
        }

        void OnDestroy()
        {
            FirebaseManager.OnLoginSuccess -= OnFirebaseReady;
            FirebaseManager.OnRoomChanged -= OnRoomChanged;
            FirebaseManager.OnPetStateApplied -= ReapplyScene;
            StopListening();
            if (Instance == this) Instance = null;
        }

        // ─── Listening ─────────────────────────────────────────────────

        public void StartListening(string roomId)
        {
            // 已在監聽同一個房間：不要重開（同路徑立刻 unlisten + listen 會觸發 Firebase desktop 斷言）
            if (_isListening && roomId == _roomId) return;
            if (_isListening) StopListening();

            if (roomId != _roomId)
            {
                ReleaseEditLock();   // 用舊房間的 editingBy ref 釋放
                ClearSpawned();
                _storedScene = null;
                ApplyScene(null); // 新房間的背景讀到之前先用寵物的預設背景
            }
            _roomId = roomId;

            _localUserId = FirebaseManager.Instance?.GetUserId() ?? "";

            var roomRef = FirebaseDatabase.DefaultInstance.GetReference("Rooms").Child(roomId);
            _decorRef      = roomRef.Child("decorations");
            _editingByRef  = roomRef.Child("editingBy");
            _sceneRef      = roomRef.Child("campScene");
            _sceneRef.ValueChanged += OnSceneValue;

            _decorRef.ChildAdded   += OnChildAdded;
            _decorRef.ChildChanged += OnChildChanged;
            _decorRef.ChildRemoved += OnChildRemoved;
            _isListening = true;
        }

        public void StopListening()
        {
            if (!_isListening || _decorRef == null) return;
            _decorRef.ChildAdded   -= OnChildAdded;
            _decorRef.ChildChanged -= OnChildChanged;
            _decorRef.ChildRemoved -= OnChildRemoved;
            if (_sceneRef != null) _sceneRef.ValueChanged -= OnSceneValue;
            _isListening = false;
        }

        // ─── 營地背景 ──────────────────────────────────────────────────

        void OnSceneValue(object sender, ValueChangedEventArgs e)
        {
            if (e.DatabaseError != null) { Debug.LogWarning($"[DecorationManager] campScene error: {e.DatabaseError}"); return; }
            string room = e.Snapshot?.Reference?.Parent?.Key;
            string id = e.Snapshot?.Value?.ToString();
            lock (_mainQueue) _mainQueue.Enqueue(() => { if (_isListening && room == _roomId) ApplyScene(id); });
        }

        string _storedScene; // Firebase 上存的 campScene（沒存過是 null）

        /// <summary>目前寵物的種類（dog／fish）。</summary>
        public static string PetKind() => BlockPet.Feed.PetBreeds.Kind(FirebaseManager.Instance != null ? FirebaseManager.Instance.CurrentBreed : 0);

        /// <summary>目前寵物沒存過背景時用的背景（狗 forest、魚 aquarium）。</summary>
        public static string PetDefaultScene() => BlockPet.Feed.PetBreeds.DefaultScene(FirebaseManager.Instance != null ? FirebaseManager.Instance.CurrentBreed : 0);

        void ReapplyScene()
        {
            if (FirebaseManager.Instance != null && FirebaseManager.Instance.RoomId == _roomId) ApplyScene(_storedScene);
        }

        /// <summary>
        /// 本地換成這個背景的格子表，家具照新格子表重新擺（格子座標不變）。
        /// 存的背景不是給目前寵物用的（或沒存過）就用寵物的預設背景（2026-11-15：背景照寵物分）。
        /// </summary>
        void ApplyScene(string stored)
        {
            _storedScene = stored;
            string fallback = PetDefaultScene();
            var g = string.IsNullOrEmpty(stored) ? null : CampGrid.Load(stored);
            string sceneId = g != null && BlockPet.Feed.PetBreeds.KindMatches(g.petKind, PetKind()) ? stored : fallback;
            if (sceneId == SceneId && _grid != null) return;
            if (g == null || g.sceneId != sceneId) g = CampGrid.Load(sceneId);
            if (g == null) { sceneId = CampSceneRules.Default; g = CampGrid.Load(sceneId); }
            SceneId = sceneId;
            _grid = g;
            if (g != null)
                foreach (var kv in _spawned)
                    if (kv.Value != null) DecorationLayout.Apply(kv.Value, database.GetById(kv.Value.ItemId), g);
            OnSceneChanged?.Invoke();
            OnLayoutChanged?.Invoke();
        }

        /// <summary>
        /// 換營地背景（佈置的「環境」分類）：新格子表放不下的家具自動收起來（2026-11-15 暫定，回傳收了幾件），
        /// 背景和收起來的家具一次寫進 Firebase，營地成員一起換。owned＝營地買過的商品（擴建格子用）。
        /// </summary>
        public void SetScene(string sceneId, ICollection<string> owned, Action<bool, int> onDone)
        {
            var g = CampGrid.Load(sceneId);
            if (g == null || _decorRef == null) { onDone?.Invoke(false, 0); return; }
            var placed = new List<(string id, Cell anchor, int w, int d)>();
            foreach (var kv in _spawned)
            {
                var o = kv.Value;
                if (o == null || !o.HasGrid) continue;
                var it = database.GetById(o.ItemId);
                if (it == null || it.hangPoint) continue;
                placed.Add((kv.Key, o.Anchor, Mathf.Max(1, it.footprintW), Mathf.Max(1, it.footprintD)));
            }
            var away = CampSceneRules.ToPutAway(placed, g.ActiveCells(owned), g.ActiveBlocked(owned));

            var data = new Dictionary<string, object> { { "campScene", sceneId } };
            foreach (var id in away)
            {
                if (_spawned.TryGetValue(id, out var o) && o != null) o.SetGrid(false, default);
                data[$"decorations/{id}/gi"] = null;
                data[$"decorations/{id}/gj"] = null;
            }
            ApplyScene(sceneId);
            _decorRef.Parent.UpdateChildrenAsync(data).ContinueWith(task =>
            {
                bool ok = !task.IsFaulted && !task.IsCanceled;
                lock (_mainQueue) _mainQueue.Enqueue(() => onDone?.Invoke(ok, away.Count));
            });
        }

        // ─── Firebase → scene ──────────────────────────────────────────

        void OnChildAdded(object sender, ChildChangedEventArgs e)
        {
            if (e.DatabaseError != null) { Debug.LogWarning($"[DecorationManager] ChildAdded error: {e.DatabaseError}"); return; }
            var snap = e.Snapshot;
            lock (_mainQueue) _mainQueue.Enqueue(() => { if (IsCurrentRoom(snap)) SpawnOrUpdate(snap); });
        }

        void OnChildChanged(object sender, ChildChangedEventArgs e)
        {
            if (e.DatabaseError != null) { Debug.LogWarning($"[DecorationManager] ChildChanged error: {e.DatabaseError}"); return; }
            var snap = e.Snapshot;
            lock (_mainQueue) _mainQueue.Enqueue(() => { if (IsCurrentRoom(snap)) SpawnOrUpdate(snap); });
        }

        void OnChildRemoved(object sender, ChildChangedEventArgs e)
        {
            if (e.DatabaseError != null) { Debug.LogWarning($"[DecorationManager] ChildRemoved error: {e.DatabaseError}"); return; }
            var snap = e.Snapshot;
            lock (_mainQueue) _mainQueue.Enqueue(() => { if (IsCurrentRoom(snap)) RemoveLocal(snap.Key); });
        }

        /// <summary>丟掉切換房間前就排進佇列的舊房間事件（路徑為 Rooms/{roomId}/decorations/{decorId}）。</summary>
        bool IsCurrentRoom(DataSnapshot snap)
        {
            string room = snap?.Reference?.Parent?.Parent?.Key;
            return _isListening && room == _roomId;
        }

        void ClearSpawned()
        {
            foreach (var kvp in _spawned)
            {
                if (kvp.Value == null) continue;
                kvp.Value.OnDeleteRequested -= HandleDeleteRequested;
                OnDecorationRemoved?.Invoke(kvp.Key);
                Destroy(kvp.Value.gameObject);
            }
            _spawned.Clear();
        }

        void SpawnOrUpdate(DataSnapshot snap)
        {
            string decorId      = snap.Key;
            string itemId       = snap.Child("itemId").Value?.ToString() ?? "";
            float  x            = ParseFloat(snap.Child("x").Value);
            float  y            = ParseFloat(snap.Child("y").Value);
            float  rotation     = ParseFloat(snap.Child("rotation").Value);
            int    sortingOrder = ParseInt(snap.Child("sortingOrder").Value);
            string placedBy     = snap.Child("placedBy").Value?.ToString() ?? "";
            bool   hasGrid      = snap.HasChild("gi") && snap.HasChild("gj");
            var    anchor       = new Cell(ParseInt(snap.Child("gi").Value), ParseInt(snap.Child("gj").Value));

            DecorationItem item = database.GetById(itemId);
            if (item == null) { Debug.LogWarning($"[DecorationManager] Unknown itemId: {itemId}"); return; }

            if (_spawned.TryGetValue(decorId, out var existing))
            {
                existing.transform.position = new Vector3(x, y, 0f);
                existing.transform.rotation = Quaternion.Euler(0f, 0f, rotation);
                existing.GetComponent<SpriteRenderer>().sortingOrder = sortingOrder;
                existing.SetGrid(hasGrid, anchor);
                DecorationLayout.Apply(existing, item, Grid);
                OnLayoutChanged?.Invoke();
            }
            else
            {
                var go = Instantiate(decorationObjectPrefab,
                                     new Vector3(x, y, 0f),
                                     Quaternion.Euler(0f, 0f, rotation),
                                     decorationContainer);
                go.name = $"Decor_{decorId}";
                go.transform.localScale = Vector3.one * item.worldScale;
                var obj = go.GetComponent<DecorationObject>();
                obj.Init(decorId, itemId, placedBy, item.worldSprite, sortingOrder);
                obj.OnDeleteRequested += HandleDeleteRequested;
                obj.SetGrid(hasGrid, anchor);
                DecorationLayout.Apply(obj, item, Grid);
                _spawned[decorId] = obj;
                OnDecorationSpawned?.Invoke(obj, item);
                OnLayoutChanged?.Invoke();
            }
        }

        void RemoveLocal(string decorId)
        {
            if (!_spawned.TryGetValue(decorId, out var obj)) return;
            obj.OnDeleteRequested -= HandleDeleteRequested;
            OnDecorationRemoved?.Invoke(decorId);
            Destroy(obj.gameObject);
            _spawned.Remove(decorId);
            OnLayoutChanged?.Invoke();
        }

        void HandleDeleteRequested(DecorationObject obj)
        {
            RemoveDecoration(obj.DecorId, null);
        }

        // ─── Place ─────────────────────────────────────────────────────

        /// <summary>
        /// Deducts coins and writes to Firebase.
        /// onDone receives (success, decorId) — decorId is null on failure.
        /// </summary>
        public void PlaceDecoration(DecorationItem item, Vector3 worldPos, float rotation,
                                    int sortingOrder, Action<bool, string> onDone)
        {
            var newRef  = _decorRef.Push();
            string decorId = newRef.Key;

            var data = new Dictionary<string, object>
            {
                { "itemId",       item.itemId },
                { "x",            worldPos.x  },
                { "y",            worldPos.y  },
                { "rotation",     rotation    },
                { "sortingOrder", sortingOrder },
                { "placedBy",     _localUserId },
                { "createdAt",    DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }
            };

            newRef.SetValueAsync(data).ContinueWith(task =>
            {
                bool ok = !task.IsFaulted && !task.IsCanceled;
                lock (_mainQueue) _mainQueue.Enqueue(() =>
                {
                    onDone?.Invoke(ok, ok ? decorId : null);
                });
            });
        }

        // ─── 格子（設計文件 5.28）─────────────────────────────────────────

        /// <summary>新家具擺到格子上（從「還沒擺出來的家具」）：寫格子座標，x、y 也寫（舊版相容）。</summary>
        public void PlaceOnGrid(DecorationItem item, Cell anchor, Action<bool, string> onDone)
        {
            var newRef = _decorRef.Push();
            string decorId = newRef.Key;
            var world = DecorationLayout.FootWorld(item, anchor, Grid);
            var data = new Dictionary<string, object>
            {
                { "itemId", item.itemId }, { "gi", anchor.i }, { "gj", anchor.j },
                { "x", world.x }, { "y", world.y }, { "rotation", 0f },
                { "sortingOrder", 0 }, { "placedBy", _localUserId },
                { "createdAt", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() },
            };
            newRef.SetValueAsync(data).ContinueWith(task =>
            {
                bool ok = !task.IsFaulted && !task.IsCanceled;
                lock (_mainQueue) _mainQueue.Enqueue(() => onDone?.Invoke(ok, ok ? decorId : null));
            });
        }

        /// <summary>家具移到另一格（或舊的自由擺放家具第一次擺到格子上）。本地先移好，其他成員收到 ChildChanged 跟著移。</summary>
        public void MoveOnGrid(string decorId, Cell anchor, Action<bool> onDone)
        {
            if (!_spawned.TryGetValue(decorId, out var obj)) { onDone?.Invoke(false); return; }
            var item = database.GetById(obj.ItemId);
            var world = DecorationLayout.FootWorld(item, anchor, Grid);
            obj.SetGrid(true, anchor);
            DecorationLayout.Apply(obj, item, Grid);
            OnLayoutChanged?.Invoke();
            var data = new Dictionary<string, object> { { "gi", anchor.i }, { "gj", anchor.j }, { "x", world.x }, { "y", world.y } };
            _decorRef.Child(decorId).UpdateChildrenAsync(data).ContinueWith(task =>
            {
                bool ok = !task.IsFaulted && !task.IsCanceled;
                lock (_mainQueue) _mainQueue.Enqueue(() => onDone?.Invoke(ok));
            });
        }

        /// <summary>
        /// 收起來（設計文件 5.28 ④-5，2026-11-09）：家具從場上收回「還沒擺出來的家具」——拿掉格子座標（gi、gj），
        /// 佔的格子空出來；資料還在（買過的家具不會不見），營地成員收到 ChildChanged 一起看到。本地先收好。
        /// </summary>
        public void PutAway(string decorId, Action<bool> onDone)
        {
            if (!_spawned.TryGetValue(decorId, out var obj)) { onDone?.Invoke(false); return; }
            obj.SetGrid(false, default);
            DecorationLayout.Apply(obj, database.GetById(obj.ItemId), Grid); // 沒有格子座標：藏起來
            OnLayoutChanged?.Invoke();
            var data = new Dictionary<string, object> { { "gi", null }, { "gj", null } };
            _decorRef.Child(decorId).UpdateChildrenAsync(data).ContinueWith(task =>
            {
                bool ok = !task.IsFaulted && !task.IsCanceled;
                lock (_mainQueue) _mainQueue.Enqueue(() => onDone?.Invoke(ok));
            });
        }

        /// <summary>
        /// 這件家具現在擺在營地上幾個（有格子座標的才算）。家具效果（5.18 家具愛好、照片畫架的大照片等）一律用這個判斷：
        /// 收起來的家具不算，擺出來才有效（5.28 ④-5）。
        /// </summary>
        public int CountOnCamp(string itemId)
        {
            int n = 0;
            foreach (var kv in _spawned) if (kv.Value != null && kv.Value.HasGrid && kv.Value.ItemId == itemId) n++;
            return n;
        }

        public string LocalUserId => _localUserId;

        // ─── Move ──────────────────────────────────────────────────────

        /// <summary>佈置模式拖曳完放開時寫回新位置（本地已經先移好，其他成員收到 ChildChanged 跟著移）。</summary>
        public void MoveDecoration(string decorId, Vector3 worldPos, Action<bool> onDone)
        {
            var data = new Dictionary<string, object> { { "x", worldPos.x }, { "y", worldPos.y } };
            _decorRef.Child(decorId).UpdateChildrenAsync(data).ContinueWith(task =>
            {
                bool ok = !task.IsFaulted && !task.IsCanceled;
                lock (_mainQueue) _mainQueue.Enqueue(() => onDone?.Invoke(ok));
            });
        }

        // ─── Remove ────────────────────────────────────────────────────

        public void RemoveDecoration(string decorId, Action<bool> onDone)
        {
            _decorRef.Child(decorId).RemoveValueAsync().ContinueWith(task =>
            {
                bool ok = !task.IsFaulted && !task.IsCanceled;
                lock (_mainQueue) _mainQueue.Enqueue(() => onDone?.Invoke(ok));
            });
        }

        // ─── Edit lock ─────────────────────────────────────────────────

        public void AcquireEditLock(Action<bool> onResult)
        {
            if (_editingByRef == null)
            {
                Debug.LogWarning("[DecorationManager] AcquireEditLock called before StartListening.");
                onResult?.Invoke(false);
                return;
            }
            _editingByRef.GetValueAsync().ContinueWith(readTask =>
            {
                if (readTask.IsFaulted || readTask.IsCanceled)
                {
                    lock (_mainQueue) _mainQueue.Enqueue(() => onResult?.Invoke(false));
                    return;
                }

                string holder = readTask.Result.Value?.ToString() ?? "";
                bool free = string.IsNullOrEmpty(holder) || holder == _localUserId;

                if (!free)
                {
                    lock (_mainQueue) _mainQueue.Enqueue(() => onResult?.Invoke(false));
                    return;
                }

                _editingByRef.SetValueAsync(_localUserId).ContinueWith(writeTask =>
                {
                    bool ok = !writeTask.IsFaulted && !writeTask.IsCanceled;
                    lock (_mainQueue) _mainQueue.Enqueue(() =>
                    {
                        _isEditLockHeld = ok;
                        onResult?.Invoke(ok);
                    });
                });
            });
        }

        public void ReleaseEditLock()
        {
            if (!_isEditLockHeld) return;
            _editingByRef.SetValueAsync(null);
            _isEditLockHeld = false;
        }

        // ─── Edit mode propagation ─────────────────────────────────────

        public void SetAllDecorationsEditMode(bool editing)
        {
            foreach (var kvp in _spawned)
            {
                bool canDelete = kvp.Value.PlacedBy == _localUserId;
                kvp.Value.SetEditMode(editing, canDelete);
            }
        }

        // ─── Helpers ───────────────────────────────────────────────────

        static float ParseFloat(object v) =>
            v != null && float.TryParse(v.ToString(),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float r) ? r : 0f;

        static int ParseInt(object v) =>
            v != null && int.TryParse(v.ToString(), out int r) ? r : 0;
    }
}
