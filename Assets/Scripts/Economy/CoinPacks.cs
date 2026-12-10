using System.Globalization;

namespace BlockPet.Feed
{
    /// <summary>一種金幣包（設計文件 5.29）。</summary>
    public sealed class CoinPack
    {
        public string id;
        public string name;
        public int coins;
        /// <summary>多送幾 %（只是標示，coins 已經是給的總數）。</summary>
        public int bonusPercent;
        /// <summary>角標：熱門、最划算；沒有是 null。</summary>
        public string tag;
        /// <summary>價格（例「NT$30」）；null＝【未定】。接 Apple 內購後改成商店回傳的在地價格。</summary>
        public string price;
        /// <summary>App Store 的商品 id（消耗型）；還沒接內購是 null。</summary>
        public string productId;
    }

    /// <summary>
    /// 買金幣的金幣包表（設計文件 5.29，2026-12-10）：之後換價格、接內購只改這裡。
    /// 數量暫用、價格全部【未定】；現階段點了只說「購買功能即將開放」，不加金幣。
    /// 買到的金幣進營地共用錢包（金幣歸營地）。
    /// </summary>
    public static class CoinPacks
    {
        public static readonly CoinPack[] All =
        {
            new CoinPack { id = "coins_100",   name = "一小袋",   coins = 100,   bonusPercent = 0 },
            new CoinPack { id = "coins_550",   name = "一大袋",   coins = 550,   bonusPercent = 10 },
            new CoinPack { id = "coins_1200",  name = "一寶箱",   coins = 1200,  bonusPercent = 20 },
            new CoinPack { id = "coins_2600",  name = "一推車",   coins = 2600,  bonusPercent = 30, tag = "熱門" },
            new CoinPack { id = "coins_7000",  name = "一倉庫",   coins = 7000,  bonusPercent = 40 },
            new CoinPack { id = "coins_15000", name = "一座金山", coins = 15000, bonusPercent = 50, tag = "最划算" },
        };

        /// <summary>還沒接內購：點金幣包不加金幣（5.29【未定】）。接好後改成 true。</summary>
        public const bool PurchasingOpen = false;

        public const string PricePending = "【價格待定】";
        public const string ComingSoon = "購買功能即將開放";

        public static string PriceLabel(CoinPack p) => p == null || string.IsNullOrEmpty(p.price) ? PricePending : p.price;

        public static string BonusLabel(CoinPack p) => p == null || p.bonusPercent <= 0 ? "" : $"+{p.bonusPercent}%";

        public static string AmountLabel(CoinPack p) => p == null ? "" : p.coins.ToString("N0", CultureInfo.InvariantCulture);

        /// <summary>買完的提示（5.29：「● +550 已加到營地」，圓點是畫面上的金幣）。</summary>
        public static string BoughtLine(CoinPack p) => $"+{AmountLabel(p)} 已加到營地";

        public struct TapResult
        {
            public bool bought;
            public int coins;
            public string message;
        }

        /// <summary>點金幣包：現在還不能買，金幣不變、說「購買功能即將開放」。</summary>
        public static TapResult Tap(CoinPack p, int currentCoins)
        {
#pragma warning disable CS0162 // PurchasingOpen 是常數：接內購前這段不會跑
            if (!PurchasingOpen || p == null) return new TapResult { bought = false, coins = currentCoins, message = ComingSoon };
            return new TapResult { bought = true, coins = currentCoins + p.coins, message = BoughtLine(p) };
#pragma warning restore CS0162
        }
    }
}
