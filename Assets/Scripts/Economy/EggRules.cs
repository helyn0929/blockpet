namespace BlockPet.Feed
{
    /// <summary>
    /// 新空間的蛋（2026-11-15 使用者決定）：新房間 petState.egg = "egg"；開房間的人餵第一張照片時開蛋。
    /// 沒有 egg 欄位＝已經孵化（舊房間都是這樣）。蛋還沒開時只有開房間的人能餵。
    /// </summary>
    public static class EggRules
    {
        public const string EggValue = "egg";

        /// <summary>
        /// 蛋籃的蛋 → 品種（PetBreeds；2026-12-04：小狗蛋、城市蛋＝牧羊犬（2026-12-06 改），星空蛋＝小丑魚；2026-12-11 改名狗蛋、魚蛋，新增貓蛋＝貓咪，名字就說是什麼）。
        /// 2026-12-07 從 GraduationRules 搬過來（送寵物出發取消）。
        /// </summary>
        static readonly System.Collections.Generic.Dictionary<string, int> EggBreeds = new System.Collections.Generic.Dictionary<string, int>
        {
            ["egg_forest"] = 0,
            ["egg_city"] = 0, // 2026-12-06：茶色牧羊犬改成極致型的樣子，城市蛋也孵牧羊犬
            ["egg_star"] = 2,
            ["egg_cat"] = PetBreeds.Cat, // 2026-12-11 貓蛋
        };

        public static bool IsBasketEgg(string eggType) => eggType != null && EggBreeds.ContainsKey(eggType);

        /// <summary>這種蛋孵出的品種；不認得回 -1。</summary>
        public static int BreedForEgg(string eggType) => eggType != null && EggBreeds.TryGetValue(eggType, out int b) ? b : -1;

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

        // ─── 出發留下的蛋（2026-12-04，設計文件 5.18 ③）：任何成員餵第一張照片就孵化，孵出那顆蛋固定的品種 ───

        /// <summary>餵食入口要不要擋；anyoneCanHatch＝出發留下的蛋（不用等開房間的人）。</summary>
        public static bool FeedBlocked(bool loaded, bool isEgg, bool ownerKnown, bool isOwner, bool anyoneCanHatch) =>
            anyoneCanHatch ? !loaded : FeedBlocked(loaded, isEgg, ownerKnown, isOwner);

        public static bool SayWait(bool loaded, bool isEgg, bool ownerKnown, bool isOwner, bool anyoneCanHatch) =>
            !anyoneCanHatch && SayWait(loaded, isEgg, ownerKnown, isOwner);

        /// <summary>敲蛋敲到一半離開（2026-12-06）：回首頁要不要再播開蛋畫面——寵物狀態讀到了、已經孵化、還是那一隻。</summary>
        public static bool ShowPendingHatch(bool loaded, bool isEgg, int pendingBreed, int currentBreed) =>
            loaded && !isEgg && pendingBreed >= 0 && pendingBreed == currentBreed;

        /// <summary>待開記錄過期了（又變回蛋、或已經是別隻）：刪掉，不再播。還沒讀到寵物狀態不判斷。</summary>
        public static bool PendingHatchStale(bool loaded, bool isEgg, int pendingBreed, int currentBreed) =>
            loaded && (isEgg || pendingBreed != currentBreed);

        /// <summary>孵出的品種：蛋有固定品種（蛋籃的蛋）就用它，不然用抽的（新營地）。</summary>
        public static int HatchBreed(int fixedBreed, int rolled) =>
            fixedBreed >= 0 && fixedBreed < PetBreeds.Count ? fixedBreed : rolled;

        /// <summary>其他家人點蛋時蛋說的話。</summary>
        public static string WaitLine(string ownerName) =>
            "等" + (string.IsNullOrWhiteSpace(ownerName) ? "開房間的人" : ownerName.Trim()) + "來打開我";
    }
}
