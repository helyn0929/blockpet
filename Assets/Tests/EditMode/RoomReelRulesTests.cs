using System.Collections.Generic;
using BlockPet.Data;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>半圓幻燈片轉盤（設計文件 5.8，2026-12-08 定案）。</summary>
    public class RoomReelRulesTests
    {
        [Test]
        public void 七間房_一圈8格_新增在第4格背面()
        {
            Assert.AreEqual(8, RoomReelRules.LogicalCount(7));
            Assert.AreEqual(4, RoomReelRules.AddPos(7));
            Assert.AreEqual(RoomReelRules.Add, RoomReelRules.EntryAt(4, 7));
            Assert.AreEqual(0, RoomReelRules.EntryAt(0, 7));
            Assert.AreEqual(3, RoomReelRules.EntryAt(3, 7));
            Assert.AreEqual(4, RoomReelRules.EntryAt(5, 7));
            Assert.AreEqual(6, RoomReelRules.EntryAt(7, 7));
        }

        [Test]
        public void 房間少_其他窗是空窗_新增還是在背面()
        {
            Assert.AreEqual(8, RoomReelRules.LogicalCount(2));
            Assert.AreEqual(RoomReelRules.Add, RoomReelRules.EntryAt(4, 2));
            Assert.AreEqual(1, RoomReelRules.EntryAt(1, 2));
            Assert.AreEqual(RoomReelRules.Empty, RoomReelRules.EntryAt(2, 2));
            Assert.AreEqual(RoomReelRules.Empty, RoomReelRules.EntryAt(7, 2));
            Assert.AreEqual(RoomReelRules.Add, RoomReelRules.EntryAt(-4, 2), "往回轉也一樣");
        }

        [Test]
        public void 超過7間_一圈變多格_每間都排得到()
        {
            int rooms = 10, n = RoomReelRules.LogicalCount(rooms);
            Assert.AreEqual(11, n);
            var seen = new HashSet<int>();
            for (int k = 0; k < n; k++)
            {
                int e = RoomReelRules.EntryAt(k, rooms);
                if (e >= 0) seen.Add(e);
            }
            Assert.AreEqual(rooms, seen.Count);
            for (int i = 0; i < rooms; i++)
                Assert.AreEqual(i, RoomReelRules.EntryAt(RoomReelRules.PositionOf(i, rooms), rooms));
        }

        [Test]
        public void 實體窗顯示離選中最近的格()
        {
            Assert.AreEqual(0, RoomReelRules.NearestK(0, 0));
            Assert.AreEqual(-1, RoomReelRules.NearestK(7, 0));
            Assert.AreEqual(3, RoomReelRules.NearestK(3, 0));
            Assert.AreEqual(-4, RoomReelRules.NearestK(4, 0));
            Assert.AreEqual(10, RoomReelRules.NearestK(2, 9));
        }

        [Test]
        public void 點某格_走最近的那一圈()
        {
            Assert.AreEqual(-1, RoomReelRules.Nearest(0, 7, 3));
            Assert.AreEqual(2, RoomReelRules.Nearest(0, 2, 3));
            Assert.AreEqual(9, RoomReelRules.Nearest(8, 1, 3));
        }

        [Test]
        public void 繞圈轉_滿一格的八成才換_跟著手指方向()
        {
            Assert.AreEqual(0, RoomReelRules.StepsForDrag(30f));
            Assert.AreEqual(-1, RoomReelRules.StepsForDrag(36f), "順時針：左邊那扇轉上來");
            Assert.AreEqual(1, RoomReelRules.StepsForDrag(-40f));
        }

        [Test]
        public void 開場停在最新有照片的房間_都沒照片停在目前的()
        {
            Assert.AreEqual(2, RoomReelRules.SpinTarget(new long[] { 5, 0, 9, 3 }, 0));
            Assert.AreEqual(1, RoomReelRules.SpinTarget(new long[] { 0, 0 }, 1));
        }

        [Test]
        public void 房間照片依時間選最新_不依清單順序()
        {
            Assert.AreEqual(1, RoomReelRules.LatestPhotoIndex(new long[] { 5, 12, 8, 0 }));
            Assert.AreEqual(-1, RoomReelRules.LatestPhotoIndex(new long[] { 0, 0 }));
        }

        [Test]
        public void 開場轉一圈多_最後停住()
        {
            Assert.AreEqual(-400f, RoomReelRules.SpinOffset(0f), 1e-3f);
            Assert.AreEqual(0f, RoomReelRules.SpinOffset(1f), 1e-3f);
            Assert.Less(System.Math.Abs(RoomReelRules.SpinOffset(0.5f)), 400f * 0.5f, "先快後慢");
        }
    }
}
