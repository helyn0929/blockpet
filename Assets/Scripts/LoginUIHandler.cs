using UnityEngine;
using System.Collections;
using TMPro;

/// <summary>
/// Login screen: Google, Apple, and Guest (Anonymous) buttons.
/// On success, shows main game and fades out the login panel.
/// </summary>
public class LoginUIHandler : MonoBehaviour
{
    /// <summary>True after login flow has shown the economy / pet HUD. PageManager uses this so wallet stays hidden during login even on Home.</summary>
    public static bool GameplayHudReleased { get; private set; }

    [Header("UI References")]
    public CanvasGroup loginPanel;
    public GameObject mainGameUI;
    public GameObject mainRoomBackground;
    public TextMeshProUGUI statusText;
    public GameObject loadingIcon;
    [Tooltip("Assign the Guest/Anonymous button here to hide it automatically.")]
    public GameObject guestButton;

    [Header("Gameplay HUD (hidden until login succeeds)")]
    [Tooltip("Optional override. If empty, finds EconomyManager in the scene.")]
    [SerializeField] EconomyManager economyManager;
    [Tooltip("Optional override. If empty, finds PetCollectionManager in the scene.")]
    [SerializeField] PetCollectionManager petCollectionManager;

    [Header("Settings")]
    public float fadeDuration = 0.5f;

    void Awake()
    {
        // Reset before any Start() runs so PageManager.Start() sees false and doesn't skip to home.
        GameplayHudReleased = false;

        // Hide game UI immediately in Awake (not Start) so it never flashes on the first rendered frame
        // before Start() is called, even when the user is already signed in.
        if (mainGameUI != null)
            mainGameUI.SetActive(false);
        if (mainRoomBackground != null)
            mainRoomBackground.SetActive(false);

        // Ensure the login screen is always visible on startup regardless of saved scene state.
        ShowLoginScreen();
    }

    /// <summary>
    /// LoginPanel（這個元件和 AuthScreenController 都在底下）開關。新手導覽的登入頁不在這裡：
    /// 平常關著，登入後由 PageManager 的自動登入路線分流；只有「用 Email 開始」時打開（2026-12-10）。
    /// </summary>
    public void SetLoginPanelActive(bool on)
    {
        var panel = loginPanel != null ? loginPanel.gameObject : gameObject;
        if (panel.activeSelf != on) panel.SetActive(on);
    }

    /// <summary>打開登入頁：新版 AuthScreenController（設計稿「帳號登入／註冊」），沒有的話用舊的 UI Toolkit 登入頁。</summary>
    void ShowLoginScreen()
    {
        var auth = FindObjectOfType<BlockPet.UI.Auth.AuthScreenController>(true);
        if (auth != null && auth.enabled)
        {
            auth.gameObject.SetActive(true);
            return;
        }
        var loginController = FindObjectOfType<LoginScreenController>(true);
        if (loginController != null)
            loginController.gameObject.SetActive(true);
    }

    /// <summary>登入頁會自己處理暱稱並呼叫 StartGameFlow；兩種登入頁都沒有時才由這裡直接進遊戲。</summary>
    static bool HasLoginScreen =>
        FindObjectOfType<BlockPet.UI.Auth.AuthScreenController>(true) != null
        || FindObjectOfType<LoginScreenController>(true) != null;

    void Start()
    {
        if (loadingIcon != null)
            loadingIcon.SetActive(false);

        if (guestButton != null)
            guestButton.SetActive(false);

        ResolveHudManagers();
        SetGameplayHudVisible(false);

        // Keep loginPanel active so this MonoBehaviour's lifecycle runs,
        // but keep Canvas invisible — UIToolkit (LoginScreenController) owns the visuals.
        if (loginPanel != null)
        {
            loginPanel.gameObject.SetActive(true);
            loginPanel.alpha = 0f;
            loginPanel.blocksRaycasts = false;
            loginPanel.interactable = false;
        }
    }

    void ResolveHudManagers()
    {
        if (economyManager == null)
            economyManager = FindObjectOfType<EconomyManager>();
        if (petCollectionManager == null)
            petCollectionManager = FindObjectOfType<PetCollectionManager>();
    }

    void SetGameplayHudVisible(bool visible)
    {
        if (visible)
            GameplayHudReleased = true;

        if (economyManager != null)
            economyManager.gameObject.SetActive(visible);
        if (petCollectionManager != null)
            petCollectionManager.gameObject.SetActive(visible);
    }

    /// <summary>
    /// Called after the player has selected / joined a room. This is the point where gameplay UI is allowed to appear.
    /// </summary>
    public void EnterMainGame()
    {
        // Show main game + world background + economy / pet progress HUD
        if (mainGameUI != null)
            mainGameUI.SetActive(true);

        if (mainRoomBackground != null)
            mainRoomBackground.SetActive(true);

        ResolveHudManagers();
        SetGameplayHudVisible(true);
    }

    void OnEnable()
    {
        FirebaseManager.OnLoginSuccess += OnLoginSuccess;
        FirebaseManager.OnLogout += OnLoggedOut;
    }

    void OnDisable()
    {
        FirebaseManager.OnLoginSuccess -= OnLoginSuccess;
        FirebaseManager.OnLogout -= OnLoggedOut;
    }

    void OnDestroy()
    {
        FirebaseManager.OnLoginSuccess -= OnLoginSuccess;
        FirebaseManager.OnLogout -= OnLoggedOut;
    }

    public void OnClickGoogle()
    {
        if (statusText != null) statusText.text = "Connecting...";
        if (loadingIcon != null) loadingIcon.SetActive(true);
        if (FirebaseManager.Instance != null)
            FirebaseManager.Instance.SignInWithGoogle();
        else
        {
            if (loadingIcon != null) loadingIcon.SetActive(false);
            Debug.LogWarning("[LoginUIHandler] FirebaseManager.Instance is null.");
        }
    }

    public void OnClickApple()
    {
        if (statusText != null) statusText.text = "Connecting...";
        if (loadingIcon != null) loadingIcon.SetActive(true);
        if (FirebaseManager.Instance != null)
            FirebaseManager.Instance.SignInWithApple();
        else
        {
            if (loadingIcon != null) loadingIcon.SetActive(false);
            Debug.LogWarning("[LoginUIHandler] FirebaseManager.Instance is null.");
        }
    }

    public void OnClickGuest()
    {
        if (statusText != null) statusText.text = "Connecting...";
        if (loadingIcon != null) loadingIcon.SetActive(true);
        if (FirebaseManager.Instance != null)
            FirebaseManager.Instance.SignInAnonymously();
        else
        {
            if (loadingIcon != null) loadingIcon.SetActive(false);
            Debug.LogWarning("[LoginUIHandler] FirebaseManager.Instance is null.");
        }
    }

    public void Logout()
    {
        AvatarManager.Instance?.ClearAvatar();
        FirebaseManager.Instance?.SignOut();
        OnLoggedOut();
    }

    void OnLoggedOut()
    {
        GameplayHudReleased = false;
        if (mainGameUI != null) mainGameUI.SetActive(false);
        if (mainRoomBackground != null) mainRoomBackground.SetActive(false);
        ResolveHudManagers();
        SetGameplayHudVisible(false);

        // Hide page manager pages
        var pageManager = FindObjectOfType<PageManager>(true);
        if (pageManager != null) pageManager.HideAllPages();

        // 2026-12-10 使用者決定：登出後開「帳號登入／註冊」（沒有訪客登入）。
        // 導覽收掉自己的畫面再打開登入頁（登入頁在 LoginPanel 底下，這裡不能再把 LoginPanel 關掉）。
        var onboarding = BlockPet.UI.Onboarding.OnboardingFlow.Instance;
        if (onboarding != null)
        {
            onboarding.ShowLogin();
            return;
        }

        // loginPanel was deactivated after login — re-enable it so its child LoginUIDocument can show.
        if (loginPanel != null) loginPanel.gameObject.SetActive(true);

        // Re-enable the login screen.
        ShowLoginScreen();
    }

    // Invoked on Main Thread by FirebaseManager (thread-safe for UI updates)
    void OnLoginSuccess(bool success)
    {
        if (loadingIcon != null) loadingIcon.SetActive(false);
        if (!success) return;

        if (statusText != null) statusText.text = "Login Successful!";
        // 頭貼由 AvatarManager 自己在登入時讀（這裡在 LoginPanel 底下，自動登入時收不到事件）

        // The login screen handles the nickname step and calls StartGameFlow()
        // once the login UI is fully dismissed. Only bypass if there is no login screen.
        if (!HasLoginScreen)
            StartCoroutine(FadeOutAndStartGame());
    }

    /// <summary>Called by <see cref="LoginScreenController"/> once all login UI steps are complete.</summary>
    public void StartGameFlow()
    {
        StartCoroutine(FadeOutAndStartGame());
    }

    IEnumerator FadeOutAndStartGame()
    {
        // Fade out login panel only if it has visible Canvas content.
        // When UIToolkit owns the visuals, alpha starts at 0 so we skip the fade.
        if (loginPanel != null && fadeDuration > 0f && loginPanel.alpha > 0.01f)
        {
            float startAlpha = loginPanel.alpha;
            float elapsed = 0f;
            while (elapsed < fadeDuration)
            {
                elapsed += Time.deltaTime;
                loginPanel.alpha = Mathf.Clamp01(startAlpha * (1f - elapsed / fadeDuration));
                yield return null;
            }
        }
        if (loginPanel != null)
            loginPanel.alpha = 0f;

        // Hide login panel.
        // IMPORTANT: if this LoginUIHandler is attached to the same GameObject as `loginPanel`,
        // deactivating it will stop coroutines and prevent post-login routing from completing.
        if (loginPanel != null)
        {
            loginPanel.blocksRaycasts = false;
            loginPanel.interactable = false;
            if (loginPanel.gameObject != null && loginPanel.gameObject != gameObject)
                loginPanel.gameObject.SetActive(false);
        }

        // Hide all pages before activating the container so no child page flashes for one frame.
        var pageManager = FindObjectOfType<PageManager>(true);
        if (pageManager != null)
            pageManager.HideAllPages();

        // Show the page system container so RoomPage (a child page) can render,
        // but keep gameplay visuals/HUD hidden until a room is selected.
        if (mainGameUI != null)
            mainGameUI.SetActive(true);
        if (mainRoomBackground != null)
            mainRoomBackground.SetActive(false);
        ResolveHudManagers();
        SetGameplayHudVisible(false);
        RouteAfterLogin(pageManager);
    }

    /// <summary>
    /// 開 App 自動登入時由 <see cref="PageManager"/> 呼叫：LoginPanel 在場景裡是關著的，自動登入不會打開它，
    /// 這個元件的協程不會跑，所以改由一直開著的 PageManager 來進上次的空間（同 AvatarManager 的做法）。
    /// </summary>
    public void ResumeLastRoomOnLaunch(PageManager pageManager)
    {
        if (GameplayHudReleased || pageManager == null) return;
        RouteAfterLogin(pageManager);
    }

    /// <summary>
    /// 登入後分流（2026-12-10 新手導覽）：新帳號、導覽做到一半 → 新手導覽；舊玩家、做完導覽 → 下面原本的路線。
    /// </summary>
    void RouteAfterLogin(PageManager pageManager)
    {
        if (mainGameUI != null && !mainGameUI.activeSelf)
        {
            // 登出後再登入走 PageManager 的路線，沒經過 FadeOutAndStartGame：頁面容器要打開
            if (pageManager != null) pageManager.HideAllPages();
            mainGameUI.SetActive(true);
        }
        var onboarding = BlockPet.UI.Onboarding.OnboardingFlow.Instance;
        if (onboarding != null)
        {
            onboarding.RouteAfterLogin(pageManager, () => RouteToRooms(pageManager));
            return;
        }
        RouteToRooms(pageManager);
    }

    /// <summary>上次待的空間還在 → 直接進去（不要每次都從選空間頁進，會錯過拍照時機）；沒有就留在選空間頁。</summary>
    void RouteToRooms(PageManager pageManager)
    {
        var fb = FirebaseManager.Instance;
        string lastRoom = fb != null ? fb.RoomId : "";
        Debug.Log($"[LoginUIHandler] Post-login: last room='{lastRoom}' uid='{fb?.GetUserId()}' saved='{PlayerPrefs.GetString("Blockpet.RoomId", "")}'");
        if (pageManager != null && !string.IsNullOrEmpty(lastRoom) && !string.IsNullOrEmpty(fb.GetUserId()))
        {
            pageManager.StartCoroutine(EnterLastRoomOrPick(pageManager, lastRoom));
            return;
        }

        ShowRoomPick(pageManager);
    }

    /// <summary>確認還是上次空間的成員就直接進首頁；空間不在了（或 3 秒沒回應又沒快取）就去選空間頁。</summary>
    IEnumerator EnterLastRoomOrPick(PageManager pageManager, string roomId)
    {
        var fb = FirebaseManager.Instance;
        bool? member = null;
        fb.CheckMyRoom(roomId, ok => member = ok);
        float until = Time.realtimeSinceStartup + 3f;
        while (member == null && Time.realtimeSinceStartup < until) yield return null;
        Debug.Log($"[LoginUIHandler] Post-login: member of {roomId}? {(member.HasValue ? member.Value.ToString() : "timeout")}, released={GameplayHudReleased}, current='{fb?.RoomId}'");

        // 沒網路又沒快取（3 秒沒回應）也直接進：寧可先進去拍照，不要卡在選空間頁
        if (member != false && fb != null && fb.RoomId == roomId && !GameplayHudReleased)
        {
            Debug.Log($"[LoginUIHandler] Post-login: entering last room {roomId}");
            fb.SetRoomId(roomId);
            EnterMainGame();
            pageManager.EndLaunchWait();
            pageManager.ShowHomePage();
            yield break;
        }
        if (!GameplayHudReleased) ShowRoomPick(pageManager);
    }

    void ShowRoomPick(PageManager pageManager)
    {
        if (pageManager != null)
        {
            pageManager.EndLaunchWait(); // 回不了上次的空間：現在才顯示選空間轉盤
            pageManager.ShowRoomPage();
            Debug.Log("[LoginUIHandler] Post-login: requested ShowRoomPage()");
            // If this component lives under LoginPanel, the panel may be deactivated right after fade-out.
            // Run the "re-assert room page" coroutine on PageManager which stays active.
            pageManager.StartCoroutine(ForceRoomPageNextFrame(pageManager));
        }
    }

    IEnumerator ForceRoomPageNextFrame(PageManager pageManager)
    {
        // Some scripts can still toggle pages on the same frame when MainGame is activated.
        // Re-assert RoomPage after a short delay to make the first screen deterministic.
        yield return null;
        yield return null;
        if (pageManager != null && !GameplayHudReleased)
        {
            Debug.Log("[LoginUIHandler] Post-login: re-asserting ShowRoomPage() (HUD not released yet)");
            pageManager.HideAllPages();
            pageManager.ShowRoomPage();
        }
    }
}
