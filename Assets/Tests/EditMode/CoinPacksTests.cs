using BlockPet.Feed;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>買金幣（設計文件 5.29，2026-12-10）：6 種金幣包、價格待定、還不能真的買。</summary>
    public class CoinPacksTests
    {
        [Test]
        public void 六種金幣包_數量和加送照設計()
        {
            var all = CoinPacks.All;
            Assert.AreEqual(6, all.Length);
            string[] names = { "一小袋", "一大袋", "一寶箱", "一推車", "一倉庫", "一座金山" };
            int[] coins = { 100, 550, 1200, 2600, 7000, 15000 };
            int[] bonus = { 0, 10, 20, 30, 40, 50 };
            for (int i = 0; i < 6; i++)
            {
                Assert.AreEqual(names[i], all[i].name);
                Assert.AreEqual(coins[i], all[i].coins);
                Assert.AreEqual(bonus[i], all[i].bonusPercent);
            }
        }

        [Test]
        public void 標籤_推車熱門_金山最划算_其他沒有()
        {
            Assert.AreEqual("熱門", CoinPacks.All[3].tag);
            Assert.AreEqual("最划算", CoinPacks.All[5].tag);
            foreach (int i in new[] { 0, 1, 2, 4 }) Assert.IsTrue(string.IsNullOrEmpty(CoinPacks.All[i].tag));
        }

        [Test]
        public void 加送的字_沒加送不寫()
        {
            Assert.AreEqual("", CoinPacks.BonusLabel(CoinPacks.All[0]));
            Assert.AreEqual("+10%", CoinPacks.BonusLabel(CoinPacks.All[1]));
            Assert.AreEqual("+50%", CoinPacks.BonusLabel(CoinPacks.All[5]));
        }

        [Test]
        public void 價格全部待定()
        {
            foreach (var p in CoinPacks.All) Assert.AreEqual("【價格待定】", CoinPacks.PriceLabel(p));
        }

        [Test]
        public void 數量有千分位()
        {
            Assert.AreEqual("100", CoinPacks.AmountLabel(CoinPacks.All[0]));
            Assert.AreEqual("1,200", CoinPacks.AmountLabel(CoinPacks.All[2]));
            Assert.AreEqual("15,000", CoinPacks.AmountLabel(CoinPacks.All[5]));
        }

        [Test]
        public void 點金幣包_還不能買_金幣不變()
        {
            Assert.IsFalse(CoinPacks.PurchasingOpen);
            var r = CoinPacks.Tap(CoinPacks.All[1], 512);
            Assert.IsFalse(r.bought);
            Assert.AreEqual(512, r.coins);
            Assert.AreEqual("購買功能即將開放", r.message);
        }

        [Test]
        public void 買完的提示照那包的數字()
        {
            Assert.AreEqual("+550 已加到營地", CoinPacks.BoughtLine(CoinPacks.All[1]));
            Assert.AreEqual("+15,000 已加到營地", CoinPacks.BoughtLine(CoinPacks.All[5]));
        }
    }
}
