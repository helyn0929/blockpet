using BlockPet.Home;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>通知文案（設計文件 5.30 ⑤，2026-12-11）：寵物口吻、輪流、點了去哪裡。推播之後再接。</summary>
    public class NotifyCopyTests
    {
        [Test]
        public void 寵物餓了_標題是寵物名字_點了去相機()
        {
            var n = NotifyCopy.Make(NotifyKind.Hungry, 0, "BowBow", null);
            Assert.AreEqual("BowBow", n.title);
            Assert.AreEqual("主人今天也辛苦了！拍一張你看到的東西給我好嗎？", n.body);
            Assert.AreEqual(LinkKind.Camera, n.target);
        }

        [Test]
        public void 寵物餓了_輪流6句()
        {
            Assert.AreEqual(6, NotifyCopy.HungryLines.Length);
            Assert.AreEqual(NotifyCopy.HungryLines[1], NotifyCopy.Make(NotifyKind.Hungry, 1, "B", null).body);
            Assert.AreEqual(NotifyCopy.HungryLines[0], NotifyCopy.Make(NotifyKind.Hungry, 6, "B", null).body);
        }

        [Test]
        public void 愛心只剩1顆_用那一句()
        {
            var n = NotifyCopy.Make(NotifyKind.Hungry, 3, "BowBow", null, lastHeart: true);
            Assert.AreEqual("主人～我只剩一顆愛心了，好想見你！", n.body);
        }

        [Test]
        public void 朋友餵了新照片_帶朋友名字_點了去照片()
        {
            var n = NotifyCopy.Make(NotifyKind.FriendPhoto, 0, "BowBow", "小美");
            Assert.AreEqual("BowBow", n.title);
            Assert.AreEqual("小美餵了我一張照片！不過我還是最想吃主人拍的～", n.body);
            Assert.AreEqual(LinkKind.Photo, n.target);
            Assert.AreEqual(4, NotifyCopy.FriendPhotoLines.Length);
        }

        [Test]
        public void 收到空間邀請_標題固定_點了去營地預覽()
        {
            var n = NotifyCopy.Make(NotifyKind.Invite, 1, "BowBow", "阿明");
            Assert.AreEqual("新的營地邀請", n.title);
            Assert.AreEqual("阿明說想跟你一起養！你可是最會照顧寵物的人～", n.body);
            Assert.AreEqual(LinkKind.Invite, n.target);
        }

        [Test]
        public void 沒有名字時用預設()
        {
            Assert.AreEqual("寵物", NotifyCopy.Make(NotifyKind.Hungry, 0, "  ", null).title);
            StringAssert.StartsWith("朋友", NotifyCopy.Make(NotifyKind.FriendPhoto, 0, "B", "").body);
        }

        [Test]
        public void 每句約30字內_沒有留下沒填的大括號()
        {
            foreach (NotifyKind k in System.Enum.GetValues(typeof(NotifyKind)))
                for (int i = 0; i < 8; i++)
                {
                    var n = NotifyCopy.Make(k, i, "BowBow", "小美");
                    Assert.LessOrEqual(n.body.Length, 32, n.body);
                    StringAssert.DoesNotContain("{", n.body);
                }
        }
    }
}
