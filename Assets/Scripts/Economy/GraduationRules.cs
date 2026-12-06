using System;
using System.Collections.Generic;

namespace BlockPet.Feed
{
    /// <summary>出發請求（原「畢業」，Rooms/{room}/departure）。時間都是伺服器毫秒。</summary>
    public class GraduationRequest
    {
        public string by;                                  // 發起人 uid
        public long at;                                    // 發起時間
        public string eggId;                               // 挑的那顆蛋（蛋籃紀錄的 key）
        public string egg;                                 // 蛋的種類（egg_forest／egg_city／egg_star）
        public int breed;                                  // 出發的寵物品種（事件、圖鑑用）
        public string petName;                             // 出發的寵物名字（送別、系統訊息用）
        public Dictionary<string, string> votes = new Dictionary<string, string>();   // uid → yes／no
        public Dictionary<string, long> waitFrom = new Dictionary<string, long>();    // 新成員：24 小時從加入時開始算
    }

    public enum GraduationOutcome { Waiting, Pass, Rejected }

    /// <summary>
    /// 送寵物出發（原「畢業」，設計文件 5.18 ②，2026-12-04 定案）：
    /// 進化成年後任何成員發起，蛋籃空的不能出發；營地只有一人直接出發；其他成員蓋章或「再陪我一陣子」，
    /// 24 小時沒回應算同意；有人不出發就取消（可以馬上再發起）；等待中新加入的成員也要蓋章，24 小時從加入時算；
    /// 時間一律用伺服器時間。出發後留下的蛋固定孵出一個品種，但不說是什麼（5.24 ①-2）。
    /// </summary>
    public static class GraduationRules
    {
        public const string Yes = "yes", No = "no";
        public const long TimeoutMs = 24L * 3600L * 1000L;
        const long DayMs = 24L * 3600L * 1000L;

        /// <summary>蛋 → 品種（PetBreeds；2026-12-04：森林蛋＝標準牧羊犬、城市蛋＝黃褐牧羊犬、星空蛋＝小丑魚；畫面上不說）。</summary>
        static readonly Dictionary<string, int> EggBreeds = new Dictionary<string, int>
        {
            ["egg_forest"] = 0,
            ["egg_city"] = 1,
            ["egg_star"] = 2,
        };

        public static bool IsBasketEgg(string eggType) => eggType != null && EggBreeds.ContainsKey(eggType);

        /// <summary>這種蛋孵出的品種；不認得回 -1。</summary>
        public static int BreedForEgg(string eggType) => eggType != null && EggBreeds.TryGetValue(eggType, out int b) ? b : -1;

        /// <summary>可以發起：進化過、沒有進行中的請求、不是蛋、蛋籃裡有蛋。</summary>
        public static bool CanStart(bool evolved, bool hasRequest, bool isEgg, int basketCount) =>
            evolved && !hasRequest && !isEgg && basketCount > 0;

        /// <summary>按「送去冒險」時蛋籃是空的：顯示「蛋籃空空的…」。</summary>
        public static bool BasketEmptyBlocks(bool evolved, bool hasRequest, int basketCount) =>
            evolved && !hasRequest && basketCount <= 0;

        /// <summary>陪伴天數（出生到現在的整天數）；不知道出生時間回 0。</summary>
        public static int DaysTogether(long bornAtMs, long nowMs) =>
            bornAtMs <= 0 || nowMs <= bornAtMs ? 0 : (int)((nowMs - bornAtMs) / DayMs);

        /// <summary>現在的結果：有人不同意＝取消；其他成員都同意或逾時＝畢業；否則等待。members＝現在的成員（含發起人）。</summary>
        public static GraduationOutcome Outcome(GraduationRequest r, IEnumerable<string> members, long nowMs)
        {
            if (r == null) return GraduationOutcome.Waiting;
            bool waiting = false;
            foreach (var m in members)
            {
                if (string.IsNullOrEmpty(m) || m == r.by) continue;
                if (r.votes != null && r.votes.TryGetValue(m, out var v))
                {
                    if (v == No) return GraduationOutcome.Rejected;
                    if (v == Yes) continue;
                }
                if (nowMs - WaitStart(r, m) < TimeoutMs) waiting = true;
            }
            return waiting ? GraduationOutcome.Waiting : GraduationOutcome.Pass;
        }

        /// <summary>還要等多久（毫秒）：還沒回應的人裡最晚到期的；沒有要等的人是 0。</summary>
        public static long RemainingMs(GraduationRequest r, IEnumerable<string> members, long nowMs)
        {
            if (r == null) return 0;
            long max = 0;
            foreach (var m in members)
            {
                if (string.IsNullOrEmpty(m) || m == r.by) continue;
                if (r.votes != null && r.votes.ContainsKey(m)) continue;
                max = Math.Max(max, WaitStart(r, m) + TimeoutMs - nowMs);
            }
            return Math.Max(0, max);
        }

        static long WaitStart(GraduationRequest r, string uid) =>
            r.waitFrom != null && r.waitFrom.TryGetValue(uid, out long t) && t > r.at ? t : r.at;
    }
}
