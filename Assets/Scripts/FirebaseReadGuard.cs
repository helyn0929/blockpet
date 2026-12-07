using System.Collections.Generic;
using System.Threading.Tasks;
using Firebase.Database;
using UnityEngine;

/// <summary>
/// 一次性讀取 Realtime Database 都走這裡（2026-12-06，追 Editor 按 Play 原生當機）。
/// 桌面版 Firebase 同一個路徑同時開兩個讀取會「Listen() called twice for same QuerySpec」，之後在
/// SyncTree::AddEventRegistration 當掉；所以同一路徑還在讀的時候，第二次直接共用第一次的結果。
/// Editor 裡記下每次讀的路徑（[FBRead]），當機時 Editor.log 最後一行就是最後開的讀取。找到原因後拿掉記錄。
/// </summary>
public static class FirebaseReadGuard
{
    static readonly Dictionary<string, Task<DataSnapshot>> _inFlight = new Dictionary<string, Task<DataSnapshot>>();

    public static Task<DataSnapshot> GetOnceAsync(this DatabaseReference r)
    {
        string key = r.ToString();
        lock (_inFlight)
        {
            if (_inFlight.TryGetValue(key, out var running))
            {
                Trace("共用進行中的讀取 " + key);
                return running;
            }
            Trace("讀 " + key);
            var t = r.GetValueAsync();
            _inFlight[key] = t;
            t.ContinueWith(_ =>
            {
                lock (_inFlight)
                    if (_inFlight.TryGetValue(key, out var cur) && cur == t) _inFlight.Remove(key);
            });
            return t;
        }
    }

    /// <summary>查詢（OrderBy／Limit…）：條件不同不能共用，只記路徑。</summary>
    public static Task<DataSnapshot> GetOnceAsync(this Query q)
    {
        Trace("讀查詢 " + q.Reference);
        return q.GetValueAsync();
    }

    // 2026-12-06 追編輯器當機時每次讀取都印 [FBRead]；找到原因（見 FirebaseManager.ChatFeed 編輯器專用）後關掉，要再追時打開 TraceReads
    static readonly bool TraceReads = false; // 不用 const：const false 會有「永遠不會執行」的警告

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    static void Trace(string what)
    {
        if (TraceReads) Debug.Log($"[FBRead] {what}（執行緒 {System.Threading.Thread.CurrentThread.ManagedThreadId}）");
    }
}
