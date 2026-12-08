using System.Collections.Generic;
using BlockPet.Data;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>首頁護照圖示的數字（2026-12-08 使用者決定：打開護照就歸零）。</summary>
    public class PassportBadgeRulesTests
    {
        [Test]
        public void 沒有明信片不出現_有一張就出現()
        {
            Assert.IsFalse(PassportBadgeRules.Unlocked(0));
            Assert.IsTrue(PassportBadgeRules.Unlocked(1));
        }

        [Test]
        public void 數字是收進護照但還沒看過的()
        {
            var collected = new List<string> { "a", "b", "c" };
            Assert.AreEqual(3, PassportBadgeRules.Unread(collected, new HashSet<string>()));
            Assert.AreEqual(1, PassportBadgeRules.Unread(collected, new HashSet<string> { "a", "b" }));
            Assert.AreEqual(0, PassportBadgeRules.Unread(collected, new HashSet<string> { "a", "b", "c" }), "打開護照就歸零");
        }

        [Test]
        public void 數字文字()
        {
            Assert.AreEqual("", PassportBadgeRules.Label(0));
            Assert.AreEqual("8", PassportBadgeRules.Label(8));
            Assert.AreEqual("99+", PassportBadgeRules.Label(120));
        }
    }
}
