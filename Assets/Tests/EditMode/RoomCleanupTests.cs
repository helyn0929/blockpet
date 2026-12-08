using System.Collections.Generic;
using BlockPet.Data;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>
    /// 2026-11-30 修：刪除營地的善後、跑錯營地的照片清理、寵物走路範圍。
    /// </summary>
    public class RoomCleanupTests
    {
        // ─── 營地列表：營地已經不存在就從自己的列表移除 ─────────────────

        [Test]
        public void 營地meta讀到了但不存在_從自己的列表移除()
        {
            Assert.IsTrue(RoomIndexRules.ShouldRemoveFromMyList(readOk: true, metaExists: false));
        }

        [Test]
        public void 讀失敗或營地還在_不移除()
        {
            Assert.IsFalse(RoomIndexRules.ShouldRemoveFromMyList(readOk: false, metaExists: false), "網路或權限錯誤不能清掉列表");
            Assert.IsFalse(RoomIndexRules.ShouldRemoveFromMyList(readOk: true, metaExists: true));
        }

        // ─── 跑錯營地的照片 ──────────────────────────────────────────

        static LocalPhoto P(string file, long t, string taker = "mom") => new LocalPhoto(file, t, taker);

        [Test]
        public void 不在營地紀錄裡又比最舊紀錄新_算跑錯營地()
        {
            var records = new HashSet<string> { "a.png", "b.png" };
            var local = new List<LocalPhoto> { P("a.png", 100), P("b.png", 110), P("x.png", 120) };
            var r = PhotoSync.FindWrongRoomPhotos(local, records, oldestRecordTime: 100, me: "me");

            CollectionAssert.AreEqual(new[] { "x.png" }, r.wrongRoom);
            Assert.IsEmpty(r.wrongRoomMine);
            Assert.IsEmpty(r.unknown);
        }

        [Test]
        public void 比最舊紀錄還舊的_不知道_不清()
        {
            // 營地超過 200 張時監聽只收最新 200 筆，更舊的無法確認
            var records = new HashSet<string> { "a.png" };
            var local = new List<LocalPhoto> { P("old.png", 50), P("a.png", 100) };
            var r = PhotoSync.FindWrongRoomPhotos(local, records, oldestRecordTime: 100, me: "me");

            Assert.IsEmpty(r.wrongRoom);
            CollectionAssert.AreEqual(new[] { "old.png" }, r.unknown);
        }

        [Test]
        public void 自己拍的另外列出_讓使用者決定()
        {
            // 自己拍的也可能是上傳失敗，所以不跟別人的一起清
            var records = new HashSet<string> { "a.png" };
            var local = new List<LocalPhoto> { P("a.png", 100), P("mine.png", 130, "me"), P("other.png", 140, "dad") };
            var r = PhotoSync.FindWrongRoomPhotos(local, records, oldestRecordTime: 100, me: "me");

            CollectionAssert.AreEqual(new[] { "other.png" }, r.wrongRoom);
            CollectionAssert.AreEqual(new[] { "mine.png" }, r.wrongRoomMine);
        }

        [Test]
        public void 還沒收到任何紀錄_全部不知道_不清()
        {
            var local = new List<LocalPhoto> { P("a.png", 100), P("b.png", 200) };
            var r = PhotoSync.FindWrongRoomPhotos(local, new HashSet<string>(), oldestRecordTime: 0, me: "me");

            Assert.IsEmpty(r.wrongRoom);
            Assert.IsEmpty(r.wrongRoomMine);
            Assert.AreEqual(2, r.unknown.Count);
        }

        // ─── 寵物走路範圍：不走到狀態欄、底部按鈕底下 ─────────────────

        [Test]
        public void 寵物整隻要在狀態欄下面_底部按鈕上面()
        {
            // 世界座標 y 向上：可走範圍 y 介於 bottom 2 和 top 8；寵物腳在 position，往下 0.5、往上 1.5
            float y = WalkLimits.ClampY(9f, bottomLimit: 2f, topLimit: 8f, below: 0.5f, above: 1.5f);
            Assert.AreEqual(6.5f, y, 1e-4, "頭頂不能超過狀態欄下緣");
            y = WalkLimits.ClampY(1f, 2f, 8f, 0.5f, 1.5f);
            Assert.AreEqual(2.5f, y, 1e-4, "腳底不能低於按鈕上緣");
            y = WalkLimits.ClampY(5f, 2f, 8f, 0.5f, 1.5f);
            Assert.AreEqual(5f, y, 1e-4, "範圍內不動");
        }

        [Test]
        public void 範圍比寵物還小_放在中間()
        {
            float y = WalkLimits.ClampY(9f, bottomLimit: 2f, topLimit: 3f, below: 0.5f, above: 1.5f);
            Assert.AreEqual(2f + (3f - 2f) / 2f - (1.5f - 0.5f) / 2f, y, 1e-4);
        }

        // ─── 移除成員（2026-12-08：只有建立者可以）────────────────────

        [Test]
        public void 只有建立者可以移除別人()
        {
            Assert.IsTrue(RoomMemberRules.CanRemove(me: "owner", owner: "owner", target: "amy"));
            Assert.IsFalse(RoomMemberRules.CanRemove(me: "amy", owner: "owner", target: "bob"), "一般成員不能移除別人");
            Assert.IsFalse(RoomMemberRules.CanRemove(me: "amy", owner: "owner", target: "owner"), "不能移除建立者");
        }

        [Test]
        public void 建立者不能移除自己_要用離開()
        {
            Assert.IsFalse(RoomMemberRules.CanRemove(me: "owner", owner: "owner", target: "owner"));
        }

        [Test]
        public void 舊營地沒記建立者_誰都不能移除()
        {
            Assert.IsFalse(RoomMemberRules.CanRemove(me: "amy", owner: "", target: "bob"));
            Assert.IsFalse(RoomMemberRules.CanRemove(me: "amy", owner: null, target: "bob"));
            Assert.IsFalse(RoomMemberRules.CanRemove(me: null, owner: null, target: "bob"));
        }

        [Test]
        public void 被移除了_從自己的營地列表拿掉()
        {
            Assert.IsTrue(RoomMemberRules.ShouldDropRemovedRoom(memberReadOk: true, isMember: false));
            Assert.IsFalse(RoomMemberRules.ShouldDropRemovedRoom(memberReadOk: true, isMember: true));
            Assert.IsFalse(RoomMemberRules.ShouldDropRemovedRoom(memberReadOk: false, isMember: false), "讀失敗（沒網路）不能動列表");
        }
    }
}
