using System;
using System.Collections.Generic;

namespace BlockPet.Travel
{
    /// <summary>
    /// 寄明信片的設定值（設計文件 5.21 ⑥ 待定的數字先放這裡；遊戲裡從 Resources/Postcard/postcard_settings.json 讀，可以直接改檔案）。
    /// </summary>
    [Serializable]
    public class PostcardSettings
    {
        /// <summary>每個營地每天免費抽幾次（台灣時間 0 點換日，伺服器時間）。</summary>
        public int drawFreePerDay = 1;
        /// <summary>免費次數用完後，抽一次幾金幣（設計稿 50，價格待定）。</summary>
        public int drawPrice = 50;
        /// <summary>好友上限（地圖上的好友位置數）。</summary>
        public int friendLimit = 10;
        /// <summary>好友位置解鎖：一次幾金幣、加幾格（2026-11-08 使用者暫定 100 金幣 +1 格）。</summary>
        public int unlockPrice = 100;
        public int unlockSlots = 1;
        /// <summary>按「加好友」後，對方多久沒確認就失效（小時，暫定 24）。</summary>
        public int confirmExpireHours = 24;
        /// <summary>寵物寄完明信片回到家，每一趟給營地幾金幣（設計文件 5.21 ⑥-2，2026-12-07 定案 5）。</summary>
        public int tripCoins = 5;
    }

    /// <summary>抽好友時看得到的營地資料（設計文件 5.21 ①：只有營地名稱和寵物，不顯示真名、照片、帳號）。</summary>
    [Serializable]
    public class CampProfile
    {
        public string roomId;
        public string name;
        public string pet;
        public string breed;
        public int members;
        /// <summary>最常拍的類別（美食／自然／城市／生活人物／寵物；還沒有照片是空字串）。</summary>
        public string top;
        /// <summary>國家代碼（手機的地區設定，例 TW）。</summary>
        public string country;
        /// <summary>最後一次更新（伺服器時間 ms）。</summary>
        public long at;

        // ─── 2026-12-07（設計文件 5.21 ⑥-4）：對方真的寵物和營地、郵戳。v＜2 的舊營地沒有這些，沿用舊的顯示方式 ───
        /// <summary>資料版本；2＝有下面這些欄位。</summary>
        public int v;
        /// <summary>寵物品種代碼（PetBreeds：0 牧羊犬、2 小丑魚）；-1＝還是蛋。</summary>
        public int petIndex = -1;
        /// <summary>進化型（DexRules 的 key：evolved／extreme／rainbow）；空字串＝還沒進化。</summary>
        public string look;
        /// <summary>營地目前那個空間的底圖代碼（CampGrid.sceneId：forest、meadow、aquarium…）。</summary>
        public string scene;
        /// <summary>郵戳圖案（dog／fish）和顏色（#RRGGBB）。</summary>
        public string stampArt, stampColor;
    }

    /// <summary>
    /// 只給好友看的營地擺設（CampFriendView/{營地}/layout，設計文件 5.21 ⑥-3、⑥-4）：在那邊畫面用。
    /// 陌生營地（抽好友時）讀不到；安全規則照「讀的人目前所在的營地是不是這個營地的好友」判斷。
    /// </summary>
    [Serializable]
    public class CampLayout
    {
        public string scene;
        public int petIndex = -1;
        public string look;
        public List<CampLayoutItem> items = new List<CampLayoutItem>();
        public long at;
    }

    [Serializable]
    public class CampLayoutItem
    {
        public string item;
        public int gi, gj;
    }

    /// <summary>
    /// 寄明信片的規則（設計文件 5.21，2026-11-08；docs/postcard/postcard_spec.json）：
    /// 抽好友的次數與價格、好友上限與解鎖、配對（最常拍的類別一樣優先、國家隨機、已是好友／封鎖過的不會再抽到）、
    /// 等確認的期限、寵物回家結算（金幣＋紀念合照）、郵票與郵戳的字。全部用伺服器時間算。
    /// </summary>
    public static class PostcardRules
    {
        const long HourMs = 3600L * 1000L;
        static readonly TimeSpan Taiwan = TimeSpan.FromHours(8);

        /// <summary>五大類別的順序（最常拍的類別一樣多時，照這個順序取）。</summary>
        public static readonly string[] Categories = { "美食", "自然", "城市", "生活人物", "寵物" };

        // ─── 抽好友 ────────────────────────────────────────────────────

        /// <summary>台灣時間的日期（yyyyMMdd）：每天 0 點換日（2026-11-08 使用者決定，和「現在想吃」一樣用台灣時間）。</summary>
        public static string DayKey(long serverMs) =>
            DateTimeOffset.FromUnixTimeMilliseconds(serverMs).ToOffset(Taiwan).ToString("yyyyMMdd");

        /// <summary>今天已經抽了幾次（存的是哪一天的次數；換日就歸零）。</summary>
        public static int DrawsToday(string storedDay, int storedCount, string today) =>
            storedDay == today ? Math.Max(0, storedCount) : 0;

        /// <summary>再抽一次要幾金幣：免費次數還有是 0。</summary>
        public static int DrawCost(int drawsToday, PostcardSettings s) =>
            drawsToday < Math.Max(0, s.drawFreePerDay) ? 0 : Math.Max(0, s.drawPrice);

        /// <summary>今天還有幾次免費。</summary>
        public static int FreeLeft(int drawsToday, PostcardSettings s) => Math.Max(0, s.drawFreePerDay - drawsToday);

        /// <summary>好友上限（基本＋解鎖過的格子）。</summary>
        public static int FriendCapacity(int unlocks, PostcardSettings s) =>
            Math.Max(0, s.friendLimit) + Math.Max(0, unlocks) * Math.Max(0, s.unlockSlots);

        public static bool IsFull(int friends, int unlocks, PostcardSettings s) => friends >= FriendCapacity(unlocks, s);

        /// <summary>
        /// 配對：排除自己、已經是好友、封鎖過（雙向）、已經在等確認的營地；
        /// 最常拍的類別和我們一樣的優先（有就只在這些裡面抽），國家不限；從剩下的隨機挑一個。沒有可以抽的回傳 null。
        /// </summary>
        public static CampProfile Pick(IEnumerable<CampProfile> candidates, string myRoom, string myTop,
                                       ICollection<string> exclude, Random rnd)
        {
            var same = new List<CampProfile>();
            var other = new List<CampProfile>();
            var seen = new HashSet<string>();
            if (candidates != null)
                foreach (var c in candidates)
                {
                    if (c == null || string.IsNullOrEmpty(c.roomId) || c.roomId == myRoom) continue;
                    if (exclude != null && exclude.Contains(c.roomId)) continue;
                    if (!seen.Add(c.roomId)) continue;
                    if (!string.IsNullOrEmpty(myTop) && c.top == myTop) same.Add(c); else other.Add(c);
                }
            var pool = same.Count > 0 ? same : other;
            if (pool.Count == 0) return null;
            return pool[(rnd ?? new Random()).Next(pool.Count)];
        }

        /// <summary>兩個營地最常拍的類別一樣（卡片上「你們都愛拍美食！」）。</summary>
        public static bool SameTop(string a, string b) => !string.IsNullOrEmpty(a) && a == b;

        /// <summary>最常拍的類別（張數最多的；一樣多照類別順序）。沒有照片回傳空字串。</summary>
        public static string TopCategory(IDictionary<string, int> counts)
        {
            if (counts == null) return "";
            string best = "";
            int bestN = 0;
            foreach (var cat in Categories)
                if (counts.TryGetValue(cat, out int n) && n > bestN) { best = cat; bestN = n; }
            return best;
        }

        /// <summary>「加好友」送出後超過期限就失效（雙方都不顯示）。</summary>
        public static bool MatchExpired(long sentAt, long now, PostcardSettings s) =>
            sentAt <= 0 || now - sentAt >= Math.Max(1, s.confirmExpireHours) * HourMs;

        // ─── 明信片 ────────────────────────────────────────────────────

        /// <summary>
        /// 寵物回到家了、這一趟還沒結算：要給金幣（每趟 5）＋對方有營地明信片就帶回紀念合照（設計文件 5.21 ⑥-2，2026-12-07；
        /// 取代原本的風景明信片）。一趟只結算一次（sent.replied 用交易佔住）。
        /// </summary>
        public static bool HomeDue(long homeAt, long now, bool alreadySettled) =>
            !alreadySettled && homeAt > 0 && now >= homeAt;

        /// <summary>地圖大頭針右上的小郵票：寄過一次只有郵票，兩次以上「×N」。</summary>
        // ─── 郵戳、營地公開資料（2026-12-07，設計文件 5.21 ⑥-5）────────────────

        public const string StampDog = "dog", StampFish = "fish";
        /// <summary>郵戳可以選的 6 色（2026-12-07 使用者選「印泥色」）；第一個是預設郵戳紅。</summary>
        public static readonly string[] StampColors = { "#C93C32", "#2F4A7A", "#3F7A4A", "#8A5A2B", "#6E4A8E", "#2E2A26" };
        public static string DefaultStampColor => StampColors[0];

        /// <summary>預設圖案＝營地目前寵物的種類（設計【未定】暫用：牧羊犬→狗頭、小丑魚→魚）。kind＝PetBreeds.Kind（dog／fish）。</summary>
        public static string DefaultStampArt(string petKind) => petKind == StampFish ? StampFish : StampDog;

        /// <summary>存的圖案不認得就用預設。</summary>
        public static string StampArtOr(string art, string petKind) => art == StampDog || art == StampFish ? art : DefaultStampArt(petKind);

        /// <summary>存的顏色不在 6 色裡就用預設紅。</summary>
        public static string StampColorOr(string color) => Array.IndexOf(StampColors, color) >= 0 ? color : DefaultStampColor;

        /// <summary>郵戳外圈的營地名最多幾個字（2026-12-07 使用者決定）。</summary>
        public const int StampNameMax = 8;

        /// <summary>郵戳外圈的營地名：超過 8 個字留前 8 個字＋「…」；沒名字寫「營地」。</summary>
        public static string StampName(string camp)
        {
            if (string.IsNullOrEmpty(camp)) return "營地";
            return camp.Length > StampNameMax ? camp.Substring(0, StampNameMax) + "…" : camp;
        }

        /// <summary>營地資料是不是新版（有真的寵物和底圖）；舊營地沿用舊的顯示方式（2026-12-07 先不處理）。</summary>
        public static bool HasRealLook(CampProfile p) => p != null && p.v >= 2;

        /// <summary>紀念合照上我們寵物貼圖的寬度＝照片寬的幾分之幾（設計【未定】約 1/3，看實際畫面調）。</summary>
        public const float MemorialPetFraction = 1f / 3f;

        /// <summary>在那邊畫面只有寵物待在對方營地的時候能打開（送到之後、離開之前）。</summary>
        public static bool CanViewThere(long arriveAt, long leaveAt, long now) => arriveAt > 0 && now >= arriveAt && now < leaveAt;

        public static string StampLabel(int times) => times > 1 ? "×" + times : "";

        /// <summary>郵戳下面的日期（台灣時間 yyyy.MM.dd）。</summary>
        public static string PostmarkDate(long ms) =>
            ms <= 0 ? "" : DateTimeOffset.FromUnixTimeMilliseconds(ms).ToOffset(Taiwan).ToString("yyyy.MM.dd");

        /// <summary>護照小拍立得上的小郵戳日期（MM.dd）。</summary>
        public static string PostmarkShort(long ms) =>
            ms <= 0 ? "" : DateTimeOffset.FromUnixTimeMilliseconds(ms).ToOffset(Taiwan).ToString("MM.dd");

        /// <summary>護照裡每張小拍立得微微歪斜：-4～3°（依明信片 id 固定）。</summary>
        public static int MiniTilt(string id) => -4 + (int)(TravelMapGen.Hash(id ?? "") % 8u);

        /// <summary>國家代碼 → 卡片上的國名；不認得的直接顯示代碼。</summary>
        public static string CountryName(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            switch (code.ToUpperInvariant())
            {
                case "TW": return "台灣";
                case "JP": return "日本";
                case "KR": return "韓國";
                case "HK": return "香港";
                case "MO": return "澳門";
                case "CN": return "中國";
                case "SG": return "新加坡";
                case "MY": return "馬來西亞";
                case "TH": return "泰國";
                case "VN": return "越南";
                case "PH": return "菲律賓";
                case "ID": return "印尼";
                case "US": return "美國";
                case "CA": return "加拿大";
                case "GB": return "英國";
                case "FR": return "法國";
                case "DE": return "德國";
                case "AU": return "澳洲";
                case "NZ": return "紐西蘭";
                default: return code.ToUpperInvariant();
            }
        }
    }
}
