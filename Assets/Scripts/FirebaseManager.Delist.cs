using System;
using System.Collections.Generic;
using BlockPet.Feed;
using Firebase.Database;
using UnityEngine;

/// <summary>
/// 下架商品的清理（2026-12-11 使用者決定，規則 <see cref="DelistRules"/>）：每次開始聽營地金幣（進營地）時跑一次。
/// ① 商店紀錄 Rooms/{room}/shop 裡下架的商品：交易裡刪掉、算出退款（兩個成員同時進營地也只有一個人算到），
///    退款照下架前的價格 × 數量加回營地帳戶，帳本記「下架退款」。
///    加金幣失敗（斷線、App 被關）時，要退的數字記在這支手機（PlayerPrefs），下次進這個營地再補。
/// ② 擺在營地裡的下架家具 Rooms/{room}/decorations/{id}：刪掉（誰進來都刪，重複刪沒關係）。
/// </summary>
public partial class FirebaseManager
{
    const string DelistPendingPrefs = "BlockPet.DelistRefund.";
    const string DelistReason = "下架退款";
    readonly HashSet<string> _delistBusy = new HashSet<string>();
    readonly HashSet<string> _delistCrediting = new HashSet<string>(); // 正在加退款的營地（避免同一筆加兩次）

    void SettleDelisted()
    {
        if (dbRef == null || auth?.CurrentUser == null || string.IsNullOrEmpty(_roomId)) return;
        string room = _roomId;
        if (!_delistBusy.Add(room)) return; // 這個營地正在處理
        var roomRef = dbRef.Child("Rooms").Child(room);

        RemoveDelistedDecorations(roomRef);

        // 上次沒加成功的退款先補
        int pending = PlayerPrefs.GetInt(DelistPendingPrefs + room, 0);
        if (pending > 0 && !_delistCrediting.Contains(room)) CreditDelistRefund(room, pending);

        // 先讀一次：沒有下架的商品就不動商店紀錄
        roomRef.Child("shop").GetOnceAsync().ContinueWith(t =>
        {
            bool any = false;
            if (t.IsCompleted && !t.IsFaulted && !t.IsCanceled && t.Result != null)
                foreach (var c in t.Result.Children)
                    if (DelistRules.IsDelisted(c.Key)) { any = true; break; }
            if (!any) { OnMain(() => _delistBusy.Remove(room)); return; }

            long refund = 0;
            roomRef.Child("shop").RunTransaction(data =>
            {
                // 交易可能先拿到本機快取（null），不能中止，照樣回傳讓伺服器拿真的資料重跑
                var shop = new Dictionary<string, long>();
                foreach (var c in data.Children)
                {
                    long n = 0;
                    try { n = Convert.ToInt64(c.Value); } catch { }
                    shop[c.Key] = n;
                }
                refund = DelistRules.Refund(shop, out var ids);
                foreach (var id in ids) data.Child(id).Value = null;
                return TransactionResult.Success(data);
            }).ContinueWith(tx =>
            {
                bool ok = tx.IsCompleted && !tx.IsFaulted && !tx.IsCanceled;
                long amount = ok ? refund : 0; // 以最後一次（伺服器確認）的計算為準
                OnMain(() =>
                {
                    _delistBusy.Remove(room);
                    if (!ok) { Debug.LogWarning("[Delist] 刪除下架商品紀錄失敗，下次進營地再試：" + tx.Exception?.GetBaseException()?.Message); return; }
                    if (amount <= 0) return;
                    int add = (int)Math.Min(amount, int.MaxValue);
                    Debug.Log($"[Delist] 營地 {room} 下架商品退款 +{add}");
                    PlayerPrefs.SetInt(DelistPendingPrefs + room, PlayerPrefs.GetInt(DelistPendingPrefs + room, 0) + add);
                    PlayerPrefs.Save();
                    CreditDelistRefund(room, add);
                });
            });
        });
    }

    /// <summary>退款加進營地帳戶；成功才從這支手機的「還沒退」扣掉。</summary>
    void CreditDelistRefund(string room, int amount)
    {
        _delistCrediting.Add(room);
        AddRoomCoinsToRoom(room, amount, DelistReason, ok =>
        {
            _delistCrediting.Remove(room);
            if (!ok) { Debug.LogWarning($"[Delist] 退款 +{amount} 沒加成功，下次進營地再補"); return; }
            int left = Mathf.Max(0, PlayerPrefs.GetInt(DelistPendingPrefs + room, 0) - amount);
            if (left > 0) PlayerPrefs.SetInt(DelistPendingPrefs + room, left);
            else PlayerPrefs.DeleteKey(DelistPendingPrefs + room);
            PlayerPrefs.Save();
        });
    }

    static void RemoveDelistedDecorations(DatabaseReference roomRef)
    {
        roomRef.Child("decorations").GetOnceAsync().ContinueWith(t =>
        {
            if (!t.IsCompleted || t.IsFaulted || t.IsCanceled || t.Result == null) return;
            foreach (var c in t.Result.Children)
            {
                string itemId = c.Child("itemId").Value?.ToString();
                if (!DelistRules.IsDelisted(itemId)) continue;
                c.Reference.RemoveValueAsync().ContinueWith(r =>
                {
                    if (r.IsFaulted) Debug.LogWarning("[Delist] 刪除營地裡的下架家具失敗：" + r.Exception?.GetBaseException()?.Message);
                });
            }
        });
    }
}
