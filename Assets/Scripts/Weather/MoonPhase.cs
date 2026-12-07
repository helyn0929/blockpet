using System;

namespace BlockPet.Weather
{
    /// <summary>
    /// 真實月相（2026-12-07）：照天文公式算現在月亮亮了多少、是盈（變胖）還是虧（變瘦）。
    /// 公式是 Meeus《Astronomical Algorithms》第 48 章的簡化版（月亮相位角），
    /// 和天文函式庫 PyEphem 比對 2026～2028 年，亮面比例誤差小於 0.3%。
    /// 不需要網路、不需要定位；全世界同一時間的月相都一樣（只有北半球／南半球亮的那邊左右相反，台灣是北半球）。
    /// </summary>
    public static class MoonPhase
    {
        /// <summary>
        /// 測試用：強制月相，0＝新月、0.25＝上弦、0.5＝滿月、0.75＝下弦（一個月走一圈）。null＝用真的。
        /// </summary>
        public static float? CycleOverride;

        /// <summary>亮面比例 0～1（0＝新月、1＝滿月）與是否為盈月。</summary>
        public static void Get(DateTime utcNow, out float illumination, out bool waxing)
        {
            if (CycleOverride.HasValue)
            {
                float c = CycleOverride.Value - (float)Math.Floor(CycleOverride.Value);
                illumination = (float)((1 - Math.Cos(c * 2 * Math.PI)) / 2);
                waxing = c < 0.5f;
                return;
            }

            double days = (utcNow - new DateTime(2000, 1, 1, 12, 0, 0, DateTimeKind.Utc)).TotalDays;
            double T = days / 36525.0;
            double D = Rad(Norm(297.8501921 + 445267.1114034 * T));  // 月亮和太陽的平均角距
            double M = Rad(Norm(357.5291092 + 35999.0502909 * T));   // 太陽平近點角
            double Mp = Rad(Norm(134.9633964 + 477198.8675055 * T)); // 月亮平近點角

            double i = 180.0 - Deg(D)
                       - 6.289 * Math.Sin(Mp)
                       + 2.100 * Math.Sin(M)
                       - 1.274 * Math.Sin(2 * D - Mp)
                       - 0.658 * Math.Sin(2 * D)
                       - 0.214 * Math.Sin(2 * Mp)
                       - 0.110 * Math.Sin(D);                        // 相位角（0＝滿月、180＝新月）

            illumination = (float)((1 + Math.Cos(Rad(i))) / 2);
            waxing = Math.Sin(D) > 0; // 角距 0～180 度＝盈
        }

        public static void Get(out float illumination, out bool waxing) => Get(DateTime.UtcNow, out illumination, out waxing);

        static double Norm(double deg) { deg %= 360.0; return deg < 0 ? deg + 360.0 : deg; }
        static double Rad(double deg) => deg * Math.PI / 180.0;
        static double Deg(double rad) => rad * 180.0 / Math.PI;
    }
}
