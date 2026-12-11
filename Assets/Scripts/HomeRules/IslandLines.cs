using System;

namespace BlockPet.Home
{
    /// <summary>動態島鎖定畫面的心情（設計文件 5.30 ③）。</summary>
    public enum IslandMood { Hungry, LastHeart, JustFed, FullWaiting }

    /// <summary>
    /// 動態島鎖定畫面的台詞（設計文件 5.30 ③，2026-12-11 使用者定案）：
    /// - 愛心 ≤ 1（含半顆、死掉）→ 只剩 1 顆愛心（最優先）。
    /// - 出牌冷卻結束 → 餓了；冷卻開始後 3 分鐘內 → 剛被餵飽；冷卻的其餘 7 分鐘 → 飽著在等。
    /// - 同一組多句時每次打開 App 輪換（counter 由 App 每次回到前景加 1）。
    /// - 叫聲依品種：狗「汪」；貓「喵」、魚「啵」先預留。【暫用】貓和魚還沒有自己的台詞，先用狗的台詞把「汪」換成自己的叫聲。
    /// </summary>
    public static class IslandLines
    {
        public const double JustFedSeconds = 180;
        public const float LastHeartAtOrBelow = 1f;

        static readonly string[] HungryDog = { "汪汪汪！好餓…", "汪！想看你的照片", "汪汪… 肚子咕嚕咕嚕" };
        static readonly string[] LastHeartDog = { "汪嗚… 好想你" };
        static readonly string[] JustFedDog = { "汪汪！好飽～", "汪！你拍的最好吃" };
        static readonly string[] WaitingDog = { "汪～今天辛苦了", "汪汪，在等你喔" };

        public static IslandMood MoodFor(float hearts, double cooldownRemaining, double cooldownTotal)
        {
            if (hearts <= LastHeartAtOrBelow) return IslandMood.LastHeart;
            if (cooldownRemaining <= 0) return IslandMood.Hungry;
            double elapsed = cooldownTotal - cooldownRemaining;
            return elapsed < JustFedSeconds ? IslandMood.JustFed : IslandMood.FullWaiting;
        }

        /// <summary>品種的叫聲（PetBreeds.AnchorKey：dog／cat／fish）。</summary>
        public static string Sound(string breedKey)
        {
            switch (breedKey)
            {
                case "cat": return "喵";
                case "fish": return "啵";
                default: return "汪";
            }
        }

        public static string[] Lines(IslandMood mood, string breedKey)
        {
            string[] dog;
            switch (mood)
            {
                case IslandMood.LastHeart: dog = LastHeartDog; break;
                case IslandMood.JustFed: dog = JustFedDog; break;
                case IslandMood.FullWaiting: dog = WaitingDog; break;
                default: dog = HungryDog; break;
            }
            string sound = Sound(breedKey);
            if (sound == "汪") return (string[])dog.Clone();
            var r = new string[dog.Length];
            for (int i = 0; i < dog.Length; i++) r[i] = dog[i].Replace("汪", sound);
            return r;
        }

        public static string Pick(IslandMood mood, string breedKey, int counter)
        {
            var lines = Lines(mood, breedKey);
            int n = lines.Length;
            return lines[((counter % n) + n) % n];
        }
    }
}
