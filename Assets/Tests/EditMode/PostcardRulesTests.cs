using System;
using System.Collections.Generic;
using BlockPet.Travel;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>寄明信片的規則（設計文件 5.21，2026-11-08；docs/postcard/postcard_spec.json）。</summary>
    public class PostcardRulesTests
    {
        static readonly PostcardSettings S = new PostcardSettings();
        const long H = 3600L * 1000L;

        static long Ms(int y, int mo, int d, int h, int mi) =>
            new DateTimeOffset(y, mo, d, h, mi, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

        [Test]
        public void 換日用台灣時間0點()
        {
            // UTC 15:59 = 台灣 23:59；UTC 16:00 = 台灣隔天 0:00
            Assert.AreEqual("20261108", PostcardRules.DayKey(Ms(2026, 11, 8, 15, 59)));
            Assert.AreEqual("20261109", PostcardRules.DayKey(Ms(2026, 11, 8, 16, 0)));
        }

        [Test]
        public void 每天免費1次_之後用金幣()
        {
            Assert.AreEqual(0, PostcardRules.DrawCost(0, S));
            Assert.AreEqual(50, PostcardRules.DrawCost(1, S));
            Assert.AreEqual(1, PostcardRules.FreeLeft(0, S));
            Assert.AreEqual(0, PostcardRules.FreeLeft(3, S));
            // 存的是昨天的次數：今天歸零
            Assert.AreEqual(0, PostcardRules.DrawsToday("20261107", 4, "20261108"));
            Assert.AreEqual(4, PostcardRules.DrawsToday("20261108", 4, "20261108"));
        }

        [Test]
        public void 好友上限10個_解鎖一次加1格()
        {
            Assert.AreEqual(10, PostcardRules.FriendCapacity(0, S));
            Assert.AreEqual(12, PostcardRules.FriendCapacity(2, S));
            Assert.IsTrue(PostcardRules.IsFull(10, 0, S));
            Assert.IsFalse(PostcardRules.IsFull(10, 1, S));
        }

        static CampProfile P(string id, string top) => new CampProfile { roomId = id, top = top };

        [Test]
        public void 配對_最常拍的類別一樣優先()
        {
            var list = new List<CampProfile> { P("A", "城市"), P("B", "美食"), P("C", "自然"), P("D", "美食") };
            for (int seed = 0; seed < 20; seed++)
            {
                var pick = PostcardRules.Pick(list, "ME", "美食", null, new Random(seed));
                Assert.AreEqual("美食", pick.top);
            }
        }

        [Test]
        public void 配對_沒有一樣的就從其他營地抽()
        {
            var list = new List<CampProfile> { P("A", "城市"), P("C", "自然") };
            Assert.IsNotNull(PostcardRules.Pick(list, "ME", "美食", null, new Random(1)));
        }

        [Test]
        public void 配對_不會抽到自己_好友_封鎖過_等確認中的()
        {
            var list = new List<CampProfile> { P("ME", "美食"), P("F", "美食"), P("X", "美食"), P("OK", "城市") };
            var exclude = new HashSet<string> { "F", "X" };
            for (int seed = 0; seed < 20; seed++)
                Assert.AreEqual("OK", PostcardRules.Pick(list, "ME", "美食", exclude, new Random(seed)).roomId);
            Assert.IsNull(PostcardRules.Pick(new List<CampProfile> { P("ME", "美食") }, "ME", "美食", null, new Random(1)));
        }

        [Test]
        public void 最常拍的類別()
        {
            Assert.AreEqual("", PostcardRules.TopCategory(new Dictionary<string, int>()));
            Assert.AreEqual("城市", PostcardRules.TopCategory(new Dictionary<string, int> { { "美食", 2 }, { "城市", 5 } }));
            // 一樣多：照類別順序（美食在前）
            Assert.AreEqual("美食", PostcardRules.TopCategory(new Dictionary<string, int> { { "城市", 3 }, { "美食", 3 } }));
            Assert.IsTrue(PostcardRules.SameTop("美食", "美食"));
            Assert.IsFalse(PostcardRules.SameTop("", ""));
        }

        [Test]
        public void 等對方確認24小時後失效()
        {
            long t0 = Ms(2026, 11, 8, 0, 0);
            Assert.IsFalse(PostcardRules.MatchExpired(t0, t0 + 23 * H, S));
            Assert.IsTrue(PostcardRules.MatchExpired(t0, t0 + 24 * H, S));
        }

        [Test]
        public void 寵物回到家就結算_一趟只結算一次()
        {
            long home = Ms(2026, 11, 8, 3, 0);
            Assert.IsFalse(PostcardRules.HomeDue(home, home - 1, false)); // 還在路上
            Assert.IsTrue(PostcardRules.HomeDue(home, home, false));
            Assert.IsFalse(PostcardRules.HomeDue(home, home + 10 * H, true)); // 這一趟已經結算過
            Assert.IsFalse(PostcardRules.HomeDue(0, home, false));
        }

        [Test]
        public void 回家每趟5金幣()
        {
            Assert.AreEqual(5, new PostcardSettings().tripCoins);
        }

        [Test]
        public void 郵戳_6色預設紅_圖案預設跟寵物種類()
        {
            Assert.AreEqual(6, PostcardRules.StampColors.Length);
            Assert.AreEqual("#C93C32", PostcardRules.DefaultStampColor);
            Assert.AreEqual("#2F4A7A", PostcardRules.StampColorOr("#2F4A7A"));
            Assert.AreEqual("#C93C32", PostcardRules.StampColorOr("#123456"), "不在 6 色裡用預設");
            Assert.AreEqual("#C93C32", PostcardRules.StampColorOr(null));
            Assert.AreEqual("dog", PostcardRules.DefaultStampArt("dog"));
            Assert.AreEqual("fish", PostcardRules.DefaultStampArt("fish"));
            Assert.AreEqual("fish", PostcardRules.StampArtOr("fish", "dog"), "營地選過就用選的");
            Assert.AreEqual("fish", PostcardRules.StampArtOr(null, "fish"), "沒選過跟寵物種類");
            Assert.AreEqual("dog", PostcardRules.StampArtOr("cat", "dog"));
        }

        [Test]
        public void 郵戳營地名_超過8個字用刪節號()
        {
            Assert.AreEqual("森林小屋", PostcardRules.StampName("森林小屋"));
            Assert.AreEqual("一二三四五六七八", PostcardRules.StampName("一二三四五六七八"), "剛好 8 個字不截");
            Assert.AreEqual("一二三四五六七八…", PostcardRules.StampName("一二三四五六七八九十"));
            Assert.AreEqual("營地", PostcardRules.StampName(""));
            Assert.AreEqual("營地", PostcardRules.StampName(null));
        }

        [Test]
        public void 舊營地資料沒有真的寵物_沿用舊顯示()
        {
            Assert.IsFalse(PostcardRules.HasRealLook(null));
            Assert.IsFalse(PostcardRules.HasRealLook(new CampProfile { name = "舊營地" }));
            Assert.IsTrue(PostcardRules.HasRealLook(new CampProfile { v = 2, petIndex = 0 }));
        }

        [Test]
        public void 在那邊畫面_只有待在對方營地時能打開()
        {
            long arrive = Ms(2026, 12, 7, 1, 0), leave = arrive + 30 * 60 * 1000L;
            Assert.IsFalse(PostcardRules.CanViewThere(arrive, leave, arrive - 1), "去程");
            Assert.IsTrue(PostcardRules.CanViewThere(arrive, leave, arrive));
            Assert.IsTrue(PostcardRules.CanViewThere(arrive, leave, leave - 1));
            Assert.IsFalse(PostcardRules.CanViewThere(arrive, leave, leave), "離開了");
            Assert.IsFalse(PostcardRules.CanViewThere(0, leave, arrive), "沒寄");
        }

        [Test]
        public void 郵票郵戳的字()
        {
            Assert.AreEqual("", PostcardRules.StampLabel(1));
            Assert.AreEqual("×2", PostcardRules.StampLabel(2));
            Assert.AreEqual("2026.11.09", PostcardRules.PostmarkDate(Ms(2026, 11, 8, 16, 0)));
            Assert.AreEqual("11.09", PostcardRules.PostmarkShort(Ms(2026, 11, 8, 16, 0)));
            for (int i = 0; i < 30; i++)
            {
                int t = PostcardRules.MiniTilt("card" + i);
                Assert.That(t, Is.InRange(-4, 3));
            }
            Assert.AreEqual(PostcardRules.MiniTilt("abc"), PostcardRules.MiniTilt("abc"));
            Assert.AreEqual("台灣", PostcardRules.CountryName("tw"));
            Assert.AreEqual("BR", PostcardRules.CountryName("BR"));
        }
    }
}
