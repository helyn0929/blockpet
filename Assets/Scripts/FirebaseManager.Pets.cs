using System;
using System.Collections.Generic;
using BlockPet.Feed;
using Firebase.Database;
using UnityEngine;

/// <summary>
/// 多隻寵物、多塊地（設計文件 5.18 ⓪，2026-12-07；計畫 docs/superpowers/plans/2026-12-07-multi-pet-lands.md）。
///
/// 資料：
/// - Rooms/{營地}/pets/{petId}：每隻寵物一份（breed、name、land、bornAt、egg…、evolution、outfit、hearts…）。
/// - Rooms/{營地}/lands/{landId}：每塊地一份（order、scene、pet）。第 1 塊地（l1）的背景還是 campScene。
/// - Rooms/{營地}/schema = 2：已經搬成多寵物。
///
/// 主角（第 1 塊地的寵物）照舊用 petState、evolution、outfit、meta/petName（餵食、愛心、進化、明信片、轉盤、小工具都不用改）；
/// petState.petId 記主角是哪一隻。換主角時把舊主角的這些資料存回 pets/{舊主角}，新主角的資料搬進來（一次 UpdateChildren）。
/// 所以 pets/{主角} 裡的愛心、進化等欄位可能是舊的：讀的時候用 <see cref="PetView"/>，主角會換成即時資料。
/// </summary>
public partial class FirebaseManager
{
    public class PetInfo
    {
        public string id;
        public int breed;
        public string name;
        public string land = "";
        public string egg, eggFrom;
        public int eggBreed;
        public long bornAt, heartsAt, genStartAt, createdAt, mainAt;
        public float hearts = PetHearts.Max;
        public int startingPhotoCount, generation;
        public EvolutionRecord evolution;
        public Dictionary<string, string> outfit = new Dictionary<string, string>();

        public bool IsEgg => EggRules.IsEgg(egg);
        public string DisplayName => !string.IsNullOrWhiteSpace(name) ? name.Trim() : IsEgg ? "新蛋" : PetBreeds.Name(breed);
    }

    public class LandInfo
    {
        public string id;
        public int order;
        public string scene;
        public string pet = "";
    }

    public const int RosterSchema = 2;

    DatabaseReference _petsRef, _landsRef;
    string _rosterRoom;
    bool _petsLoaded, _landsLoaded, _migrating;
    readonly Dictionary<string, PetInfo> _pets = new Dictionary<string, PetInfo>();
    readonly List<LandInfo> _lands = new List<LandInfo>();

    /// <summary>寵物或地變了（主執行緒）。</summary>
    public static event Action OnRosterChanged;

    /// <summary>pets、lands 都讀到了，而且已經搬成多寵物。</summary>
    public bool RosterReady => _petsLoaded && _landsLoaded && _lands.Count > 0;

    /// <summary>主角是哪一隻（petState.petId；舊資料沒有就是 p1）。</summary>
    /// <summary>現在的主角從什麼時候開始當主角（伺服器毫秒；舊資料 0）。之前就進化過的不要再補播進化。</summary>
    public long MainSince => _petState != null ? _petState.mainAt : 0;

    /// <summary>
    /// 主角是營地的第一顆蛋（新空間，還沒有別的寵物）：營地用素色底、不能佈置（2026-11-15）。
    /// 已經有寵物的營地孵蛋籃的蛋時不是：背景和家具照常（2026-12-07 修：原本孵蛋時整個營地變素色底、家具還在）。
    /// </summary>
    public bool IsFirstEgg
    {
        get
        {
            if (!IsEgg) return false;
            string main = MainPetId;
            foreach (var kv in _pets) if (kv.Key != main && !kv.Value.IsEgg) return false;
            return true;
        }
    }

    public string MainPetId => _petState != null && !string.IsNullOrEmpty(_petState.petId) ? _petState.petId : PetRosterRules.LegacyPetId;

    /// <summary>照順序排好的地；還沒讀到時只有第 1 塊。</summary>
    public IReadOnlyList<LandInfo> Lands
    {
        get
        {
            if (_lands.Count > 0) return _lands;
            return new List<LandInfo> { new LandInfo { id = PetRosterRules.MainLand, order = 1, pet = MainPetId } };
        }
    }

    /// <summary>全部寵物（主角用即時資料）。</summary>
    public List<PetInfo> AllPets()
    {
        var list = new List<PetInfo>();
        foreach (var kv in _pets) list.Add(PetView(kv.Key));
        if (!_pets.ContainsKey(MainPetId) && _petState != null) list.Add(PetView(MainPetId));
        return list;
    }

    /// <summary>某一隻寵物；主角的品種、名字、愛心、進化、穿搭換成即時資料。找不到回 null。</summary>
    public PetInfo PetView(string petId)
    {
        if (string.IsNullOrEmpty(petId)) return null;
        _pets.TryGetValue(petId, out var p);
        if (petId != MainPetId || _petState == null) return p;
        var st = _petState;
        var v = new PetInfo
        {
            id = petId,
            breed = st.petIndex,
            name = CurrentPetName,
            land = PetRosterRules.MainLand,
            egg = st.egg, eggFrom = st.eggFrom, eggBreed = st.eggBreed,
            bornAt = st.bornAt, hearts = Mathf.Max(0f, GetRoomHeartsNow()), heartsAt = st.heartsAt,
            startingPhotoCount = st.startingPhotoCount, genStartAt = st.genStartAt, generation = st.generation,
            evolution = CurrentEvolution,
            createdAt = p != null ? p.createdAt : 0,
            mainAt = st.mainAt,
        };
        foreach (var kv in _worn) v.outfit[kv.Key] = kv.Value;
        return v;
    }

    /// <summary>站在這塊地上的寵物；空地回 null。</summary>
    public PetInfo PetOnLand(string landId)
    {
        foreach (var l in Lands) if (l.id == landId) return string.IsNullOrEmpty(l.pet) ? null : PetView(l.pet);
        return null;
    }

    public int LandNumber(string landId) => PetRosterRules.LandNumber(ToRosterLands(), landId);

    List<RosterLand> ToRosterLands()
    {
        var list = new List<RosterLand>();
        foreach (var l in Lands) list.Add(new RosterLand { id = l.id, order = l.order, pet = l.pet ?? "" });
        return list;
    }

    List<RosterPet> ToRosterPets()
    {
        var list = new List<RosterPet>();
        foreach (var p in AllPets()) if (p != null) list.Add(new RosterPet { id = p.id, breed = p.breed, land = p.land ?? "", egg = p.IsEgg });
        return list;
    }

    // ─── 監聽 ────────────────────────────────────────────────────

    void StartRosterListening()
    {
        if (dbRef == null || string.IsNullOrEmpty(_roomId)) return;
        if (_petsRef != null && _rosterRoom == _roomId) return;
        StopRosterListening();
        _rosterRoom = _roomId;
        TraceListen("寵物小屋：pets、lands");
        StartOutfit(); // 換主角要存回穿搭：穿搭一定要在聽
        _petsRef = RoomRoot().Child("pets");
        _petsRef.ValueChanged += HandlePetsChanged;
        _landsRef = RoomRoot().Child("lands");
        _landsRef.ValueChanged += HandleLandsChanged;
    }

    void StopRosterListening()
    {
        if (_petsRef != null) _petsRef.ValueChanged -= HandlePetsChanged;
        if (_landsRef != null) _landsRef.ValueChanged -= HandleLandsChanged;
        _petsRef = _landsRef = null;
        _rosterRoom = null;
        _petsLoaded = _landsLoaded = false;
        bool had = _pets.Count > 0 || _lands.Count > 0;
        _pets.Clear();
        _lands.Clear();
        if (had) OnRosterChanged?.Invoke();
    }

    void HandlePetsChanged(object s, ValueChangedEventArgs e)
    {
        if (e.DatabaseError != null) { Debug.LogWarning("[FirebaseManager] 讀寵物失敗：" + e.DatabaseError.Message); return; }
        var next = new Dictionary<string, PetInfo>();
        if (e.Snapshot != null && e.Snapshot.Exists)
            foreach (var c in e.Snapshot.Children)
            {
                var p = ParsePet(c.Key, c.Value as Dictionary<string, object>);
                if (p != null) next[c.Key] = p;
            }
        string room = _rosterRoom;
        OnMain(() =>
        {
            if (room != _rosterRoom) return;
            _pets.Clear();
            foreach (var kv in next) _pets[kv.Key] = kv.Value;
            _petsLoaded = true;
            OnRosterChanged?.Invoke();
            EnsureRosterSchema();
        });
    }

    void HandleLandsChanged(object s, ValueChangedEventArgs e)
    {
        if (e.DatabaseError != null) { Debug.LogWarning("[FirebaseManager] 讀地失敗：" + e.DatabaseError.Message); return; }
        var next = new List<LandInfo>();
        if (e.Snapshot != null && e.Snapshot.Exists)
            foreach (var c in e.Snapshot.Children)
            {
                var d = c.Value as Dictionary<string, object>;
                if (d == null) continue;
                next.Add(new LandInfo
                {
                    id = c.Key,
                    order = (int)ReadLong(d, "order"),
                    scene = d.TryGetValue("scene", out var sc) ? sc?.ToString() : null,
                    pet = d.TryGetValue("pet", out var pt) ? pt?.ToString() ?? "" : "",
                });
            }
        next.Sort((a, b) => a.order.CompareTo(b.order));
        string room = _rosterRoom;
        OnMain(() =>
        {
            if (room != _rosterRoom) return;
            _lands.Clear();
            _lands.AddRange(next);
            _landsLoaded = true;
            OnRosterChanged?.Invoke();
            EnsureRosterSchema();
        });
    }

    static PetInfo ParsePet(string id, Dictionary<string, object> d)
    {
        if (d == null) return null;
        var p = new PetInfo
        {
            id = id,
            breed = (int)ReadLong(d, "breed"),
            name = d.TryGetValue("name", out var n) ? n?.ToString() : null,
            land = d.TryGetValue("land", out var l) ? l?.ToString() ?? "" : "",
            egg = d.TryGetValue("egg", out var eg) ? eg?.ToString() : null,
            eggFrom = d.TryGetValue("eggFrom", out var ef) ? ef?.ToString() : null,
            eggBreed = (int)ReadLong(d, "eggBreed"),
            bornAt = ReadLong(d, "bornAt"),
            heartsAt = ReadLong(d, "heartsAt"),
            genStartAt = ReadLong(d, "genStartAt"),
            createdAt = ReadLong(d, "createdAt"),
            mainAt = ReadLong(d, "mainAt"),
            hearts = d.ContainsKey("hearts") ? ReadFloat(d, "hearts") : PetHearts.Max,
            startingPhotoCount = (int)ReadLong(d, "startingPhotoCount"),
            generation = (int)ReadLong(d, "generation"),
            evolution = ParseEvolution(d.TryGetValue("evolution", out var ev) ? ev as Dictionary<string, object> : null),
        };
        if (d.TryGetValue("outfit", out var o) && o is Dictionary<string, object> od)
            foreach (var kv in od) if (kv.Value is string s && !string.IsNullOrEmpty(s)) p.outfit[kv.Key] = s;
        return p;
    }

    // ─── 舊營地搬成多寵物 ─────────────────────────────────────────────

    /// <summary>
    /// 舊營地（還沒有 lands）：第一個打開的成員把現在的寵物變成 pets/p1、站在 lands/l1。
    /// 先用交易搶 schema（只有一台會搬），再一次寫好。以前買過大草地（背景）不多給地（2026-12-07 使用者改：買背景跟買地不一樣）。
    /// 舊的 petState、evolution、outfit、campScene 不動（主角照舊用它們）。
    /// </summary>
    void EnsureRosterSchema()
    {
        if (!_petsLoaded || !_landsLoaded || _lands.Count > 0 || _migrating || _petState == null || dbRef == null) return;
        _migrating = true;
        string room = _roomId;
        bool claimed = false;
        RoomRoot().Child("schema").RunTransaction(data =>
        {
            long cur = 0;
            try { if (data.Value != null) cur = Convert.ToInt64(data.Value); } catch { }
            claimed = cur < RosterSchema;
            if (!claimed) return TransactionResult.Abort();
            data.Value = (long)RosterSchema;
            return TransactionResult.Success(data);
        }).ContinueWith(t =>
        {
            bool ok = claimed && t.IsCompleted && !t.IsFaulted && !t.IsCanceled;
            OnMain(() =>
            {
                if (!ok || room != _roomId) { _migrating = false; return; }
                GetRoomShop(shop =>
                {
                    if (room != _roomId) { _migrating = false; return; }
                    WriteRosterMigration(room, shop);
                });
            });
        });
    }

    void WriteRosterMigration(string room, Dictionary<string, int> shop)
    {
        var st = _petState;
        string pid = PetRosterRules.LegacyPetId;
        long now = ServerNowMs;
        var root = $"Rooms/{room}";
        var updates = new Dictionary<string, object>
        {
            [$"{root}/petState/petId"] = pid,
            [$"{root}/pets/{pid}"] = new Dictionary<string, object>
            {
                ["breed"] = (long)(st != null ? st.petIndex : 0),
                ["name"] = CurrentPetName ?? "",
                ["land"] = PetRosterRules.MainLand,
                ["bornAt"] = st != null ? st.bornAt : 0L,
                ["createdAt"] = now,
            },
            [$"{root}/lands/{PetRosterRules.MainLand}"] = new Dictionary<string, object>
            {
                ["order"] = 1L, ["pet"] = pid, ["createdAt"] = now,
            },
        };
        // 2026-12-07 使用者改：以前買大草地是買背景，不是買地，搬的時候不多送地
        dbRef.UpdateChildrenAsync(updates).ContinueWith(t =>
        {
            bool ok = t.IsCompleted && !t.IsFaulted && !t.IsCanceled;
            if (!ok) Debug.LogWarning("[FirebaseManager] 搬成多寵物失敗：" + t.Exception?.GetBaseException().Message);
            OnMain(() =>
            {
                _migrating = false;
                if (ok && room == _roomId && st != null && !EggRules.IsEgg(st.egg) && CurrentEvolution == null)
                    RecordDexHatch(pid, st.petIndex, st.bornAt); // 還沒進化的第一隻記進一般型（不給金幣）
            });
        });
    }

    /// <summary>商店「環境」的大草地背景（2026-12-07 使用者改回只是背景，買地是另一個商品 <see cref="LandItemId"/>）。</summary>
    public const string MeadowEnvId = "env_meadow";
    /// <summary>商店「環境」的「多一塊地」（2026-12-07，500 金幣，最多 5 塊；新的地背景是大草地，之後在佈置的「環境」可以換）。</summary>
    public const string LandItemId = "land_plus";
    public const string MeadowScene = "meadow";

    static Dictionary<string, object> NewLandDict(int order, long now) => new Dictionary<string, object>
    {
        ["order"] = (long)order, ["scene"] = MeadowScene, ["pet"] = "", ["createdAt"] = now,
    };

    // ─── 多蓋一塊地 ──────────────────────────────────────────────

    /// <summary>
    /// 多蓋一塊地（商店大草地買完呼叫；扣款由商店做）：交易寫 lands，最多 5 塊。done(ok, 第幾塊) 在主執行緒。
    /// </summary>
    public void AddLand(Action<bool, int> done)
    {
        if (dbRef == null || string.IsNullOrEmpty(_roomId)) { done?.Invoke(false, 0); return; }
        string room = _roomId;
        int order = 0;
        long now = ServerNowMs;
        RoomRoot().Child("lands").RunTransaction(data =>
        {
            var dict = data.Value as Dictionary<string, object> ?? new Dictionary<string, object>();
            if (dict.Count == 0) // 還沒搬（不應該發生）：先補第 1 塊
                dict[PetRosterRules.MainLand] = new Dictionary<string, object> { ["order"] = 1L, ["pet"] = MainPetId, ["createdAt"] = now };
            order = 0;
            if (!PetRosterRules.CanAddLand(dict.Count)) return TransactionResult.Abort();
            int max = 0;
            foreach (var kv in dict) if (kv.Value is Dictionary<string, object> l) max = Math.Max(max, (int)ReadLong(l, "order"));
            order = max + 1;
            string id = PetRosterRules.LandId(order);
            while (dict.ContainsKey(id)) id += "b";
            dict[id] = NewLandDict(order, now);
            data.Value = dict;
            return TransactionResult.Success(data);
        }).ContinueWith(t =>
        {
            bool ok = order > 0 && t.IsCompleted && !t.IsFaulted && !t.IsCanceled;
            OnMain(() => done?.Invoke(ok && room == _roomId, order));
        });
    }

    /// <summary>
    /// 收掉一塊地（2026-12-07 使用者決定：不退金幣；第 1 塊地不能收；任何成員都能收）：
    /// 上面的寵物去休息、家具收回倉庫（沒有格子座標＝還沒擺出來）。done(ok, 失敗原因) 在主執行緒。
    /// </summary>
    public void RemoveLand(string landId, Action<bool, string> done)
    {
        if (dbRef == null || string.IsNullOrEmpty(_roomId) || !RosterReady) { done?.Invoke(false, "還沒準備好，請再試一次"); return; }
        if (!PetRosterRules.CanRemoveLand(landId)) { done?.Invoke(false, "第 1 塊地不能收掉"); return; }
        LandInfo land = null;
        foreach (var l in Lands) if (l.id == landId) land = l;
        if (land == null) { done?.Invoke(false, "這塊地已經不在了"); return; }
        var root = $"Rooms/{_roomId}";
        var updates = new Dictionary<string, object> { [$"{root}/lands/{landId}"] = null };
        if (!string.IsNullOrEmpty(land.pet)) updates[$"{root}/pets/{land.pet}/land"] = "";
        var dm = BlockPet.Decoration.DecorationManager.Instance;
        if (dm != null)
            foreach (var id in dm.DecorIdsOn(landId))
            {
                updates[$"{root}/decorations/{id}/gi"] = null;
                updates[$"{root}/decorations/{id}/gj"] = null;
                updates[$"{root}/decorations/{id}/land"] = null;
            }
        dbRef.UpdateChildrenAsync(updates).ContinueWith(t =>
        {
            bool ok = t.IsCompleted && !t.IsFaulted && !t.IsCanceled;
            if (!ok) Debug.LogWarning("[FirebaseManager] 收掉地失敗：" + t.Exception?.GetBaseException().Message);
            OnMain(() => done?.Invoke(ok, ok ? null : "沒有成功，請再試一次"));
        });
    }

    // ─── 叫寵物出來（換地、換主角） ─────────────────────────────────────

    /// <summary>主角現在能不能被換下來；不行時 reason 是給玩家看的話。</summary>
    public bool CanReplaceMain(out string reason)
    {
        reason = null;
        bool onTrip = CurrentTrip != null;
        if (PetRosterRules.CanReplaceMain(onTrip, IsEgg)) return true;
        string name = PetView(MainPetId)?.DisplayName ?? "寵物";
        reason = onTrip ? $"{name} 正在寄明信片，回來才能換" : "蛋還沒孵，不能換下來";
        return false;
    }

    /// <summary>
    /// 把 petId 叫到 landId（設計 5.18 ⓪）：那塊地原本的寵物換到叫出來那隻原本的地（原本在休息就去休息）。
    /// 換到第 1 塊地＝換主角：舊主角的愛心（凍結在現在的值）、進化、穿搭、名字存回 pets；新主角的搬進 petState。
    /// 聊天室系統訊息「小美把小橘叫出來了」。done(ok, 失敗原因) 在主執行緒。
    /// </summary>
    public void CallPetOut(string petId, string landId, Action<bool, string> done)
    {
        if (dbRef == null || string.IsNullOrEmpty(_roomId) || !RosterReady || _petState == null) { done?.Invoke(false, "還沒準備好，請再試一次"); return; }
        var pet = PetView(petId);
        if (pet == null) { done?.Invoke(false, "找不到這隻寵物"); return; }
        if (pet.IsEgg) { done?.Invoke(false, "蛋還沒孵，不能叫出來"); return; }
        var plan = PetRosterRules.PlanCallOut(ToRosterLands(), petId, pet.land ?? "", landId);
        if (plan.petLand.Count == 0) { done?.Invoke(true, null); return; }

        string main = MainPetId;
        bool mainChanges = plan.landPet.TryGetValue(PetRosterRules.MainLand, out var newMain) && newMain != main;
        if (mainChanges && !CanReplaceMain(out var why)) { done?.Invoke(false, why); return; }
        if (mainChanges && string.IsNullOrEmpty(newMain)) { done?.Invoke(false, "第 1 塊地一定要有寵物"); return; }

        string room = _roomId;
        long now = ServerNowMs;
        var root = $"Rooms/{room}";
        var updates = new Dictionary<string, object>();
        foreach (var kv in plan.petLand)
            if (!(mainChanges && kv.Key == main)) updates[$"{root}/pets/{kv.Key}/land"] = kv.Value; // 舊主角整份重寫，land 在裡面
        foreach (var kv in plan.landPet) updates[$"{root}/lands/{kv.Key}/pet"] = kv.Value;
        if (mainChanges)
        {
            string oldTo = plan.petLand.TryGetValue(main, out var t0) ? t0 : "";
            updates[$"{root}/pets/{main}"] = MainSnapshot(oldTo);
            WriteNewMain(updates, root, room, "CallPetOut", PetView(newMain), now, writeLand: true);
        }
        string who = GetDisplayName();
        dbRef.UpdateChildrenAsync(updates).ContinueWith(t =>
        {
            bool ok = t.IsCompleted && !t.IsFaulted && !t.IsCanceled;
            if (mainChanges) OnMain(() => LogPetState($"write result source=CallPetOut room={room} ok={ok}"));
            if (!ok) Debug.LogWarning("[FirebaseManager] 叫寵物出來失敗：" + t.Exception?.GetBaseException().Message);
            OnMain(() =>
            {
                if (ok && room == _roomId) SendSystemMessage(PetRosterRules.CallOutMessage(who, pet.DisplayName));
                done?.Invoke(ok, ok ? null : "沒有成功，請再試一次");
            });
        });
    }

    /// <summary>現在的主角存成 pets 的一份（愛心凍結在現在的值），站到 land（"" 休息）。</summary>
    Dictionary<string, object> MainSnapshot(string land)
    {
        var st = _petState;
        _pets.TryGetValue(MainPetId, out var old);
        float hearts = GetRoomHeartsNow();
        var d = new Dictionary<string, object>
        {
            ["breed"] = (long)st.petIndex,
            ["name"] = CurrentPetName ?? "",
            ["land"] = land ?? "",
            ["hearts"] = (double)Mathf.Max(0f, hearts < 0f ? PetHearts.Max : hearts),
            ["heartsAt"] = ServerNowMs,
            ["bornAt"] = st.bornAt,
            ["startingPhotoCount"] = (long)st.startingPhotoCount,
            ["genStartAt"] = st.genStartAt,
            ["generation"] = (long)st.generation,
            ["createdAt"] = old != null && old.createdAt > 0 ? old.createdAt : ServerNowMs,
        };
        if (!string.IsNullOrEmpty(st.egg)) d["egg"] = st.egg;
        if (!string.IsNullOrEmpty(st.eggFrom)) { d["eggFrom"] = st.eggFrom; d["eggBreed"] = (long)st.eggBreed; }
        if (CurrentEvolution != null) d["evolution"] = EvolutionToDict(CurrentEvolution);
        if (_worn.Count > 0)
        {
            var o = new Dictionary<string, object>();
            foreach (var kv in _worn) o[kv.Key] = kv.Value;
            d["outfit"] = o;
        }
        return d;
    }

    /// <summary>新主角搬進 petState、evolution、outfit、meta/petName；愛心從牠自己凍結的值、從現在開始算。</summary>
    void WriteNewMain(Dictionary<string, object> updates, string root, string room, string source, PetInfo p, long now, bool writeLand)
    {
        LogPetState($"write prepared source={source} room={room} petId={p.id} egg={(string.IsNullOrEmpty(p.egg) ? "none" : p.egg)}");
        var st = new Dictionary<string, object>
        {
            ["petIndex"] = (long)p.breed,
            ["hearts"] = (double)PetHearts.Snap(p.hearts),
            ["heartsAt"] = now,
            ["startingPhotoCount"] = (long)p.startingPhotoCount,
            ["genStartAt"] = p.genStartAt, // 照原本的（舊營地第一隻是 0：舊照片從起點算，PetRosterRules.PhotoBelongs）
            ["generation"] = (long)p.generation,
            ["bornAt"] = p.bornAt,
            ["petId"] = p.id,
            ["mainAt"] = now,
        };
        if (!string.IsNullOrEmpty(p.egg)) st["egg"] = p.egg;
        if (!string.IsNullOrEmpty(p.eggFrom)) { st["eggFrom"] = p.eggFrom; st["eggBreed"] = (long)p.eggBreed; }
        updates[$"{root}/petState"] = st;
        updates[$"{root}/evolution"] = p.evolution != null ? EvolutionToDict(p.evolution) : null;
        Dictionary<string, object> outfit = null;
        if (p.outfit != null && p.outfit.Count > 0) { outfit = new Dictionary<string, object>(); foreach (var kv in p.outfit) outfit[kv.Key] = kv.Value; }
        updates[$"{root}/outfit"] = outfit;
        updates[$"{root}/meta/petName"] = string.IsNullOrWhiteSpace(p.name) ? null : p.name.Trim();
        if (writeLand) updates[$"{root}/pets/{p.id}/land"] = PetRosterRules.MainLand; // 新寵物整份寫的時候不能再寫子路徑
    }

    // ─── 孵蛋籃的蛋 ──────────────────────────────────────────────

    /// <summary>
    /// 孵這顆蛋（設計 5.18 ⓪「新蛋」、5.24）：蛋放到第 1 塊地當主角（只有主角能餵第一張照片），任何成員餵第一張照片、連點 20 下敲開。
    /// 現在的主角去 mainTo（"" 休息；null＝照規則：一塊地去休息、有空地搬過去）。地都滿了而且 mainTo 是 null：回 (false, "full") 讓畫面問。
    /// done(ok, 原因) 在主執行緒；原因：full／fish／其他給玩家看的話。
    /// </summary>
    public void HatchBasketEgg(BasketEgg egg, string mainTo, Action<bool, string> done)
    {
        if (egg == null || dbRef == null || string.IsNullOrEmpty(_roomId) || !RosterReady || _petState == null) { done?.Invoke(false, "還沒準備好，請再試一次"); return; }
        int breed = EggRules.BreedForEgg(egg.egg);
        if (breed < 0) { done?.Invoke(false, "這顆蛋孵不出來"); return; }
        if (!PetRosterRules.CanAddBreed(ToRosterPets(), breed)) { done?.Invoke(false, "fish"); return; }
        if (!CanReplaceMain(out var why)) { done?.Invoke(false, why); return; }
        if (mainTo == null) mainTo = PetRosterRules.HatchMainGoesTo(ToRosterLands());
        if (mainTo == null) { done?.Invoke(false, "full"); return; }

        string room = _roomId;
        long now = ServerNowMs;
        var root = $"Rooms/{room}";
        var ids = new List<string>(_pets.Keys) { MainPetId };
        string newId = PetRosterRules.NextPetId(ids);
        string main = MainPetId;
        var updates = new Dictionary<string, object>
        {
            [$"{root}/pets/{main}"] = MainSnapshot(mainTo),
            [$"{root}/pets/{newId}"] = new Dictionary<string, object>
            {
                ["breed"] = (long)breed, ["name"] = "", ["land"] = PetRosterRules.MainLand, ["egg"] = EggRules.EggValue,
                ["eggFrom"] = EggFromDeparture, ["eggBreed"] = (long)breed, ["createdAt"] = now,
            },
            [$"{root}/lands/{PetRosterRules.MainLand}/pet"] = newId,
        };
        if (mainTo != "") updates[$"{root}/lands/{mainTo}/pet"] = main;
        WriteNewMain(updates, root, room, "HatchBasketEgg", new PetInfo
        {
            id = newId, breed = 0, egg = EggRules.EggValue, eggFrom = EggFromDeparture, eggBreed = breed,
            hearts = PetHearts.Max, genStartAt = now,
        }, now, writeLand: false);
        bool legacy = egg.legacy || (egg.key != null && egg.key.StartsWith("legacy:"));
        if (!legacy && !string.IsNullOrEmpty(egg.key)) updates[$"{root}/eggBasket/{egg.key}"] = null;
        dbRef.UpdateChildrenAsync(updates).ContinueWith(t =>
        {
            bool ok = t.IsCompleted && !t.IsFaulted && !t.IsCanceled;
            OnMain(() => LogPetState($"write result source=HatchBasketEgg room={room} mainPetId={newId} ok={ok} egg=egg"));
            if (!ok) Debug.LogWarning("[FirebaseManager] 孵蛋籃的蛋失敗：" + t.Exception?.GetBaseException().Message);
            OnMain(() =>
            {
                if (ok && legacy && room == _roomId) UseRoomShopItem(egg.egg, _ => RefreshLegacyEggs()); // 以前買的蛋：商店數量 −1
                done?.Invoke(ok, ok ? null : "沒有成功，請再試一次");
            });
        });
    }

    /// <summary>開蛋寫好之後（HatchEgg）：pets 裡的主角補上品種、出生時間，記進圖鑑一般型（2026-12-07，不給金幣）。</summary>
    void NoteMainHatched(string room, string petId, int breed, long bornAt)
    {
        if (dbRef == null || string.IsNullOrEmpty(room) || string.IsNullOrEmpty(petId)) return;
        var root = $"Rooms/{room}";
        dbRef.UpdateChildrenAsync(new Dictionary<string, object>
        {
            [$"{root}/pets/{petId}/breed"] = (long)breed,
            [$"{root}/pets/{petId}/bornAt"] = bornAt,
            [$"{root}/pets/{petId}/egg"] = null,
            [$"{root}/pets/{petId}/eggFrom"] = null,
            [$"{root}/pets/{petId}/eggBreed"] = null,
        });
        if (room == _roomId) RecordDexHatch(petId, breed, bornAt);
    }
}
