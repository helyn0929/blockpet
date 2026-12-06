using BlockPet.Feed;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>敲開揭曉（進化光繭、開蛋）：連點 20 下才破開，第 15 下起自己發抖（2026-12-06 使用者決定）。</summary>
    public class TapRevealRulesTests
    {
        [Test]
        public void Tap_StopsAtTwenty()
        {
            Assert.AreEqual(1, TapRevealRules.Tap(0));
            Assert.AreEqual(20, TapRevealRules.Tap(19));
            Assert.AreEqual(20, TapRevealRules.Tap(20));
        }

        [Test]
        public void IsOpen_OnlyAtTwenty()
        {
            Assert.IsFalse(TapRevealRules.IsOpen(19));
            Assert.IsTrue(TapRevealRules.IsOpen(20));
        }

        [Test]
        public void Progress_Clamped()
        {
            Assert.AreEqual(0f, TapRevealRules.Progress(-3));
            Assert.AreEqual(0.5f, TapRevealRules.Progress(10), 1e-5f);
            Assert.AreEqual(1f, TapRevealRules.Progress(25));
        }

        [Test]
        public void CrackCount_OnePerTapUntilBreak()
        {
            Assert.AreEqual(0, TapRevealRules.CrackCount(0));
            Assert.AreEqual(7, TapRevealRules.CrackCount(7));
            Assert.AreEqual(19, TapRevealRules.CrackCount(20));
        }

        [Test]
        public void Intensity_GrowsToOne()
        {
            Assert.AreEqual(0f, TapRevealRules.Intensity(0));
            Assert.Less(TapRevealRules.Intensity(5), TapRevealRules.Intensity(14));
            Assert.AreEqual(1f, TapRevealRules.Intensity(19), 1e-5f);
        }

        [Test]
        public void Trembling_FromFifteenUntilOpen()
        {
            Assert.IsFalse(TapRevealRules.Trembling(14));
            Assert.IsTrue(TapRevealRules.Trembling(15));
            Assert.IsTrue(TapRevealRules.Trembling(19));
            Assert.IsFalse(TapRevealRules.Trembling(20));
        }
    }
}
