using BlockPet.Outfit;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>穿搭位置表（2026-12-10 聖誕帽真圖）：依品項＋品種查位置、查不到品種用狗、寵物轉身時鏡像。</summary>
    public class OutfitAnchorsTests
    {
        const string Json = @"{
  ""_note"": ""說明"",
  ""outfit_santa"": {
    ""cat"":  { ""cx"": 0.5635, ""cy"": 0.2183, ""w"": 0.4453, ""rot"": -24, ""flip"": true },
    ""dog"":  { ""cx"": 0.8828, ""cy"": 0.1768, ""w"": 0.4570, ""rot"": 8,   ""flip"": false },
    ""fish"": { ""cx"": 0.2661, ""cy"": 0.1328, ""w"": 0.3408, ""rot"": 0,   ""flip"": true }
  }
}";

        [Test]
        public void 讀得到三個品種的位置()
        {
            var t = OutfitAnchors.Parse(Json);
            Assert.AreEqual(OutfitAnchors.Lookup.Found, OutfitAnchors.Find(t, "outfit_santa", "cat", out var cat));
            Assert.AreEqual(0.5635f, cat.cx, 1e-4f);
            Assert.AreEqual(0.2183f, cat.cy, 1e-4f);
            Assert.AreEqual(0.4453f, cat.w, 1e-4f);
            Assert.AreEqual(-24f, cat.rot, 1e-4f);
            Assert.IsTrue(cat.flip);

            OutfitAnchors.Find(t, "outfit_santa", "dog", out var dog);
            Assert.AreEqual(0.8828f, dog.cx, 1e-4f);
            Assert.AreEqual(8f, dog.rot, 1e-4f);
            Assert.IsFalse(dog.flip);

            OutfitAnchors.Find(t, "outfit_santa", "fish", out var fish);
            Assert.AreEqual(0.3408f, fish.w, 1e-4f);
            Assert.IsTrue(fish.flip);
        }

        [Test]
        public void 查不到品種_先用狗的位置()
        {
            var t = OutfitAnchors.Parse(Json);
            Assert.AreEqual(OutfitAnchors.Lookup.FellBackToDog, OutfitAnchors.Find(t, "outfit_santa", "rabbit", out var a));
            Assert.AreEqual(0.8828f, a.cx, 1e-4f);
        }

        [Test]
        public void 品項沒有資料_回報沒資料()
        {
            var t = OutfitAnchors.Parse(Json);
            Assert.AreEqual(OutfitAnchors.Lookup.NoData, OutfitAnchors.Find(t, "outfit_strawhat", "dog", out _));
            Assert.AreEqual(OutfitAnchors.Lookup.NoData, OutfitAnchors.Find(t, "_note", "dog", out _));
        }

        [Test]
        public void 寵物轉身_中心x變1減x_角度變號_鏡像再反一次()
        {
            var dog = new OutfitAnchor { cx = 0.8828f, cy = 0.1768f, w = 0.457f, rot = 8f, flip = false };
            var m = OutfitAnchors.Mirror(dog);
            Assert.AreEqual(1f - 0.8828f, m.cx, 1e-5f);
            Assert.AreEqual(0.1768f, m.cy, 1e-5f);
            Assert.AreEqual(0.457f, m.w, 1e-5f);
            Assert.AreEqual(-8f, m.rot, 1e-5f);
            Assert.IsTrue(m.flip);
        }

        [Test]
        public void 角度正數順時針_Unity要變號()
        {
            Assert.AreEqual(-8f, OutfitAnchors.UnityZ(8f));
            Assert.AreEqual(24f, OutfitAnchors.UnityZ(-24f));
        }

        [Test]
        public void 高照帽子圖比例()
        {
            Assert.AreEqual(100f * 1110f / 1427f, OutfitAnchors.HeightFor(100f, 1427f, 1110f), 1e-3f);
        }

        [Test]
        public void 壞掉的檔案_不會當掉()
        {
            Assert.AreEqual(0, OutfitAnchors.Parse("{ broken").Count);
            Assert.AreEqual(0, OutfitAnchors.Parse(null).Count);
        }
    }
}
