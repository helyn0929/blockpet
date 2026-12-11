using System.Collections;
using System.Collections.Generic;
using BlockPet.Home;
using UnityEngine;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace BlockPet.Widget
{
    /// <summary>
    /// 點了打開 App 去哪裡（設計文件 5.30 ⑥）：小工具、動態島、鎖定畫面、通知用 picpals:// 網址打開 App。
    /// - 冷啟動讀 Application.absoluteURL，開著時接 Application.deepLinkActivated。網址照 <see cref="DeepLinkRules"/> 解析、分流。
    /// - 還沒登入：網址先留著，等登入、開 App 的分流（新手導覽、回上次的營地）做完再去。
    /// - camera：進那個營地 → 相機；相機權限關掉 → 營地首頁＋提示；營地不在了 → 營地轉盤。
    ///   【暫用】冷卻中相機打不開：留在營地首頁，提示還要等多久（規格沒寫）。
    /// - photo：進那個營地 → 那張照片的拍立得；invite：營地轉盤 → 照「輸入邀請碼」查（營地預覽）。
    /// - 不是 picpals:// 的網址（Google 登入的回呼）不管，Google 登入照舊由 BlockPetGoogleSignIn.mm 處理。
    /// </summary>
    public class DeepLinkRouter : MonoBehaviour
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int _BlockPet_CameraAuthStatus();
#endif
        const float HomeWaitSeconds = 8f;

        static DeepLinkRouter _instance;
        DeepLink? _pending;
        bool _running;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (_instance != null) return;
            var go = new GameObject("DeepLinkRouter (auto)");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<DeepLinkRouter>();
        }

        void Awake()
        {
            Application.deepLinkActivated += OnLink;
            if (!string.IsNullOrEmpty(Application.absoluteURL)) OnLink(Application.absoluteURL); // 冷啟動
        }

        void OnDestroy()
        {
            Application.deepLinkActivated -= OnLink;
            if (_instance == this) _instance = null;
        }

        void OnLink(string url)
        {
            var link = DeepLinkRules.Parse(url);
            if (link.kind == LinkKind.None) return;
            Debug.Log($"[DeepLink] 收到 {url} → {link.kind} room={link.room} id={link.photoId} code={link.code}");
            _pending = link; // 新的網址取代還沒處理的舊網址
        }

        void Update()
        {
            if (_pending == null || _running || !Ready()) return;
            var link = _pending.Value;
            _pending = null;
            StartCoroutine(Handle(link));
        }

        /// <summary>登入了、開 App 的分流也做完了（已經進營地，或停在選空間轉盤）。</summary>
        static bool Ready()
        {
            var fb = FirebaseManager.Instance;
            if (fb == null || string.IsNullOrEmpty(fb.GetUserId())) return false;
            if (BlockPet.UI.Onboarding.OnboardingFlow.Instance != null && BlockPet.UI.Onboarding.OnboardingFlow.Instance.isActiveAndEnabled && !LoginUIHandler.GameplayHudReleased) return false;
            var pages = FindObjectOfType<PageManager>(true);
            return LoginUIHandler.GameplayHudReleased || (pages != null && pages.IsRoomPageActive);
        }

        IEnumerator Handle(DeepLink link)
        {
            _running = true;
            var fb = FirebaseManager.Instance;
            var pages = FindObjectOfType<PageManager>(true);

            bool exists = false;
            if (link.kind != LinkKind.Invite && !string.IsNullOrWhiteSpace(link.room))
            {
                bool? member = null;
                fb.CheckMyRoom(link.room, ok => member = ok);
                float until = Time.realtimeSinceStartup + 5f;
                while (member == null && Time.realtimeSinceStartup < until) yield return null;
                exists = member == true;
            }

            var action = DeepLinkRules.Route(link, signedIn: true, roomExists: exists, cameraDenied: CameraDenied());
            Debug.Log($"[DeepLink] {link.kind} → {action}");
            switch (action)
            {
                case LinkAction.RoomRing:
                    pages?.ShowRoomPage();
                    break;
                case LinkAction.OpenInvite:
                    BlockPet.UI.Room.RoomRingController.PendingInviteCode = link.code;
                    pages?.ShowRoomPage();
                    break;
                case LinkAction.OpenCamera:
                case LinkAction.HomeWithCameraHint:
                case LinkAction.OpenPhoto:
                case LinkAction.Home:
                    yield return EnterRoom(link.room, pages);
                    if (action == LinkAction.OpenCamera) OpenCamera();
                    else if (action == LinkAction.HomeWithCameraHint)
                        BlockPet.UI.Common.PetDialog.Toast("相機權限關掉了，到「設定」把 PicPals 的相機打開就能拍照");
                    else if (action == LinkAction.OpenPhoto) yield return OpenPhoto(link.photoId);
                    break;
            }
            _running = false;
        }

        /// <summary>進那個營地的首頁（已經在那裡就只回首頁），等寵物資料讀好。</summary>
        static IEnumerator EnterRoom(string room, PageManager pages)
        {
            var fb = FirebaseManager.Instance;
            if (fb.RoomId != room || !LoginUIHandler.GameplayHudReleased)
            {
                fb.SetRoomId(room);
                fb.JoinRoom(room, (ok, err) => { if (!ok) Debug.LogWarning("[DeepLink] JoinRoom failed: " + err); });
                FindObjectOfType<LoginUIHandler>(true)?.EnterMainGame();
            }
            pages?.ShowHomePage();
            float until = Time.realtimeSinceStartup + HomeWaitSeconds;
            while (Time.realtimeSinceStartup < until && !(fb.RoomId == room && fb.PetStateLoaded && pages != null && pages.IsHomePageActive))
                yield return null;
            yield return new WaitForSecondsRealtime(0.4f); // 首頁的按鈕、手牌排好
        }

        static void OpenCamera()
        {
            if (PhotoCooldown.IsActive)
            {
                BlockPet.UI.Common.PetDialog.Toast("剛餵過，還要等 " + PhotoCooldown.RemainingText + " 才能再拍");
                return;
            }
            var ui = FindObjectOfType<CameraUIManager>(true);
            if (ui != null) ui.OpenCameraFromHand();
        }

        static IEnumerator OpenPhoto(string fileName)
        {
            float until = Time.realtimeSinceStartup + HomeWaitSeconds;
            PhotoMeta meta = null;
            while (meta == null && Time.realtimeSinceStartup < until)
            {
                meta = SaveManager.Instance?.data?.photos?.Find(p => p != null && p.fileName == fileName);
                if (meta == null) yield return new WaitForSecondsRealtime(0.25f);
            }
            if (meta == null) { BlockPet.UI.Common.PetDialog.Toast("找不到這張照片"); yield break; }

            // 照相簿一樣新的在前面，可以左右滑看營地其他照片
            var list = new List<PhotoMeta>(SaveManager.Instance.data.photos.FindAll(p => p != null && !string.IsNullOrEmpty(p.fileName)));
            list.Sort((a, b) => PhotoTime(b).CompareTo(PhotoTime(a)));
            BlockPet.UI.Polaroid.PolaroidScreen.Open(list, Mathf.Max(0, list.IndexOf(meta)));
        }

        static System.DateTime PhotoTime(PhotoMeta p)
        {
            System.DateTime.TryParse(p.timestamp, out var t);
            return t;
        }

        /// <summary>相機權限被拒絕（或家長控制擋住）。還沒問過不算：打開相機時系統會問。</summary>
        static bool CameraDenied()
        {
#if UNITY_IOS && !UNITY_EDITOR
            int s = _BlockPet_CameraAuthStatus();
            return s == 1 || s == 2;
#else
            return false;
#endif
        }
    }
}
