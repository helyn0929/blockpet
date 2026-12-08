using System;
using BlockPet.Data;
using Firebase.Database;
using UnityEngine;

/// <summary>
/// 移除成員（2026-12-08 使用者決定：只有建立者可以，`RoomMemberRules`）。
/// - 建立者在空間資訊頁移除別人：只刪 Rooms/{營地}/members/{uid}（安全規則不讓改別人的 Users/{uid}/rooms）。
/// - 被移除的人：
///   - 正在那個營地裡 → 聽 members/{自己} 消失，自己拿掉 Users/{uid}/rooms/{營地}、回到轉盤，轉盤顯示「你已經被移出○○」。
///   - 不在那個營地 → 下次載入營地列表時讀 members/{自己}，確定不是成員就自己拿掉（FetchRoomSummary）。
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

    /// <summary>每幀：目前空間換了就改聽自己的成員資格。</summary>
    void TickMembership()
    {
        string room = _roomId;
        if (room == _myMemberRoom) return;
        StopMembershipWatch();
        _myMemberRoom = room;
        string uid = auth?.CurrentUser?.UserId;
        if (dbRef == null || string.IsNullOrEmpty(room) || string.IsNullOrEmpty(uid)) return;
        _myMemberRef = dbRef.Child("Rooms").Child(room).Child("members").Child(uid);
        _myMemberRef.ValueChanged += HandleMyMember;
    }

    void StopMembershipWatch()
    {
        if (_myMemberRef != null) _myMemberRef.ValueChanged -= HandleMyMember;
        _myMemberRef = null;
        _myMemberSeen = false;
    }

    void HandleMyMember(object sender, ValueChangedEventArgs e)
    {
        if (e.DatabaseError != null) return; // 讀失敗（沒網路、權限）不動
        bool exists = e.Snapshot != null && e.Snapshot.Exists;
        string room = _myMemberRoom;
        lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() =>
        {
            if (room != _myMemberRoom || room != _roomId) return;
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
