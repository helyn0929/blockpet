using BlockPet.Home;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>點了打開 App 去哪裡（設計文件 5.30 ⑥，2026-12-11）：picpals:// 網址解析與分流。</summary>
    public class DeepLinkRulesTests
    {
        [Test]
        public void 相機網址()
        {
            var l = DeepLinkRules.Parse("picpals://camera?room=ABC234");
            Assert.AreEqual(LinkKind.Camera, l.kind);
            Assert.AreEqual("ABC234", l.room);
        }

        [Test]
        public void 照片網址()
        {
            var l = DeepLinkRules.Parse("picpals://photo?room=ABC234&id=photo_1700000000.jpg");
            Assert.AreEqual(LinkKind.Photo, l.kind);
            Assert.AreEqual("ABC234", l.room);
            Assert.AreEqual("photo_1700000000.jpg", l.photoId);
        }

        [Test]
        public void 邀請網址_碼轉大寫去空白()
        {
            var l = DeepLinkRules.Parse("picpals://invite?code=%20xyz789%20");
            Assert.AreEqual(LinkKind.Invite, l.kind);
            Assert.AreEqual("XYZ789", l.code);
        }

        [Test]
        public void 網址大小寫和編碼()
        {
            var l = DeepLinkRules.Parse("PicPals://Camera?room=A%2FB");
            Assert.AreEqual(LinkKind.Camera, l.kind);
            Assert.AreEqual("A/B", l.room);
        }

        [Test]
        public void 不是我們的網址_或亂的_不處理()
        {
            Assert.AreEqual(LinkKind.None, DeepLinkRules.Parse("com.googleusercontent.apps.123:/oauth2redirect?code=x").kind);
            Assert.AreEqual(LinkKind.None, DeepLinkRules.Parse("https://picpals.app/camera?room=A").kind);
            Assert.AreEqual(LinkKind.None, DeepLinkRules.Parse("picpals://unknown?room=A").kind);
            Assert.AreEqual(LinkKind.None, DeepLinkRules.Parse("").kind);
            Assert.AreEqual(LinkKind.None, DeepLinkRules.Parse(null).kind);
        }

        [Test]
        public void 做出相機網址_和解析對得起來()
        {
            string url = DeepLinkRules.CameraUrl("A B");
            Assert.AreEqual("picpals://camera?room=A%20B", url);
            Assert.AreEqual("A B", DeepLinkRules.Parse(url).room);
        }

        // ── 分流 ──

        static DeepLink Cam(string room = "R1") => DeepLinkRules.Parse("picpals://camera?room=" + room);

        [Test]
        public void 還沒登入_先等登入()
        {
            Assert.AreEqual(LinkAction.WaitForLogin, DeepLinkRules.Route(Cam(), signedIn: false, roomExists: true, cameraDenied: false));
            Assert.AreEqual(LinkAction.WaitForLogin, DeepLinkRules.Route(DeepLinkRules.Parse("picpals://invite?code=X"), false, false, false));
        }

        [Test]
        public void 進營地相機()
        {
            Assert.AreEqual(LinkAction.OpenCamera, DeepLinkRules.Route(Cam(), true, true, false));
        }

        [Test]
        public void 相機權限關掉_營地首頁加提示()
        {
            Assert.AreEqual(LinkAction.HomeWithCameraHint, DeepLinkRules.Route(Cam(), true, true, true));
        }

        [Test]
        public void 營地不在了_營地轉盤()
        {
            Assert.AreEqual(LinkAction.RoomRing, DeepLinkRules.Route(Cam(), true, false, false));
            Assert.AreEqual(LinkAction.RoomRing, DeepLinkRules.Route(DeepLinkRules.Parse("picpals://photo?room=R&id=p.jpg"), true, false, false));
            Assert.AreEqual(LinkAction.RoomRing, DeepLinkRules.Route(DeepLinkRules.Parse("picpals://camera"), true, true, false)); // 沒寫營地
        }

        [Test]
        public void 照片_不管相機權限()
        {
            var p = DeepLinkRules.Parse("picpals://photo?room=R&id=p.jpg");
            Assert.AreEqual(LinkAction.OpenPhoto, DeepLinkRules.Route(p, true, true, true));
        }

        [Test]
        public void 照片沒寫是哪張_進營地首頁()
        {
            Assert.AreEqual(LinkAction.Home, DeepLinkRules.Route(DeepLinkRules.Parse("picpals://photo?room=R"), true, true, false));
        }

        [Test]
        public void 邀請_營地預覽_沒有碼就不處理()
        {
            Assert.AreEqual(LinkAction.OpenInvite, DeepLinkRules.Route(DeepLinkRules.Parse("picpals://invite?code=ABC234"), true, false, true));
            Assert.AreEqual(LinkAction.Ignore, DeepLinkRules.Route(DeepLinkRules.Parse("picpals://invite"), true, false, false));
        }

        [Test]
        public void 不是我們的網址_不處理()
        {
            Assert.AreEqual(LinkAction.Ignore, DeepLinkRules.Route(DeepLinkRules.Parse("https://x"), true, true, false));
        }
    }
}
