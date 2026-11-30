using System;
using System.Collections.Generic;
using BlockPet.Data;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>
    /// 照片下載（docs/design/blockpet-data-split-spec.md 2.2、第 6 節「照片下載」）：
    /// 用假的 PhotoBlobs 數下載了幾次圖片，假的手機相簿記住存了哪些。
    /// </summary>
    public class PhotoSyncTests
    {
        /// <summary>假的 PhotoBlobs：記下每次下載；可以先不回（模擬下載中）。</summary>
        class FakeBlobs : IPhotoBlobSource
        {
            public readonly List<string> Fetched = new List<string>();
            public readonly List<Action> Pending = new List<Action>();
            public bool Defer;
            public bool Fail;

            public void Fetch(string roomId, string photoId, Action<byte[]> done)
            {
                Fetched.Add(roomId + "/" + photoId);
                byte[] bytes = Fail ? null : new byte[] { 1, 2, 3 };
                if (Defer) Pending.Add(() => done(bytes)); else done(bytes);
            }

            public void Flush()
            {
                var list = new List<Action>(Pending);
                Pending.Clear();
                foreach (var a in list) a();
            }
        }

        /// <summary>假的手機：存了哪些照片。</summary>
        class FakePhone
        {
            public readonly HashSet<string> Photos = new HashSet<string>();
            public int Saved;
        }

        struct Rec
        {
            public string key, file;
            public bool inline;
            public Rec(string key, string file, bool inline = false) { this.key = key; this.file = file; this.inline = inline; }
        }

        /// <summary>模擬照片監聽送來一筆紀錄（FirebaseManager 收到 ChildAdded 時做的事）。</summary>
        static void Receive(PhotoSync sync, FakePhone phone, string room, Rec r)
        {
            var action = sync.Handle(room, r.key, phone.Photos.Contains(r.file), r.inline, bytes =>
            {
                if (bytes != null && phone.Photos.Add(r.file)) phone.Saved++;
            });
            if (action == PhotoSyncAction.UseInline && phone.Photos.Add(r.file)) phone.Saved++;
        }

        /// <summary>模擬開始監聽某營地：照片監聽會把最新的紀錄全部送一次。</summary>
        static void StartListening(PhotoSync sync, FakePhone phone, string room, IEnumerable<Rec> records)
        {
            if (!sync.ShouldStartListening(room)) return;
            sync.MarkListening(room);
            foreach (var r in records) Receive(sync, phone, room, r);
        }

        static List<Rec> Records(int n)
        {
            var list = new List<Rec>();
            for (int i = 0; i < n; i++) list.Add(new Rec("k" + i, "IMG_" + i + ".jpg"));
            return list;
        }

        [Test]
        public void 重開App_手機上已有全部照片_不下載任何照片圖片()
        {
            var blobs = new FakeBlobs();
            var phone = new FakePhone();
            var records = Records(200);
            foreach (var r in records) phone.Photos.Add(r.file);

            // 重開 App＝新的 PhotoSync、重新開始監聽，200 筆紀錄全部再送一次
            StartListening(new PhotoSync(blobs), phone, "roomA", records);

            Assert.AreEqual(0, blobs.Fetched.Count, "手機上都有了，不該下載任何圖片");
            Assert.AreEqual(0, phone.Saved);
        }

        [Test]
        public void 有人新拍一張_其他成員只下載這一張一次()
        {
            var blobs = new FakeBlobs { Defer = true };
            var phone = new FakePhone();
            var old = Records(5);
            foreach (var r in old) phone.Photos.Add(r.file);
            var sync = new PhotoSync(blobs);
            StartListening(sync, phone, "roomA", old);

            var fresh = new Rec("kNew", "IMG_new.jpg");
            Receive(sync, phone, "roomA", fresh);
            Receive(sync, phone, "roomA", fresh); // 同一筆又送來一次（下載還沒回來）
            blobs.Flush();
            Receive(sync, phone, "roomA", fresh); // 下載完又送來一次

            CollectionAssert.AreEqual(new[] { "roomA/kNew" }, blobs.Fetched, "只下載新的那一張、只下載一次");
            Assert.AreEqual(1, phone.Saved);
            Assert.IsTrue(phone.Photos.Contains("IMG_new.jpg"));
        }

        [Test]
        public void 切換營地再切回來_不重新下載已有的照片()
        {
            var blobs = new FakeBlobs();
            var phone = new FakePhone();
            var a = Records(3);
            var b = new List<Rec> { new Rec("b0", "B_0.jpg"), new Rec("b1", "B_1.jpg") };
            var sync = new PhotoSync(blobs);

            StartListening(sync, phone, "roomA", a);
            Assert.AreEqual(3, blobs.Fetched.Count, "第一次進營地 A：手機上沒有，下載 3 張");

            // 再「進入」同一個營地不重開監聽
            Assert.IsFalse(sync.ShouldStartListening("roomA"));

            sync.MarkStopped();
            StartListening(sync, phone, "roomB", b);
            sync.MarkStopped();
            StartListening(sync, phone, "roomA", a); // 切回來：紀錄又全部送一次

            Assert.AreEqual(5, blobs.Fetched.Count, "A 的 3 張不重新下載，只有 B 的 2 張");
            Assert.AreEqual(5, phone.Saved);
        }

        [Test]
        public void 切換營地後_舊營地晚到的照片不放進新營地()
        {
            // 照片監聽換營地後，舊營地的查詢可能還有事件在路上；照片屬於哪個營地看紀錄的路徑，不看「現在在聽哪個」
            Assert.IsFalse(PhotoSync.BelongsToCurrentRoom("roomA", "roomB", "roomB"), "A 的照片不能放進 B 的相簿");
            Assert.IsFalse(PhotoSync.BelongsToCurrentRoom("roomA", "roomA", "roomB"), "存檔還停在別的營地也不能放");
            Assert.IsFalse(PhotoSync.BelongsToCurrentRoom(null, "roomA", "roomA"), "不知道是哪個營地的不放");
            Assert.IsTrue(PhotoSync.BelongsToCurrentRoom("roomA", "roomA", "roomA"));
        }

        [Test]
        public void 舊紀錄帶著圖片_直接用_不另外下載()
        {
            var blobs = new FakeBlobs();
            var phone = new FakePhone();
            StartListening(new PhotoSync(blobs), phone, "roomA", new[] { new Rec("old", "OLD.jpg", inline: true) });

            Assert.AreEqual(0, blobs.Fetched.Count);
            Assert.IsTrue(phone.Photos.Contains("OLD.jpg"));
        }

        [Test]
        public void 下載失敗_下次收到再試()
        {
            var blobs = new FakeBlobs { Fail = true };
            var phone = new FakePhone();
            var sync = new PhotoSync(blobs);
            var r = new Rec("k", "IMG.jpg");

            Receive(sync, phone, "roomA", r);
            blobs.Fail = false;
            Receive(sync, phone, "roomA", r);

            Assert.AreEqual(2, blobs.Fetched.Count);
            Assert.IsTrue(phone.Photos.Contains("IMG.jpg"));
        }
    }
}
