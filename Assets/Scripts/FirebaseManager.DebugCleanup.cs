using System;
using System.Collections.Generic;
using System.Text;
using BlockPet.Feed;
using Firebase.Database;
using UnityEngine;

/// <summary>
/// （測試用）整理目前營地的寵物和圖鑑（2026-12-08 使用者：測試孵蛋、進化留下好多隻牧羊犬，每種只留一隻）。
/// - 每種樣子（PetBreeds.ArtIndex：黑白／茶色牧羊犬、小丑魚）只留一隻：主角一定留；其他先留站在地上的，再留最早的。
///   隕石牧羊犬（彩虹型）不留（測試做出來的，2026-12-08 使用者），除非牠是主角。
/// - 蛋不動。刪掉的寵物：pets/{id} 刪除、站的那塊地變空地。
/// - 圖鑑：只留連到「留下來的寵物」的紀錄（舊紀錄沒寫 pet 的，進化時間和 p1 一樣才算 p1），其他刪掉；已經給過的金幣不收回。
/// BlockPet/Debug/蛋/ 的「整理…（先看）」只印出來，「整理…（刪除）」才真的刪。
/// </summary>
public partial class FirebaseManager
{
    /// <summary>算出要刪哪些寵物（id）。</summary>
    List<string> DebugExtraPets(out List<string> keep)
    {
        keep = new List<string>();
        var groups = new Dictionary<int, List<PetInfo>>();
        foreach (var p in AllPets())
        {
            if (p == null || p.IsEgg) { if (p != null) keep.Add(p.id); continue; }
            int k = PetBreeds.ArtIndex(p.breed, p.evolution != null ? p.evolution.type : null);
            if (!groups.TryGetValue(k, out var list)) groups[k] = list = new List<PetInfo>();
            list.Add(p);
        }
        string main = MainPetId;
        var extra = new List<string>();
        int rainbow = PetBreeds.ArtIndex(PetBreeds.Normalize(0), DexRules.Rainbow);
        foreach (var kv in groups)
        {
            var g = kv.Value;
            // 隕石牧羊犬（彩虹型）是測試進化做出來的，沒真的抽到：整組不留（主角例外，2026-12-08 使用者）
            if (kv.Key == rainbow)
            {
                foreach (var p in g) if (p.id == main) keep.Add(p.id); else extra.Add(p.id);
                continue;
            }
            g.Sort((a, b) =>
            {
                int ra = a.id == main ? 0 : !string.IsNullOrEmpty(a.land) ? 1 : 2;
                int rb = b.id == main ? 0 : !string.IsNullOrEmpty(b.land) ? 1 : 2;
                if (ra != rb) return ra.CompareTo(rb);
                long ta = a.createdAt > 0 ? a.createdAt : a.bornAt, tb = b.createdAt > 0 ? b.createdAt : b.bornAt;
                return ta.CompareTo(tb);
            });
            keep.Add(g[0].id);
            for (int i = 1; i < g.Count; i++) if (g[i].id != main) extra.Add(g[i].id); else keep.Add(g[i].id);
        }
        return extra;
    }

    /// <summary>這筆圖鑑紀錄是不是留下來的寵物的（舊紀錄沒寫 pet：進化時間和 p1 一樣才算 p1）。</summary>
    bool DexEntryKept(Dictionary<string, object> e, HashSet<string> keep)
    {
        string pet = e.TryGetValue("pet", out var pv) ? pv?.ToString() : null;
        if (!string.IsNullOrEmpty(pet)) return keep.Contains(pet);
        var p1 = PetView(PetRosterRules.LegacyPetId);
        long at = ReadLong(e, "at");
        return keep.Contains(PetRosterRules.LegacyPetId) && p1 != null && p1.evolution != null && at > 0 && p1.evolution.at == at;
    }

    /// <summary>（測試用）整理寵物和圖鑑；apply＝false 只回傳要刪什麼。done(說明) 主執行緒。</summary>
    public void DebugCleanupPets(bool apply, Action<string> done)
    {
        if (dbRef == null || string.IsNullOrEmpty(_roomId) || !RosterReady) { done?.Invoke("寵物資料還沒讀到，等一下再試"); return; }
        var extra = DebugExtraPets(out var keepList);
        var keep = new HashSet<string>(keepList);
        var sb = new StringBuilder();
        sb.Append($"營地 {_roomId}：留 {keep.Count} 隻");
        foreach (var id in keepList) { var p = PetView(id); sb.Append($"\n  留 {id}：{p?.DisplayName}（{Look(p)}）{(id == MainPetId ? "・主角" : "")}"); }
        sb.Append($"\n要刪 {extra.Count} 隻");
        foreach (var id in extra) { var p = PetView(id); sb.Append($"\n  刪 {id}：{p?.DisplayName}（{Look(p)}）{(string.IsNullOrEmpty(p?.land) ? "休息中" : "在 " + p.land)}"); }

        RoomRoot().Child("dex").GetOnceAsync().ContinueWith(t =>
        {
            var dropDex = new List<string>(); // series/form/key
            if (t.IsCompleted && !t.IsFaulted && t.Result != null && t.Result.Value is Dictionary<string, object> root)
                foreach (var s in root)
                    if (s.Value is Dictionary<string, object> forms)
                        foreach (var f in forms)
                            if (f.Value is Dictionary<string, object> entries)
                                foreach (var e in entries)
                                    if (e.Value is Dictionary<string, object> d && !DexEntryKept(d, keep)) dropDex.Add($"{s.Key}/{f.Key}/{e.Key}");
            OnMain(() =>
            {
                sb.Append($"\n圖鑑要刪 {dropDex.Count} 筆");
                foreach (var k in dropDex) sb.Append("\n  ").Append(k);
                if (!apply) { done?.Invoke(sb.ToString()); return; }

                var updates = new Dictionary<string, object>();
                string room = _roomId;
                foreach (var id in extra) updates[$"Rooms/{room}/pets/{id}"] = null;
                foreach (var l in Lands) if (!string.IsNullOrEmpty(l.pet) && extra.Contains(l.pet)) updates[$"Rooms/{room}/lands/{l.id}/pet"] = "";
                foreach (var k in dropDex) updates[$"Rooms/{room}/dex/{k}"] = null;
                if (updates.Count == 0) { done?.Invoke(sb.Append("\n沒有要刪的").ToString()); return; }
                dbRef.UpdateChildrenAsync(updates).ContinueWith(t2 =>
                {
                    bool ok = t2.IsCompleted && !t2.IsFaulted && !t2.IsCanceled;
                    OnMain(() => done?.Invoke(sb.Append(ok ? "\n已刪除" : "\n刪除失敗：" + t2.Exception?.GetBaseException()?.Message).ToString()));
                });
            });
        });
    }

    static string Look(PetInfo p)
    {
        if (p == null) return "?";
        if (p.IsEgg) return "蛋";
        string type = p.evolution != null ? p.evolution.type : null;
        return PetBreeds.Name(p.breed) + (string.IsNullOrEmpty(type) ? "・還沒進化" : "・" + type);
    }
}
