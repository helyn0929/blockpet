namespace BlockPet.Data
{
    /// <summary>聊天訊息從哪裡讀（現在是 Realtime Database 的 Rooms/{roomId}/Chat）。收到的訊息由實作自己放進快取。</summary>
    public interface IChatSource
    {
        /// <summary>讀一次最新 limit 則（不監聽）。</summary>
        void FetchLatest(string roomId, int limit);
        /// <summary>讀一次 beforeTimestamp（含）以前的 limit 則（往上捲載更早的）。</summary>
        void FetchBefore(string roomId, long beforeTimestamp, int limit);
        /// <summary>只收新訊息的小監聽：timestamp 從 fromTimestamp 開始，不讀更早的歷史。</summary>
        void ListenNewFrom(string roomId, long fromTimestamp);
        void StopNew();
        /// <summary>聊天室打開時的監聽：最新 limit 則（含 emoji、收回的即時變化）。</summary>
        void ListenWindow(string roomId, int limit);
        void StopWindow();
    }

    /// <summary>
    /// 聊天什麼時候讀、讀多少（docs/design/blockpet-data-split-spec.md 2.2 B、3.1，2026-11-28 定案方案 2）：
    /// - 進入營地：讀一次最新 50 則（首頁未讀數、相簿、拍立得留言用），再開「只收新訊息」的小監聽（從進入營地的時間開始）。
    /// - 打開聊天室：監聽最新 50 則；往上捲再讀 50 則。
    /// - 離開聊天室：停止聊天室的監聽，保留只收新訊息的小監聽（chatRead、photoReplies 完成前的過渡做法）。
    /// - 換營地：兩個監聽都停掉，換新營地重來；不會讀其他營地的訊息。
    /// 不碰 Firebase，測試用假的 <see cref="IChatSource"/>。只在主執行緒用。
    /// </summary>
    public sealed class ChatFeed
    {
        public const int PageSize = 50;
        /// <summary>小監聽往前多收幾秒（訊息時間是傳送者手機的時間，可能慢一點；重複的訊息依 key 合併）。</summary>
        public const long NewOnlyMarginSeconds = 120;

        readonly IChatSource _source;
        string _room;
        bool _windowOpen;
        bool _loadingOlder;

        public ChatFeed(IChatSource source) => _source = source;

        public string Room => _room;
        public bool WindowOpen => _windowOpen;
        public bool LoadingOlder => _loadingOlder;

        /// <summary>進入營地（同一個營地不重複）；nowSeconds＝現在的時間（Unix 秒，和訊息的 timestamp 同單位）。</summary>
        public void EnterRoom(string roomId, long nowSeconds)
        {
            if (string.IsNullOrEmpty(roomId) || roomId == _room) return;
            LeaveRoom();
            _room = roomId;
            _source.FetchLatest(roomId, PageSize);
            _source.ListenNewFrom(roomId, nowSeconds - NewOnlyMarginSeconds);
        }

        /// <summary>離開營地（換營地、登出）：全部停掉。</summary>
        public void LeaveRoom()
        {
            if (_room == null) return;
            CloseChat();
            _source.StopNew();
            _room = null;
            _loadingOlder = false;
        }

        public void OpenChat()
        {
            if (_room == null || _windowOpen) return;
            _windowOpen = true;
            _source.ListenWindow(_room, PageSize);
        }

        public void CloseChat()
        {
            if (!_windowOpen) return;
            _windowOpen = false;
            _source.StopWindow();
        }

        /// <summary>往上捲：讀 oldestTimestamp 以前的 50 則（上一次還沒回來就不重複讀）。</summary>
        public bool LoadOlder(long oldestTimestamp)
        {
            if (_room == null || _loadingOlder) return false;
            _loadingOlder = true;
            _source.FetchBefore(_room, oldestTimestamp, PageSize);
            return true;
        }

        /// <summary>更早的訊息讀回來了（成功或失敗都要呼叫）。</summary>
        public void OlderLoaded() => _loadingOlder = false;
    }
}
