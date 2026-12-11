using BlockPet.Feed;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>新空間開蛋：品種表與蛋的規則（docs/superpowers/specs/2026-11-15-new-room-egg-hatch-design.md）。</summary>
    public class PetBreedsTests
    {
        class FixedRandom : System.Random
        {
            readonly double _v;
            public FixedRandom(double v) { _v = v; }
            protected override double Sample() => _v;
        }

        [Test]
        public void 名字照品種_舊的茶色房間也是牧羊犬()
        {
            Assert.AreEqual(11, PetBreeds.Count, "牧羊犬、小丑魚、貓咪；1、3～9 是舊資料，都當牧羊犬");
            Assert.AreEqual("牧羊犬", PetBreeds.Name(0));
            Assert.AreEqual("牧羊犬", PetBreeds.Name(1));
            Assert.AreEqual("小丑魚", PetBreeds.Name(2));
            for (int i = 3; i <= 9; i++)
            {
                // 最早的版本隨機換成 0～9 號寵物，舊房間可能存著；2026-12-10 貓用 4 時茶色牧羊犬變成貓
                Assert.AreEqual("牧羊犬", PetBreeds.Name(i), $"舊資料 {i} 還是牧羊犬，不會變成貓");
                Assert.AreEqual(PetBreeds.ArtTan, PetBreeds.ArtIndex(i, DexRules.Extreme), $"舊資料 {i} 極致型是茶色牧羊犬");
            }
            Assert.AreEqual(10, PetBreeds.Cat);
            Assert.AreEqual("貓咪", PetBreeds.Name(PetBreeds.Cat));
        }

        [Test]
        public void 種類和預設背景()
        {
            Assert.AreEqual(PetBreeds.Dog, PetBreeds.Kind(0));
            Assert.AreEqual(PetBreeds.Dog, PetBreeds.Kind(1));
            Assert.AreEqual(PetBreeds.Fish, PetBreeds.Kind(2));
            Assert.AreEqual("meadow", PetBreeds.DefaultScene(0), "森林拿掉了，大草地免費預設");
            Assert.AreEqual("meadow", PetBreeds.DefaultScene(1));
            Assert.AreEqual("aquarium", PetBreeds.DefaultScene(2));
            Assert.AreEqual(PetBreeds.Dog, PetBreeds.Kind(PetBreeds.Cat), "貓的背景和家具跟狗一樣");
            Assert.AreEqual("meadow", PetBreeds.DefaultScene(PetBreeds.Cat));
        }

        [Test]
        public void 超出範圍的編號當牧羊犬()
        {
            Assert.AreEqual(0, PetBreeds.Normalize(11));
            Assert.AreEqual(PetBreeds.Dog, PetBreeds.Kind(3), "三花牧羊犬拿掉了，舊資料當牧羊犬");
            Assert.AreEqual(PetBreeds.ArtBlack, PetBreeds.ArtIndex(3, null));
            Assert.AreEqual(0, PetBreeds.Normalize(-1));
            Assert.AreEqual(2, PetBreeds.Normalize(2));
            Assert.AreEqual("牧羊犬", PetBreeds.Name(7));
            Assert.AreEqual(PetBreeds.Dog, PetBreeds.Kind(-3));
        }

        [Test]
        public void 抽品種_牧羊犬小丑魚貓咪各三分之一()
        {
            Assert.AreEqual(0, PetBreeds.Roll(new FixedRandom(0.0)));
            Assert.AreEqual(0, PetBreeds.Roll(new FixedRandom(0.33)));
            Assert.AreEqual(2, PetBreeds.Roll(new FixedRandom(0.34)));
            Assert.AreEqual(2, PetBreeds.Roll(new FixedRandom(0.66)));
            Assert.AreEqual(PetBreeds.Cat, PetBreeds.Roll(new FixedRandom(0.67)));
            Assert.AreEqual(PetBreeds.Cat, PetBreeds.Roll(new FixedRandom(0.9999999)));
        }

        [Test]
        public void 貓咪三型先用同一張()
        {
            Assert.AreEqual(PetBreeds.ArtCat, PetBreeds.ArtIndex(PetBreeds.Cat, null));
            Assert.AreEqual(PetBreeds.ArtCat, PetBreeds.ArtIndex(PetBreeds.Cat, DexRules.Evolved));
            Assert.AreEqual(PetBreeds.ArtCat, PetBreeds.ArtIndex(PetBreeds.Cat, DexRules.Extreme));
            Assert.AreEqual(PetBreeds.ArtCat, PetBreeds.ArtIndex(PetBreeds.Cat, DexRules.Rainbow));
        }

        // ─── 牧羊犬的樣子（2026-12-06：黑色＝一般型、茶色＝極致型、花色＝彩虹型）────────

        [Test]
        public void 牧羊犬還沒進化是黑色_進化後照型換圖()
        {
            Assert.AreEqual(PetBreeds.ArtBlack, PetBreeds.ArtIndex(0, null));
            Assert.AreEqual(PetBreeds.ArtBlack, PetBreeds.ArtIndex(1, null), "舊的茶色房間還沒進化：黑色");
            Assert.AreEqual(PetBreeds.ArtBlack, PetBreeds.ArtIndex(0, DexRules.Evolved));
            Assert.AreEqual(PetBreeds.ArtTan, PetBreeds.ArtIndex(0, DexRules.Extreme));
            Assert.AreEqual(PetBreeds.ArtCalico, PetBreeds.ArtIndex(1, DexRules.Rainbow));
            Assert.AreEqual(PetBreeds.ArtBlack, PetBreeds.ArtIndex(0, "unknown"));
        }

        [Test]
        public void 小丑魚照進化型換圖()
        {
            Assert.AreEqual(PetBreeds.ArtFish, PetBreeds.ArtIndex(2, null));
            Assert.AreEqual(PetBreeds.ArtFish, PetBreeds.ArtIndex(2, DexRules.Evolved));
            Assert.AreEqual(PetBreeds.ArtFishExtreme, PetBreeds.ArtIndex(2, DexRules.Extreme));
            Assert.AreEqual(PetBreeds.ArtFishRainbow, PetBreeds.ArtIndex(2, DexRules.Rainbow));
        }

        [Test]
        public void 沒標種類的東西算狗的()
        {
            Assert.IsTrue(PetBreeds.KindMatches(null, PetBreeds.Dog));
            Assert.IsTrue(PetBreeds.KindMatches("", PetBreeds.Dog));
            Assert.IsFalse(PetBreeds.KindMatches(null, PetBreeds.Fish));
            Assert.IsFalse(PetBreeds.KindMatches(PetBreeds.Fish, PetBreeds.Dog));
            Assert.IsTrue(PetBreeds.KindMatches(PetBreeds.Fish, PetBreeds.Fish));
        }

        [Test]
        public void 蛋還沒開_商店家具狗和魚都看得到()
        {
            string egg = PetBreeds.ShopFurnitureKind(true, PetBreeds.Dog);
            Assert.IsTrue(PetBreeds.KindMatches(null, egg));
            Assert.IsTrue(PetBreeds.KindMatches(PetBreeds.Dog, egg));
            Assert.IsTrue(PetBreeds.KindMatches(PetBreeds.Fish, egg));

            string dog = PetBreeds.ShopFurnitureKind(false, PetBreeds.Dog);
            Assert.IsTrue(PetBreeds.KindMatches(null, dog));
            Assert.IsFalse(PetBreeds.KindMatches(PetBreeds.Fish, dog));
            Assert.IsFalse(PetBreeds.KindMatches(PetBreeds.Dog, PetBreeds.ShopFurnitureKind(false, PetBreeds.Fish)));
        }

        [Test]
        public void 還不知道誰開的房間_先擋住但不說等人來開()
        {
            // 2026-11-30 修：寵物狀態先載入、營地 meta（開房間的人）晚到，開房間的人會被當成別人而看到「等○○來打開我」
            Assert.IsTrue(EggRules.FeedBlocked(loaded: true, isEgg: true, ownerKnown: false, isOwner: false), "還不知道就先擋");
            Assert.IsFalse(EggRules.SayWait(loaded: true, isEgg: true, ownerKnown: false, isOwner: false), "還不知道不說話");
            Assert.IsTrue(EggRules.SayWait(true, true, ownerKnown: true, isOwner: false), "知道了、不是開房間的人：說等人來開");
            Assert.IsFalse(EggRules.SayWait(true, true, true, isOwner: true));
            Assert.IsFalse(EggRules.FeedBlocked(true, true, ownerKnown: true, isOwner: true), "開房間的人可以餵");
            Assert.IsFalse(EggRules.FeedBlocked(true, isEgg: false, ownerKnown: false, isOwner: false), "孵化了誰都能餵，不用等 meta");
            Assert.IsTrue(EggRules.FeedBlocked(loaded: false, isEgg: false, ownerKnown: true, isOwner: true), "寵物狀態沒載入先擋");
            Assert.IsFalse(EggRules.SayWait(loaded: false, isEgg: true, ownerKnown: true, isOwner: false));
        }

        [Test]
        public void 出發留下的蛋_任何人都能餵_孵出固定品種()
        {
            Assert.IsFalse(EggRules.FeedBlocked(loaded: true, isEgg: true, ownerKnown: false, isOwner: false, anyoneCanHatch: true), "不用等開房間的人");
            Assert.IsTrue(EggRules.FeedBlocked(loaded: false, isEgg: true, ownerKnown: true, isOwner: true, anyoneCanHatch: true), "沒載入還是先擋");
            Assert.IsFalse(EggRules.SayWait(true, true, true, false, anyoneCanHatch: true), "不說等人來開");
            Assert.IsTrue(EggRules.FeedBlocked(true, true, true, false, anyoneCanHatch: false), "新營地的蛋照舊只有開房間的人");
            Assert.AreEqual(2, EggRules.HatchBreed(fixedBreed: 2, rolled: 0));
            Assert.AreEqual(1, EggRules.HatchBreed(fixedBreed: -1, rolled: 1), "沒有固定品種用抽的");
            Assert.AreEqual(0, EggRules.HatchBreed(fixedBreed: 99, rolled: 0), "不認得的品種用抽的");
        }

        [Test]
        public void 沒有蛋欄位就是已經孵化()
        {
            Assert.IsTrue(EggRules.IsEgg(EggRules.EggValue));
            Assert.IsTrue(EggRules.IsEgg("egg"));
            Assert.IsFalse(EggRules.IsEgg(null));
            Assert.IsFalse(EggRules.IsEgg(""));
        }

        [Test]
        public void 開蛋_還是蛋才寫_已經孵化就沿用()
        {
            var a = EggRules.Hatch("egg", 0, 2);
            Assert.IsTrue(a.write);
            Assert.AreEqual(2, a.breed);
            var b = EggRules.Hatch(null, 1, 2);
            Assert.IsFalse(b.write);
            Assert.AreEqual(1, b.breed);
        }

        [Test]
        public void 蛋還沒開只有開房間的人能餵()
        {
            Assert.IsTrue(EggRules.CanFeed(true, true));
            Assert.IsFalse(EggRules.CanFeed(true, false));
            Assert.IsTrue(EggRules.CanFeed(false, false));
            Assert.IsTrue(EggRules.CanFeed(false, true));
        }

        [Test]
        public void 寵物狀態還沒載入時不能餵()
        {
            Assert.IsTrue(EggRules.FeedBlocked(false, false, true));
            Assert.IsTrue(EggRules.FeedBlocked(false, false, false));
            Assert.IsTrue(EggRules.FeedBlocked(true, true, false));
            Assert.IsFalse(EggRules.FeedBlocked(true, true, true));
            Assert.IsFalse(EggRules.FeedBlocked(true, false, false));
        }

        [Test]
        public void 等人開蛋的話()
        {
            Assert.AreEqual("等小美來打開我", EggRules.WaitLine("小美"));
            Assert.AreEqual("等開房間的人來打開我", EggRules.WaitLine(""));
            Assert.AreEqual("等開房間的人來打開我", EggRules.WaitLine(null));
        }

        // 敲蛋敲到一半離開（2026-12-06）：回首頁再出現開蛋畫面，但寵物狀態要讀到、還是那一隻才播
        [Test]
        public void PendingHatch_OnlyWhenLoadedHatchedAndSameBreed()
        {
            Assert.IsTrue(EggRules.ShowPendingHatch(loaded: true, isEgg: false, pendingBreed: 2, currentBreed: 2));
            Assert.IsFalse(EggRules.ShowPendingHatch(loaded: false, isEgg: false, pendingBreed: 2, currentBreed: 2), "還沒讀到寵物狀態");
            Assert.IsFalse(EggRules.ShowPendingHatch(loaded: true, isEgg: true, pendingBreed: 2, currentBreed: 2), "又變回蛋了（出發了）");
            Assert.IsFalse(EggRules.ShowPendingHatch(loaded: true, isEgg: false, pendingBreed: 2, currentBreed: 0), "已經是別隻了");
            Assert.IsFalse(EggRules.ShowPendingHatch(loaded: true, isEgg: false, pendingBreed: -1, currentBreed: 0), "沒有待開");
        }

        [Test]
        public void PendingHatch_StaleWhenLoadedButNotThatPet()
        {
            Assert.IsTrue(EggRules.PendingHatchStale(loaded: true, isEgg: true, pendingBreed: 2, currentBreed: 2));
            Assert.IsTrue(EggRules.PendingHatchStale(loaded: true, isEgg: false, pendingBreed: 2, currentBreed: 1));
            Assert.IsFalse(EggRules.PendingHatchStale(loaded: false, isEgg: false, pendingBreed: 2, currentBreed: 1), "還沒讀到不能判斷");
            Assert.IsFalse(EggRules.PendingHatchStale(loaded: true, isEgg: false, pendingBreed: 2, currentBreed: 2));
        }

        [Test]
        public void 蛋籃的蛋固定孵出一個品種_但不說()
        {
            Assert.AreEqual(0, EggRules.BreedForEgg("egg_forest"), "狗蛋→牧羊犬");
            Assert.AreEqual(0, EggRules.BreedForEgg("egg_city"), "城市蛋（商店不賣了，已經買的）→牧羊犬");
            Assert.AreEqual(2, EggRules.BreedForEgg("egg_star"), "魚蛋→小丑魚");
            Assert.AreEqual(PetBreeds.Cat, EggRules.BreedForEgg("egg_cat"), "貓蛋→貓咪");
            Assert.IsFalse(EggRules.IsBasketEgg("egg_calico"), "三花蛋拿掉了");
            Assert.AreEqual(-1, EggRules.BreedForEgg("unknown"), "不認得的蛋");
            Assert.IsTrue(EggRules.IsBasketEgg("egg_star"));
            Assert.IsFalse(EggRules.IsBasketEgg("furn_bone"));
        }

        [Test]
        public void 穿搭位置用的品種名_貓魚狗分開()
        {
            Assert.AreEqual("cat", PetBreeds.AnchorKey(PetBreeds.Cat));
            Assert.AreEqual("fish", PetBreeds.AnchorKey(2));
            Assert.AreEqual("dog", PetBreeds.AnchorKey(0));
            Assert.AreEqual("dog", PetBreeds.AnchorKey(1));
            Assert.AreEqual("dog", PetBreeds.AnchorKey(4), "舊資料 3～9 也是牧羊犬");
            Assert.AreEqual("dog", PetBreeds.AnchorKey(99), "超出範圍當牧羊犬");
        }
    }
}
