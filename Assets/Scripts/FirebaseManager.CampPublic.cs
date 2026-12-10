using System;
using System.Collections.Generic;
using System.Text;
using BlockPet.Travel;
using Firebase.Database;
using UnityEngine;

/// <summary>
/// 營地公開資料、只給好友看的擺設、旅行設定（設計文件 5.21 ⑥-1、⑥-4、⑥-5，2026-12-07）：
/// - CampProfiles/{營地}（陌生營地也讀得到）多存：寵物品種代碼＋進化型、營地底圖代碼、郵戳（圖案＋顏色），v＝2。
/// - CampFriendView/{營地}/layout＝底圖、寵物、家具擺設（CampLayout）；/postcardImg＝營地明信片 JPG（base64）、/postcard＝{at}。
///   只有好友讀得到：安全規則看 Users/{uid}/activeRoom（讀的人目前所在的營地）是不是這個營地的好友，而且讀的人真的是那個營地的成員。
/// - Rooms/{營地}/travelSettings＝{stampArt, stampColor}；campPostcard＝{fileName, at, by}（只有自己營地看得到用了哪張照片）；
///   campPostcardTaken/{趟}＝{from, at}：別人寵物帶走幾次（只有自己營地看得到，寫的人是帶走的那個營地的成員）。
/// - 營地有變動（換寵物、進化、搬家具、換空間、換郵戳、換營地明信片、改名字）時更新：每 3 秒比一次「簽名」，變了才寫（不限制頻率，設計【未定】）。
/// </summary>
public partial class FirebaseManager
{
    const string CampFriendViewNode = "CampFriendView";
    /// <summary>CampProfiles 的資料版本（有真的寵物和底圖）。</summary>
    const int CampProfileVersion = 2;
    const float CampPublishInterval = 3f;

    [Serializable]
    class TravelSettingsData { public string stampArt = "", stampColor = ""; }

    [Serializable]
    public class CampPostcardInfo { public string fileName = ""; public long at; public string by = ""; }

    /// <summary>旅行設定、營地明信片、被帶走次數變了（主執行緒）。</summary>
    public static event Action OnTravelSettingsChanged;

    string _campPublicRoom, _activeRoomWritten, _campSignature;
    float _nextCampPublish;
    DatabaseReference _travelSettingsRef, _campPostcardRef, _campTakenRef;
    TravelSettingsData _travelSettings = new TravelSettingsData();
    CampPostcardInfo _campPostcard;
    int _campTaken;
    readonly Dictionary<string, CampProfile> _friendProfiles = new Dictionary<string, CampProfile>();
    readonly HashSet<string> _friendProfilesLoading = new HashSet<string>();

    /// <summary>營地郵戳的圖案（dog／fish；沒選過＝寵物種類）。</summary>
    public string StampArt => PostcardRules.StampArtOr(_travelSettings.stampArt, BlockPet.Feed.PetBreeds.Kind(CurrentBreed));
    /// <summary>營地郵戳的顏色（#RRGGBB；沒選過＝郵戳紅）。</summary>
    public string StampColor => PostcardRules.StampColorOr(_travelSettings.stampColor);
    /// <summary>目前的營地明信片（沒設是 null）。</summary>
    public CampPostcardInfo CampPostcard => _campPostcard != null && !string.IsNullOrEmpty(_campPostcard.fileName) ? _campPostcard : null;
    /// <summary>好友營地卡讀到新的就 +1（畫面用來判斷要不要重畫）。</summary>
    public int FriendProfilesVersion { get; private set; }

    /// <summary>營地明信片被別人寵物帶走幾次（只有自己營地看得到）。</summary>
    public int CampPostcardTaken => _campTaken;

    /// <summary>被帶走的一筆：哪一趟、哪個營地、什麼時候（伺服器毫秒）。</summary>
    public class CampTakenRecord { public string trip, from; public long at; }

    readonly List<CampTakenRecord> _campTakenList = new List<CampTakenRecord>();

    /// <summary>營地明信片被帶走的紀錄（新的在前；首頁小橫幅用，2026-12-08）。</summary>
    public IReadOnlyList<CampTakenRecord> CampTakenList => _campTakenList;

    /// <summary>
    /// （測試用）假裝第一個好友營地的寵物帶走了我們的營地明信片：只加在這台手機的記憶體裡，不寫資料庫
    /// （安全規則只讓真的帶走的那個營地的成員寫），下次資料庫有變動就不見。用來看首頁小橫幅。
    /// </summary>
    public void DebugFakeCampTaken()
    {
        string from = _campFriends.Count > 0 ? _campFriends[0].roomId : "DEBUG_FRIEND_0";
        _campTakenList.Insert(0, new CampTakenRecord { trip = "DEBUG_TAKEN_" + UnityEngine.Random.Range(1000, 9999), from = from, at = ServerNowMs });
        OnTravelSettingsChanged?.Invoke();
    }

    /// <summary>（測試用）清掉營地明信片（寄出後會再問要用哪張）。</summary>
    public void DebugClearCampPostcard()
    {
        string room = _roomId;
        if (dbRef == null || string.IsNullOrEmpty(room)) return;
        dbRef.Child("Rooms").Child(room).Child("campPostcard").RemoveValueAsync();
        dbRef.Child(CampFriendViewNode).Child(room).Child("postcardImg").RemoveValueAsync();
        dbRef.Child(CampFriendViewNode).Child(room).Child("postcard").RemoveValueAsync();
    }

    /// <summary>營地名字：好友卡（讀過的）→ 好友名單 → 空字串。</summary>
    public string CampDisplayName(string roomId)
    {
        if (string.IsNullOrEmpty(roomId)) return "";
        if (_friendProfiles.TryGetValue(roomId, out var p) && p != null && !string.IsNullOrEmpty(p.name)) return p.name;
        foreach (var f in _campFriends) if (f != null && f.roomId == roomId && !string.IsNullOrEmpty(f.name)) return f.name;
        return "";
    }

    // ─── 每幀：換空間、營地有變動就更新 ─────────────────────────────

    void TickCampPublic()
    {
        string uid = _signedInUid; // 每幀跑：不直接讀 auth.CurrentUser（見 SignedInUid）
        if (dbRef == null || string.IsNullOrEmpty(uid)) return;
        TickCampPostcardRerender();
        if (Time.unscaledTime < _nextCampPublish) return;
        _nextCampPublish = Time.unscaledTime + CampPublishInterval;
        string room = _roomId;

        // 讀的人目前所在的營地（給「只有好友讀得到」的安全規則用）
        string active = uid + "|" + (room ?? "");
        if (_activeRoomWritten != active)
        {
            _activeRoomWritten = active;
            dbRef.Child(UsersNode).Child(uid).Child("activeRoom").SetValueAsync(string.IsNullOrEmpty(room) ? null : room);
        }

        if (_campPublicRoom != room) StartCampPublic(room);
        if (string.IsNullOrEmpty(room) || _roomMeta == null || _petState == null) return;

        var layout = MyLayout(out bool layoutReady);
        string sig = CampSignature(layout, layoutReady);
        if (sig == _campSignature) return;
        _campSignature = sig;
        PublishCampProfile();
        if (layoutReady) PublishLayout(room, layout);
    }

    void StartCampPublic(string room)
    {
        if (_travelSettingsRef != null) _travelSettingsRef.ValueChanged -= HandleTravelSettings;
        if (_campPostcardRef != null) _campPostcardRef.ValueChanged -= HandleCampPostcard;
        if (_campTakenRef != null) _campTakenRef.ValueChanged -= HandleCampTaken;
        _travelSettingsRef = _campPostcardRef = _campTakenRef = null;
        _travelSettings = new TravelSettingsData();
        _campPostcard = null;
        _campTaken = 0;
        _campTakenList.Clear();
        _campSignature = null;
        _friendProfiles.Clear();
        _campPublicRoom = room;
        if (string.IsNullOrEmpty(room)) return;
        var root = dbRef.Child("Rooms").Child(room);
        _travelSettingsRef = root.Child("travelSettings");
        _campPostcardRef = root.Child("campPostcard");
        _campTakenRef = root.Child("campPostcardTaken");
        _travelSettingsRef.ValueChanged += HandleTravelSettings;
        _campPostcardRef.ValueChanged += HandleCampPostcard;
        _campTakenRef.ValueChanged += HandleCampTaken;
    }

    void CampPublicEvent(string room, Action apply)
    {
        lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() =>
        {
            if (room != _campPublicRoom) return;
            apply();
            OnTravelSettingsChanged?.Invoke();
        });
    }

    void HandleTravelSettings(object s, ValueChangedEventArgs e)
    {
        string room = _campPublicRoom;
        TravelSettingsData d = null;
        if (e.DatabaseError == null && e.Snapshot != null && e.Snapshot.Exists) try { d = JsonUtility.FromJson<TravelSettingsData>(e.Snapshot.GetRawJsonValue()); } catch { }
        CampPublicEvent(room, () => _travelSettings = d ?? new TravelSettingsData());
    }

    void HandleCampPostcard(object s, ValueChangedEventArgs e)
    {
        string room = _campPublicRoom;
        CampPostcardInfo d = null;
        if (e.DatabaseError == null && e.Snapshot != null && e.Snapshot.Exists) try { d = JsonUtility.FromJson<CampPostcardInfo>(e.Snapshot.GetRawJsonValue()); } catch { }
        CampPublicEvent(room, () => _campPostcard = d);
    }

    void HandleCampTaken(object s, ValueChangedEventArgs e)
    {
        string room = _campPublicRoom;
        int n = e.DatabaseError == null && e.Snapshot != null && e.Snapshot.Exists ? (int)e.Snapshot.ChildrenCount : 0;
        var list = new List<CampTakenRecord>();
        if (n > 0)
            foreach (var c in e.Snapshot.Children)
            {
                if (c == null) continue;
                long at = 0;
                try { at = Convert.ToInt64(c.Child("at").Value ?? 0L); } catch { }
                list.Add(new CampTakenRecord { trip = c.Key, from = c.Child("from").Value as string ?? "", at = at });
            }
        list.Sort((a, b) => b.at.CompareTo(a.at));
        CampPublicEvent(room, () =>
        {
            _campTaken = n;
            _campTakenList.Clear();
            _campTakenList.AddRange(list);
        });
    }

    /// <summary>目前營地的擺設（家具要等 DecorationManager 開始聽這個營地才算數）。</summary>
    CampLayout MyLayout(out bool ready)
    {
        var dm = BlockPet.Decoration.DecorationManager.Instance;
        var l = new CampLayout
        {
            scene = dm != null ? dm.MainSceneId : BlockPet.Feed.PetBreeds.DefaultScene(CurrentBreed), // 好友只看第 1 塊地（主角在的地，2026-12-07）
            petIndex = IsEgg ? -1 : CurrentBreed,
            look = CurrentEvolution != null ? CurrentEvolution.type ?? "" : "",
        };
        ready = dm != null && dm.IsListening;
        if (!ready) return l;
        foreach (var it in dm.GridItemsOn(BlockPet.Feed.PetRosterRules.MainLand))
            l.items.Add(new CampLayoutItem { item = it.item, gi = it.gi, gj = it.gj });
        l.items.Sort((a, b) => a.gi != b.gi ? a.gi.CompareTo(b.gi) : a.gj != b.gj ? a.gj.CompareTo(b.gj) : string.CompareOrdinal(a.item, b.item));
        return l;
    }

    string CampSignature(CampLayout l, bool layoutReady)
    {
        var sb = new StringBuilder();
        sb.Append(CurrentRoomName).Append('|').Append(CurrentPetName).Append('|').Append(l.petIndex).Append('|').Append(l.look)
          .Append('|').Append(l.scene).Append('|').Append(StampArt).Append('|').Append(StampColor).Append('|').Append(layoutReady);
        foreach (var it in l.items) sb.Append('|').Append(it.item).Append('@').Append(it.gi).Append(',').Append(it.gj);
        return sb.ToString();
    }

    void PublishLayout(string room, CampLayout l)
    {
        l.at = ServerNowMs;
        dbRef.Child(CampFriendViewNode).Child(room).Child("layout").SetRawJsonValueAsync(JsonUtility.ToJson(l)).ContinueWith(t =>
        {
            if (t.IsFaulted) Debug.LogWarning("[FirebaseManager] 更新好友看的營地擺設失敗（Firebase 規則要允許 CampFriendView）：" + t.Exception?.GetBaseException()?.Message);
        });
    }

    /// <summary>新版營地卡要多存的：寵物、進化型、底圖、郵戳。</summary>
    void FillCampLook(CampProfile p)
    {
        var dm = BlockPet.Decoration.DecorationManager.Instance;
        p.v = CampProfileVersion;
        p.petIndex = IsEgg ? -1 : CurrentBreed;
        p.look = CurrentEvolution != null ? CurrentEvolution.type ?? "" : "";
        p.scene = dm != null ? dm.MainSceneId : BlockPet.Feed.PetBreeds.DefaultScene(CurrentBreed);
        p.stampArt = StampArt;
        p.stampColor = StampColor;
    }

    // ─── 旅行設定（任一成員都能改，整個營地共用）─────────────────────

    /// <summary>換郵戳（圖案、顏色）；之後寄出／被帶走的才用新的。</summary>
    public void SetStamp(string art, string color)
    {
        if (dbRef == null || string.IsNullOrEmpty(_roomId)) return;
        var d = new Dictionary<string, object>
        {
            { "stampArt", PostcardRules.StampArtOr(art, BlockPet.Feed.PetBreeds.Kind(CurrentBreed)) },
            { "stampColor", PostcardRules.StampColorOr(color) },
        };
        _travelSettings.stampArt = (string)d["stampArt"];
        _travelSettings.stampColor = (string)d["stampColor"];
        _nextCampPublish = 0f;
        RoomRoot().Child("travelSettings").UpdateChildrenAsync(d);
        OnTravelSettingsChanged?.Invoke();
    }

    /// <summary>
    /// 設營地明信片：fileName＝營地相簿那張照片、jpg＝整張拍立得（裝飾過就是裝飾後的版本）。
    /// 圖放在 CampFriendView（只有好友讀得到），用了哪張照片放在自己營地。done(ok) 主執行緒。
    /// </summary>
    public void SetCampPostcard(string fileName, byte[] jpg, Action<bool> done)
    {
        string room = _roomId;
        if (dbRef == null || string.IsNullOrEmpty(room) || string.IsNullOrEmpty(fileName) || jpg == null || jpg.Length == 0) { done?.Invoke(false); return; }
        long now = ServerNowMs;
        var updates = new Dictionary<string, object>
        {
            [$"Rooms/{room}/campPostcard"] = new Dictionary<string, object> { { "fileName", fileName }, { "at", now }, { "by", GetUserId() ?? "" } },
            [$"{CampFriendViewNode}/{room}/postcardImg"] = Convert.ToBase64String(jpg),
            [$"{CampFriendViewNode}/{room}/postcard"] = new Dictionary<string, object> { { "at", now } },
        };
        dbRef.UpdateChildrenAsync(updates).ContinueWith(t =>
        {
            bool ok = t.IsCompleted && !t.IsFaulted && !t.IsCanceled;
            if (!ok) Debug.LogWarning("[FirebaseManager] 設營地明信片失敗（Firebase 規則要允許 CampFriendView、campPostcard）：" + t.Exception?.GetBaseException()?.Message);
            lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() => done?.Invoke(ok));
        });
    }

    // ─── 營地明信片自動換新版（2026-12-07 使用者決定）─────────────────────
    // 營地明信片那張照片的拍立得只要有存檔（旅行設定、相簿、首頁哪裡改的都算），就換成新版：
    // 由存檔的那個人在最後一次改完 2 秒後重畫一次（其他成員不重畫，避免大家一起寫）。之後來的客人帶走新版，已帶走的不變。

    const float CampPostcardRerenderDelay = 2f;
    float _campPostcardRerenderAt = -1f;
    string _campPostcardRerenderFile;

    /// <summary>自己改了某張照片的拍立得（樣式或貼紙）：是營地明信片那張就排一次重畫。</summary>
    void NoteCampPostcardEdited(string fileName)
    {
        var info = CampPostcard;
        if (info == null || string.IsNullOrEmpty(fileName) || info.fileName != fileName) return;
        _campPostcardRerenderFile = fileName;
        _campPostcardRerenderAt = Time.unscaledTime + CampPostcardRerenderDelay;
    }

    void TickCampPostcardRerender()
    {
        if (_campPostcardRerenderAt < 0f || Time.unscaledTime < _campPostcardRerenderAt) return;
        _campPostcardRerenderAt = -1f;
        string file = _campPostcardRerenderFile, room = _roomId;
        if (CampPostcard == null || CampPostcard.fileName != file) return; // 這中間換了別張
        PhotoMeta meta = null;
        var photos = SaveManager.Instance != null && SaveManager.Instance.data != null ? SaveManager.Instance.data.photos : null;
        if (photos != null) meta = photos.Find(p => p != null && p.fileName == file);
        if (meta == null) return;
        GetPolaroid(file, (style, stickers) =>
        {
            if (room != _roomId || CampPostcard == null || CampPostcard.fileName != file) return;
            byte[] jpg = null;
            try { jpg = BlockPet.UI.Polaroid.PolaroidScreen.RenderPostcard(meta, style, stickers); }
            catch (Exception e) { Debug.LogWarning("[FirebaseManager] 營地明信片重畫失敗：" + e.Message); }
            if (jpg != null) SetCampPostcard(file, jpg, null);
        });
    }

    /// <summary>別人的寵物帶走我們的營地明信片：記一筆（被帶走 N 次，只有那個營地自己看得到）。tripId＝寄出紀錄的 id，同一趟只記一次。</summary>
    void MarkCampPostcardTaken(string otherRoom, string tripId)
    {
        if (dbRef == null || string.IsNullOrEmpty(otherRoom) || string.IsNullOrEmpty(tripId) || otherRoom.StartsWith("DEBUG_")) return;
        dbRef.Child("Rooms").Child(otherRoom).Child("campPostcardTaken").Child(tripId)
             .SetValueAsync(new Dictionary<string, object> { { "from", _roomId ?? "" }, { "at", ServerNowMs } });
    }

    // ─── 讀好友的營地 ─────────────────────────────────────────────

    /// <summary>好友的營地卡（新版才有真的寵物和底圖）；還沒讀過回 null，並開始讀（讀到後發 OnPostcardChanged）。</summary>
    public CampProfile FriendProfile(string roomId)
    {
        if (string.IsNullOrEmpty(roomId) || dbRef == null) return null;
        if (roomId.StartsWith("DEBUG_")) return DebugProfile(roomId);
        if (_friendProfiles.TryGetValue(roomId, out var p)) return p;
        LoadFriendProfile(roomId);
        return null;
    }

    /// <summary>（測試用）測試好友營地沒有真的營地卡：給一個假的寵物名字和國家（地圖名牌、被帶走卡片看得到）。</summary>
    static CampProfile DebugProfile(string roomId)
    {
        string[] pets = { "小黑", "團子", "麻糬", "布丁", "可可" };
        string[] countries = { "JP", "KR", "US", "FR", "TH" };
        int i = (int)((uint)roomId.GetHashCode() % (uint)pets.Length);
        return new CampProfile { roomId = roomId, pet = pets[i], country = countries[i] };
    }

    void LoadFriendProfile(string roomId)
    {
        if (dbRef == null || roomId.StartsWith("DEBUG_") || !_friendProfilesLoading.Add(roomId)) return;
        string room = _campPublicRoom;
        dbRef.Child(CampProfilesNode).Child(roomId).GetOnceAsync().ContinueWith(t =>
        {
            CampProfile got = null;
            if (t.IsCompleted && !t.IsFaulted && t.Result != null && t.Result.Exists)
                try { got = JsonUtility.FromJson<CampProfile>(t.Result.GetRawJsonValue()); if (got != null) got.roomId = roomId; } catch { }
            lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() =>
            {
                _friendProfilesLoading.Remove(roomId);
                if (room != _campPublicRoom) return;
                _friendProfiles[roomId] = got;
                FriendProfilesVersion++;
                OnPostcardChanged?.Invoke();
            });
        });
    }

    /// <summary>
    /// 讀任一營地的營地卡一次（封面轉盤用：主角的進化型、第 1 塊地的底圖）。沒有或讀不到回 null；回呼在主執行緒。
    /// </summary>
    public void LoadCampProfile(string roomId, Action<CampProfile> done)
    {
        if (dbRef == null || string.IsNullOrEmpty(roomId) || roomId.StartsWith("DEBUG_")) { done?.Invoke(null); return; }
        dbRef.Child(CampProfilesNode).Child(roomId).GetOnceAsync().ContinueWith(t =>
        {
            CampProfile got = null;
            if (t.IsCompleted && !t.IsFaulted && t.Result != null && t.Result.Exists)
                try { got = JsonUtility.FromJson<CampProfile>(t.Result.GetRawJsonValue()); if (got != null) got.roomId = roomId; } catch { }
            lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() => done?.Invoke(got));
        });
    }

    /// <summary>重新讀好友的營地卡（打開明信片地圖時；對方換了寵物、進化、換空間才看得到新的）。</summary>
    public void RefreshFriendProfiles()
    {
        // 不先清掉：舊的先顯示，讀到新的再換（不會閃回上色版）
        foreach (var f in _campFriends) if (f != null && !string.IsNullOrEmpty(f.roomId)) LoadFriendProfile(f.roomId);
    }

    /// <summary>好友營地的擺設（在那邊畫面用；只有好友讀得到）。done 主執行緒，讀不到是 null。</summary>
    public void LoadFriendLayout(string roomId, Action<CampLayout> done)
    {
        if (dbRef == null || string.IsNullOrEmpty(roomId) || roomId.StartsWith("DEBUG_")) { done?.Invoke(null); return; }
        dbRef.Child(CampFriendViewNode).Child(roomId).Child("layout").GetOnceAsync().ContinueWith(t =>
        {
            CampLayout l = null;
            if (t.IsCompleted && !t.IsFaulted && t.Result != null && t.Result.Exists)
                try { l = JsonUtility.FromJson<CampLayout>(t.Result.GetRawJsonValue()); } catch { }
            else if (t.IsFaulted) Debug.LogWarning("[FirebaseManager] 讀好友營地擺設失敗（要是好友、Firebase 規則要允許 CampFriendView）：" + t.Exception?.GetBaseException()?.Message);
            lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() => done?.Invoke(l));
        });
    }

    /// <summary>營地明信片的 JPG（自己營地或好友營地；沒設是 null）。done 主執行緒。</summary>
    public void LoadCampPostcardJpg(string roomId, Action<byte[]> done)
    {
        if (dbRef == null || string.IsNullOrEmpty(roomId) || roomId.StartsWith("DEBUG_")) { done?.Invoke(null); return; }
        dbRef.Child(CampFriendViewNode).Child(roomId).Child("postcardImg").GetOnceAsync().ContinueWith(t =>
        {
            byte[] bytes = null;
            try { if (t.IsCompleted && !t.IsFaulted && t.Result != null && t.Result.Exists) bytes = Convert.FromBase64String(t.Result.Value.ToString()); } catch { }
            lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() => done?.Invoke(bytes));
        });
    }
}
