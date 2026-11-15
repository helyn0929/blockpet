using System.Collections.Generic;
using BlockPet.Decoration;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>營地背景（佈置的「環境」分類，2026-11-15 使用者決定）。</summary>
    public class CampSceneRulesTests
    {
        static readonly List<(string id, string unlock, string kind)> Scenes = new List<(string, string, string)>
        {
            ("meadow", "env_meadow", "dog"), ("forest", "", "dog"), ("aquarium", "", "fish"),
        };

        [Test]
        public void 能用的背景_免費的加上買過的_免費的排前面()
        {
            CollectionAssert.AreEqual(new[] { "forest" }, CampSceneRules.Available(Scenes, new HashSet<string>(), "dog"));
            CollectionAssert.AreEqual(new[] { "forest", "meadow" }, CampSceneRules.Available(Scenes, new HashSet<string> { "env_meadow" }, "dog"));
            CollectionAssert.AreEqual(new[] { "forest" }, CampSceneRules.Available(Scenes, null, "dog"));
        }

        [Test]
        public void 能用的背景_照寵物分()
        {
            CollectionAssert.AreEqual(new[] { "aquarium" }, CampSceneRules.Available(Scenes, new HashSet<string> { "env_meadow" }, "fish"));
            CollectionAssert.DoesNotContain(CampSceneRules.Available(Scenes, new HashSet<string> { "env_meadow" }, "dog"), "aquarium");
        }

        [Test]
        public void 能用的背景_沒標種類的算狗的()
        {
            var scenes = new List<(string, string, string)> { ("forest", "", null), ("aquarium", "", "fish") };
            CollectionAssert.AreEqual(new[] { "forest" }, CampSceneRules.Available(scenes, null, null));
            CollectionAssert.AreEqual(new[] { "forest" }, CampSceneRules.Available(scenes, null, "dog"));
        }

        [Test]
        public void 現在的背景_沒存過或不能用就回寵物的預設背景()
        {
            var avail = new List<string> { "forest", "meadow" };
            Assert.AreEqual("meadow", CampSceneRules.Resolve("meadow", avail, "forest"));
            Assert.AreEqual("forest", CampSceneRules.Resolve(null, avail, "forest"));
            Assert.AreEqual("forest", CampSceneRules.Resolve("lake", avail, "forest"));
            Assert.AreEqual("forest", CampSceneRules.Resolve("meadow", new List<string> { "forest" }, "forest"));
            Assert.AreEqual("aquarium", CampSceneRules.Resolve("forest", new List<string> { "aquarium" }, "aquarium"));
            Assert.AreEqual("aquarium", CampSceneRules.Resolve(null, new List<string> { "aquarium" }, "aquarium"));
        }

        [Test]
        public void 換背景_新格子放不下的家具要收起來()
        {
            var cells = new HashSet<Cell> { new Cell(0, 0), new Cell(1, 0), new Cell(0, 1), new Cell(1, 1) };
            var blocked = new HashSet<Cell> { new Cell(1, 1) };
            var placed = new List<(string id, Cell anchor, int w, int d)>
            {
                ("a", new Cell(0, 0), 1, 1),  // 放得下
                ("b", new Cell(1, 0), 2, 1),  // 超出格子
                ("c", new Cell(1, 1), 1, 1),  // 不能放的格子
                ("d", new Cell(0, 0), 2, 2),  // 底座蓋到不能放的格子
            };
            CollectionAssert.AreEquivalent(new[] { "b", "c", "d" }, CampSceneRules.ToPutAway(placed, cells, blocked));
        }
    }
}
