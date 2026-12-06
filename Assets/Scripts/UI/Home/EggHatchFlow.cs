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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void InitPendingRunner()
        {
            var go = new GameObject("PendingHatch (runtime)");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<PendingHatchRunner>();
        }

        /// <summary>
        /// 敲蛋敲到一半關掉 App（2026-12-06）：蛋其實已經孵化了，回到首頁再出現開蛋畫面，從 0 下開始敲。
        /// 待開記錄在 <see cref="HatchScreen"/>（按「好」才刪）。
        /// </summary>
        class PendingHatchRunner : MonoBehaviour
        {
            PageManager _pages;
            CameraUIManager _camera;
            float _next;

            void Update()
            {
                if (Time.unscaledTime < _next) return;
                _next = Time.unscaledTime + 0.5f;
                var fb = FirebaseManager.Instance;
                if (fb == null || string.IsNullOrEmpty(fb.RoomId) || HatchScreen.IsOpen) return;
                if (!HatchScreen.TryGetPending(fb.RoomId, out int breed)) return;
                // 過期（又變回蛋、已經是別隻）就刪掉；寵物狀態還沒讀到先等
                if (EggRules.PendingHatchStale(fb.PetStateLoaded, fb.IsEgg, breed, fb.CurrentBreed)) { HatchScreen.ClearPending(fb.RoomId); return; }
                if (!EggRules.ShowPendingHatch(fb.PetStateLoaded, fb.IsEgg, breed, fb.CurrentBreed)) return;
                if (EvolutionFlow.Playing || DepartureScreen.IsOpen || !OnHome()) return;
                HatchScreen.Show(breed);
            }

            bool OnHome()
            {
                if (_pages == null) _pages = FindObjectOfType<PageManager>(true);
                if (_camera == null) _camera = FindObjectOfType<CameraUIManager>(true);
                return (_pages == null || _pages.IsHomePageActive)
                    && (_camera == null || _camera.CurrentMode == UIMode.Home)
                    && !BlockPet.UI.TopBar.DecorModeSettings.IsDecorating;
            }
        }

        static void OnSettled(FeedResult r)
        {
            var fb = FirebaseManager.Instance;
            // 新營地的蛋只有開房間的人能開；出發留下的蛋任何成員都能開（2026-12-04）
            if (_hatching || r.dead || fb == null || !fb.IsEgg || !(fb.IsRoomOwner || fb.IsDepartureEgg)) return;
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
