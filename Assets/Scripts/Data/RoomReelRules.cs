using System;
using System.Collections.Generic;

namespace BlockPet.Data
{
    /// <summary>
    /// 選擇寵物空間的半圓幻燈片轉盤（設計文件 5.8，2026-12-08 定案）：8 扇窗、每扇間隔 45°，選中的轉到 12 點鐘。
    /// 轉盤上的位置是「邏輯格」k（可以一直轉、不限正負）：
    /// 一圈有 LogicalCount 格（房間數＋新增，至少 8），「＋ 新增」在第 floor(格數/2) 格（背面），
    /// 房間依序放在其他格，多出來的格是空窗。實體窗 w＝k mod 8。
    /// 【未定】超過 7 間房間：暫時讓一圈變多格，轉到哪裡就把那附近的房間填進 8 扇窗（看起來還是 8 扇）。
    /// </summary>
    public static class RoomReelRules
    {
        public const int Windows = 8;
        public const float Step = 360f / Windows;
        /// <summary>EntryAt 的回傳值：「＋ 新增」。</summary>
        public const int Add = -1;
        /// <summary>EntryAt 的回傳值：空窗（房間很少時）。</summary>
        public const int Empty = -2;

        public static int Mod(int k, int n) => n <= 0 ? 0 : ((k % n) + n) % n;

        /// <summary>一圈有幾格：房間數＋新增，至少 8。</summary>
        public static int LogicalCount(int rooms) => Math.Max(Windows, Math.Max(0, rooms) + 1);

        /// <summary>「＋ 新增」在第幾格（背面）。</summary>
        public static int AddPos(int rooms) => LogicalCount(rooms) / 2;

        /// <summary>第 k 格放什麼：房間的編號（0 起）、<see cref="Add"/> 或 <see cref="Empty"/>。</summary>
        public static int EntryAt(int k, int rooms)
        {
            int p = Mod(k, LogicalCount(rooms)), add = AddPos(rooms);
            if (p == add) return Add;
            int i = p < add ? p : p - 1;
            return i < rooms ? i : Empty;
        }

        /// <summary>第 roomIndex 間房間在第幾格（EntryAt 的反函數）；不存在回 -1。</summary>
        public static int PositionOf(int roomIndex, int rooms)
        {
            if (roomIndex < 0 || roomIndex >= rooms) return -1;
            return roomIndex < AddPos(rooms) ? roomIndex : roomIndex + 1;
        }

        /// <summary>實體窗 w 現在顯示哪一格：和 sel 同餘、離 sel 最近（往前 4 格、往後 3 格）。</summary>
        public static int NearestK(int window, int sel)
        {
            int d = Mod(window - sel, Windows);
            if (d > Windows / 2) d -= Windows;
            if (d == Windows / 2) d = -Windows / 2;
            return sel + d;
        }

        /// <summary>從 sel 轉到第 pos 格（0～格數−1）走最近的那一圈，回傳新的 k。</summary>
        public static int Nearest(int sel, int pos, int rooms)
        {
            int n = LogicalCount(rooms);
            int d = Mod(pos - sel, n);
            if (d > n / 2) d -= n;
            return sel + d;
        }

        /// <summary>
        /// 繞圓心轉了 deg 度（畫面座標順時針為正）要換幾格：滿一格的 80% 就換（和設計稿一樣）。
        /// 轉盤跟著手指轉：順時針轉，左邊那扇窗轉到最上面＝往回一格。
        /// </summary>
        public static int StepsForDrag(float deg)
        {
            float need = Step * 0.8f;
            if (deg >= need) return -1;
            if (deg <= -need) return 1;
            return 0;
        }

        /// <summary>照片清單中時間最新且有效的項目索引；沒有有效時間回傳 -1。</summary>
        public static int LatestPhotoIndex(IList<long> photoTicks)
        {
            int best = -1;
            long bestT = 0;
            if (photoTicks != null)
                for (int i = 0; i < photoTicks.Count; i++)
                    if (photoTicks[i] > bestT) { bestT = photoTicks[i]; best = i; }
            return best;
        }

        /// <summary>一打開要停在哪一間：最新照片時間最大的那間；都沒照片回 fallback。</summary>
        public static int SpinTarget(IList<long> newestPhotoTicks, int fallback)
        {
            int best = LatestPhotoIndex(newestPhotoTicks);
            return best >= 0 ? best : fallback;
        }

        /// <summary>開場轉一圈多（設計稿 rotate(-400deg)→0、1.6 秒先快後慢）：t 是 0～1，回傳還差幾度。</summary>
        public const float SpinDegrees = -400f, SpinSeconds = 1.6f;
        public static float SpinOffset(float t)
        {
            if (t <= 0f) return SpinDegrees;
            if (t >= 1f) return 0f;
            float u = 1f - t;
            return SpinDegrees * u * u * u * u; // 先快後慢（近似 cubic-bezier(.15,.75,.25,1)）
        }
    }
}
