using BlockPet.Home;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>動態島鎖定畫面的台詞（設計文件 5.30 ③，2026-12-11）。</summary>
    public class IslandLinesTests
    {
        const double Total = 600; // 冷卻 10 分鐘

        [Test]
        public void 冷卻結束_餓了()
        {
            Assert.AreEqual(IslandMood.Hungry, IslandLines.MoodFor(4f, 0, Total));
        }

        [Test]
        public void 冷卻開始3分鐘內_剛被餵飽()
        {
            Assert.AreEqual(IslandMood.JustFed, IslandLines.MoodFor(4f, Total - 1, Total));
            Assert.AreEqual(IslandMood.JustFed, IslandLines.MoodFor(4f, Total - 179, Total));
        }

        [Test]
        public void 冷卻其餘7分鐘_飽著在等()
        {
            Assert.AreEqual(IslandMood.FullWaiting, IslandLines.MoodFor(4f, Total - 180, Total));
            Assert.AreEqual(IslandMood.FullWaiting, IslandLines.MoodFor(4f, 1, Total));
        }

        [Test]
        public void 愛心小於等於1_含半顆和死掉_只剩1顆愛心優先()
        {
            Assert.AreEqual(IslandMood.LastHeart, IslandLines.MoodFor(1f, 0, Total));
            Assert.AreEqual(IslandMood.LastHeart, IslandLines.MoodFor(0.5f, Total - 1, Total));
            Assert.AreEqual(IslandMood.LastHeart, IslandLines.MoodFor(0f, 0, Total));
            Assert.AreEqual(IslandMood.Hungry, IslandLines.MoodFor(1.5f, 0, Total));
        }

        [Test]
        public void 狗的台詞照規格()
        {
            CollectionAssert.AreEqual(new[] { "汪汪汪！好餓…", "汪！想看你的照片", "汪汪… 肚子咕嚕咕嚕" }, IslandLines.Lines(IslandMood.Hungry, "dog"));
            CollectionAssert.AreEqual(new[] { "汪嗚… 好想你" }, IslandLines.Lines(IslandMood.LastHeart, "dog"));
            CollectionAssert.AreEqual(new[] { "汪汪！好飽～", "汪！你拍的最好吃" }, IslandLines.Lines(IslandMood.JustFed, "dog"));
            CollectionAssert.AreEqual(new[] { "汪～今天辛苦了", "汪汪，在等你喔" }, IslandLines.Lines(IslandMood.FullWaiting, "dog"));
        }

        [Test]
        public void 每次開App輪換()
        {
            Assert.AreEqual("汪汪汪！好餓…", IslandLines.Pick(IslandMood.Hungry, "dog", 0));
            Assert.AreEqual("汪！想看你的照片", IslandLines.Pick(IslandMood.Hungry, "dog", 1));
            Assert.AreEqual("汪汪… 肚子咕嚕咕嚕", IslandLines.Pick(IslandMood.Hungry, "dog", 2));
            Assert.AreEqual("汪汪汪！好餓…", IslandLines.Pick(IslandMood.Hungry, "dog", 3));
            Assert.AreEqual("汪嗚… 好想你", IslandLines.Pick(IslandMood.LastHeart, "dog", 7));
        }

        [Test]
        public void 負的次數也不會壞()
        {
            Assert.IsNotEmpty(IslandLines.Pick(IslandMood.JustFed, "dog", -5));
        }

        [Test]
        public void 叫聲依品種_貓喵_魚啵_其他汪()
        {
            Assert.AreEqual("汪", IslandLines.Sound("dog"));
            Assert.AreEqual("喵", IslandLines.Sound("cat"));
            Assert.AreEqual("啵", IslandLines.Sound("fish"));
            Assert.AreEqual("汪", IslandLines.Sound(null));
            Assert.AreEqual("喵嗚… 好想你", IslandLines.Pick(IslandMood.LastHeart, "cat", 0));
        }

        [Test]
        public void 台詞最多約12個字()
        {
            foreach (IslandMood m in System.Enum.GetValues(typeof(IslandMood)))
                foreach (var line in IslandLines.Lines(m, "dog"))
                    Assert.LessOrEqual(line.Length, 12, line);
        }
    }
}
