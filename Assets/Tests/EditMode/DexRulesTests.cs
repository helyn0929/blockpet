using BlockPet.Feed;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>
    /// 圖鑑規則（設計文件 5.23）與進化三種型的判斷（5.17 ②）：
    /// 每系列 3 格（彩虹型、極致型、進化型，沒有稀有）、同一格收好幾次只算一格、新格判斷、系列順序、獎勵暫用值。
    /// </summary>
    public class DexRulesTests
    {
        static DexEntry E(int gen) => new DexEntry { gen = gen, evolvedAt = 1000L * gen, days = 30 };

        // ─── 格子 ───────────────────────────────────────────────────

        [Test]
        public void 每系列三格_一般極致彩虹()
        {
            Assert.AreEqual(3, DexRules.CellsPerSeries);
            Assert.AreEqual(3, DexRules.Forms.Length);
            Assert.AreEqual("一般型", DexRules.Forms[0].name);
            Assert.AreEqual(DexRules.Evolved, DexRules.Forms[0].key, "存檔的 key 不變");
            Assert.AreEqual("極致型", DexRules.Forms[1].name);
            Assert.AreEqual("彩虹型", DexRules.Forms[2].name);
            foreach (var f in DexRules.Forms) Assert.IsNotEmpty(f.how, f.name);
        }

        // ─── 進化三種型（5.17 ②，依序看）────────────────────────────

        [TestCase(new[] { 51, 20, 10, 10, 9 }, "extreme")]  // 主色超過 50%
        [TestCase(new[] { 50, 20, 10, 10, 10 }, "evolved")] // 剛好 50% 不算超過
        [TestCase(new[] { 0, 100, 0, 0, 0 }, "extreme")]
        [TestCase(new[] { 29, 20, 20, 16, 15 }, "rainbow")] // 五色都有、主色不到 30%
        [TestCase(new[] { 30, 20, 20, 15, 15 }, "evolved")] // 剛好 30% 不算不到
        [TestCase(new[] { 28, 28, 28, 16, 0 }, "evolved")]  // 少一色就不是彩虹
        [TestCase(new[] { 40, 35, 10, 10, 5 }, "evolved")]
        public void 進化型的判斷(int[] palette, string expected)
        {
            Assert.AreEqual(expected, DexRules.TypeFor(palette));
        }

        [Test]
        public void 用張數或百分比判斷都一樣()
        {
            // 100 張裡 46／20／14／12／8 和 23／10／7／6／4（一半）是同一個比例
            Assert.AreEqual(DexRules.TypeFor(new[] { 46, 20, 14, 12, 8 }), DexRules.TypeFor(new[] { 23, 10, 7, 6, 4 }));
            Assert.AreEqual(DexRules.Extreme, DexRules.TypeFor(new[] { 26, 10, 7, 5, 2 })); // 26/50 超過一半
        }

        [Test]
        public void 沒有資料算進化型()
        {
            Assert.AreEqual(DexRules.Evolved, DexRules.TypeFor(null));
            Assert.AreEqual(DexRules.Evolved, DexRules.TypeFor(new int[5]));
        }

        // ─── 圖鑑內容 ───────────────────────────────────────────────

        [Test]
        public void 空的圖鑑()
        {
            var book = new DexBook();
            Assert.AreEqual(0, book.TotalGot());
            Assert.AreEqual(DexRules.Series.Length * 3, DexBook.TotalMax);
            Assert.IsTrue(book.IsNewCell("bowbow", DexRules.Extreme));
        }

        [Test]
        public void 同一格收兩次只算一格()
        {
            var book = new DexBook();
            book.Add("bowbow", DexRules.Evolved, E(2));
            book.Add("bowbow", DexRules.Evolved, E(4));
            book.Add("bowbow", DexRules.Extreme, E(1));
            Assert.AreEqual(2, book.Got("bowbow"));
            Assert.AreEqual(2, book.Count("bowbow", DexRules.Evolved));
            Assert.AreEqual(3, book.TotalEntries());
            Assert.IsFalse(book.IsNewCell("bowbow", DexRules.Evolved));
            Assert.IsTrue(book.IsNewCell("bowbow", DexRules.Rainbow));
        }

        [Test]
        public void 舊的七格資料不算進三格()
        {
            var book = new DexBook();
            book.Add("bowbow", "forest", E(1)); // 11-05 以前的外型
            Assert.AreEqual(0, book.Got("bowbow"));
        }

        [Test]
        public void 每一代按代數排()
        {
            var book = new DexBook();
            book.Add("bowbow", DexRules.Evolved, E(4));
            book.Add("bowbow", DexRules.Evolved, E(2));
            var list = book.Entries("bowbow", DexRules.Evolved);
            Assert.AreEqual(2, list[0].gen);
            Assert.AreEqual(4, list[1].gen);
        }

        [Test]
        public void 收滿三格()
        {
            var book = new DexBook();
            for (int i = 0; i < DexRules.Forms.Length; i++) book.Add("fish", DexRules.Forms[i].key, E(i + 1));
            Assert.IsTrue(book.IsComplete("fish"));
            Assert.AreEqual(3, book.TotalGot());
            Assert.IsFalse(book.IsComplete("bowbow"));
        }

        [Test]
        public void 圖鑑只有牧羊犬小丑魚貓咪()
        {
            var order = new DexBook().OrderedSeries();
            Assert.AreEqual(3, order.Count);
            Assert.AreEqual("bowbow", order[0].id);
            Assert.AreEqual("fish", order[1].id);
            Assert.AreEqual("cat", order[2].id);
            Assert.IsNull(DexRules.FindSeries("rabbit"));
            Assert.IsNull(DexRules.FindSeries("halloween"));
        }

        [Test]
        public void 小丑魚系列_用型的名字_用魚的圖()
        {
            var fish = DexRules.FindSeries(DexRules.FishSeries);
            Assert.AreEqual("小丑魚系列", fish.name);
            Assert.AreEqual("一般型", DexRules.FormName(fish, DexRules.Evolved));
            Assert.AreEqual("彩虹型 小丑魚", DexRules.FullName(fish, DexRules.Rainbow));
            Assert.AreEqual(PetBreeds.Fish, PetBreeds.Kind(fish.breed));
            Assert.AreEqual(PetBreeds.Dog, PetBreeds.Kind(DexRules.FindSeries(DexRules.DefaultSeries).breed));
        }

        [Test]
        public void 品種記在哪個系列()
        {
            Assert.AreEqual("bowbow", DexRules.SeriesForBreed(0));
            Assert.AreEqual("bowbow", DexRules.SeriesForBreed(1));
            Assert.AreEqual("fish", DexRules.SeriesForBreed(2));
            for (int i = 3; i <= 9; i++) Assert.AreEqual("bowbow", DexRules.SeriesForBreed(i), $"舊資料 {i}");
            Assert.AreEqual("cat", DexRules.SeriesForBreed(PetBreeds.Cat));
            Assert.AreEqual(PetBreeds.Cat, DexRules.FindSeries(DexRules.CatSeries).breed);
            Assert.AreEqual("小貓蛋", DexRules.FindSeries(DexRules.CatSeries).eggName);
        }

        [Test]
        public void 舊的魚紀錄顯示在小丑魚系列()
        {
            Assert.AreEqual("fish", DexRules.ShownSeries("bowbow", 2), "記在牧羊犬的魚");
            Assert.AreEqual("bowbow", DexRules.ShownSeries("bowbow", 0));
            Assert.AreEqual("bowbow", DexRules.ShownSeries("bowbow", null), "不知道是哪隻就照存的");
            Assert.AreEqual("fish", DexRules.ShownSeries("fish", null));
        }

        [Test]
        public void 現在的寵物都算牧羊犬系列_一開始就有()
        {
            Assert.AreEqual("牧羊犬", DexRules.FindSeries(DexRules.DefaultSeries).shortName);
            var book = new DexBook();
            Assert.IsTrue(book.Owns("bowbow"));
            Assert.AreEqual(0, book.Got("bowbow"));
            Assert.IsFalse(book.Owns("fish"));
            book.Add("fish", DexRules.Evolved, E(1));
            Assert.IsTrue(book.Owns("fish"));
        }

        [Test]
        public void 牧羊犬系列三格用型的名字()
        {
            var dog = DexRules.FindSeries(DexRules.DefaultSeries);
            Assert.AreEqual("牧羊犬系列", dog.name);
            Assert.AreEqual("小狗蛋", dog.eggName);
            Assert.AreEqual("一般型", DexRules.FormName(dog, DexRules.Evolved));
            Assert.AreEqual("極致型", DexRules.FormName(dog, DexRules.Extreme));
            Assert.AreEqual("彩虹型", DexRules.FormName(dog, DexRules.Rainbow));
            Assert.AreEqual("", DexRules.FormName(dog, "unknown"));
            Assert.AreEqual("極致型 牧羊犬", DexRules.FullName(dog, DexRules.Extreme));
            var named = new DexSeries { shortName = "X", formNames = new[] { "甲", "乙", "丙" } };
            Assert.AreEqual("乙", DexRules.FormName(named, DexRules.Extreme), "有自己名字的系列還是用自己的名字");
            Assert.AreEqual("乙", DexRules.FullName(named, DexRules.Extreme));
        }

        [Test]
        public void 系列說明()
        {
            var bow = DexRules.FindSeries("bowbow");
            var fish = DexRules.FindSeries("fish");
            var halloween = new DexSeries { shortName = "萬聖節", eggName = "萬聖節蛋", seasonal = true, seasonNote = "10/15～11/15 才抽得到萬聖節蛋" };
            Assert.AreEqual("收滿 3 格送免費抽一次寵物蛋", DexRules.Note(bow, true, false));
            Assert.AreEqual("收滿了！已經送過免費抽一次寵物蛋", DexRules.Note(bow, true, true));
            Assert.AreEqual("還沒有小丑魚：抽寵物蛋有機會抽到", DexRules.Note(fish, false, false));
            Assert.AreEqual("10/15～11/15 才抽得到萬聖節蛋", DexRules.Note(halloween, false, false));
            Assert.AreEqual("去商店抽寵物蛋", DexRules.ShopCta(fish));
            Assert.AreEqual("去商店抽萬聖節蛋", DexRules.ShopCta(halloween));
        }

        [Test]
        public void 不認得的系列或型不記()
        {
            var book = new DexBook();
            book.Add("", DexRules.Evolved, E(1));
            book.Add("bowbow", "", E(1));
            book.Add("bowbow", DexRules.Evolved, null);
            Assert.AreEqual(0, book.TotalEntries());
            Assert.IsNull(DexRules.Form("forest"));
            Assert.IsNull(DexRules.FindSeries("nope"));
        }

        [Test]
        public void 暫用_新格獎勵一百金幣()
        {
            Assert.AreEqual(100, EconomyRules.DexNewCellCoins);
        }
    }
}
