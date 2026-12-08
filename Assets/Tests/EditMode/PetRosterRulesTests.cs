using System.Collections.Generic;
using BlockPet.Feed;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>多隻寵物、多塊地（設計文件 5.18 ⓪，2026-12-07；計畫 docs/superpowers/plans/2026-12-07-multi-pet-lands.md）。</summary>
    public class PetRosterRulesTests
    {
        static List<RosterLand> Lands(params string[] pets)
        {
            var list = new List<RosterLand>();
            for (int i = 0; i < pets.Length; i++) list.Add(new RosterLand { id = "l" + (i + 1), order = i + 1, pet = pets[i] });
            return list;
        }

        [Test]
        public void 地最多5塊_含預設那塊()
        {
            Assert.IsTrue(PetRosterRules.CanAddLand(1));
            Assert.IsTrue(PetRosterRules.CanAddLand(4));
            Assert.IsFalse(PetRosterRules.CanAddLand(5));
        }

        [Test]
        public void 魚最多10隻_休息中的也算_蛋不算()
        {
            var pets = new List<RosterPet>();
            for (int i = 0; i < 9; i++) pets.Add(new RosterPet { id = "p" + i, breed = 2, land = "" });
            pets.Add(new RosterPet { id = "dog", breed = 0, land = "l1" });
            pets.Add(new RosterPet { id = "egg", breed = 2, egg = true });
            Assert.IsTrue(PetRosterRules.CanAddBreed(pets, 2), "9 隻魚還可以");
            pets.Add(new RosterPet { id = "p9", breed = 2, land = "l2" });
            Assert.IsFalse(PetRosterRules.CanAddBreed(pets, 2), "10 隻魚就滿了");
            Assert.IsTrue(PetRosterRules.CanAddBreed(pets, 0), "狗不設上限");
        }

        [Test]
        public void 照片歸屬_有記寵物看寵物_舊照片只算第一隻()
        {
            Assert.IsTrue(PetRosterRules.PhotoBelongs("p2", 0, "p2", 0));
            Assert.IsFalse(PetRosterRules.PhotoBelongs("p2", 0, "p1", 0), "別隻的照片");
            Assert.IsTrue(PetRosterRules.PhotoBelongs(null, 5, "p1", 3), "舊照片、在起點之後");
            Assert.IsFalse(PetRosterRules.PhotoBelongs("", 2, "p1", 3), "舊照片、在起點之前");
            Assert.IsFalse(PetRosterRules.PhotoBelongs(null, 5, "p2", 0), "舊照片不算新寵物");
            Assert.IsFalse(PetRosterRules.PhotoBelongs("p1", 0, "", 0));
        }

        [Test]
        public void 新寵物id_接著最大的數字()
        {
            Assert.AreEqual("p1", PetRosterRules.NextPetId(new string[0]));
            Assert.AreEqual("p4", PetRosterRules.NextPetId(new[] { "p1", "p3", "x9" }));
        }

        [Test]
        public void 空地照順序找_第1塊不算()
        {
            var lands = Lands("p1", "p2", "", "");
            lands.Reverse();
            Assert.AreEqual("l3", PetRosterRules.FirstEmptyLand(lands));
            Assert.IsNull(PetRosterRules.FirstEmptyLand(Lands("p1", "p2")));
            Assert.IsNull(PetRosterRules.FirstEmptyLand(Lands("")), "第 1 塊不算空地");
            Assert.AreEqual(2, PetRosterRules.LandNumber(lands, "l2"));
            Assert.AreEqual(0, PetRosterRules.LandNumber(lands, "l9"));
        }

        [Test]
        public void 休息中的叫到空地_直接站上去()
        {
            var plan = PetRosterRules.PlanCallOut(Lands("p1", ""), "p3", "", "l2");
            Assert.AreEqual("l2", plan.petLand["p3"]);
            Assert.AreEqual("p3", plan.landPet["l2"]);
            Assert.IsNull(plan.swappedOut);
        }

        [Test]
        public void 休息中的叫到有寵物的地_原本那隻去休息()
        {
            var plan = PetRosterRules.PlanCallOut(Lands("p1", "p2"), "p3", "", "l1");
            Assert.AreEqual("l1", plan.petLand["p3"]);
            Assert.AreEqual("p1", plan.swappedOut);
            Assert.AreEqual("", plan.petLand["p1"], "主角去休息");
            Assert.AreEqual("p3", plan.landPet["l1"]);
            Assert.IsFalse(plan.landPet.ContainsKey("l2"), "別塊地不動");
        }

        [Test]
        public void 陪伴叫到第1塊地_和主角交換位置()
        {
            var plan = PetRosterRules.PlanCallOut(Lands("p1", "p2"), "p2", "l2", "l1");
            Assert.AreEqual("l1", plan.petLand["p2"]);
            Assert.AreEqual("l2", plan.petLand["p1"], "原本的主角移到第 2 塊地");
            Assert.AreEqual("p2", plan.landPet["l1"]);
            Assert.AreEqual("p1", plan.landPet["l2"]);
        }

        [Test]
        public void 陪伴搬到空地_原本的地空出來()
        {
            var plan = PetRosterRules.PlanCallOut(Lands("p1", "p2", ""), "p2", "l2", "l3");
            Assert.AreEqual("", plan.landPet["l2"]);
            Assert.AreEqual("p2", plan.landPet["l3"]);
            Assert.AreEqual(0, PetRosterRules.PlanCallOut(Lands("p1"), "p1", "l1", "l1").petLand.Count, "同一塊地不動");
        }

        [Test]
        public void 主角寄明信片途中或還是蛋_不能換下()
        {
            Assert.IsTrue(PetRosterRules.CanReplaceMain(false, false));
            Assert.IsFalse(PetRosterRules.CanReplaceMain(true, false));
            Assert.IsFalse(PetRosterRules.CanReplaceMain(false, true));
        }

        [Test]
        public void 孵蛋_一塊地主角去休息_有空地搬過去_滿了要問()
        {
            Assert.AreEqual("", PetRosterRules.HatchMainGoesTo(Lands("p1")));
            Assert.AreEqual("l3", PetRosterRules.HatchMainGoesTo(Lands("p1", "p2", "")));
            Assert.IsNull(PetRosterRules.HatchMainGoesTo(Lands("p1", "p2")));
        }

        [Test]
        public void 左右切換與滑動()
        {
            Assert.AreEqual(1, PetRosterRules.Step(0, 3, 1));
            Assert.AreEqual(-1, PetRosterRules.Step(0, 3, -1), "最左邊");
            Assert.AreEqual(-1, PetRosterRules.Step(2, 3, 1), "最右邊");
            Assert.AreEqual(1, PetRosterRules.SwipeDir(-120f, 10f, 80f), "往左滑看下一塊");
            Assert.AreEqual(-1, PetRosterRules.SwipeDir(120f, 10f, 80f));
            Assert.AreEqual(0, PetRosterRules.SwipeDir(-60f, 0f, 80f), "太短");
            Assert.AreEqual(0, PetRosterRules.SwipeDir(-120f, 100f, 80f), "太斜");
        }

        [Test]
        public void 叫出來的系統訊息()
        {
            Assert.AreEqual("小美把小橘叫出來了", PetRosterRules.CallOutMessage("小美", "小橘"));
        }

        [Test]
        public void 圖鑑_孵出來記一般型_進化成別的型才移格子()
        {
            Assert.AreEqual(DexRules.Evolved, DexRules.HatchForm);
            Assert.IsTrue(DexRules.EvolveMovesRecord(DexRules.Evolved, DexRules.Extreme));
            Assert.IsTrue(DexRules.EvolveMovesRecord(DexRules.Evolved, DexRules.Rainbow));
            Assert.IsFalse(DexRules.EvolveMovesRecord(DexRules.Evolved, DexRules.Evolved), "一般型留在原格");
            Assert.IsFalse(DexRules.EvolveMovesRecord(null, DexRules.Extreme), "沒有孵化紀錄（舊寵物）：照舊記一筆");
        }

        [Test]
        public void 進化條_不到100張一張一格_超過照佔比()
        {
            var under = EvolutionRules.BarFill(new[] { 30, 20, 0, 0, 0 });
            Assert.AreEqual(30f, under[0], 0.001f);
            Assert.AreEqual(20f, under[1], 0.001f);
            var over = EvolutionRules.BarFill(new[] { 150, 50, 0, 0, 0 });
            Assert.AreEqual(75f, over[0], 0.001f);
            Assert.AreEqual(25f, over[1], 0.001f);
            Assert.AreEqual(0f, EvolutionRules.BarFill(new int[5])[0]);
        }
    
        [Test]
        public void 新空間_前三間免費_第四間起收費()
        {
            Assert.IsTrue(PetRosterRules.HasFreeRoomSlot(0));
            Assert.IsTrue(PetRosterRules.HasFreeRoomSlot(2));
            Assert.IsFalse(PetRosterRules.HasFreeRoomSlot(3));
            Assert.IsFalse(PetRosterRules.HasFreeRoomSlot(4));
            Assert.AreEqual(3, PetRosterRules.FreeRoomSlotsRemaining(0));
            Assert.AreEqual(1, PetRosterRules.FreeRoomSlotsRemaining(2));
            Assert.AreEqual(0, PetRosterRules.FreeRoomSlotsRemaining(3));
            Assert.AreEqual(0, PetRosterRules.RoomCreationCost(2));
            Assert.AreEqual(1000, PetRosterRules.RoomCreationCost(3));
        }
    
        [Test]
        public void 收掉地_第1塊不能收()
        {
            Assert.IsFalse(PetRosterRules.CanRemoveLand("l1"));
            Assert.IsFalse(PetRosterRules.CanRemoveLand(""));
            Assert.IsTrue(PetRosterRules.CanRemoveLand("l2"));
        }

        [Test]
        public void 多一塊地_狗和魚的商店都看得到()
        {
            Assert.IsTrue(PetBreeds.KindMatches(PetBreeds.Any, PetBreeds.Dog));
            Assert.IsTrue(PetBreeds.KindMatches(PetBreeds.Any, PetBreeds.Fish));
            Assert.IsFalse(PetBreeds.KindMatches(PetBreeds.Fish, PetBreeds.Dog));
        }
    }
}
