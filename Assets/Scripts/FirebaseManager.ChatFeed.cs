using System;
using System.Collections.Generic;
using BlockPet.Data;
using Firebase.Database;
using UnityEngine;

/// <summary>
/// 聊天監聽（docs/design/blockpet-data-split-spec.md 2.2 B、3.1；2026-11-28 定案方案 2）。什麼時候讀、讀多少由 <see cref="ChatFeed"/> 決定：
/// - 進入營地：讀一次最新 50 則，再開「只收新訊息」的小監聽（timestamp 從進入營地的時間開始，不讀歷史）。
/// - 打開聊天室：監聽最新 50 則；往上捲（「看更早的訊息」）再讀 50 則。
/// - 離開聊天室：停止聊天室的監聽，保留只收新訊息的小監聽（chatRead、photoReplies 完成前的過渡做法）。
/// 收到的訊息都放進 <see cref="ChatEntries"/>（依 key 合併，不重複）。
/// </summary>
public partial class FirebaseManager
{
    ChatFeed _chatFeedImpl;
    ChatFeed ChatFeedNow => _chatFeedImpl ??= new ChatFeed(new FirebaseChatSource(this));

    /// <summary>伺服器上可能還有更早的訊息（「看更早的訊息」要不要顯示）。</summary>
    public bool ChatMayHaveOlder { get; private set; }
    public bool ChatLoadingOlder => _chatFeedImpl != null && _chatFeedImpl.LoadingOlder;

    /// <summary>更早的訊息讀回來了（參數＝新加進快取幾則）。主執行緒。</summary>
    public static event Action<int> OnChatOlderLoaded;

    bool CanListenChat => !string.IsNullOrEmpty(_roomId) && dbRef != null && auth?.CurrentUser != null;

    /// <summary>進入營地時呼叫（很多地方會呼叫；同一個營地不重複讀）。</summary>
    void TryStartListeningForMessages()
    {
        // 初始化從背景執行緒呼叫：丟回主執行緒（ChatFeed 只在主執行緒用；兩邊同時進來會讀兩次同一個查詢，desktop SDK 會斷言，2026-11-30）
        if (!IsMainThread) { OnMain(TryStartListeningForMessages); return; }
        if (!CanListenChat)
        {
#if UNITY_EDITOR
            if (auth != null && auth.CurrentUser == null) Debug.Log("[FirebaseManager] Chat listen skipped: not signed in (auth.CurrentUser is null).");
#endif
            return;
        }
        ChatFeedNow.EnterRoom(_roomId, ServerNowMs / 1000L);
    }

    /// <summary>打開聊天室：確定已進入營地，再開聊天室的監聽（最新 50 則）。</summary>
    public void EnsureChatListening()
    {
        TryStartListeningForMessages();
        ChatFeedNow.OpenChat();
    }

    /// <summary>離開聊天室：停止聊天室的監聽，保留只收新訊息的小監聽。</summary>
    public void StopChatListening() => _chatFeedImpl?.CloseChat();

    /// <summary>「看更早的訊息」：讀目前最舊那則以前的 50 則。正在讀或沒有更早的回傳 false。</summary>
    public bool LoadOlderChat()
    {
        if (!CanListenChat || !ChatMayHaveOlder) return false;
        long oldest = _chatEntries.Count > 0 ? _chatEntries[0].msg.timestamp : ServerNowMs / 1000L;
        return ChatFeedNow.LoadOlder(oldest);
    }

    /// <summary>換營地、登出：全部停掉、快取清空。</summary>
    void ResetChatListenState()
    {
        RememberRecentChat(_chatFeedImpl?.Room); // 轉盤彈幕用（編輯器不另外讀別的營地的聊天，2026-12-08）
        _chatFeedImpl?.LeaveRoom();
        ChatMayHaveOlder = false;
        if (_chatEntries.Count > 0)
        {
            _chatEntries.Clear();
            OnChatEntriesReset?.Invoke();
        }
    }

    /// <summary>離開營地前記下最新幾則文字訊息（GetRecentChat 在編輯器用）。</summary>
    void RememberRecentChat(string room)
    {
        if (string.IsNullOrEmpty(room) || _chatEntries.Count == 0) return;
        var mine = new List<ChatMessage>();
        foreach (var e in _chatEntries)
            if (e?.msg != null && !e.msg.IsSystem && !string.IsNullOrWhiteSpace(e.msg.message)) mine.Add(e.msg);
        mine.Sort((a, b) => a.timestamp.CompareTo(b.timestamp));
        if (mine.Count > 5) mine.RemoveRange(0, mine.Count - 5);
        lock (_recentChatByRoom) _recentChatByRoom[room] = mine;
    }

    // ─── Firebase 實作 ─────────────────────────────────────────────

    /// <summary>
    /// 讀寫 Rooms/{roomId}/Chat。收到的資料一律回主執行緒、確認還是同一個營地／同一個查詢才放進快取。
    /// 小監聽等「最新 50 則」讀回來才開（同一路徑同時讀和開監聽，desktop 版 SDK 會斷言）。編輯器另有做法，見下面「編輯器專用」。
    /// </summary>
    sealed class FirebaseChatSource : IChatSource
    {
        readonly FirebaseManager _fb;
#if !UNITY_EDITOR
        Query _newQuery, _windowQuery;
#endif
        readonly List<(Query q, EventHandler<ChildChangedEventArgs> add, EventHandler<ChildChangedEventArgs> change, EventHandler<ChildChangedEventArgs> remove)> _hooks
            = new List<(Query, EventHandler<ChildChangedEventArgs>, EventHandler<ChildChangedEventArgs>, EventHandler<ChildChangedEventArgs>)>();
#if !UNITY_EDITOR
        string _latestLoadingRoom;
        (string room, long from)? _pendingNew;
#endif

        public FirebaseChatSource(FirebaseManager fb) => _fb = fb;

        Query Chat(string roomId) => _fb.dbRef.Child("Rooms").Child(roomId).Child("Chat").OrderByChild("timestamp");

        // desktop 版 SDK（Unity 編輯器）讀過一次的查詢不會完全放掉，之後再監聽「一模一樣」的查詢會斷言
        // （Listen() called twice for same QuerySpec，2026-11-30 進營地讀最新 50 則、再打開聊天室時發生）。
        // 每次查詢加一個不同的、遠在未來的上限（訊息時間是 Unix 秒，不會碰到），讓查詢條件都不一樣，結果不變。
        const double FarFuture = 9_000_000_000_000d;
        long _seq;
        double UniqueEnd() => FarFuture - (++_seq);

        bool StillIn(string roomId) => _fb._roomId == roomId && _fb._chatFeedImpl != null && _fb._chatFeedImpl.Room == roomId;

#if UNITY_EDITOR
        // ── 編輯器專用（2026-12-06）：desktop 版 SDK 在「同一個聊天位置先一次性讀取、讀完後再開監聽」時會原生當機
        //   （SyncTree::AddEventRegistration → VariantUpdateChild；進營地開「只收新訊息」、打開聊天室開「聊天室 50」都當過）。
        //   所以編輯器裡聊天完全不用一次性讀取：進營地就開一個「最新 50 則」的監聽，一直開到離開營地，
        //   同時當首頁未讀、聊天室、新訊息用；「看更早的訊息」在編輯器不提供。手機（iOS 原生 SDK）照原本的做法。
        Query _editorQuery;
        string _editorRoom;

        void EditorListen(string roomId, int limit)
        {
            if (_editorQuery != null && _editorRoom == roomId) return;
            EditorStop();
            TraceListen("聊天：編輯器用一個監聽（最新 " + limit + "）");
            _editorRoom = roomId;
            _editorQuery = Chat(roomId).EndAt(UniqueEnd()).LimitToLast(limit);
            Hook(_editorQuery, roomId, () => _editorQuery);
            _fb.ChatMayHaveOlder = false;
        }

        void EditorStop()
        {
            Unhook(_editorQuery);
            _editorQuery = null;
            _editorRoom = null;
        }

        public void FetchLatest(string roomId, int limit) => EditorListen(roomId, limit);

        public void FetchBefore(string roomId, long beforeTimestamp, int limit)
        {
            _fb.OnMain(() =>
            {
                _fb.ChatMayHaveOlder = false;
                _fb._chatFeedImpl?.OlderLoaded();
                OnChatOlderLoaded?.Invoke(0);
            });
        }

        public void ListenNewFrom(string roomId, long fromTimestamp) { }

        /// <summary>離開營地時 ChatFeed 會呼叫：停掉編輯器的那個監聽。</summary>
        public void StopNew() => EditorStop();

        public void ListenWindow(string roomId, int limit) => EditorListen(roomId, limit);

        public void StopWindow() { } // 離開聊天室不停：同一個監聽還要給首頁用
#else
        public void FetchLatest(string roomId, int limit)
        {
            _latestLoadingRoom = roomId;
            TraceListen("聊天：讀最新 " + limit);
            Chat(roomId).EndAt(UniqueEnd()).LimitToLast(limit).GetOnceAsync().ContinueWith(t =>
            {
                var entries = new List<ChatEntry>();
                bool ok = t.IsCompleted && !t.IsFaulted && !t.IsCanceled && t.Result != null;
                if (!ok) Debug.LogWarning("[FirebaseManager] 讀最新聊天失敗：" + (t.Exception?.GetBaseException().Message ?? "canceled"));
                else foreach (var c in t.Result.Children) { var e = ParseChatEntry(c); if (e != null) entries.Add(e); }
                _fb.OnMain(() =>
                {
                    if (_latestLoadingRoom == roomId) _latestLoadingRoom = null;
                    if (!StillIn(roomId)) return;
                    foreach (var e in entries) _fb.UpsertChatEntry(e);
                    _fb.ChatMayHaveOlder = entries.Count >= limit;
                    if (_pendingNew.HasValue && _pendingNew.Value.room == roomId)
                    {
                        var p = _pendingNew.Value;
                        _pendingNew = null;
                        ListenNewFrom(p.room, p.from);
                    }
                });
            });
        }

        public void FetchBefore(string roomId, long beforeTimestamp, int limit)
        {
            // EndAt 含最舊那則本身，多讀一則；重複的依 key 合併
            Chat(roomId).EndAt(beforeTimestamp).LimitToLast(limit + 1).GetOnceAsync().ContinueWith(t =>
            {
                var entries = new List<ChatEntry>();
                bool ok = t.IsCompleted && !t.IsFaulted && !t.IsCanceled && t.Result != null;
                if (!ok) Debug.LogWarning("[FirebaseManager] 讀更早的聊天失敗：" + (t.Exception?.GetBaseException().Message ?? "canceled"));
                else foreach (var c in t.Result.Children) { var e = ParseChatEntry(c); if (e != null) entries.Add(e); }
                _fb.OnMain(() =>
                {
                    if (!StillIn(roomId)) return;
                    int before = _fb._chatEntries.Count;
                    foreach (var e in entries) _fb.UpsertChatEntry(e);
                    int added = _fb._chatEntries.Count - before;
                    if (ok) _fb.ChatMayHaveOlder = entries.Count > limit;
                    _fb._chatFeedImpl?.OlderLoaded();
                    OnChatOlderLoaded?.Invoke(added);
                });
            });
        }

        public void ListenNewFrom(string roomId, long fromTimestamp)
        {
            if (_latestLoadingRoom == roomId) { _pendingNew = (roomId, fromTimestamp); return; } // 等最新 50 則讀回來
            StopNew();
            TraceListen("聊天：只收新訊息");
            _newQuery = Chat(roomId).StartAt(fromTimestamp).EndAt(UniqueEnd());
            Hook(_newQuery, roomId, () => _newQuery);
        }

        public void StopNew()
        {
            _pendingNew = null;
            Unhook(_newQuery);
            _newQuery = null;
        }

        public void ListenWindow(string roomId, int limit)
        {
            StopWindow();
            TraceListen("聊天：聊天室 " + limit);
            _windowQuery = Chat(roomId).EndAt(UniqueEnd()).LimitToLast(limit);
            Hook(_windowQuery, roomId, () => _windowQuery);
        }

        public void StopWindow()
        {
            Unhook(_windowQuery);
            _windowQuery = null;
        }
#endif

        void Hook(Query q, string roomId, Func<Query> current)
        {
            EventHandler<ChildChangedEventArgs> add = (s, a) => Upsert(a, roomId, q, current);
            EventHandler<ChildChangedEventArgs> change = (s, a) => Upsert(a, roomId, q, current);
            EventHandler<ChildChangedEventArgs> remove = (s, a) =>
            {
                if (a.DatabaseError != null || a.Snapshot == null) return;
                if (!TryGetChatSnapshotKey(a.Snapshot, out string key)) return;
                _fb.OnMain(() =>
                {
                    if (!ReferenceEquals(current(), q) || !StillIn(roomId)) return;
                    if (_fb._chatEntries.RemoveAll(e => e.key == key) > 0) OnChatEntryRemoved?.Invoke(key);
                });
            };
            q.ChildAdded += add;
            q.ChildChanged += change;
            q.ChildRemoved += remove;
            _hooks.Add((q, add, change, remove));
        }

        void Upsert(ChildChangedEventArgs a, string roomId, Query q, Func<Query> current)
        {
            if (a.DatabaseError != null) { Debug.LogWarning("[FirebaseManager] 聊天監聽錯誤：" + a.DatabaseError.Message); return; }
            var entry = ParseChatEntry(a.Snapshot);
            if (entry == null) return;
            _fb.OnMain(() =>
            {
                if (!ReferenceEquals(current(), q) || !StillIn(roomId)) return;
                _fb.UpsertChatEntry(entry);
            });
        }

        void Unhook(Query q)
        {
            if (q == null) return;
            TraceListen("聊天：停止監聽");
            for (int i = _hooks.Count - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(_hooks[i].q, q)) continue;
                q.ChildAdded -= _hooks[i].add;
                q.ChildChanged -= _hooks[i].change;
                q.ChildRemoved -= _hooks[i].remove;
                _hooks.RemoveAt(i);
            }
        }
    }

    /// <summary>丟回主執行緒做。</summary>
    void OnMain(Action a)
    {
        lock (_mainThreadQueue) _mainThreadQueue.Enqueue(a);
    }
}
