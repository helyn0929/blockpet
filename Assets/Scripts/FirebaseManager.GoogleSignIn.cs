using System;
using System.Runtime.InteropServices;
using Firebase;
using Firebase.Auth;
using UnityEngine;

/// <summary>
/// 用 Google 登入（iOS，2026-12-10）：原生 Assets/Plugins/iOS/BlockPetGoogleSignIn.mm（Google 官方 GoogleSignIn-iOS SDK）拿到
/// ID token＋access token → GoogleAuthProvider 換成 Firebase 憑證 → Firebase 登入。
///
/// 同一個 Email 已經有帳號（Firebase 設定「同一個 Email 連到同一個帳號」）：
/// - Gmail：Google 是這個 Email 的正式提供者，Firebase 直接登入同一個帳號（uid 不變，寵物、空間都在）。
/// - 其他 Email（例如公司信箱的 Google 帳號）：Firebase 回 AccountExistsWithDifferentCredentials。這時先記住 Google 憑證，
///   叫玩家用原本的方式登入（<see cref="OnGoogleNeedsExistingLogin"/>），登入成功後如果是同一個 Email 就把 Google 綁上去
///   （<see cref="LinkPendingGoogle"/>），下次就能直接用 Google 登入。
/// Android 還是舊的 google-signin-unity 套件（GOOGLE_SIGN_IN，目前沒開），在 FirebaseManager.cs。
/// </summary>
public partial class FirebaseManager
{
    /// <summary>這個 Email 已經有 PicPals 帳號、要先用原本的方式登入才能綁 Google（主執行緒；參數是 Email，可能是空的）。</summary>
    public static Action<string> OnGoogleNeedsExistingLogin;

    /// <summary>玩家自己關掉 Google 登入頁（主執行緒）。之後還會收到 OnLoginSuccess(false)，畫面不用顯示錯誤。</summary>
    public static Action OnLoginCanceled;

    Credential _pendingGoogleCredential;
    string _pendingGoogleEmail;

    struct GoogleTokens
    {
        public int status; // 0 成功、1 取消、2 失敗
        public string idToken, accessToken, email, error;
    }

#if UNITY_IOS && !UNITY_EDITOR
    delegate void NativeGoogleCallback(int status, IntPtr idToken, IntPtr accessToken, IntPtr email, IntPtr error);

    [DllImport("__Internal")] static extern bool _BlockPet_GoogleSignInConfigured();
    [DllImport("__Internal")] static extern void _BlockPet_GoogleSignIn(NativeGoogleCallback callback);
    [DllImport("__Internal")] static extern void _BlockPet_GoogleSignOut();

    static Action<GoogleTokens> s_googleDone;

    [AOT.MonoPInvokeCallback(typeof(NativeGoogleCallback))]
    static void OnNativeGoogle(int status, IntPtr idToken, IntPtr accessToken, IntPtr email, IntPtr error)
    {
        // 字串在原生回呼結束後就釋放，先複製
        var t = new GoogleTokens
        {
            status = status,
            idToken = idToken == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(idToken),
            accessToken = accessToken == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(accessToken),
            email = email == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(email),
            error = error == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(error),
        };
        var done = s_googleDone;
        s_googleDone = null;
        done?.Invoke(t);
    }
#endif

    /// <summary>這個版本能不能用 Google 登入（iOS 實機：有 GoogleService-Info.plist 的 CLIENT_ID 才行）。</summary>
    static bool NativeGoogleAvailable
    {
        get
        {
#if UNITY_IOS && !UNITY_EDITOR
            return _BlockPet_GoogleSignInConfigured();
#else
            return false;
#endif
        }
    }

    /// <summary>跳出 Google 帳號選擇，拿 token。done 可能在任何執行緒。</summary>
    void RequestGoogleTokens(Action<GoogleTokens> done)
    {
#if UNITY_IOS && !UNITY_EDITOR
        s_googleDone = done; // 同時只會有一個（按鈕在處理中時不能再按）
        _BlockPet_GoogleSignIn(OnNativeGoogle);
#else
        done(new GoogleTokens { status = 2, error = "這個平台沒有原生 Google 登入" });
#endif
    }

    /// <summary>登出時一起登出 Google，下次才會再讓玩家選帳號。</summary>
    void SignOutGoogleNative()
    {
        _pendingGoogleCredential = null;
        _pendingGoogleEmail = null;
#if UNITY_IOS && !UNITY_EDITOR
        _BlockPet_GoogleSignOut();
#endif
    }

    void SignInWithGoogleNative()
    {
        if (auth == null) { EnqueueLogin(false); return; }
        RequestGoogleTokens(t =>
        {
            if (t.status != 0)
            {
                if (t.status == 1) { Debug.Log("[Google] 玩家取消登入"); lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() => OnLoginCanceled?.Invoke()); }
                else Debug.LogError("[Google] 登入失敗：" + t.error);
                EnqueueLogin(false);
                return;
            }
            Credential credential = GoogleAuthProvider.GetCredential(t.idToken, t.accessToken);
            auth.SignInAndRetrieveDataWithCredentialAsync(credential).ContinueWith(task =>
            {
                bool ok = task.IsCompleted && !task.IsFaulted && !task.IsCanceled;
                if (ok) { Debug.Log("[Google/Firebase] 登入成功"); EnqueueLogin(true); return; }

                if (IsAccountExists(task.Exception, out var updated))
                {
                    // 同一個 Email 已經有別的登入方式：記住 Google 憑證，等玩家用原本的方式登入後綁上去（Email 用 Google 帳號的）
                    _pendingGoogleCredential = updated != null && updated.IsValid() ? updated : credential;
                    _pendingGoogleEmail = t.email;
                    string email = _pendingGoogleEmail;
                    Debug.Log("[Google/Firebase] 這個 Email 已經有帳號，等玩家用原本的方式登入後綁 Google");
                    lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() =>
                    {
                        // 先讓登入畫面切到 Email 登入（同時解除「處理中」），再送一般的失敗通知給其他畫面（例如 LoginUIHandler 收起轉圈）；
                        // 登入畫面那時已經不在處理中，不會再顯示錯誤
                        OnGoogleNeedsExistingLogin?.Invoke(email);
                        OnLoginSuccess?.Invoke(false);
                    });
                    return;
                }
                Debug.LogError("[Google/Firebase] 登入失敗：" + task.Exception?.GetBaseException()?.Message);
                EnqueueLogin(false);
            });
        });
    }

    /// <summary>訪客綁 Google（保留同一個 uid）。callback 在主執行緒。</summary>
    void LinkWithGoogleNative(Action<bool, string> done)
    {
        if (auth == null) { done?.Invoke(false, "系統還沒準備好"); return; }
        RequestGoogleTokens(t =>
        {
            if (t.status != 0)
            {
                lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() => done?.Invoke(false, "Google 登入沒有完成"));
                return;
            }
            LinkCredential(GoogleAuthProvider.GetCredential(t.idToken, t.accessToken), done);
        });
    }

    /// <summary>
    /// 用原本的方式（Email／Apple）登入成功後呼叫：有等著綁的 Google 憑證、而且是同一個 Email，就綁上去。
    /// 綁失敗不影響這次登入，只是下次還要用原本的方式。
    /// </summary>
    void LinkPendingGoogle()
    {
        var cred = _pendingGoogleCredential;
        string email = _pendingGoogleEmail;
        _pendingGoogleCredential = null;
        _pendingGoogleEmail = null;
        var user = auth?.CurrentUser;
        if (cred == null || user == null) return;
        if (!string.IsNullOrEmpty(email) && !string.Equals(email.Trim(), user.Email?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            Debug.Log("[Google/Firebase] 登入的不是同一個 Email，不綁 Google");
            return;
        }
        user.LinkWithCredentialAsync(cred).ContinueWith(t =>
        {
            if (t.IsCompleted && !t.IsFaulted && !t.IsCanceled) Debug.Log("[Google/Firebase] 已把 Google 綁到原本的帳號");
            else Debug.LogWarning("[Google/Firebase] 綁 Google 失敗：" + t.Exception?.GetBaseException()?.Message);
        });
    }

    /// <summary>Firebase 回「這個 Email 已經用別的方式註冊」嗎？有的話拿出 Firebase 給的新憑證（可能沒有）。</summary>
    static bool IsAccountExists(AggregateException ex, out Credential updated)
    {
        updated = null;
        if (ex == null) return false;
        foreach (var e in ex.Flatten().InnerExceptions)
        {
            if (e is FirebaseAccountLinkException link)
            {
                updated = link.UserInfo?.UpdatedCredential;
                return true;
            }
            if (e is FirebaseException fe && fe.ErrorCode == (int)AuthError.AccountExistsWithDifferentCredentials) return true;
        }
        return false;
    }

    /// <summary>登入結果交回主執行緒；成功時開始聽訊息、照片、寵物（同 Email 登入）。</summary>
    void EnqueueLogin(bool success)
    {
        lock (_mainThreadQueue)
        {
            _mainThreadQueue.Enqueue(() =>
            {
                OnLoginSuccess?.Invoke(success);
                if (!success) return;
                TryStartListeningForMessages();
                TryStartListeningForPhotos();
                TryStartListeningForPetState();
            });
        }
    }
}
