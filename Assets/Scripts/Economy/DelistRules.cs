using System.Collections.Generic;

namespace BlockPet.Feed
{
    /// <summary>
    /// 下架的商品（2026-12-11 使用者決定）：不是自己上傳的美術（照設計稿用程式畫的圖）的家具和環境下架。
    /// 已經買過的也刪掉（商店紀錄、擺在營地的家具），金幣照下架前的價格 × 買的數量退回營地帳戶。
    /// 留下：熊熊、骨頭、照片帳篷、15 件海底家具、寵物蛋、多一塊地（大草地）、聖誕帽。
    /// 價格是下架前商店的價格（10-24 上架後沒改過），只在這裡記，退款用。
    /// </summary>
    public static class DelistRules
    {
        public static readonly IReadOnlyDictionary<string, int> Prices = new Dictionary<string, int>
        {
            { "furn_lights", 450 },   // 拍立得燈串
            { "furn_fire", 200 },     // 營火
            { "furn_hammock", 380 },  // 吊床
            { "furn_mat", 150 },      // 野餐墊
            { "furn_easel", 500 },    // 大照片畫架
            { "furn_lantern", 120 },  // 燈籠
            { "furn_mailbox", 260 },  // 明信片信箱
            { "furn_screen", 600 },   // 露天投影幕
            { "exp_lake", 1200 },     // 湖畔
            { "exp_tree", 1800 },     // 樹屋
            { "exp_flower", 1200 },   // 花田
        };

        public static bool IsDelisted(string id) => id != null && Prices.ContainsKey(id);

        /// <summary>營地商店紀錄（id → 數量）裡要退的金幣；ids＝要刪掉的紀錄。</summary>
        public static long Refund(IDictionary<string, long> shop, out List<string> ids)
        {
            ids = new List<string>();
            long total = 0;
            if (shop == null) return 0;
            foreach (var kv in shop)
            {
                if (kv.Value <= 0 || !Prices.TryGetValue(kv.Key, out int price)) continue;
                ids.Add(kv.Key);
                total += price * kv.Value;
            }
            return total;
        }
    }
}
