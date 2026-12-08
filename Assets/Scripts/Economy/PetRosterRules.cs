using System;
using System.Collections.Generic;

namespace BlockPet.Feed
{
    /// <summary>營地裡的一隻寵物（Rooms/{營地}/pets/{petId}）：規則只需要這幾個欄位。</summary>
    public class RosterPet
    {
        public string id;
        public int breed;
        /// <summary>站在哪塊地；空字串＝在圖鑑休息。</summary>
        public string land = "";
        public bool egg;
    }

    /// <summary>營地的一塊地（Rooms/{營地}/lands/{landId}）。</summary>
    public class RosterLand
    {
        public string id;
        public int order;
        /// <summary>站在這塊地的 petId；空字串＝空地。</summary>
        public string pet = "";
    }

    /// <summary>叫寵物出來的結果：每隻寵物要去哪塊地（"" 去休息），每塊地上是誰。</summary>
    public class CallOutPlan
    {
        public readonly Dictionary<string, string> petLand = new Dictionary<string, string>();
        public readonly Dictionary<string, string> landPet = new Dictionary<string, string>();
        /// <summary>被換下來的那隻（沒有是 null）。</summary>
        public string swappedOut;
        /// <summary>被換下來的那隻去哪（"" 去休息）。</summary>
        public string swappedTo = "";
    }

    /// <summary>
    /// 多隻寵物、多塊地（設計文件 5.18 ⓪，2026-12-07 使用者決定）：
    /// - 營地預設 1 塊地，最多 5 塊（含預設，暫定）；每塊地站一隻，或空著。
    /// - 只有第 1 塊地的寵物是主角（要餵、愛心、進化、寄明信片都只算牠）；其他地上的是陪伴，休息中的在圖鑑。
    /// - 魚最多 10 隻（休息中的也算）。
    /// - 主角在寄明信片途中、或還是蛋時，不能被換下。
    /// 計畫：docs/superpowers/plans/2026-12-07-multi-pet-lands.md。
    /// </summary>
    public static class PetRosterRules
    {
        public const int MaxLands = 5;
        public const int FishCap = 10;
        public const int FreeRoomCount = 3;
        public const int ExtraRoomPrice = 1000;
        /// <summary>第 1 塊地（主角站的地）。</summary>
        public const string MainLand = "l1";
        /// <summary>舊營地搬過來的第一隻寵物；沒有 pet 欄位的舊照片都算牠的。</summary>
        public const string LegacyPetId = "p1";

        public static bool HasFreeRoomSlot(int ownedRoomCount) =>
            ownedRoomCount >= 0 && ownedRoomCount < FreeRoomCount;

        public static int FreeRoomSlotsRemaining(int ownedRoomCount) =>
            Math.Max(0, FreeRoomCount - ownedRoomCount);

        public static int RoomCreationCost(int ownedRoomCount) =>
            HasFreeRoomSlot(ownedRoomCount) ? 0 : ExtraRoomPrice;

        public static string LandId(int order) => "l" + order;

        public static bool CanAddLand(int landCount) => landCount < MaxLands;

        /// <summary>收掉地（2026-12-07）：第 1 塊地不能收。</summary>
        public static bool CanRemoveLand(string landId) => !string.IsNullOrEmpty(landId) && landId != MainLand;

        public static int FishCount(IEnumerable<RosterPet> pets)
        {
            int n = 0;
            if (pets != null) foreach (var p in pets) if (p != null && !p.egg && PetBreeds.Kind(p.breed) == PetBreeds.Fish) n++;
            return n;
        }

        /// <summary>再孵一隻這個品種可以嗎（魚滿 10 隻就不行；蛋還沒孵不算）。</summary>
        public static bool CanAddBreed(IEnumerable<RosterPet> pets, int breed) =>
            PetBreeds.Kind(breed) != PetBreeds.Fish || FishCount(pets) < FishCap;

        /// <summary>
        /// 這張照片是不是這隻寵物的：有記 pet 就看 pet；沒記的是舊照片，只算舊營地的第一隻（從 legacyStart 那一張開始）。
        /// </summary>
        public static bool PhotoBelongs(string photoPet, int index, string petId, int legacyStart)
        {
            if (string.IsNullOrEmpty(petId)) return false;
            if (!string.IsNullOrEmpty(photoPet)) return photoPet == petId;
            return petId == LegacyPetId && index >= Math.Max(0, legacyStart);
        }

        /// <summary>新的寵物 id：p{最大的數字 + 1}。</summary>
        public static string NextPetId(IEnumerable<string> existing)
        {
            int max = 0;
            if (existing != null)
                foreach (var id in existing)
                    if (id != null && id.Length > 1 && id[0] == 'p' && int.TryParse(id.Substring(1), out int n)) max = Math.Max(max, n);
            return "p" + (max + 1);
        }

        /// <summary>依順序排好的地。</summary>
        public static List<RosterLand> Ordered(IEnumerable<RosterLand> lands)
        {
            var list = new List<RosterLand>();
            if (lands != null) foreach (var l in lands) if (l != null) list.Add(l);
            list.Sort((a, b) => a.order.CompareTo(b.order));
            return list;
        }

        /// <summary>第一塊空地（照順序；第 1 塊地不算，主角一定在）；沒有是 null。</summary>
        public static string FirstEmptyLand(IEnumerable<RosterLand> lands)
        {
            foreach (var l in Ordered(lands))
                if (l.id != MainLand && string.IsNullOrEmpty(l.pet)) return l.id;
            return null;
        }

        /// <summary>地是第幾塊（1 起算）；找不到回 0。</summary>
        public static int LandNumber(IEnumerable<RosterLand> lands, string landId)
        {
            var list = Ordered(lands);
            for (int i = 0; i < list.Count; i++) if (list[i].id == landId) return i + 1;
            return 0;
        }

        /// <summary>
        /// 主角能不能被換下來：寄明信片途中不行、還是蛋不行（設計 5.18 ⓪「寄明信片途中主角不能被換下」）。
        /// </summary>
        public static bool CanReplaceMain(bool mainOnTrip, bool mainIsEgg) => !mainOnTrip && !mainIsEgg;

        /// <summary>
        /// 把 petId 叫到 targetLand：原本在那塊地的寵物，換到叫出來那隻原本的地（牠原本在休息就去休息）。
        /// fromLand＝叫出來那隻現在在哪（"" 休息中）。同一塊地不動。
        /// </summary>
        public static CallOutPlan PlanCallOut(IEnumerable<RosterLand> lands, string petId, string fromLand, string targetLand)
        {
            var plan = new CallOutPlan();
            fromLand = fromLand ?? "";
            if (string.IsNullOrEmpty(petId) || string.IsNullOrEmpty(targetLand) || fromLand == targetLand) return plan;
            string occupant = "";
            foreach (var l in lands ?? Array.Empty<RosterLand>()) if (l != null && l.id == targetLand) occupant = l.pet ?? "";
            plan.petLand[petId] = targetLand;
            plan.landPet[targetLand] = petId;
            if (!string.IsNullOrEmpty(occupant) && occupant != petId)
            {
                plan.swappedOut = occupant;
                plan.swappedTo = fromLand;
                plan.petLand[occupant] = fromLand;
                if (fromLand != "") plan.landPet[fromLand] = occupant;
            }
            else if (fromLand != "") plan.landPet[fromLand] = "";
            return plan;
        }

        /// <summary>
        /// 孵蛋時主角去哪（蛋一定放第 1 塊地當主角，才能餵第一張照片）：
        /// 只有一塊地 → 去休息（不另外問）；有空地 → 搬到第一塊空地；地都滿了 → 要問（回 null）。
        /// </summary>
        public static string HatchMainGoesTo(IEnumerable<RosterLand> lands)
        {
            var list = Ordered(lands);
            if (list.Count <= 1) return "";
            return FirstEmptyLand(list);
        }

        /// <summary>左右切換：往 dir（-1 左、+1 右）切到第幾塊（0 起算）；到底了回 -1。</summary>
        public static int Step(int index, int count, int dir)
        {
            int next = index + Math.Sign(dir);
            return next >= 0 && next < count && next != index ? next : -1;
        }

        /// <summary>滑動切換：水平距離超過 threshold、而且比垂直多才算；往左滑＝看右邊（下一塊）。回傳 -1／0／+1。</summary>
        public static int SwipeDir(float dx, float dy, float threshold)
        {
            if (Math.Abs(dx) < threshold || Math.Abs(dx) < Math.Abs(dy) * 1.5f) return 0;
            return dx < 0 ? 1 : -1;
        }

        /// <summary>系統訊息「小美把小橘叫出來了」。</summary>
        public static string CallOutMessage(string who, string pet) =>
            $"{(string.IsNullOrWhiteSpace(who) ? "有人" : who.Trim())}把{(string.IsNullOrWhiteSpace(pet) ? "寵物" : pet.Trim())}叫出來了";
    }
}
