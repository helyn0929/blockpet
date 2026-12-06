using System.Collections.Generic;
using BlockPet.Feed;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>送寵物出發（原「畢業」，設計文件 5.18 ②，2026-12-04 定案）。時間都是伺服器毫秒。</summary>
    public class GraduationRulesTests
    {
        const long H = 3600L * 1000L;
        const long T0 = 1_800_000_000_000L; // 發起時間

        static GraduationRequest Req(string by = "a", Dictionary<string, string> votes = null, Dictionary<string, long> waitFrom = null) =>
            new GraduationRequest { by = by, at = T0, votes = votes ?? new Dictionary<string, string>(), waitFrom = waitFrom ?? new Dictionary<string, long>() };

        [Test]
        public void 進化成年後才能發起_已經有請求或還是蛋不能()
        {
            Assert.IsTrue(GraduationRules.CanStart(evolved: true, hasRequest: false, isEgg: false, basketCount: 1));
            Assert.IsFalse(GraduationRules.CanStart(false, false, false, 1), "還沒進化");
            Assert.IsFalse(GraduationRules.CanStart(true, true, false, 1), "已經有人發起");
            Assert.IsFalse(GraduationRules.CanStart(true, false, true, 1), "還是蛋");
        }

        [Test]
        public void 蛋籃空的不能出發_要先去挑蛋()
        {
            Assert.IsFalse(GraduationRules.CanStart(true, false, false, basketCount: 0));
            Assert.IsTrue(GraduationRules.BasketEmptyBlocks(evolved: true, hasRequest: false, basketCount: 0), "顯示「蛋籃空空的」");
            Assert.IsFalse(GraduationRules.BasketEmptyBlocks(true, false, 2));
            Assert.IsFalse(GraduationRules.BasketEmptyBlocks(false, false, 0), "還沒進化不顯示");
        }

        [Test]
        public void 陪伴天數_從出生算整天()
        {
            Assert.AreEqual(0, GraduationRules.DaysTogether(T0, T0 + 23 * H));
            Assert.AreEqual(218, GraduationRules.DaysTogether(T0, T0 + 218 * 24 * H + H));
            Assert.AreEqual(0, GraduationRules.DaysTogether(0, T0), "不知道出生時間");
        }

        [Test]
        public void 營地只有一人_直接畢業()
        {
            Assert.AreEqual(GraduationOutcome.Pass, GraduationRules.Outcome(Req("a"), new[] { "a" }, T0));
        }

        [Test]
        public void 其他人都同意_畢業()
        {
            var r = Req("a", new Dictionary<string, string> { ["b"] = GraduationRules.Yes, ["c"] = GraduationRules.Yes });
            Assert.AreEqual(GraduationOutcome.Pass, GraduationRules.Outcome(r, new[] { "a", "b", "c" }, T0 + H));
        }

        [Test]
        public void 有人不同意_取消()
        {
            var r = Req("a", new Dictionary<string, string> { ["b"] = GraduationRules.Yes, ["c"] = GraduationRules.No });
            Assert.AreEqual(GraduationOutcome.Rejected, GraduationRules.Outcome(r, new[] { "a", "b", "c" }, T0 + H));
        }

        [Test]
        public void 二十四小時沒回應算同意_還沒到就等()
        {
            var r = Req("a", new Dictionary<string, string> { ["b"] = GraduationRules.Yes });
            var members = new[] { "a", "b", "c" };
            Assert.AreEqual(GraduationOutcome.Waiting, GraduationRules.Outcome(r, members, T0 + 24 * H - 1));
            Assert.AreEqual(GraduationOutcome.Pass, GraduationRules.Outcome(r, members, T0 + 24 * H));
        }

        [Test]
        public void 等待中新成員加入_他的24小時從加入時開始算()
        {
            var r = Req("a", waitFrom: new Dictionary<string, long> { ["d"] = T0 + 10 * H });
            var members = new[] { "a", "d" };
            Assert.AreEqual(GraduationOutcome.Waiting, GraduationRules.Outcome(r, members, T0 + 30 * H), "d 才加入 20 小時");
            Assert.AreEqual(GraduationOutcome.Pass, GraduationRules.Outcome(r, members, T0 + 34 * H));
        }

        [Test]
        public void 已經離開的人的票不算_發起人不用投()
        {
            var r = Req("a", new Dictionary<string, string> { ["gone"] = GraduationRules.No });
            Assert.AreEqual(GraduationOutcome.Pass, GraduationRules.Outcome(r, new[] { "a" }, T0), "離開的人投不同意不影響");
        }

        [Test]
        public void 剩多久_取還沒回應的人裡最晚到期的()
        {
            var r = Req("a", new Dictionary<string, string> { ["b"] = GraduationRules.Yes },
                        new Dictionary<string, long> { ["d"] = T0 + 5 * H });
            Assert.AreEqual(29 * H - 2 * H, GraduationRules.RemainingMs(r, new[] { "a", "b", "c", "d" }, T0 + 2 * H));
            Assert.AreEqual(0, GraduationRules.RemainingMs(r, new[] { "a", "b" }, T0 + 2 * H), "沒有要等的人");
        }

        [Test]
        public void 蛋固定孵出一個品種_但不說()
        {
            Assert.AreEqual(0, GraduationRules.BreedForEgg("egg_forest"), "森林蛋→標準牧羊犬");
            Assert.AreEqual(1, GraduationRules.BreedForEgg("egg_city"), "城市蛋→黃褐牧羊犬");
            Assert.AreEqual(2, GraduationRules.BreedForEgg("egg_star"), "星空蛋→小丑魚");
            Assert.AreEqual(-1, GraduationRules.BreedForEgg("unknown"), "不認得的蛋");
            Assert.IsTrue(GraduationRules.IsBasketEgg("egg_star"));
            Assert.IsFalse(GraduationRules.IsBasketEgg("furn_bone"));
        }

        [Test]
        public void 時間不信任手機_用伺服器時間_時間倒退不算逾時()
        {
            var r = Req("a");
            Assert.AreEqual(GraduationOutcome.Waiting, GraduationRules.Outcome(r, new[] { "a", "b" }, T0 - 5 * H));
        }
    }
}
