using System;
using System.Collections.Generic;
using BlockPet.Data;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>選擇寵物空間轉盤 2026-12-08 改版（設計文件 5.8）。</summary>
    public class RoomRingRulesTests
    {
        [Test]
        public void 格子角度_90度除以格數_最少20度()
        {
            Assert.AreEqual(30f, RoomRingRules.StepFor(3), 1e-4f);
            Assert.AreEqual(22.5f, RoomRingRules.StepFor(4), 1e-4f);
            Assert.AreEqual(20f, RoomRingRules.StepFor(5), 1e-4f);
            Assert.AreEqual(20f, RoomRingRules.StepFor(9), 1e-4f);
        }

        [Test]
        public void 房間少於5間_新增放最後()
        {
            Assert.AreEqual(4, RoomRingRules.AddIndex(4, 0));
            Assert.AreEqual(2, RoomRingRules.AddIndex(2, 1));
        }

        /// <summary>插入後，新增和選中房間在環上的距離（往後數）。</summary>
        static int Distance(int rooms, int selected)
        {
            int q = RoomRingRules.AddIndex(rooms, selected);
            var list = new List<string>();
            for (int i = 0; i < rooms; i++) list.Add("r" + i);
            list.Insert(q, "add");
            int n = list.Count;
            int s = list.IndexOf("r" + selected), a = list.IndexOf("add");
            int d = ((a - s) % n + n) % n;
            return Math.Min(d, n - d);
        }

        [Test]
        public void 房間5間以上_新增在選中房間的對面()
        {
            for (int rooms = 5; rooms <= 9; rooms++)
                for (int sel = 0; sel < rooms; sel++)
                    Assert.AreEqual((rooms + 1) / 2, Distance(rooms, sel), $"rooms={rooms} sel={sel}");
        }

        [Test]
        public void 新N_只算別人餵的_比上次看相簿新的()
        {
            var seen = new DateTime(2026, 12, 8, 10, 0, 0);
            var photos = new List<(DateTime, bool)>
            {
                (seen.AddMinutes(5), false),
                (seen.AddMinutes(6), true),   // 自己的不算
                (seen.AddMinutes(-5), false), // 看過了
                (seen.AddHours(1), false),
            };
            Assert.AreEqual(2, RoomRingRules.NewCount(photos, seen));
            Assert.AreEqual(0, RoomRingRules.NewCount(photos, null), "沒看過相簿不顯示");
        }
    }
}
