using System.Collections.Generic;
using BlockPet.Data;
using Firebase.Analytics;
using Firebase.Crashlytics;
using UnityEngine;

/// <summary>
/// Firebase Analytics 與 Crashlytics（2026-11-30）：
/// - FirebaseManager 確認 Firebase 可用後呼叫 <see cref="Init"/>：開啟 Analytics 收集、C# 沒接住的例外當成當機回報。
/// - 自訂事件的內容在 <see cref="AnalyticsEvents"/>（只放 ID 和類別），這裡只負責送出；初始化前的事件先排隊（最多 50 筆）。
/// - 使用者 ID 只放 Firebase uid，不放名字、Email。
/// 編輯器裡 Analytics、Crashlytics 不會真的送出（要在手機上看）。
/// </summary>
public static class GameAnalytics
{
    const int MaxQueued = 50;
    static bool _ready;
    static readonly List<AnalyticsEvent> _queue = new List<AnalyticsEvent>();

    /// <summary>Firebase 可用之後呼叫一次（可以在背景執行緒）。</summary>
    public static void Init()
    {
        try
        {
            Crashlytics.ReportUncaughtExceptionsAsFatal = true;
            FirebaseAnalytics.SetAnalyticsCollectionEnabled(true);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[GameAnalytics] 初始化失敗：" + e.Message);
            return;
        }
        List<AnalyticsEvent> pending;
        lock (_queue)
        {
            _ready = true;
            pending = new List<AnalyticsEvent>(_queue);
            _queue.Clear();
        }
        foreach (var e in pending) Send(e);
    }

    /// <summary>登入／登出時設定使用者 ID（只有 uid；登出傳 null）。</summary>
    public static void SetUser(string uid)
    {
        if (!_ready) return;
        try
        {
            FirebaseAnalytics.SetUserId(uid);
            Crashlytics.SetUserId(uid ?? "");
        }
        catch (System.Exception e) { Debug.LogWarning("[GameAnalytics] SetUser 失敗：" + e.Message); }
    }

    public static void Log(AnalyticsEvent e)
    {
        if (string.IsNullOrEmpty(e.name)) return;
        lock (_queue)
        {
            if (!_ready)
            {
                if (_queue.Count < MaxQueued) _queue.Add(e);
                return;
            }
        }
        Send(e);
    }

    static void Send(AnalyticsEvent e)
    {
        try
        {
            var ps = new Parameter[e.parameters != null ? e.parameters.Length : 0];
            for (int i = 0; i < ps.Length; i++)
            {
                var p = e.parameters[i];
                ps[i] = p.number.HasValue ? new Parameter(p.key, p.number.Value) : new Parameter(p.key, p.text ?? "");
            }
            FirebaseAnalytics.LogEvent(e.name, ps);
#if UNITY_EDITOR
            Debug.Log("[GameAnalytics] " + e.name);
#endif
        }
        catch (System.Exception ex) { Debug.LogWarning("[GameAnalytics] 送出 " + e.name + " 失敗：" + ex.Message); }
    }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
    /// <summary>
    /// Crashlytics 測試（只在開發版和編輯器編進去，正式版自動拿掉）：丟一個沒接住的例外，下次開 App 會上傳。
    /// 編輯器裡 Crashlytics 不會上傳，要在手機的 Development Build 測。
    /// </summary>
    public static void TestCrash()
    {
        Crashlytics.Log("BlockPet Crashlytics 測試按鈕");
        throw new System.Exception("BlockPet Crashlytics 測試（設定頁隱藏按鈕）");
    }
#endif
}
