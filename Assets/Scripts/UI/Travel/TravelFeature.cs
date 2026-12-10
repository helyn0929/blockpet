namespace BlockPet.UI.Travel
{
    /// <summary>
    /// 旅行（寄明信片，設計文件 5.21）總開關。2026-12-11 使用者決定先不要作用：
    /// 右上選單的「旅行」圖示留著但點了不進去；首頁的旅行畫面（護照圖示、收到明信片彈窗、寵物回家、
    /// 「帶走了你的明信片」橫幅、出門木牌、客人）全部不出現（<see cref="TravelHomeOverlay"/> 不建立）。
    /// 程式和資料都保留，改回 true 就恢復。
    /// </summary>
    public static class TravelFeature
    {
        public static readonly bool Enabled = false;
    }
}
