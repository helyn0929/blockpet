using System.Collections.Generic;
using BlockPet.Data;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>
    /// 聊天（docs/design/blockpet-data-split-spec.md 2.2 B、第 6 節「聊天」；2026-11-28 定案方案 2）：
    /// 用假的聊天來源記下每次讀了哪個營地、讀幾則、哪些監聽開著。
    /// </summary>
    public class ChatFeedTests
    {
        class FakeChat : IChatSource
        {
            public readonly List<string> Calls = new List<string>();
            public readonly List<string> Rooms = new List<string>();
            public bool WindowOn, NewOn;
            public long NewFrom;

            public void FetchLatest(string roomId, int limit) { Rooms.Add(roomId); Calls.Add($"latest:{roomId}:{limit}"); }
            public void FetchBefore(string roomId, long before, int limit) { Rooms.Add(roomId); Calls.Add($"before:{roomId}:{before}:{limit}"); }
            public void ListenNewFrom(string roomId, long from) { Rooms.Add(roomId); NewOn = true; NewFrom = from; Calls.Add($"new:{roomId}"); }
            public void StopNew() { NewOn = false; Calls.Add("stopNew"); }
            public void ListenWindow(string roomId, int limit) { Rooms.Add(roomId); WindowOn = true; Calls.Add($"window:{roomId}:{limit}"); }
            public void StopWindow() { WindowOn = false; Calls.Add("stopWindow"); }
        }

        const long Now = 1_800_000_000;

        [Test]
        public void 打開聊天室_只下載這個營地最新50則_不下載其他營地的訊息()
        {
            var src = new FakeChat();
            var feed = new ChatFeed(src);
            feed.EnterRoom("roomA", Now);
            feed.OpenChat();

            CollectionAssert.Contains(src.Calls, "latest:roomA:50");
            CollectionAssert.Contains(src.Calls, "window:roomA:50");
            CollectionAssert.AreEquivalent(new[] { "roomA" }, new HashSet<string>(src.Rooms));
        }

        [Test]
        public void 往上捲_再載50則()
        {
            var src = new FakeChat();
            var feed = new ChatFeed(src);
            feed.EnterRoom("roomA", Now);
            feed.OpenChat();

            Assert.IsTrue(feed.LoadOlder(1_700_000_123));
            Assert.IsFalse(feed.LoadOlder(1_700_000_123), "上一次還沒讀回來，不重複讀");
            feed.OlderLoaded();
            Assert.IsTrue(feed.LoadOlder(1_600_000_000));

            CollectionAssert.AreEqual(new[] { "before:roomA:1700000123:50", "before:roomA:1600000000:50" },
                src.Calls.FindAll(c => c.StartsWith("before:")));
        }

        [Test]
        public void 離開聊天室_停止監聽_保留只收新訊息的小監聽()
        {
            var src = new FakeChat();
            var feed = new ChatFeed(src);
            feed.EnterRoom("roomA", Now);
            feed.OpenChat();
            Assert.IsTrue(src.WindowOn);

            feed.CloseChat();

            Assert.IsFalse(src.WindowOn, "聊天室的監聽要停");
            Assert.IsFalse(feed.WindowOpen);
            Assert.IsTrue(src.NewOn, "只收新訊息的小監聽保留（2026-11-28 定案方案 2）");
        }

        [Test]
        public void 只收新訊息的監聽從進入營地的時間開始_不讀歷史()
        {
            var src = new FakeChat();
            var feed = new ChatFeed(src);
            feed.EnterRoom("roomA", Now);

            Assert.AreEqual(Now - ChatFeed.NewOnlyMarginSeconds, src.NewFrom);
            Assert.That(ChatFeed.NewOnlyMarginSeconds, Is.LessThanOrEqualTo(300), "只往前多收幾分鐘，不是讀歷史");
        }

        [Test]
        public void 換營地_停掉舊營地的監聽_同一個營地不重複讀()
        {
            var src = new FakeChat();
            var feed = new ChatFeed(src);
            feed.EnterRoom("roomA", Now);
            feed.EnterRoom("roomA", Now + 10); // 同一個營地
            feed.OpenChat();
            feed.EnterRoom("roomB", Now + 20);

            Assert.AreEqual(1, src.Calls.FindAll(c => c == "latest:roomA:50").Count, "同一個營地只讀一次");
            Assert.IsFalse(src.WindowOn, "換營地時聊天室監聽停掉");
            Assert.IsFalse(feed.WindowOpen);
            int stopNew = src.Calls.IndexOf("stopNew"), newB = src.Calls.IndexOf("new:roomB");
            Assert.That(stopNew, Is.GreaterThanOrEqualTo(0).And.LessThan(newB), "先停 A 的小監聽，再開 B 的");
        }
    }
}
