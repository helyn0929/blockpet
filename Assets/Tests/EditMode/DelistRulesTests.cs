using System.Collections.Generic;
using BlockPet.Feed;
using NUnit.Framework;

public class DelistRulesTests
{
    [Test]
    public void 下架的是八件家具和三個環境()
    {
        foreach (var id in new[] { "furn_lights", "furn_fire", "furn_hammock", "furn_mat", "furn_easel", "furn_lantern", "furn_mailbox", "furn_screen",
                                   "exp_lake", "exp_tree", "exp_flower" })
            Assert.IsTrue(DelistRules.IsDelisted(id), id);
        Assert.AreEqual(11, DelistRules.Prices.Count);
    }

    [Test]
    public void 自己上傳的魚的蛋和多一塊地都不下架()
    {
        foreach (var id in new[] { "furn_bear", "furn_bone", "furn_tent", "furn_starfish_blue", "furn_anemone", "egg_forest", "egg_star", "land_plus", "free_egg_draw", "outfit_santa_hat" })
            Assert.IsFalse(DelistRules.IsDelisted(id), id);
        Assert.IsFalse(DelistRules.IsDelisted(null));
    }

    [Test]
    public void 退款是原價乘買的數量()
    {
        var shop = new Dictionary<string, long> { { "furn_fire", 2 }, { "exp_lake", 1 }, { "furn_bone", 3 }, { "egg_forest", 1 } };
        Assert.AreEqual(200 * 2 + 1200, DelistRules.Refund(shop, out var ids));
        CollectionAssert.AreEquivalent(new[] { "furn_fire", "exp_lake" }, ids);
    }

    [Test]
    public void 數量零或負的不退也不刪()
    {
        var shop = new Dictionary<string, long> { { "furn_fire", 0 }, { "furn_mat", -1 } };
        Assert.AreEqual(0, DelistRules.Refund(shop, out var ids));
        Assert.IsEmpty(ids);
        Assert.AreEqual(0, DelistRules.Refund(null, out ids));
    }

    [Test]
    public void 價格和下架前商店一樣()
    {
        Assert.AreEqual(450, DelistRules.Prices["furn_lights"]);
        Assert.AreEqual(380, DelistRules.Prices["furn_hammock"]);
        Assert.AreEqual(150, DelistRules.Prices["furn_mat"]);
        Assert.AreEqual(500, DelistRules.Prices["furn_easel"]);
        Assert.AreEqual(120, DelistRules.Prices["furn_lantern"]);
        Assert.AreEqual(260, DelistRules.Prices["furn_mailbox"]);
        Assert.AreEqual(600, DelistRules.Prices["furn_screen"]);
        Assert.AreEqual(1800, DelistRules.Prices["exp_tree"]);
        Assert.AreEqual(1200, DelistRules.Prices["exp_flower"]);
    }
}
