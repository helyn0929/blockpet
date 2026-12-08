using System.Collections.Generic;

namespace BlockPet.Data
{
    /// <summary>
    /// 首頁的護照圖示（2026-12-08 使用者決定）：第一次收到明信片後出現；右上的數字＝收進護照、還沒打開護照看過的張數，
    /// 打開護照就歸零。還在彈窗、還沒按「收進護照」的不算（飛進去那一刻才 +1）。
    /// </summary>
    public static class PassportBadgeRules
    {
        /// <summary>護照裡有明信片才出現（之後就一直在）。</summary>
        public static bool Unlocked(int passportCount) => passportCount > 0;

        /// <summary>收進護照（collected）但還沒看過（viewed）的張數。</summary>
        public static int Unread(IEnumerable<string> collected, ICollection<string> viewed)
        {
            if (collected == null) return 0;
            int n = 0;
            foreach (var id in collected)
                if (!string.IsNullOrEmpty(id) && (viewed == null || !viewed.Contains(id))) n++;
            return n;
        }

        /// <summary>數字太大顯示「99+」。</summary>
        public static string Label(int unread) => unread <= 0 ? "" : unread > 99 ? "99+" : unread.ToString();
    }
}
