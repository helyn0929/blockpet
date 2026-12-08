using System.Collections.Generic;

namespace BlockPet.Data
{
    /// <summary>
    /// 自己的營地列表 Users/{uid}/rooms 的善後（2026-11-30）：營地被刪掉時，安全規則不讓刪的人改別人的列表，
    /// 所以每個人載入自己的列表時，發現營地已經不存在就自己移除。
    /// </summary>
    public static class RoomIndexRules
    {
        /// <summary>讀營地 meta 成功、而且確定不存在才移除（讀失敗不能動，免得網路錯誤把列表清掉）。</summary>
        public static bool ShouldRemoveFromMyList(bool readOk, bool metaExists) => readOk && !metaExists;
    }

    /// <summary>
    /// 移除成員（2026-12-08 使用者決定：只有建立者可以）。建立者看 Rooms/{營地}/meta/ownerUserId；舊營地沒記建立者就誰都不能移除。
    /// 建立者只刪 Rooms/{營地}/members/{uid}；安全規則不讓改別人的 Users/{uid}/rooms，被移除的人自己發現後拿掉。
    /// </summary>
    public static class RoomMemberRules
    {
        /// <summary>我能不能把 target 移出空間：我是建立者、對方不是我自己。</summary>
        public static bool CanRemove(string me, string owner, string target) =>
            !string.IsNullOrEmpty(owner) && !string.IsNullOrEmpty(me) && !string.IsNullOrEmpty(target) && me == owner && target != me;

        /// <summary>讀自己的成員資格成功、而且確定已經不是成員：從自己的營地列表拿掉（讀失敗不能動）。</summary>
        public static bool ShouldDropRemovedRoom(bool memberReadOk, bool isMember) => memberReadOk && !isMember;
    }

    /// <summary>
    /// 選擇寵物空間轉盤（設計文件 5.8，2026-12-08 改版）：格子角度、「＋ 新增」放哪、「新 N」張數。
    /// </summary>
    public static class RoomRingRules
    {
        /// <summary>房間 5 間以上，「＋ 新增」放到轉盤背面。</summary>
        public const int AddOppositeFrom = 5;
        public const float MinStep = 20f;

        /// <summary>每格角度＝90° ÷ 格數（房間數＋新增），最少 20°。</summary>
        public static float StepFor(int cells) => System.Math.Max(90f / System.Math.Max(1, cells), MinStep);

        /// <summary>
        /// 「＋ 新增」要插在房間列表的第幾個位置：房間少於 5 間放最後；5 間以上放在離選中房間最遠的地方（環的對面）。
        /// rooms＝房間格數，selected＝選中房間在列表裡的位置（不知道就 0）。
        /// </summary>
        public static int AddIndex(int rooms, int selected)
        {
            if (rooms < AddOppositeFrom) return rooms;
            if (selected < 0 || selected >= rooms) selected = 0;
            int far = (rooms + 1) / 2; // 插完共 rooms+1 格，往後數第 far 格是對面
            int q = selected + far;
            return q <= rooms ? q : q - rooms;
        }

        /// <summary>「新 N」：別人餵的、比我上次看相簿還新的照片張數；從沒看過相簿就不顯示（0）。</summary>
        public static int NewCount(IEnumerable<(System.DateTime time, bool mine)> photos, System.DateTime? seen)
        {
            if (seen == null || photos == null) return 0;
            int n = 0;
            foreach (var p in photos) if (!p.mine && p.time > seen.Value) n++;
            return n;
        }
    }

    /// <summary>
    /// 寵物走路範圍（2026-11-30）：整隻寵物要在狀態欄下緣和底部按鈕上緣之間（世界座標，y 向上）。
    /// </summary>
    public static class WalkLimits
    {
        /// <summary>
        /// 把寵物位置 y 夾在範圍內：below＝位置到圖片底部的距離、above＝位置到圖片頂部的距離。
        /// 範圍比寵物還小時放在中間。
        /// </summary>
        public static float ClampY(float y, float bottomLimit, float topLimit, float below, float above)
        {
            float min = bottomLimit + below, max = topLimit - above;
            if (min > max) return bottomLimit + (topLimit - bottomLimit) / 2f - (above - below) / 2f;
            return y < min ? min : y > max ? max : y;
        }
    }
}
