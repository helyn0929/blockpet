namespace BlockPet.Home
{
    public enum NotifyKind { Hungry, FriendPhoto, Invite }

    public struct Notice
    {
        public string title, body;
        /// <summary>點了打開 App 去哪裡（網址見 <see cref="DeepLinkRules"/>）。</summary>
        public LinkKind target;
    }

    /// <summary>
    /// 通知文案（設計文件 5.30 ⑤；設計稿「設定」頁的通知文案便利貼，2026-12-11）：寵物口吻、多誇主人、只誇不罵，每種幾句輪流用。
    /// 現在還沒有推播程式：先只做文案和「點了去哪裡」，推播之後再接（counter 由送推播的那一端決定輪到第幾句）。
    /// </summary>
    public static class NotifyCopy
    {
        public const string InviteTitle = "新的營地邀請";

        public static readonly string[] HungryLines =
        {
            "主人今天也辛苦了！拍一張你看到的東西給我好嗎？",
            "好想你～你拍的照片是全世界最好吃的！",
            "主人的眼光最好了，今天有看到什麼漂亮的東西嗎？",
            "肚子咕嚕咕嚕… 只有你拍的照片能餵飽我！",
            "我最喜歡看主人的生活了，快分享一點給我～",
            "你今天一定也很棒！來跟我說說你去了哪裡？",
        };

        public const string HungryLastHeart = "主人～我只剩一顆愛心了，好想見你！";

        public static readonly string[] FriendPhotoLines =
        {
            "{朋友}餵了我一張照片！不過我還是最想吃主人拍的～",
            "{朋友}拍了新照片，主人要不要也來一張？你拍的最好看！",
            "營地好熱鬧！{朋友}剛餵了我，快來看看～",
            "{朋友}分享了今天的生活，主人的呢？我好期待！",
        };

        public static readonly string[] InviteLines =
        {
            "{朋友}邀請你一起養寵物！有你在，寵物一定很幸福～",
            "{朋友}說想跟你一起養！你可是最會照顧寵物的人～",
        };

        public static Notice Make(NotifyKind kind, int counter, string petName, string friend, bool lastHeart = false)
        {
            string pet = string.IsNullOrWhiteSpace(petName) ? "寵物" : petName.Trim();
            string who = string.IsNullOrWhiteSpace(friend) ? "朋友" : friend.Trim();
            switch (kind)
            {
                case NotifyKind.FriendPhoto:
                    return new Notice { title = pet, body = Fill(Pick(FriendPhotoLines, counter), who), target = LinkKind.Photo };
                case NotifyKind.Invite:
                    return new Notice { title = InviteTitle, body = Fill(Pick(InviteLines, counter), who), target = LinkKind.Invite };
                default:
                    return new Notice { title = pet, body = lastHeart ? HungryLastHeart : Pick(HungryLines, counter), target = LinkKind.Camera };
            }
        }

        static string Pick(string[] lines, int counter) => lines[((counter % lines.Length) + lines.Length) % lines.Length];
        static string Fill(string line, string friend) => line.Replace("{朋友}", friend);
    }
}
