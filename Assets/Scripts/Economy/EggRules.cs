namespace BlockPet.Feed
{
    /// <summary>
    /// 新空間的蛋（2026-11-15 使用者決定）：新房間 petState.egg = "egg"；開房間的人餵第一張照片時開蛋。
    /// 沒有 egg 欄位＝已經孵化（舊房間都是這樣）。蛋還沒開時只有開房間的人能餵。
    /// </summary>
    public static class EggRules
    {
        public const string EggValue = "egg";

        public static bool IsEgg(string egg) => egg == EggValue;

        /// <summary>開蛋時 transaction 用：還是蛋就寫入抽到的品種；已經孵化（別台手機先開了）就沿用現有的，不重抽。</summary>
        public static (bool write, int breed) Hatch(string currentEgg, int currentIndex, int rolled) =>
            IsEgg(currentEgg) ? (true, rolled) : (false, currentIndex);

        public static bool CanFeed(bool isEgg, bool isOwner) => !isEgg || isOwner;

        /// <summary>餵食入口要不要擋：寵物狀態還沒載入（不知道是不是蛋）也先擋，免得別人趁載入時餵了蛋。</summary>
        public static bool FeedBlocked(bool loaded, bool isEgg, bool isOwner) => !loaded || !CanFeed(isEgg, isOwner);

        /// <summary>
        /// 餵食入口要不要擋（2026-11-30 改）：寵物狀態沒載入先擋；還是蛋時，還不知道誰開的房間（營地 meta 晚到）也先擋，
        /// 知道了只有開房間的人能餵。孵化之後誰都能餵。
        /// </summary>
        public static bool FeedBlocked(bool loaded, bool isEgg, bool ownerKnown, bool isOwner) =>
            !loaded || (isEgg && (!ownerKnown || !isOwner));

        /// <summary>擋住時要不要說「等○○來打開我」：確定是蛋、確定知道開房間的人、而且我不是。</summary>
        public static bool SayWait(bool loaded, bool isEgg, bool ownerKnown, bool isOwner) =>
            loaded && isEgg && ownerKnown && !isOwner;

        /// <summary>其他家人點蛋時蛋說的話。</summary>
        public static string WaitLine(string ownerName) =>
            "等" + (string.IsNullOrWhiteSpace(ownerName) ? "開房間的人" : ownerName.Trim()) + "來打開我";
    }
}
