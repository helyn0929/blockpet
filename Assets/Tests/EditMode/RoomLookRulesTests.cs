using BlockPet.Home;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>進空間時先照手機記住的樣子畫（2026-12-10 使用者決定：不要先閃預設的黑白狗和森林）。</summary>
    public class RoomLookRulesTests
    {
        [Test]
        public void 存了再讀回來一樣()
        {
            var saved = new RoomLook { breed = 1, look = "extreme", scene = "meadow" };
            Assert.IsTrue(RoomLookRules.TryDecode(RoomLookRules.Encode(saved), out var got));
            Assert.AreEqual(1, got.breed);
            Assert.AreEqual("extreme", got.look);
            Assert.AreEqual("meadow", got.scene);
        }

        [Test]
        public void 沒進化_沒存背景_讀回來是null()
        {
            var saved = new RoomLook { breed = 2, look = null, scene = null };
            Assert.IsTrue(RoomLookRules.TryDecode(RoomLookRules.Encode(saved), out var got));
            Assert.AreEqual(2, got.breed);
            Assert.IsNull(got.look);
            Assert.IsNull(got.scene);
        }

        [Test]
        public void 只記了背景_寵物不算記過()
        {
            var saved = new RoomLook { breed = RoomLook.NoPet, look = null, scene = "meadow" };
            Assert.IsTrue(RoomLookRules.TryDecode(RoomLookRules.Encode(saved), out var got));
            Assert.IsFalse(got.HasPet, "只有背景：寵物不能照記錄畫，不然會先畫成一般型");
            Assert.AreEqual("meadow", got.scene);
            Assert.IsTrue(new RoomLook { breed = 0 }.HasPet);
        }

        [Test]
        public void 沒記錄或壞掉的記錄_當作沒有()
        {
            Assert.IsFalse(RoomLookRules.TryDecode(null, out _));
            Assert.IsFalse(RoomLookRules.TryDecode("", out _));
            Assert.IsFalse(RoomLookRules.TryDecode("亂碼", out _));
            Assert.IsFalse(RoomLookRules.TryDecode("v1|x|a|b", out _), "品種不是數字");
            Assert.IsFalse(RoomLookRules.TryDecode("v1|-2|a|b", out _), "品種只能是 -1（寵物還沒記到）或 0 以上");
            Assert.IsFalse(RoomLookRules.TryDecode("v9|1|a|b", out _), "不認得的版本");
        }

        [Test]
        public void 寵物資料和進化記錄都到了_用正式資料()
        {
            Assert.AreEqual(PetLookSource.Live, RoomLookRules.PetSource(true, true, hasCache: true));
            Assert.AreEqual(PetLookSource.Live, RoomLookRules.PetSource(true, true, hasCache: false));
        }

        [Test]
        public void 還沒到齊_有記錄照記錄畫()
        {
            Assert.AreEqual(PetLookSource.Cached, RoomLookRules.PetSource(false, false, hasCache: true));
            Assert.AreEqual(PetLookSource.Cached, RoomLookRules.PetSource(true, false, hasCache: true), "寵物到了、進化記錄還沒到：不能先畫成一般型");
            Assert.AreEqual(PetLookSource.Cached, RoomLookRules.PetSource(false, true, hasCache: true));
        }

        [Test]
        public void 還沒到齊_沒記錄先藏起來()
        {
            Assert.AreEqual(PetLookSource.Hidden, RoomLookRules.PetSource(false, false, hasCache: false));
            Assert.AreEqual(PetLookSource.Hidden, RoomLookRules.PetSource(true, false, hasCache: false));
        }
    }
}
