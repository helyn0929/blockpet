namespace BlockPet.Feed
{
    /// <summary>
    /// 敲開揭曉（進化光繭、開蛋）：玩家連點 20 下才破開，第 15 下起殼自己發抖、發亮（2026-12-06 使用者決定）。
    /// 設計：docs/superpowers/specs/2026-12-06-tap-to-reveal-design.md。結果在開始敲之前就寫好，這裡只管演出的節奏。
    /// </summary>
    public static class TapRevealRules
    {
        /// <summary>敲幾下破開。</summary>
        public const int Taps = 20;

        /// <summary>從第幾下開始殼自己發抖。</summary>
        public const int TrembleFrom = 15;

        /// <summary>再敲一下之後是第幾下（破開後就不再加）。</summary>
        public static int Tap(int taps) => taps >= Taps ? Taps : (taps < 0 ? 1 : taps + 1);

        /// <summary>破開了沒。</summary>
        public static bool IsOpen(int taps) => taps >= Taps;

        /// <summary>進度 0～1（進度小點用）。</summary>
        public static float Progress(int taps) => Clamp01(taps / (float)Taps);

        /// <summary>要畫幾道裂痕：一下一道，第 20 下是破開、不再多一道。</summary>
        public static int CrackCount(int taps) => taps <= 0 ? 0 : (taps < Taps - 1 ? taps : Taps - 1);

        /// <summary>晃動、裂痕光的強度 0～1：第 19 下到滿。</summary>
        public static float Intensity(int taps) => Clamp01(taps / (float)(Taps - 1));

        /// <summary>殼自己發抖（第 15～19 下）。</summary>
        public static bool Trembling(int taps) => taps >= TrembleFrom && taps < Taps;

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
