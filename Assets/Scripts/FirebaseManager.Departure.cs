using System;
using System.Collections.Generic;
using BlockPet.Feed;
using Firebase.Database;
using UnityEngine;

/// <summary>
/// 送寵物出發（原「畢業」，設計文件 5.18 ②③，2026-12-04 定案）的資料：
/// - Rooms/{room}/departure：進行中的出發請求（by、at 伺服器時間、eggId、egg、breed、petName、votes/{uid}、waitFrom/{uid}）。
/// - Rooms/{room}/eggBasket/{id}：蛋籃（egg、by、byName、at）；以前買的蛋（Rooms/{room}/shop 的數量）也算在蛋籃裡，顯示「之前買的」。
/// - Rooms/{room}/departures/{id}：出發紀錄（圖鑑歷代、每個成員補看一次送別）。
/// 規則在 GraduationRules；時間一律用伺服器時間（寫入用 ServerValue.Timestamp，判斷用 ServerNowMs）。
/// 收尾：任何成員的 App 看到「全部蓋章或逾時」就用 transaction 搶下請求，只有一台會成功，再把寵物變回蛋（固定品種、任何人能餵）。
/// </summary>
public partial class FirebaseManager
{
    public const string EggFromDeparture = "departure";

    /// <summary>
    /// 追查編輯器 Play 當掉用（2026-12-05）：每個開查詢／監聽的地方記一行（只在編輯器）。
    /// 當掉時 Editor.log 最後一行「[FBListen]」就是最後開的查詢。找到原因後拿掉。
    /// </summary>
    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    static void TraceListen(string what) =>
        Debug.Log($"[FBListen] {what}（執行緒 {System.Threading.Thread.CurrentThread.ManagedThreadId}）");

    // ─── 寵物狀態上的新欄位 ──────────────────────────────────────────

    /// <summary>目前的蛋是出發留下的（任何成員都能餵、孵出固定品種）。</summary>
    public bool IsDepartureEgg => IsEgg && _petState != null && _petState.eggFrom == EggFromDeparture;

    /// <summary>出發留下的蛋固定孵出的品種；不是就 -1。</summary>
    public int EggFixedBreed => IsDepartureEgg ? _petState.eggBreed : -1;

    /// <summary>第幾代（第一代 0）；幼年的家具愛好用它當隨機種子的一部分，每一代重新抽。</summary>
    public int PetGeneration => _petState != null ? _petState.generation : 0;

    /// <summary>這一代從什麼時候開始（伺服器毫秒）；0＝第一代，進化條從營地第一張照片算。</summary>
    public long GenerationStartAt => _petState != null ? _petState.genStartAt : 0;

    /// <summary>寵物出生（孵化）時間（伺服器毫秒）；舊寵物沒有就用營地建立時間；都不知道是 0。</summary>
    public long PetBornAt
    {
        get
        {
            if (_petState != null && _petState.bornAt > 0) return _petState.bornAt;
            var m = _roomMeta;
            if (m != null && DateTime.TryParse(m.createdAt, null, System.Globalization.DateTimeStyles.RoundtripKind, out var dt))
                return new DateTimeOffset(dt.ToUniversalTime()).ToUnixTimeMilliseconds();
            return 0;
        }
    }

    // ─── 出發請求 ────────────────────────────────────────────────

    DatabaseReference _depRef, _basketRef;
    // 要留住同一個 Query 物件：用新建的 Query 去 -= 不會真的移除，舊監聽留在 Firebase 原生層，
    // C# 那邊的 Query 被回收後原生層會崩潰（2026-12-06 Editor 按 Play 後當掉的原因）。
    Query _departedQuery;
    string _depRoom;

    /// <summary>進行中的出發請求；沒有是 null。主執行緒。</summary>
    public GraduationRequest CurrentDeparture { get; private set; }
    public static event Action OnDepartureChanged;

    /// <summary>最新一筆出發紀錄（每個成員補看一次送別用）。</summary>
    public DepartureRecord LatestDeparture { get; private set; }
    public static event Action<DepartureRecord> OnDepartureRecord;

    [Serializable]
    public class DepartureRecord
    {
        public string id;
        public string petName;
        public int breed;
        public string egg;        // 留下的蛋（只放種類，不說品種）
        public long at;           // 出發時間
        public long bornAt;
        public string by;         // 發起人
    }

    /// <summary>蛋籃裡的一顆蛋；legacy＝以前在商店買的（只有數量，沒有誰買的）。</summary>
    public class BasketEgg
    {
        public string key;
        public string egg;
        public string by, byName;
        public long at;
        public bool legacy;
    }

    readonly List<BasketEgg> _basket = new List<BasketEgg>();
    readonly Dictionary<string, int> _legacyEggs = new Dictionary<string, int>();
    public IReadOnlyList<BasketEgg> Basket => _basket;
    public int BasketCount => _basket.Count;
    public static event Action OnBasketChanged;

    List<RoomMemberInfo> _depMembers;
    float _nextDepTick, _nextMemberRefresh;
    bool _finalizing;

    void StartDepartureListening()
    {
        if (dbRef == null || string.IsNullOrEmpty(_roomId)) return;
        if (_depRef != null && _depRoom == _roomId) return;
        StopDepartureListening();
        _depRoom = _roomId;
        TraceListen("出發：departure、eggBasket、departures");
        var room = RoomRoot();
        _depRef = room.Child("departure");
        _depRef.ValueChanged += HandleDepartureChanged;
        _basketRef = room.Child("eggBasket");
        _basketRef.ValueChanged += HandleBasketChanged;
        _departedQuery = room.Child("departures").OrderByKey().LimitToLast(1);
        _departedQuery.ValueChanged += HandleDepartedChanged;
        RefreshLegacyEggs();
    }

    void StopDepartureListening()
    {
        TraceListen("StopDepartureListening");
        if (_depRef != null) _depRef.ValueChanged -= HandleDepartureChanged;
        if (_basketRef != null) _basketRef.ValueChanged -= HandleBasketChanged;
        if (_departedQuery != null) _departedQuery.ValueChanged -= HandleDepartedChanged;
        _depRef = _basketRef = null;
        _departedQuery = null;
        _depRoom = null;
        CurrentDeparture = null;
        LatestDeparture = null;
        _depMembers = null;
        _basket.Clear();
        _legacyEggs.Clear();
    }

    void HandleDepartureChanged(object s, ValueChangedEventArgs e)
    {
        if (e.DatabaseError != null) { Debug.LogWarning("[FirebaseManager] 讀出發請求失敗：" + e.DatabaseError.Message); return; }
        var req = ParseDeparture(e.Snapshot);
        TraceListen(req == null ? "出發請求：沒有" : $"出發請求：有（{req.votes.Count} 票）");
        string room = _depRoom;
        OnMain(() =>
        {
            if (room != _roomId) return;
            CurrentDeparture = req;
            _nextDepTick = 0f;
            _nextMemberRefresh = 0f;
            OnDepartureChanged?.Invoke();
        });
    }

    static GraduationRequest ParseDeparture(DataSnapshot snap)
    {
        if (snap == null || !snap.Exists) return null;
        var r = new GraduationRequest
        {
            by = snap.Child("by").Value?.ToString(),
            at = ToLong(snap.Child("at").Value),
            eggId = snap.Child("eggId").Value?.ToString(),
            egg = snap.Child("egg").Value?.ToString(),
            breed = (int)ToLong(snap.Child("breed").Value),
            petName = snap.Child("petName").Value?.ToString(),
        };
        foreach (var v in snap.Child("votes").Children) r.votes[v.Key] = v.Value?.ToString();
        foreach (var w in snap.Child("waitFrom").Children) r.waitFrom[w.Key] = ToLong(w.Value);
        return string.IsNullOrEmpty(r.by) || r.at <= 0 ? null : r;
    }

    void HandleBasketChanged(object s, ValueChangedEventArgs e)
    {
        if (e.DatabaseError != null) return;
        var list = new List<BasketEgg>();
        if (e.Snapshot != null && e.Snapshot.Exists)
            foreach (var c in e.Snapshot.Children)
            {
                string egg = c.Child("egg").Value?.ToString();
                if (!GraduationRules.IsBasketEgg(egg)) continue;
                list.Add(new BasketEgg
                {
                    key = c.Key, egg = egg,
                    by = c.Child("by").Value?.ToString(), byName = c.Child("byName").Value?.ToString(),
                    at = ToLong(c.Child("at").Value),
                });
            }
        string room = _depRoom;
        OnMain(() =>
        {
            if (room != _roomId) return;
            _basket.Clear();
            _basket.AddRange(list);
            AppendLegacyEggs();
            OnBasketChanged?.Invoke();
        });
    }

    /// <summary>以前在商店買的蛋（Rooms/{room}/shop 的數量）也放進蛋籃顯示。</summary>
    void RefreshLegacyEggs()
    {
        string room = _roomId;
        TraceListen("蛋籃：讀 shop");
        GetRoomShop(shop =>
        {
            if (room != _roomId || shop == null) return;
            _legacyEggs.Clear();
            foreach (var kv in shop) if (GraduationRules.IsBasketEgg(kv.Key) && kv.Value > 0) _legacyEggs[kv.Key] = kv.Value;
            _basket.RemoveAll(b => b.legacy);
            AppendLegacyEggs();
            OnBasketChanged?.Invoke();
        });
    }

    void AppendLegacyEggs()
    {
        foreach (var kv in _legacyEggs)
            for (int i = 0; i < kv.Value; i++)
                _basket.Add(new BasketEgg { key = "legacy:" + kv.Key + ":" + i, egg = kv.Key, legacy = true });
    }

    void HandleDepartedChanged(object s, ValueChangedEventArgs e)
    {
        if (e.DatabaseError != null || e.Snapshot == null || !e.Snapshot.Exists) return;
        DepartureRecord rec = null;
        foreach (var c in e.Snapshot.Children)
        {
            try { rec = JsonUtility.FromJson<DepartureRecord>(c.GetRawJsonValue()); if (rec != null) rec.id = c.Key; } catch { rec = null; }
        }
        string room = _depRoom;
        OnMain(() =>
        {
            if (room != _roomId || rec == null) return;
            LatestDeparture = rec;
            OnDepartureRecord?.Invoke(rec);
        });
    }

    // ─── 蛋籃：商店買蛋放進來 ─────────────────────────────────────────

    /// <summary>商店買了 count 顆蛋：放進蛋籃（誰買的、伺服器時間）。</summary>
    public void AddEggsToBasket(string eggType, int count)
    {
        TraceListen("AddEggsToBasket");
        if (dbRef == null || string.IsNullOrEmpty(_roomId) || !GraduationRules.IsBasketEgg(eggType)) return;
        var updates = new Dictionary<string, object>();
        for (int i = 0; i < Math.Max(1, count); i++)
        {
            string id = RoomRoot().Child("eggBasket").Push().Key;
            updates[id] = new Dictionary<string, object>
            {
                ["egg"] = eggType, ["by"] = GetUserId(), ["byName"] = GetDisplayName(), ["at"] = ServerValue.Timestamp,
            };
        }
        RoomRoot().Child("eggBasket").UpdateChildrenAsync(updates).ContinueWith(t =>
        {
            if (t.IsFaulted) Debug.LogWarning("[FirebaseManager] 放進蛋籃失敗：" + t.Exception?.GetBaseException().Message);
        });
    }

    // ─── 發起、蓋章、取消 ──────────────────────────────────────────

    /// <summary>發起出發（蛋籃挑一顆蛋）。transaction：已經有人發起就失敗。done(ok, 原因) 在主執行緒。</summary>
    public void StartDeparture(BasketEgg egg, string petName, Action<bool, string> done)
    {
        TraceListen("StartDeparture");
        if (dbRef == null || string.IsNullOrEmpty(_roomId) || egg == null) { done?.Invoke(false, "error"); return; }
        string me = GetUserId();
        string room = _roomId;
        int breed = CurrentBreed;
        long now = ServerNowMs;
        bool started = false;
        RoomRoot().Child("departure").RunTransaction(data =>
        {
            if (data.Value != null) { started = false; return TransactionResult.Abort(); }
            data.Value = new Dictionary<string, object>
            {
                ["by"] = me, ["at"] = now, ["eggId"] = egg.key, ["egg"] = egg.egg, ["breed"] = (long)breed, ["petName"] = petName ?? "",
            };
            started = true;
            return TransactionResult.Success(data);
        }).ContinueWith(t =>
        {
            bool ok = started && t.IsCompleted && !t.IsFaulted && !t.IsCanceled;
            OnMain(() =>
            {
                if (room != _roomId) return;
                if (!ok) { done?.Invoke(false, started ? "error" : "exists"); return; }
                SendSystemMessage($"{GetDisplayName()}幫 {petName} 寄出了出發信，留下一顆{EggName(egg.egg)}");
                _nextDepTick = 0f; // 只有一個人的營地：下一幀就收尾
                _nextMemberRefresh = 0f;
                done?.Invoke(true, null);
            });
        });
    }

    /// <summary>蓋章（yes）或「再陪我一陣子」（no：請求取消）。</summary>
    public void VoteDeparture(bool yes, Action<bool> done = null)
    {
        TraceListen("VoteDeparture");
        var req = CurrentDeparture;
        if (dbRef == null || req == null) { done?.Invoke(false); return; }
        string me = GetUserId();
        string room = _roomId;
        long at = req.at;
        if (yes)
        {
            RoomRoot().Child("departure").Child("votes").Child(me).SetValueAsync(GraduationRules.Yes).ContinueWith(t =>
                OnMain(() => { _nextDepTick = 0f; done?.Invoke(!t.IsFaulted); }));
            return;
        }
        // 不出發：同一個請求才刪（免得刪到別人剛發起的新請求）
        RoomRoot().Child("departure").RunTransaction(data =>
        {
            var d = data.Value as Dictionary<string, object>;
            if (d == null || !d.TryGetValue("at", out var a) || ToLong(a) != at) return TransactionResult.Abort();
            data.Value = null;
            return TransactionResult.Success(data);
        }).ContinueWith(t =>
        {
            bool ok = t.IsCompleted && !t.IsFaulted && !t.IsCanceled;
            OnMain(() =>
            {
                if (ok && room == _roomId) SendSystemMessage($"{GetDisplayName()}想再陪 {req.petName} 一陣子，這次不出發了");
                done?.Invoke(ok);
            });
        });
    }

    /// <summary>發起人收回出發信。</summary>
    public void CancelDeparture(Action<bool> done = null)
    {
        TraceListen("CancelDeparture");
        var req = CurrentDeparture;
        if (dbRef == null || req == null || req.by != GetUserId()) { done?.Invoke(false); return; }
        string room = _roomId;
        long at = req.at;
        RoomRoot().Child("departure").RunTransaction(data =>
        {
            var d = data.Value as Dictionary<string, object>;
            if (d == null || !d.TryGetValue("at", out var a) || ToLong(a) != at) return TransactionResult.Abort();
            data.Value = null;
            return TransactionResult.Success(data);
        }).ContinueWith(t =>
        {
            bool ok = t.IsCompleted && !t.IsFaulted && !t.IsCanceled;
            OnMain(() =>
            {
                if (ok && room == _roomId) SendSystemMessage($"{GetDisplayName()}收回了出發信");
                done?.Invoke(ok);
            });
        });
    }

    /// <summary>新成員加入時，進行中的出發請求也要他蓋章：24 小時從加入時算（伺服器時間）。</summary>
    void NoteJoinForDeparture(string roomId)
    {
        TraceListen("NoteJoinForDeparture");
        string uid = GetUserId();
        if (dbRef == null || string.IsNullOrEmpty(roomId) || string.IsNullOrEmpty(uid)) return;
        var dep = dbRef.Child("Rooms").Child(roomId).Child("departure");
        dep.Child("by").GetValueAsync().ContinueWith(t =>
        {
            if (!t.IsCompleted || t.IsFaulted || t.Result == null || !t.Result.Exists) return;
            dep.Child("waitFrom").Child(uid).SetValueAsync(ServerValue.Timestamp);
        });
    }

    // ─── 收尾 ──────────────────────────────────────────────────

    /// <summary>每幀呼叫：有請求時定時看成員和結果，可以出發就收尾。</summary>
    void TickDeparture()
    {
        var req = CurrentDeparture;
        if (req == null || dbRef == null || _finalizing) return;
        if (Time.unscaledTime >= _nextMemberRefresh)
        {
            _nextMemberRefresh = Time.unscaledTime + 60f;
            string room = _roomId;
            GetRoomMembers(room, list => { if (room == _roomId && list != null) { _depMembers = list; _nextDepTick = 0f; OnDepartureChanged?.Invoke(); } });
        }
        if (_depMembers == null || Time.unscaledTime < _nextDepTick) return;
        _nextDepTick = Time.unscaledTime + 10f;
        if (GraduationRules.Outcome(req, MemberIds(), ServerNowMs) == GraduationOutcome.Pass) FinalizeDeparture(req);
    }

    /// <summary>目前營地成員的 uid（出發用；還沒讀到是空的）。</summary>
    public List<string> MemberIds()
    {
        var ids = new List<string>();
        if (_depMembers != null) foreach (var m in _depMembers) ids.Add(m.uid);
        return ids;
    }

    /// <summary>目前營地成員（名字、uid）；送行卡顯示章用。還沒讀到是 null。</summary>
    public IReadOnlyList<RoomMemberInfo> DepartureMembers => _depMembers;

    void FinalizeDeparture(GraduationRequest req)
    {
        TraceListen("FinalizeDeparture");
        _finalizing = true;
        string room = _roomId;
        long at = req.at;
        bool claimed = false;
        // 搶下請求：同一個請求只有一台會成功
        RoomRoot().Child("departure").RunTransaction(data =>
        {
            var d = data.Value as Dictionary<string, object>;
            if (d == null || !d.TryGetValue("at", out var a) || ToLong(a) != at) { claimed = false; return TransactionResult.Abort(); }
            data.Value = null;
            claimed = true;
            return TransactionResult.Success(data);
        }).ContinueWith(t =>
        {
            bool ok = claimed && t.IsCompleted && !t.IsFaulted && !t.IsCanceled;
            OnMain(() =>
            {
                _finalizing = false;
                if (!ok || room != _roomId) return;
                WriteDeparted(room, req);
            });
        });
    }

    /// <summary>出發：寵物變回蛋（固定品種、任何人能餵）、愛心補滿、這一代從現在開始算、清掉進化、蛋籃拿掉那顆蛋、記一筆出發紀錄。</summary>
    void WriteDeparted(string room, GraduationRequest req)
    {
        TraceListen("WriteDeparted");
        long now = ServerNowMs;
        int nextBreed = GraduationRules.BreedForEgg(req.egg);
        var root = $"Rooms/{room}";
        string recId = dbRef.Child("Rooms").Child(room).Child("departures").Push().Key;
        var updates = new Dictionary<string, object>
        {
            [$"{root}/petState/egg"] = EggRules.EggValue,
            [$"{root}/petState/eggFrom"] = EggFromDeparture,
            [$"{root}/petState/eggBreed"] = (long)nextBreed,
            [$"{root}/petState/hearts"] = (double)PetHearts.Max,
            [$"{root}/petState/heartsAt"] = now,
            [$"{root}/petState/genStartAt"] = now,
            [$"{root}/petState/bornAt"] = 0L,
            [$"{root}/petState/generation"] = (long)((_petState != null ? _petState.generation : 0) + 1),
            [$"{root}/evolution"] = null,
            [$"{root}/meta/petName"] = null, // 下一代先叫「新蛋」，孵出來用品種名（2026-12-04）
            [$"{root}/departures/{recId}"] = new Dictionary<string, object>
            {
                ["petName"] = req.petName ?? "", ["breed"] = (long)req.breed, ["egg"] = req.egg ?? "",
                ["at"] = now, ["bornAt"] = PetBornAt, ["by"] = req.by ?? "",
            },
        };
        bool legacy = req.eggId != null && req.eggId.StartsWith("legacy:");
        if (!legacy && !string.IsNullOrEmpty(req.eggId)) updates[$"{root}/eggBasket/{req.eggId}"] = null;
        dbRef.UpdateChildrenAsync(updates).ContinueWith(t =>
        {
            bool ok = t.IsCompleted && !t.IsFaulted && !t.IsCanceled;
            if (!ok) Debug.LogWarning("[FirebaseManager] 出發寫入失敗：" + t.Exception?.GetBaseException().Message);
            OnMain(() =>
            {
                if (!ok) return;
                if (legacy) UseRoomShopItem(req.egg, _ => RefreshLegacyEggs()); // 以前買的蛋：商店數量 −1
                SendSystemMessage($"大家都蓋章了！{req.petName} 出發去冒險，留下一顆{EggName(req.egg)}");
                GameAnalytics.Log(BlockPet.Data.AnalyticsEvents.PetGraduate(room, req.breed));
            });
        });
    }

    /// <summary>蛋的名字（只說蛋，不說品種）。</summary>
    public static string EggName(string eggType) => BlockPet.UI.Market.MarketCatalog.Get(eggType)?.name ?? "蛋";

    // ─── 聊天室系統訊息 ──────────────────────────────────────────

    /// <summary>聊天室的系統訊息（置中灰色泡泡；出發相關）。</summary>
    public void SendSystemMessage(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        SendChatMessage(new ChatMessage("", text) { kind = ChatMessage.KindSystem, senderId = "" });
    }
}
