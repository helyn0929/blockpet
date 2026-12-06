using UnityEngine;

namespace BlockPet.UI.Home
{
    /// <summary>
    /// 送寵物出發（設計文件 5.18 ②，2026-12-04）在首頁的時機：
    /// - 有進行中的請求、我不是發起人、還沒蓋章 → 跳出寵物的信（每個請求每次開 App 跳一次；關掉後從空間資訊的冒險卡再打開）。
    /// - 有新的出發紀錄、這支手機還沒看過 → 播送別（每個成員都補看一次，同進化）。
    /// - 請求不見了、也沒有新的出發紀錄 → 有人按「再陪我一陣子」或發起人收回：短暫提示（文字取聊天室最新那則系統訊息）。
    /// 只在首頁、沒有其他畫面（進化、開蛋、佈置）時才出現。空間資訊的冒險卡用 <see cref="OpenFromRoomInfo"/>。
    /// </summary>
    public class DepartureFlow : MonoBehaviour
    {
        const string PrefsSeen = "BlockPet.Departure.Seen.";

        static DepartureFlow _instance;
        PageManager _pages;
        CameraUIManager _camera;
        string _promptedKey;          // 這次開 App 已經跳過信的請求
        string _lastReqKey, _lastReqRoom;
        float _goneAt = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            if (_instance != null) return;
            var go = new GameObject("DepartureFlow (runtime)");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<DepartureFlow>();
        }

        /// <summary>空間資訊的「送 ○○ 去冒險」：依狀態打開送行卡、信、挑蛋或蛋籃空的。</summary>
        public static void OpenFromRoomInfo()
        {
            var fb = FirebaseManager.Instance;
            if (fb == null) return;
            FindObjectOfType<PageManager>(true)?.ShowHomePage();
            var req = fb.CurrentDeparture;
            string me = fb.GetUserId();
            if (req != null)
            {
                if (req.by != me && !req.votes.ContainsKey(me)) DepartureScreen.ShowVote();
                else DepartureScreen.ShowWaiting();
                return;
            }
            if (fb.BasketCount <= 0) DepartureScreen.ShowEmpty();
            else DepartureScreen.ShowPick();
        }

        void Update()
        {
            var fb = FirebaseManager.Instance;
            if (fb == null || string.IsNullOrEmpty(fb.RoomId)) return;
            TrackGone(fb);
            if (!OnHome() || DepartureScreen.IsOpen || EvolutionFlow.Playing || HatchScreen.IsOpen) return;

            // 送別：每個成員都補看一次
            var rec = fb.LatestDeparture;
            if (rec != null && !string.IsNullOrEmpty(rec.id) && PlayerPrefs.GetString(PrefsSeen + fb.RoomId, "") != rec.id)
            {
                PlayerPrefs.SetString(PrefsSeen + fb.RoomId, rec.id);
                PlayerPrefs.Save();
                _goneAt = -1f; // 是出發了，不是取消
                DepartureScreen.ShowFarewell(rec);
                return;
            }

            // 取消提示：等系統訊息同步（最多 6 秒）；找不到取消的系統訊息就不提示（可能是出發了，送別紀錄晚一點才到）
            if (_goneAt >= 0f && Time.unscaledTime - _goneAt > 1.5f)
            {
                string text = LatestCancelText(fb);
                if (text != null || Time.unscaledTime - _goneAt > 6f) _goneAt = -1f;
                if (text != null) { DepartureScreen.ShowRejected(text); return; }
            }

            // 寵物的信：還沒蓋章的人
            var req = fb.CurrentDeparture;
            string me = fb.GetUserId();
            if (req != null && req.by != me && !req.votes.ContainsKey(me))
            {
                string key = fb.RoomId + "@" + req.at;
                if (_promptedKey != key)
                {
                    _promptedKey = key;
                    DepartureScreen.ShowVote();
                }
            }
        }

        /// <summary>請求消失時記下來；如果之後沒有新的出發紀錄，就是被取消了。</summary>
        void TrackGone(FirebaseManager fb)
        {
            var req = fb.CurrentDeparture;
            string room = fb.RoomId;
            if (req != null)
            {
                _lastReqKey = room + "@" + req.at;
                _lastReqRoom = room;
                _goneAt = -1f;
                return;
            }
            if (_lastReqKey == null) return;
            if (_lastReqRoom != room) { _lastReqKey = null; return; } // 換營地不算
            var rec = fb.LatestDeparture;
            bool departed = rec != null && PlayerPrefs.GetString(PrefsSeen + room, "") != rec.id;
            _lastReqKey = null;
            if (!departed) _goneAt = Time.unscaledTime; // 等一下系統訊息同步下來再顯示
        }

        /// <summary>取消的提示文字：聊天室最新那則「不出發了／收回」的系統訊息。</summary>
        string LatestCancelText(FirebaseManager fb)
        {
            var list = fb.ChatEntries;
            for (int i = list.Count - 1; i >= 0 && i >= list.Count - 10; i--)
            {
                var m = list[i].msg;
                if (m == null || !m.IsSystem || string.IsNullOrEmpty(m.message)) continue;
                if (m.message.Contains("出發去冒險")) return null; // 最新的是出發了
                if (m.message.Contains("不出發了") || m.message.Contains("收回了出發信")) return m.message;
            }
            return null;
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
}

namespace BlockPet.UI.Home
{
    /// <summary>UI 小東西上下輕晃（冒險卡上的寵物，設計稿 gBob：2.2 秒、6px）。</summary>
    public class UIBob : MonoBehaviour
    {
        public float period = 2.2f, amount = 5f;
        Vector2 _base;
        bool _init;

        void LateUpdate()
        {
            var rt = (RectTransform)transform;
            if (!_init) { _base = rt.anchoredPosition; _init = true; }
            rt.anchoredPosition = _base + new Vector2(0f, Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / period) * amount);
        }
    }
}
