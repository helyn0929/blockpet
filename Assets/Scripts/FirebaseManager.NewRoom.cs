using System;
using System.Collections.Generic;
using BlockPet.Feed;
using Firebase.Database;

/// <summary>
/// 新空間規則：每人前三個自建空間免費，第四個起每間 1,000 金幣；建立時都附一顆隨機蛋。
/// 只計 meta.ownerUserId 明確等於目前使用者的空間；joined rooms 不算，缺建立者欄位的舊空間也不算。
/// </summary>
public partial class FirebaseManager
{
    DatabaseReference UserRoot()
    {
        string uid = GetUserId();
        return dbRef == null || string.IsNullOrEmpty(uid) ? null : dbRef.Child(UsersNode).Child(uid);
    }

    /// <summary>依建立者欄位計算本人建立的空間數，排除加入的空間；done(count, error) 在主執行緒呼叫。</summary>
    public void GetOwnedRoomCount(Action<int, string> done)
    {
        string uid = GetUserId();
        var database = dbRef;
        var u = UserRoot();
        if (u == null || database == null || string.IsNullOrEmpty(uid))
        {
            done?.Invoke(0, "還沒登入，無法確認空間名額");
            return;
        }

        u.Child("rooms").GetValueAsync().ContinueWith(t =>
        {
            if (!t.IsCompleted || t.IsFaulted || t.IsCanceled || t.Result == null)
            {
                OnMain(() => done?.Invoke(0, "無法查詢空間名額，請稍後再試"));
                return;
            }

            var roomIds = new List<string>();
            foreach (var room in t.Result.Children) roomIds.Add(room.Key);
            if (roomIds.Count == 0)
            {
                OnMain(() => done?.Invoke(0, null));
                return;
            }

            int pending = roomIds.Count;
            int ownedCount = 0;
            string error = null;
            var errorLock = new object();
            foreach (string roomId in roomIds)
            {
                database.Child("Rooms").Child(roomId).Child("meta").Child("ownerUserId").GetValueAsync().ContinueWith(ownerTask =>
                {
                    if (!ownerTask.IsCompleted || ownerTask.IsFaulted || ownerTask.IsCanceled || ownerTask.Result == null)
                    {
                        lock (errorLock)
                            if (error == null) error = "無法查詢空間建立者，請稍後再試";
                    }
                    else if (ownerTask.Result.Exists &&
                             string.Equals(ownerTask.Result.Value?.ToString(), uid, StringComparison.Ordinal))
                    {
                        System.Threading.Interlocked.Increment(ref ownedCount);
                    }

                    if (System.Threading.Interlocked.Decrement(ref pending) != 0) return;
                    string finalError;
                    lock (errorLock) finalError = error;
                    int finalCount = System.Threading.Volatile.Read(ref ownedCount);
                    OnMain(() => done?.Invoke(finalCount, finalError));
                });
            }
        });
    }

    /// <summary>測試用：拿掉最後一塊地（不能拿第 1 塊），和佈置裡「收掉這塊地」一樣。</summary>
    public void DebugRemoveLastLand(Action<string> done)
    {
        LandInfo last = null;
        foreach (var l in Lands) if (l.id != PetRosterRules.MainLand && (last == null || l.order > last.order)) last = l;
        if (last == null) { done?.Invoke("只有第 1 塊地，不能拿"); return; }
        int n = last.order;
        RemoveLand(last.id, (ok, why) => done?.Invoke(ok ? $"拿掉第 {n} 塊地（{last.id}）" : why));
    }

    /// <summary>測試用：在 Console 印出寵物和地的狀態。</summary>
    public string DebugRosterSummary()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append($"營地 {_roomId}：主角 {MainPetId}，是蛋 {IsEgg}（新空間第一顆蛋 {IsFirstEgg}，蛋籃的蛋 {IsDepartureEgg}），蛋籃 {BasketCount} 顆\n");
        foreach (var l in Lands) sb.Append($"  地 {l.id}（第 {l.order} 塊，背景 {l.scene ?? "—"}）：{(string.IsNullOrEmpty(l.pet) ? "空地" : l.pet)}\n");
        foreach (var p in AllPets()) if (p != null) sb.Append($"  寵物 {p.id}：{p.DisplayName}，品種 {p.breed}，{(p.IsEgg ? "蛋" : "已孵化")}，{(string.IsNullOrEmpty(p.land) ? "休息中" : "在 " + p.land)}\n");
        return sb.ToString();
    }

}
