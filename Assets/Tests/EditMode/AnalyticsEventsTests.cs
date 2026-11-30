using System.Collections.Generic;
using System.Text.RegularExpressions;
using BlockPet.Data;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>
    /// Firebase Analytics 自訂事件（2026-11-30 使用者決定）：只追蹤資料庫沒記錄的事；事件裡只放 ID 和類別，
    /// 不放照片、名字、聊天內容。
    /// </summary>
    public class AnalyticsEventsTests
    {
        static List<AnalyticsEvent> All() => new List<AnalyticsEvent>
        {
            AnalyticsEvents.RoomCreate("QNGV2Z"),
            AnalyticsEvents.RoomJoin("QNGV2Z"),
            AnalyticsEvents.RoomLeave("QNGV2Z", deleted: true),
            AnalyticsEvents.PetHatch("QNGV2Z", 2, "fish"),
            AnalyticsEvents.PetEvolve("QNGV2Z", "rainbow", "美食"),
            AnalyticsEvents.PetGraduate("QNGV2Z", 1),
            AnalyticsEvents.PetDeath("QNGV2Z"),
            AnalyticsEvents.PostcardSend("QNGV2Z", "X976YD"),
            AnalyticsEvents.PhotoFeed("QNGV2Z", "自然", hit: true),
        };

        [Test]
        public void 事件名稱符合Firebase規則()
        {
            var re = new Regex("^[a-z][a-z0-9_]{0,39}$");
            foreach (var e in All())
            {
                Assert.That(re.IsMatch(e.name), e.name);
                Assert.That(e.name.StartsWith("firebase_") || e.name.StartsWith("google_") || e.name.StartsWith("ga_"), Is.False, e.name);
                foreach (var p in e.parameters)
                {
                    Assert.That(re.IsMatch(p.key), e.name + "." + p.key);
                    if (p.text != null) Assert.That(p.text.Length, Is.LessThanOrEqualTo(100), e.name + "." + p.key);
                }
                Assert.That(e.parameters.Length, Is.LessThanOrEqualTo(25), e.name);
            }
        }

        [Test]
        public void 只放ID和類別_不放個人資料()
        {
            var allowed = new HashSet<string>(AnalyticsEvents.AllowedParams);
            foreach (var e in All())
                foreach (var p in e.parameters)
                    Assert.That(allowed.Contains(p.key), $"{e.name} 不該有參數 {p.key}");
            foreach (var bad in new[] { "name", "nickname", "photo", "image", "file", "caption", "message", "text", "email" })
                Assert.That(allowed.Contains(bad), Is.False, bad);
        }

        [Test]
        public void 餵照片_帶類別和是否命中()
        {
            var e = AnalyticsEvents.PhotoFeed("QNGV2Z", "自然", hit: true);
            Assert.AreEqual("photo_feed", e.name);
            Assert.AreEqual("自然", Find(e, "category").text);
            Assert.AreEqual(1L, Find(e, "hit").number);
            Assert.AreEqual(0L, Find(AnalyticsEvents.PhotoFeed("QNGV2Z", null, hit: false), "hit").number);
            Assert.AreEqual("none", Find(AnalyticsEvents.PhotoFeed("QNGV2Z", null, hit: false), "category").text, "沒辨識出類別記 none");
        }

        [Test]
        public void 離開營地_記下是不是整個刪掉()
        {
            Assert.AreEqual(1L, Find(AnalyticsEvents.RoomLeave("A", deleted: true), "deleted").number);
            Assert.AreEqual(0L, Find(AnalyticsEvents.RoomLeave("A", deleted: false), "deleted").number);
        }

        [Test]
        public void 死亡_同一次只記一次_復活後再死才再記()
        {
            // 死亡的那一次用「最後一次餵食或復活的時間」heartsAt 分辨
            Assert.IsTrue(AnalyticsEvents.ShouldLogDeath(isDead: true, lastLoggedKey: null, room: "A", heartsAt: 100));
            string key = AnalyticsEvents.DeathKey("A", 100);
            Assert.IsFalse(AnalyticsEvents.ShouldLogDeath(true, key, "A", 100), "同一次死亡（重開 App、切回來）不再記");
            Assert.IsTrue(AnalyticsEvents.ShouldLogDeath(true, key, "A", 200), "復活後又死了：再記一次");
            Assert.IsFalse(AnalyticsEvents.ShouldLogDeath(false, null, "A", 100), "活著不記");
            Assert.IsFalse(AnalyticsEvents.ShouldLogDeath(true, null, "A", 0), "還沒載入（heartsAt 0）不記");
            Assert.IsFalse(AnalyticsEvents.ShouldLogDeath(true, null, null, 100), "沒有營地不記");
        }

        static AnalyticsParam Find(AnalyticsEvent e, string key)
        {
            foreach (var p in e.parameters) if (p.key == key) return p;
            Assert.Fail($"{e.name} 沒有參數 {key}");
            return default;
        }
    }
}
