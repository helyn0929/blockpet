using System;
using System.Collections.Generic;
using BlockPet.Feed;
using Firebase.Database;
using UnityEngine;

/// <summary>
/// 開新空間的第一隻（設計 5.24「開新空間」、⑦，2026-12-07 使用者決定）：
/// - 免費蛋只有剛開始玩、建立第一個空間時送一顆（目前做法：牧羊犬、小丑魚各 1/2，見 HatchEgg）。用過記在 Users/{uid}/freeEggUsed。
/// - 之後開新空間，第一隻一定要用自己營地蛋籃裡的蛋；用 A 營地的蛋，那顆就從 A 營地的蛋籃拿走。
/// - 不能從別的營地帶寵物過去、不能空著。
/// 「空間」＝轉盤上的一格（每人免費 3 個，之後付費解鎖：還沒做）；和同一個空間裡的「地」無關。
/// </summary>
public partial class FirebaseManager
{
    /// <summary>可以拿來開新空間的一顆蛋：在哪個營地的蛋籃。</summary>
    public class NewRoomEgg
    {
        public string roomId, roomName;
        public BasketEgg egg;
    }

    DatabaseReference UserRoot()
    {
        string uid = GetUserId();
        return dbRef == null || string.IsNullOrEmpty(uid) ? null : dbRef.Child(UsersNode).Child(uid);
    }

    /// <summary>
    /// 這次開空間能不能用免費蛋：還沒用過（Users/{uid}/freeEggUsed）而且一個空間都還沒有。
    /// 以前就有空間的老玩家沒有這個記號，有空間就當作用過了。done 在主執行緒。
    /// </summary>
    public void CheckFreeFirstEgg(Action<bool> done)
    {
        var u = UserRoot();
        if (u == null) { done?.Invoke(false); return; }
        u.Child("freeEggUsed").GetOnceAsync().ContinueWith(t =>
        {
            bool used = t.IsCompleted && !t.IsFaulted && !t.IsCanceled && t.Result != null && t.Result.Exists && t.Result.Value is bool b && b;
            if (used) { OnMain(() => done?.Invoke(false)); return; }
            u.Child("rooms").GetOnceAsync().ContinueWith(t2 =>
            {
                bool ok2 = t2.IsCompleted && !t2.IsFaulted && !t2.IsCanceled;
                bool hasRooms = ok2 && t2.Result != null && t2.Result.Exists && t2.Result.ChildrenCount > 0;
                OnMain(() => done?.Invoke(ok2 && !hasRooms));
            });
        });
    }

    void MarkFreeEggUsed() => UserRoot()?.Child("freeEggUsed").SetValueAsync(true);

    /// <summary>測試用（BlockPet/Debug/蛋）：拿掉「免費蛋用過了」的記號。注意：還有空間的帳號照樣當作用過。</summary>
    public void DebugClearFreeEggUsed() => UserRoot()?.Child("freeEggUsed").RemoveValueAsync();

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

    /// <summary>我所有營地蛋籃裡的蛋（現在這個營地排最前面）。done 在主執行緒。</summary>
    public void LoadMyBasketEggs(Action<List<NewRoomEgg>> done)
    {
        var result = new List<NewRoomEgg>();
        var u = UserRoot();
        if (u == null) { done?.Invoke(result); return; }
        u.Child("rooms").GetOnceAsync().ContinueWith(t =>
        {
            var rooms = new List<string>();
            if (t.IsCompleted && !t.IsFaulted && !t.IsCanceled && t.Result != null)
                foreach (var c in t.Result.Children) rooms.Add(c.Key);
            OnMain(() =>
            {
                string current = _roomId;
                rooms.Sort((a, b) => (b == current).CompareTo(a == current));
                int pending = rooms.Count;
                if (pending == 0) { done?.Invoke(result); return; }
                var perRoom = new Dictionary<string, List<NewRoomEgg>>();
                foreach (var r in rooms)
                {
                    string room = r;
                    LoadRoomBasketForNewRoom(room, list =>
                    {
                        perRoom[room] = list;
                        if (--pending > 0) return;
                        foreach (var rr in rooms) if (perRoom.TryGetValue(rr, out var l)) result.AddRange(l);
                        done?.Invoke(result);
                    });
                }
            });
        });
    }

    /// <summary>一個營地的蛋籃（eggBasket＋以前在商店買的數量）＋營地名字。現在這個營地的蛋籃正在監聽，用記憶體裡的。</summary>
    void LoadRoomBasketForNewRoom(string room, Action<List<NewRoomEgg>> done)
    {
        var list = new List<NewRoomEgg>();
        var root = dbRef.Child("Rooms").Child(room);
        root.Child("meta").Child("name").GetOnceAsync().ContinueWith(tn =>
        {
            string name = tn.IsCompleted && !tn.IsFaulted && !tn.IsCanceled && tn.Result != null ? tn.Result.Value?.ToString() : null;
            if (string.IsNullOrWhiteSpace(name)) name = "營地";
            OnMain(() =>
            {
                if (room == _roomId)
                {
                    foreach (var b in _basket) list.Add(new NewRoomEgg { roomId = room, roomName = name, egg = b });
                    done?.Invoke(list);
                    return;
                }
                root.Child("eggBasket").GetOnceAsync().ContinueWith(tb =>
                {
                    if (tb.IsCompleted && !tb.IsFaulted && !tb.IsCanceled && tb.Result != null)
                        foreach (var c in tb.Result.Children)
                        {
                            string egg = c.Child("egg").Value?.ToString();
                            if (!EggRules.IsBasketEgg(egg)) continue;
                            list.Add(new NewRoomEgg
                            {
                                roomId = room, roomName = name,
                                egg = new BasketEgg
                                {
                                    key = c.Key, egg = egg, by = c.Child("by").Value?.ToString(),
                                    byName = c.Child("byName").Value?.ToString(), at = ToLong(c.Child("at").Value),
                                },
                            });
                        }
                    root.Child("shop").GetOnceAsync().ContinueWith(ts =>
                    {
                        if (ts.IsCompleted && !ts.IsFaulted && !ts.IsCanceled && ts.Result != null)
                            foreach (var c in ts.Result.Children)
                            {
                                if (!EggRules.IsBasketEgg(c.Key)) continue;
                                long n = ToLong(c.Value);
                                for (int i = 0; i < n; i++)
                                    list.Add(new NewRoomEgg { roomId = room, roomName = name, egg = new BasketEgg { key = "legacy:" + c.Key + ":" + i, egg = c.Key, legacy = true } });
                            }
                        OnMain(() => done?.Invoke(list));
                    });
                });
            });
        });
    }

    /// <summary>
    /// 用蛋籃的蛋開新空間：先從原本的營地拿走那顆（交易，被別人先用掉就失敗），再建立空間（第一隻是這顆蛋，孵出固定品種）。
    /// 建立失敗就把蛋放回去。done(ok, 原因) 在主執行緒。
    /// </summary>
    public void CreateRoomFromEgg(string roomId, string roomName, NewRoomEgg src, Action<bool, string> done)
    {
        if (dbRef == null || src == null || src.egg == null) { done?.Invoke(false, "還沒準備好，請再試一次"); return; }
        int breed = EggRules.BreedForEgg(src.egg.egg);
        if (breed < 0) { done?.Invoke(false, "這顆蛋孵不出來"); return; }
        TakeEgg(src, ok =>
        {
            if (!ok) { done?.Invoke(false, "這顆蛋已經被用掉了，換一顆試試"); return; }
            CreateRoomCore(roomId, roomName, breed, (ok2, err) =>
            {
                if (!ok2) PutEggBack(src);
                done?.Invoke(ok2, ok2 ? null : "建立失敗，蛋已經放回蛋籃");
            });
        });
    }

    void TakeEgg(NewRoomEgg src, Action<bool> done)
    {
        var root = dbRef.Child("Rooms").Child(src.roomId);
        bool legacy = src.egg.legacy || (src.egg.key != null && src.egg.key.StartsWith("legacy:"));
        bool missing = false;
        var node = legacy ? root.Child("shop").Child(src.egg.egg) : root.Child("eggBasket").Child(src.egg.key);
        node.RunTransaction(data =>
        {
            missing = false;
            if (legacy)
            {
                long cur = 0;
                try { if (data.Value != null) cur = Convert.ToInt64(data.Value); } catch { }
                if (cur <= 0) { missing = true; return TransactionResult.Abort(); }
                data.Value = cur - 1;
            }
            else
            {
                if (data.Value == null) { missing = true; return TransactionResult.Abort(); }
                data.Value = null;
            }
            return TransactionResult.Success(data);
        }).ContinueWith(t =>
        {
            bool ok = t.IsCompleted && !t.IsFaulted && !t.IsCanceled && !missing;
            OnMain(() =>
            {
                if (ok && legacy && src.roomId == _roomId) RefreshLegacyEggs();
                done?.Invoke(ok);
            });
        });
    }

    void PutEggBack(NewRoomEgg src)
    {
        var root = dbRef.Child("Rooms").Child(src.roomId);
        bool legacy = src.egg.legacy || (src.egg.key != null && src.egg.key.StartsWith("legacy:"));
        if (legacy)
        {
            root.Child("shop").Child(src.egg.egg).RunTransaction(data =>
            {
                long cur = 0;
                try { if (data.Value != null) cur = Convert.ToInt64(data.Value); } catch { }
                data.Value = cur + 1;
                return TransactionResult.Success(data);
            });
            return;
        }
        root.Child("eggBasket").Child(src.egg.key).SetValueAsync(new Dictionary<string, object>
        {
            ["egg"] = src.egg.egg, ["by"] = src.egg.by ?? "", ["byName"] = src.egg.byName ?? "", ["at"] = src.egg.at,
        });
    }
}
