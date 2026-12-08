using BlockPet.Feed;
using BlockPet.UI.Home;
using UnityEditor;
using UnityEngine;

namespace BlockPet.EditorTools.Pets
{
    /// <summary>
    /// 蛋和多寵物測試（Play 中、已進營地時用；2026-12-07）。會真的寫進營地資料，營地其他成員也看得到。
    /// </summary>
    public static class EggDebugMenu
    {
        [MenuItem("BlockPet/Debug/蛋/整理：每種樣子只留一隻（先看，不刪）", false, 100)]
        static void CleanupPreview()
        {
            if (!Check()) return;
            FirebaseManager.Instance.DebugCleanupPets(false, msg => Debug.Log("[EggDebug] 整理預覽\n" + msg));
        }

        [MenuItem("BlockPet/Debug/蛋/整理：每種樣子只留一隻（刪除）", false, 101)]
        static void CleanupApply()
        {
            if (!Check()) return;
            if (!EditorUtility.DisplayDialog("整理寵物和圖鑑",
                    "黑白、茶色牧羊犬和小丑魚每種只留一隻，隕石牧羊犬全部刪掉；其他寵物和牠們的圖鑑紀錄會從營地刪掉，不能復原。\n建議先按「先看，不刪」確認 Console 的清單。",
                    "刪除", "取消")) return;
            FirebaseManager.Instance.DebugCleanupPets(true, msg => Debug.Log("[EggDebug] 整理\n" + msg));
        }

        [MenuItem("BlockPet/Debug/蛋/蛋籃 +1 小狗蛋（不扣金幣）")]
        static void AddDogEgg() => AddEgg("egg_forest");

        [MenuItem("BlockPet/Debug/蛋/蛋籃 +1 星空蛋（不扣金幣）")]
        static void AddStarEgg() => AddEgg("egg_star");

        [MenuItem("BlockPet/Debug/蛋/孵蛋籃第一顆蛋")]
        static void HatchFirst()
        {
            if (!Check()) return;
            var fb = FirebaseManager.Instance;
            if (fb.BasketCount == 0) { Debug.LogWarning("[EggDebug] 蛋籃是空的，先用「蛋籃 +1」"); return; }
            BasketHatch.Hatch(fb.Basket[0], ok => Debug.Log("[EggDebug] 孵蛋籃的蛋：" + (ok ? "蛋放到第 1 塊地了" : "沒有成功（看上面的提示）")));
        }

        [MenuItem("BlockPet/Debug/蛋/現在的蛋直接敲開（不用餵照片）")]
        static void CrackNow()
        {
            if (!Check()) return;
            var fb = FirebaseManager.Instance;
            if (!fb.IsEgg) { Debug.LogWarning("[EggDebug] 主角不是蛋"); return; }
            fb.HatchEgg(PetBreeds.Roll(new System.Random()), (ok, breed) =>
            {
                if (!ok) { Debug.LogWarning("[EggDebug] 開蛋失敗"); return; }
                Debug.Log("[EggDebug] 孵出來了：" + PetBreeds.Name(breed));
                HatchScreen.Show(breed);
            });
        }

        [MenuItem("BlockPet/Debug/蛋/多蓋一塊地（不扣金幣）")]
        static void AddLand()
        {
            if (!Check()) return;
            FirebaseManager.Instance.AddLand((ok, n) => Debug.Log(ok ? $"[EggDebug] 多了第 {n} 塊地" : "[EggDebug] 沒有蓋成（最多 5 塊）"));
        }

        [MenuItem("BlockPet/Debug/蛋/拿掉最後一塊地（上面的寵物去休息）")]
        static void RemoveLand()
        {
            if (!Check()) return;
            FirebaseManager.Instance.DebugRemoveLastLand(msg => Debug.Log("[EggDebug] " + msg));
        }

        [MenuItem("BlockPet/Debug/蛋/印出寵物和地")]
        static void Print()
        {
            if (!Check()) return;
            Debug.Log("[EggDebug] " + FirebaseManager.Instance.DebugRosterSummary());
        }

        [MenuItem("BlockPet/Debug/蛋/重置第一個空間的免費蛋")]
        static void ResetFree()
        {
            if (!Check()) return;
            FirebaseManager.Instance.DebugClearFreeEggUsed();
            Debug.Log("[EggDebug] 已拿掉記號（帳號還有空間的話，照樣當作用過）");
        }

        static void AddEgg(string eggType)
        {
            if (!Check()) return;
            FirebaseManager.Instance.AddEggsToBasket(eggType, 1);
            Debug.Log("[EggDebug] 蛋籃 +1 " + FirebaseManager.EggName(eggType));
        }

        static bool Check()
        {
            if (Application.isPlaying && FirebaseManager.Instance != null && !string.IsNullOrEmpty(FirebaseManager.Instance.RoomId)) return true;
            Debug.LogWarning("[EggDebug] 要在 Play 中、進了營地才能用");
            return false;
        }
    }
}
