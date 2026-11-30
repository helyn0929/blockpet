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
