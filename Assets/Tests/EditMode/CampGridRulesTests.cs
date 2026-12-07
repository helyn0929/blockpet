using System.Collections.Generic;
using BlockPet.Decoration;
using NUnit.Framework;
using UnityEngine;

namespace BlockPet.Tests
{
    /// <summary>佈置營地的斜角格子（設計文件 5.28；docs/decorate/decorate_spec.json）。</summary>
    public class CampGridRulesTests
    {
        static readonly Vector2 O = new Vector2(205, 370); // 設計稿 OX, OY

        [Test]
        public void 底圖等比填滿螢幕_窄螢幕照高度_寬螢幕照寬度()
        {
            // 底圖 2×4（寬高比 0.5），相機高 10
            CampGrid.CoverBounds(new Vector2(2f, 4f), 5f, 0.4f, out float minX, out float maxY, out float w);
            Assert.AreEqual(5f, w, 1e-4f, "螢幕比底圖窄：高度撐滿 10，寬 5（左右超出螢幕）");
            Assert.AreEqual(-2.5f, minX, 1e-4f);
            Assert.AreEqual(5f, maxY, 1e-4f);
            CampGrid.CoverBounds(new Vector2(2f, 4f), 5f, 0.75f, out minX, out maxY, out w);
            Assert.AreEqual(7.5f, w, 1e-4f, "螢幕比底圖寬：寬度撐滿 7.5，上下超出");
            Assert.AreEqual(7.5f, maxY, 1e-4f);
        }

        [Test]
        public void 格子換成底圖上的位置_跟螢幕無關()
        {
            var tex = new Texture2D(200, 400);
            var grid = ScriptableObject.CreateInstance<CampGrid>();
            try
            {
                grid.background = Sprite.Create(tex, new Rect(0, 0, 200, 400), new Vector2(0.5f, 0.5f), 100f); // 世界大小 2×4
                CampGrid.CoverBounds(new Vector2(2f, 4f), CampGrid.ReferenceOrtho, CampGrid.ReferenceAspect, out float minX, out float maxY, out float w);
                // 格子原點放在底圖左上角、一格寬＝底圖寬的 1/10
                grid.worldOrigin = new Vector2(minX, maxY);
                grid.tileWorldWidth = w / 10f;
                Assert.IsTrue(grid.ToBackground(Vector2.zero, out var p, out float pxToBg));
                Assert.AreEqual(0f, p.x, 1e-4f);
                Assert.AreEqual(0f, p.y, 1e-4f);
                Assert.AreEqual(1f / 10f / GridMath.TileW, pxToBg, 1e-6f);
                grid.ToBackground(new Vector2(GridMath.TileW * 5f, GridMath.TileW * 2f), out p, out _);
                Assert.AreEqual(0.5f, p.x, 1e-4f, "往右 5 格＝底圖寬的一半");
                Assert.AreEqual(0.2f, p.y, 1e-4f, "往下也以底圖寬為 1");
            }
            finally
            {
                Object.DestroyImmediate(grid.background);
                Object.DestroyImmediate(grid);
                Object.DestroyImmediate(tex);
            }
        }

        [Test]
        public void 格子中心_照公式()
        {
            Assert.AreEqual(new Vector2(205, 385), GridMath.Center(new Cell(0, 0), O));
            Assert.AreEqual(new Vector2(235, 400), GridMath.Center(new Cell(1, 0), O), "i 往右下");
            Assert.AreEqual(new Vector2(175, 400), GridMath.Center(new Cell(0, 1), O), "j 往左下");
        }

        [Test]
        public void 點到哪一格_菱形裡面都算那一格()
        {
            var c = GridMath.Center(new Cell(3, 2), O);
            Assert.AreEqual(new Cell(3, 2), GridMath.CellAt(c, O));
            Assert.AreEqual(new Cell(3, 2), GridMath.CellAt(c + new Vector2(25, 0), O), "靠右但還在菱形裡");
            Assert.AreEqual(new Cell(3, 2), GridMath.CellAt(c + new Vector2(0, -12), O), "靠上但還在菱形裡");
            Assert.AreEqual(new Cell(4, 2), GridMath.CellAt(c + new Vector2(30, 15), O), "右下那格");
        }

        [Test]
        public void 底座佔的格子_寬沿i_深沿j()
        {
            var cells = GridMath.Footprint(new Cell(2, 5), 2, 1);
            CollectionAssert.AreEquivalent(new[] { new Cell(2, 5), new Cell(3, 5) }, cells);
            Assert.AreEqual(4, GridMath.Footprint(new Cell(0, 0), 2, 2).Count);
        }

        [Test]
        public void 能不能放_要存在_不是不能放_沒被別人佔()
        {
            var exists = new HashSet<Cell> { new Cell(0, 0), new Cell(1, 0), new Cell(0, 1), new Cell(1, 1), new Cell(2, 0) };
            var blocked = new HashSet<Cell> { new Cell(2, 0) };
            var taken = new Dictionary<Cell, string> { { new Cell(0, 1), "tent" } };

            Assert.IsTrue(GridMath.Fits(new Cell(0, 0), 2, 1, exists, blocked, taken, null));
            Assert.IsFalse(GridMath.Fits(new Cell(1, 0), 2, 1, exists, blocked, taken, null), "蓋到不能放的格子");
            Assert.IsFalse(GridMath.Fits(new Cell(0, 0), 2, 2, exists, blocked, taken, null), "蓋到別人的家具");
            Assert.IsTrue(GridMath.Fits(new Cell(0, 0), 2, 2, exists, blocked, taken, "tent"), "自己原本的位置可以");
            Assert.IsFalse(GridMath.Fits(new Cell(1, 1), 1, 2, exists, blocked, taken, null), "蓋到不存在的格子");
        }

        [Test]
        public void 前後順序_i加j加寬加深_越大越前面()
        {
            Assert.AreEqual(2 + 3 + 2 + 1, GridMath.DepthKey(new Cell(2, 3), 2, 1));
            Assert.Greater(GridMath.DepthKey(new Cell(3, 3), 1, 1), GridMath.DepthKey(new Cell(2, 3), 1, 1));
        }

        [Test]
        public void 家具圖_底部在底座最下角往上6_寬約寬加深乘30乘0點86()
        {
            var place = GridMath.ImagePlacement(new Cell(0, 0), 2, 1, O);
            // 最下角：格子 (1,0) 的下頂點 → y = OY + (1+0+1)*15 + 15 = 415
            Assert.AreEqual(415f - 6f, place.bottom, 0.01f);
            Assert.AreEqual((2 + 1) * 30f * 0.86f, place.width, 0.01f);
            // 水平置中在底座中心
            Assert.AreEqual(205f + (0 - 0 + (2 - 1) / 2f) * 30f, place.centerX, 0.01f);
        }

        [Test]
        public void 家具圖大小倍率_只改寬度_底部和中心不變()
        {
            var normal = GridMath.ImagePlacement(new Cell(0, 0), 2, 2, O);
            var big = GridMath.ImagePlacement(new Cell(0, 0), 2, 2, O, 1.64f);
            Assert.AreEqual(normal.width * 1.64f, big.width, 0.01f);
            Assert.AreEqual(normal.bottom, big.bottom, 0.01f);
            Assert.AreEqual(normal.centerX, big.centerX, 0.01f);
            // 0 或負數當 1（舊資料沒有這個欄位）
            Assert.AreEqual(normal.width, GridMath.ImagePlacement(new Cell(0, 0), 2, 2, O, 0f).width, 0.01f);
        }

        [Test]
        public void 已用格子數()
        {
            var placed = new List<(Cell anchor, int w, int d)> { (new Cell(0, 0), 2, 2), (new Cell(5, 5), 1, 1) };
            Assert.AreEqual(5, GridMath.UsedCells(placed));
        }

        [Test]
        public void 拖曳_底座中心在哪就放哪一格_稍微偏一點也一樣()
        {
            var o = new Vector2(205, 370);
            foreach (var (w, d) in new[] { (1, 1), (2, 1), (2, 2) })
            {
                var anchor = new Cell(3, -2);
                var p = GridMath.AnchorPoint(anchor, w, d, o);
                Assert.AreEqual(anchor, GridMath.AnchorAt(p, w, d, o), $"{w}x{d}");
                Assert.AreEqual(anchor, GridMath.AnchorAt(p + new Vector2(8, -4), w, d, o), $"{w}x{d} 偏一點");
            }
            // 往右下拖一格（i + 1）
            var c1 = GridMath.AnchorPoint(new Cell(0, 0), 1, 1, o) + new Vector2(30, 15);
            Assert.AreEqual(new Cell(1, 0), GridMath.AnchorAt(c1, 1, 1, o));
        }
    }
}
