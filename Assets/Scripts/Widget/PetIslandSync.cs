using BlockPet.Feed;
using BlockPet.Home;
using UnityEngine;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace BlockPet.Widget
{
    /// <summary>
    /// 動態島（即時動態，設計文件 5.30）：設定頁「在動態島顯示寵物」開著時，把最後進的營地的寵物放上動態島和鎖定畫面。
    /// - 預設關，存在手機上（PlayerPrefs）。關掉馬上結束。
    /// - 打開 App、回到前景、換營地、餵食後開始或更新；一次只有一個（iOS 一次最多 8 小時，到了自己收掉，下次打開 App 再開）。
    /// - 台詞照 <see cref="IslandLines"/>：每次打開 App（回到前景）輪到下一句；餵食後只換心情、不換輪到的那句。
    /// - 寵物圖用小工具已經寫好的 App Group widget/art/ 那張（<see cref="WidgetSync.CurrentPetFile"/>），動態島那邊直接讀。
    /// 只在 iOS 實機有作用：Unity 叫 BlockPetIsland.mm，那邊發通知給主 App 的 Swift（PetIslandApp.swift）用 ActivityKit 做。
    /// </summary>
    public class PetIslandSync : MonoBehaviour
    {
        public const string PrefsEnabled = "BlockPet.Island.Enabled";
        const string PrefsRotation = "BlockPet.Island.Rotation";

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void _BlockPet_IslandUpdate(string room, string petName, string line, string petFile);
        [DllImport("__Internal")] static extern void _BlockPet_IslandEnd();
#endif

        static PetIslandSync _instance;
        bool _pending = true;
        string _last;

        public static bool Enabled => PlayerPrefs.GetInt(PrefsEnabled, 0) == 1;

        /// <summary>設定頁的開關。</summary>
        public static void SetEnabled(bool on)
        {
            PlayerPrefs.SetInt(PrefsEnabled, on ? 1 : 0);
            PlayerPrefs.Save();
            if (on) { if (_instance != null) { _instance._last = null; _instance._pending = true; } }
            else End();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (_instance != null) return;
            var go = new GameObject("PetIslandSync (auto)");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<PetIslandSync>();
        }

        void Awake()
        {
            NextRotation(); // 打開 App
            FeedSettlement.OnSettled += OnSettled;
            FirebaseManager.OnRoomChanged += Refresh;
            SaveManager.OnRoomSwitched += Refresh;
        }

        void OnDestroy()
        {
            FeedSettlement.OnSettled -= OnSettled;
            FirebaseManager.OnRoomChanged -= Refresh;
            SaveManager.OnRoomSwitched -= Refresh;
            if (_instance == this) _instance = null;
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) return;
            NextRotation(); // 回到前景：輪到下一句
            Refresh();
        }

        void OnSettled(FeedResult r) => Refresh();

        void Refresh() { _last = null; _pending = true; }

        void Update()
        {
            if (!_pending || !Enabled) return;
            var fb = FirebaseManager.Instance;
            if (fb == null || string.IsNullOrEmpty(fb.RoomId) || !fb.PetStateLoaded) return; // 還沒進營地：等一下
            _pending = false;

            string room = fb.RoomId;
            string name = fb.CurrentPetName ?? (string.IsNullOrWhiteSpace(fb.CurrentRoomName) ? "寵物" : fb.CurrentRoomName.Trim());
            var health = FindObjectOfType<PetHealthManager>();
            float hearts = health != null ? health.Hearts : fb.GetRoomHeartsNow();
            if (hearts < 0f) hearts = PetHearts.Max;
            var mood = IslandLines.MoodFor(hearts, PhotoCooldown.RemainingSeconds, PhotoCooldown.DurationSeconds);
            string line = IslandLines.Pick(mood, PetBreeds.AnchorKey(fb.CurrentBreed), PlayerPrefs.GetInt(PrefsRotation, 0));
            string pet = WidgetSync.CurrentPetFile(fb);

            string key = room + "|" + name + "|" + line + "|" + pet;
            if (key == _last) return;
            _last = key;
            Debug.Log($"[PetIsland] 更新：{room} {name}「{line}」（{mood}）{pet}");
#if UNITY_IOS && !UNITY_EDITOR
            _BlockPet_IslandUpdate(room, name, line, pet);
#endif
        }

        static void End()
        {
            Debug.Log("[PetIsland] 關掉");
#if UNITY_IOS && !UNITY_EDITOR
            _BlockPet_IslandEnd();
#endif
        }

        static void NextRotation()
        {
            PlayerPrefs.SetInt(PrefsRotation, (PlayerPrefs.GetInt(PrefsRotation, 0) + 1) & 0x3FFFFFFF);
            PlayerPrefs.Save();
        }
    }
}
