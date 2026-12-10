using BlockPet.Home;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>新狀態欄的寵物名字自適應（設計文件 5.5 補充，2026-12-10）：框寬 76，13 → 最小 9，縮到 9 還放不下才「…」。</summary>
    public class StatusBarRulesTests
    {
        [Test]
        public void 短名字_BowBow_用13不截斷()
        {
            var fit = StatusBarRules.FitName(StatusBarRules.EstimateWidthAtMax("BowBow"));
            Assert.AreEqual(13f, fit.size);
            Assert.IsFalse(fit.ellipsis);
        }

        [Test]
        public void 長名字_小黑小白球球_縮小而且不超出76()
        {
            float w = StatusBarRules.EstimateWidthAtMax("小黑小白球球");
            Assert.Greater(w, StatusBarRules.NameBoxWidth, "13 放不下");
            var fit = StatusBarRules.FitName(w);
            Assert.Less(fit.size, 13f);
            Assert.GreaterOrEqual(fit.size, 9f);
            Assert.LessOrEqual(w * fit.size / 13f, StatusBarRules.NameBoxWidth);
            Assert.IsFalse(fit.ellipsis, "縮小就放得下，不截斷");
        }

        [Test]
        public void 縮到9還放不下才截斷()
        {
            var fit = StatusBarRules.FitName(StatusBarRules.EstimateWidthAtMax("小黑小白球球毛毛小可愛"));
            Assert.AreEqual(9f, fit.size);
            Assert.IsTrue(fit.ellipsis);
        }

        [Test]
        public void 剛好縮到9放得下_不截斷()
        {
            // 9 號時寬 = 76 剛好
            var fit = StatusBarRules.FitName(76f * 13f / 9f);
            Assert.AreEqual(9f, fit.size);
            Assert.IsFalse(fit.ellipsis);
        }

        [Test]
        public void 字號是整數_往下取()
        {
            var fit = StatusBarRules.FitName(80f); // 13 × 76 / 80 = 12.35
            Assert.AreEqual(12f, fit.size);
            Assert.IsFalse(fit.ellipsis);
        }

        [Test]
        public void 沒有名字或量不到_用13()
        {
            Assert.AreEqual(13f, StatusBarRules.FitName(0f).size);
            Assert.AreEqual(13f, StatusBarRules.FitName(-5f).size);
            Assert.AreEqual(0f, StatusBarRules.EstimateWidthAtMax(null));
        }

        [Test]
        public void 名字框跟著名字寬_短名字最小52()
        {
            Assert.AreEqual(52f, StatusBarRules.NameBoxWidthFor(StatusBarRules.EstimateWidthAtMax("小JJ")), "小JJ 太短，留到 52");
            Assert.AreEqual(52f, StatusBarRules.NameBoxWidthFor(0f));
            Assert.AreEqual(60f, StatusBarRules.NameBoxWidthFor(60f), "52～76 之間跟著名字");
        }

        [Test]
        public void 名字框最大76_長名字縮字不撐開()
        {
            Assert.AreEqual(76f, StatusBarRules.NameBoxWidthFor(76f));
            Assert.AreEqual(76f, StatusBarRules.NameBoxWidthFor(StatusBarRules.EstimateWidthAtMax("小黑小白球球")));
        }
    }
}
