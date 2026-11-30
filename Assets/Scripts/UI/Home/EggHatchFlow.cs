using BlockPet.Feed;
using UnityEngine;

namespace BlockPet.UI.Home
{
    /// <summary>
    /// 新空間開蛋（2026-11-15）：開房間的人在蛋的狀態下餵完照片（照片照常算進進化條）→ 抽品種（各 1/3）→
    /// FirebaseManager.HatchEgg（transaction，已經孵化就沿用）→ 開蛋畫面。其他家人不播，直接看到寵物。
    /// </summary>
    public static class EggHatchFlow
    {
        static bool _hatching;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            FeedSettlement.OnSettled -= OnSettled;
            FeedSettlement.OnSettled += OnSettled;
        }

        static void OnSettled(FeedResult r)
        {
            var fb = FirebaseManager.Instance;
            if (_hatching || r.dead || fb == null || !fb.IsEgg || !fb.IsRoomOwner) return;
            _hatching = true;
            string room = fb.RoomId;
            int rolled = PetBreeds.Roll(new System.Random());
            fb.HatchEgg(rolled, (ok, breed) =>
            {
                _hatching = false;
                // 結果回來時已經換到別的營地：不播開蛋畫面、不說話（2026-11-30 修）；回到那個營地會直接看到寵物
                if (FirebaseManager.Instance == null || FirebaseManager.Instance.RoomId != room) return;
                if (!ok)
                {
                    Debug.LogWarning("[EggHatch] 開蛋失敗，下次餵照片再試");
                    Object.FindObjectOfType<BlockPet.Hand.HandController>()?.SayLine("開蛋失敗，再餵一張試試");
                    return;
                }
                Debug.Log($"[EggHatch] 孵出來了：{PetBreeds.Name(breed)}");
                HatchScreen.Show(breed);
            });
        }
    }
}
