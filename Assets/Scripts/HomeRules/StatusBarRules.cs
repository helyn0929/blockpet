using System;

namespace BlockPet.Home
{
    /// <summary>
    /// 新狀態欄的寵物名字自適應（設計文件 5.5 補充，2026-12-10；設計稿 CoinBarName）：
    /// 名字框固定寬 76；13 放不下就縮小（整數字號，往下取），最小 9；縮到 9 還放不下才用「…」截斷。
    /// 畫面上由 TMP Auto Size（最大 13、最小 9）＋Ellipsis 做（TopBarView）；<see cref="FitName"/> 是同一套規則，給測試和估算用。
    /// </summary>
    public static class StatusBarRules
    {
        public const float NameBoxWidth = 76f;
        public const float NameMaxSize = 13f;
        public const float NameMinSize = 9f;
        /// <summary>名字框最小寬（2026-12-10 使用者決定）：名字很短時也留一點空，進化條才有基本長度。</summary>
        public const float NameBoxMinWidth = 52f;
        /// <summary>第一列名字和愛心的間距（設計 5.5 補充：間距 4）。</summary>
        public const float NameHeartGap = 4f;

        public struct NameFit
        {
            public float size;
            public bool ellipsis;
        }

        /// <summary>widthAtMax＝名字用 13 號字的寬度。</summary>
        public static NameFit FitName(float widthAtMax)
        {
            if (widthAtMax <= NameBoxWidth) return new NameFit { size = NameMaxSize, ellipsis = false };
            float size = (float)Math.Floor(NameMaxSize * NameBoxWidth / widthAtMax + 1e-4);
            size = Math.Max(NameMinSize, Math.Min(NameMaxSize, size));
            bool ellipsis = widthAtMax * size / NameMaxSize > NameBoxWidth + 0.01f;
            return new NameFit { size = size, ellipsis = ellipsis };
        }

        /// <summary>
        /// 名字框的寬（2026-12-10 使用者決定，和設計 5.5 補充「固定 76」不同）：跟著名字在 13 號字的寬，
        /// 最小 52、最大 76；超過 76 就固定 76，字再縮小（<see cref="FitName"/>）。愛心緊接在名字框後面。
        /// </summary>
        public static float NameBoxWidthFor(float widthAtMax)
        {
            if (widthAtMax >= NameBoxWidth) return NameBoxWidth;
            return Math.Max(NameBoxMinWidth, widthAtMax);
        }

        /// <summary>
        /// 估計名字在 13 號字的寬（設計稿的算法：中日韓字 1 個字寬、大寫英文 0.68、其他 0.58）。
        /// 量不到字型時用（測試也用這個）。
        /// </summary>
        public static float EstimateWidthAtMax(string name)
        {
            if (string.IsNullOrEmpty(name)) return 0f;
            float em = 0f;
            foreach (char ch in name)
                em += ch > 0x2E80 ? 1f : (ch >= 'A' && ch <= 'Z' ? 0.68f : 0.58f);
            return em * NameMaxSize;
        }
    }
}
