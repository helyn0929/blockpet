namespace BlockPet.Data
{
    /// <summary>事件參數：文字或整數其中一個。</summary>
    public readonly struct AnalyticsParam
    {
        public readonly string key;
        public readonly string text;
        public readonly long? number;

        public AnalyticsParam(string key, string text) { this.key = key; this.text = text; number = null; }
        public AnalyticsParam(string key, long number) { this.key = key; text = null; this.number = number; }
    }

    public readonly struct AnalyticsEvent
    {
        public readonly string name;
        public readonly AnalyticsParam[] parameters;
        public AnalyticsEvent(string name, params AnalyticsParam[] parameters) { this.name = name; this.parameters = parameters; }
    }

    /// <summary>
    /// Firebase Analytics 自訂事件（2026-11-30 使用者決定）：
    /// - 只追蹤資料庫沒記錄的事：建立／加入／離開營地、寵物孵化／進化／畢業／死亡、寄出明信片、餵照片（類別、是否命中現在想吃）。
    /// - 事件裡只放 ID 和類別，不放照片、名字、聊天內容（參數只能用 <see cref="AllowedParams"/>）。
    /// 名稱照 Firebase 規則：英文小寫開頭、40 字以內；文字參數 100 字以內。
    /// 不碰 Firebase；送出在 GameAnalytics。
    /// </summary>
    public static class AnalyticsEvents
    {
        /// <summary>事件可以用的參數（全部是 ID 或類別）。</summary>
        public static readonly string[] AllowedParams =
        {
            "room_id", "to_room_id", "deleted", "breed", "pet_kind", "evo_type", "main_category", "category", "hit",
        };

        public static AnalyticsEvent RoomCreate(string roomId) => new AnalyticsEvent("room_create", Room(roomId));
        public static AnalyticsEvent RoomJoin(string roomId) => new AnalyticsEvent("room_join", Room(roomId));

        /// <summary>離開營地；deleted＝最後一個人離開，整個營地刪掉。</summary>
        public static AnalyticsEvent RoomLeave(string roomId, bool deleted) =>
            new AnalyticsEvent("room_leave", Room(roomId), new AnalyticsParam("deleted", deleted ? 1 : 0));

        /// <summary>開蛋（只有真的開蛋的那台記）；breed＝品種編號（PetBreeds），petKind＝dog／fish。</summary>
        public static AnalyticsEvent PetHatch(string roomId, int breed, string petKind) =>
            new AnalyticsEvent("pet_hatch", Room(roomId), new AnalyticsParam("breed", breed), Text("pet_kind", petKind));

        /// <summary>進化（只有判定進化的那台記）；evoType＝進化型（DexRules），mainCategory＝主色類別。</summary>
        public static AnalyticsEvent PetEvolve(string roomId, string evoType, string mainCategory) =>
            new AnalyticsEvent("pet_evolve", Room(roomId), Text("evo_type", evoType), Text("main_category", mainCategory));

        /// <summary>畢業（畢業系統還沒做，先定義好）。</summary>
        public static AnalyticsEvent PetGraduate(string roomId, int breed) =>
            new AnalyticsEvent("pet_graduate", Room(roomId), new AnalyticsParam("breed", breed));

        /// <summary>寵物死亡（每台手機每一次死亡記一次，見 <see cref="ShouldLogDeath"/>）。</summary>
        public static AnalyticsEvent PetDeath(string roomId) => new AnalyticsEvent("pet_death", Room(roomId));

        public static AnalyticsEvent PostcardSend(string roomId, string toRoomId) =>
            new AnalyticsEvent("postcard_send", Room(roomId), Text("to_room_id", toRoomId));

        /// <summary>餵一張照片：類別（沒辨識出來記 none）、是否命中現在想吃。</summary>
        public static AnalyticsEvent PhotoFeed(string roomId, string category, bool hit) =>
            new AnalyticsEvent("photo_feed", Room(roomId), Text("category", string.IsNullOrEmpty(category) ? "none" : category),
                               new AnalyticsParam("hit", hit ? 1 : 0));

        // ─── 死亡只記一次 ─────────────────────────────────────────────

        /// <summary>一次死亡的代號：營地＋最後一次餵食或復活的時間（復活後 heartsAt 會變，下次死亡就是新的一次）。</summary>
        public static string DeathKey(string room, long heartsAt) => room + "@" + heartsAt;

        /// <summary>要不要記這次死亡：死了、資料載入了、而且這一次還沒記過（重開 App、切回營地不重複記）。</summary>
        public static bool ShouldLogDeath(bool isDead, string lastLoggedKey, string room, long heartsAt) =>
            isDead && !string.IsNullOrEmpty(room) && heartsAt > 0 && DeathKey(room, heartsAt) != lastLoggedKey;

        static AnalyticsParam Room(string roomId) => Text("room_id", roomId);

        static AnalyticsParam Text(string key, string value)
        {
            value = value ?? "";
            return new AnalyticsParam(key, value.Length > 100 ? value.Substring(0, 100) : value);
        }
    }
}
