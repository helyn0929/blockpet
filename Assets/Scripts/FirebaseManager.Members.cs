using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BlockPet.Data;
using Firebase.Database;
using UnityEngine;

/// <summary>
/// 移除成員（2026-12-08 使用者決定：只有建立者可以，`RoomMemberRules`）。
/// - 建立者在空間資訊頁移除別人：只刪 Rooms/{營地}/members/{uid}（安全規則不讓改別人的 Users/{uid}/rooms）。
/// - 被移除的人：
///   - 正在那個營地裡 → 聽 members/{自己} 消失，自己拿掉 Users/{uid}/rooms/{營地}、回到轉盤，轉盤顯示「你已經被移出○○」。
///   - 不在那個營地 → 下次載入營地列表時讀 petState 被安全規則拒絕，就自己拿掉（FetchRoomSummary；不另外讀 members/{自己}，2026-12-08）。
/// 注意：資料庫規則還是讓任何成員都能寫整個營地（Rooms/{營地} 的 .write），「只有建立者」目前只在 App 裡擋。
/// </summary>
public partial class FirebaseManager
{
    /// <summary>自己被移出某個空間（參數：空間名稱）；主執行緒。</summary>
    public static event Action<string> OnRemovedFromRoom;

    DatabaseReference _myMemberRef;
    string _myMemberRoom;
    bool _myMemberSeen;
    /// <summary>我能不能把這個成員移出目前的空間（只有建立者，不能移除自己）。</summary>
    public bool CanRemoveMember(string targetUid) => RoomMemberRules.CanRemove(GetUserId(), RoomOwnerId, targetUid);

    /// <summary>建立者把一個成員移出目前的空間。done(ok, 錯誤訊息) 主執行緒。</summary>
    public void RemoveMember(string targetUid, Action<bool, string> done)
    {
        string room = _roomId;
        if (dbRef == null || string.IsNullOrEmpty(room)) { done?.Invoke(false, "還沒進空間"); return; }
        if (!CanRemoveMember(targetUid)) { done?.Invoke(false, "只有建立者可以移除成員"); return; }
        dbRef.Child("Rooms").Child(room).Child("members").Child(targetUid).RemoveValueAsync().ContinueWith(t =>
        {
            bool ok = t.IsCompleted && !t.IsFaulted && !t.IsCanceled;
            if (!ok) Debug.LogWarning("[FirebaseManager] 移除成員失敗：" + t.Exception?.GetBaseException()?.Message);
            else Debug.Log("[FirebaseManager] 已把 " + targetUid + " 移出空間 " + room);
            lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() => done?.Invoke(ok, ok ? null : "移除失敗，請再試一次"));
        });
    }

    // 聽整個 Rooms/{目前營地}/members（2026-12-08）：原本只聽 members/{我}，GetRoomMembers 一次性讀上層 members 時，
    // desktop SDK 讀完會重新登記子路徑的監聽 →「Listen() called twice」→ 內部監聽表亂掉，換營地寵物很久才出現、頭像全變同一隻。
    // 現在目前營地的成員名單直接用這個監聽的資料，不再另外讀。
    readonly List<string> _memberUids = new List<string>();
    bool _membersLoaded;
    readonly List<KeyValuePair<string, Action<List<string>>>> _memberWaiters = new List<KeyValuePair<string, Action<List<string>>>>();

    /// <summary>目前營地的成員 uid（監聽讀到後才回呼；主執行緒）。換營地了就回空的。</summary>
    void WithCurrentMemberUids(string room, Action<List<string>> done)
    {
        if (room == _myMemberRoom && _membersLoaded) { done?.Invoke(new List<string>(_memberUids)); return; }
        _memberWaiters.Add(new KeyValuePair<string, Action<List<string>>>(room, done));
    }

    void FlushMemberWaiters(Func<string, bool> deliver, Func<string, List<string>> list)
    {
        if (_memberWaiters.Count == 0) return;
        var keep = new List<KeyValuePair<string, Action<List<string>>>>();
        var ready = new List<KeyValuePair<string, Action<List<string>>>>();
        foreach (var w in _memberWaiters) (deliver(w.Key) ? ready : keep).Add(w);
        _memberWaiters.Clear();
        _memberWaiters.AddRange(keep);
        foreach (var w in ready) w.Value?.Invoke(list(w.Key));
    }

    /// <summary>每幀：目前空間換了就改聽那個空間的成員名單。</summary>
    void TickMembership()
    {
        string room = _roomId;
        if (room == _myMemberRoom) return;
        StopMembershipWatch();
        string uid = auth?.CurrentUser?.UserId;
        if (string.IsNullOrEmpty(room)) { _myMemberRoom = room; FlushMemberWaiters(_ => true, _ => new List<string>()); return; }
        if (dbRef == null || string.IsNullOrEmpty(uid)) { _myMemberRoom = ""; return; }
        _myMemberRoom = room;
        FlushMemberWaiters(r => r != room, _ => new List<string>()); // 等別的營地名單的：已經換走了
        _myMemberRef = dbRef.Child("Rooms").Child(room).Child("members");
        _myMemberRef.ValueChanged += HandleMyMember;
    }

    void StopMembershipWatch()
    {
        if (_myMemberRef != null) _myMemberRef.ValueChanged -= HandleMyMember;
        _myMemberRef = null;
        _myMemberSeen = false;
        _membersLoaded = false;
        _memberUids.Clear();
    }

    void HandleMyMember(object sender, ValueChangedEventArgs e)
    {
        if (e.DatabaseError != null) return; // 讀失敗（沒網路、權限）不動
        string me = auth?.CurrentUser?.UserId;
        var uids = new List<string>();
        if (e.Snapshot != null && e.Snapshot.Exists)
            foreach (var c in e.Snapshot.Children)
                if (c != null && !string.IsNullOrEmpty(c.Key)) uids.Add(c.Key);
        bool exists = !string.IsNullOrEmpty(me) && uids.Contains(me);
        string room = _myMemberRoom;
        lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() =>
        {
            if (room != _myMemberRoom || room != _roomId) return;
            _memberUids.Clear();
            _memberUids.AddRange(uids);
            _membersLoaded = true;
            FlushMemberWaiters(r => r == room, _ => new List<string>(uids));
            if (exists) { _myMemberSeen = true; return; }
            if (!_myMemberSeen) return; // 一開始還沒看到自己（剛加入、寫入還沒到）不算被移除
            string name = !string.IsNullOrEmpty(CurrentRoomName) ? CurrentRoomName : "這個空間";
            Debug.Log("[FirebaseManager] 自己被移出空間 " + room);
            StopMembershipWatch();
            UserRoomsRoot()?.Child(room).RemoveValueAsync();
            SetRoomId("");
            OnRemovedFromRoom?.Invoke(name);
        });
    }
}
