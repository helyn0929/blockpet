using System;
using System.Collections;
using System.Runtime.InteropServices;
using Firebase.Auth;
using UnityEngine;

/// <summary>
/// 用 Apple 登入 → Firebase（2026-12-10 修）。
///
/// 以前用 C# 的 OAuthProvider.GetCredential("apple.com", idToken, rawNonce, null)，iOS 上一定失敗：
/// Firebase C++ SDK（Unity 版底下）把 null 的 access token 變成空字串送出去，伺服器回「Invalid OAuth response from apple.com」
/// （firebase/firebase-cpp-sdk#1954，還沒修；Xcode 紀錄 2026-12-10 確認就是這個錯誤）。
/// iOS 實機改由原生 Assets/Plugins/iOS/BlockPetAppleFirebase.mm 用 Apple 專用憑證（不帶 access token）登入同一個 FIRAuth，
/// 登入後等 C# 的 auth.CurrentUser 換成這個人再回報成功。Firebase SDK 修好後可以改回 C# 寫法、刪掉原生檔。
/// </summary>
public partial class FirebaseManager
{
    /// <summary>原生登入成功後，最多等多久讓 C# 的 CurrentUser 跟上（秒）。</summary>
    const float AppleUserSyncTimeout = 5f;

#if UNITY_IOS && !UNITY_EDITOR
    delegate void NativeAppleFirebaseCallback(int ok, IntPtr uid, IntPtr error, int code);

    [DllImport("__Internal")]
    static extern void _BlockPet_FirebaseAppleCredential(string idToken, string rawNonce, int link, NativeAppleFirebaseCallback callback);

    static Action<bool, string, string> s_appleFirebaseDone;

    [AOT.MonoPInvokeCallback(typeof(NativeAppleFirebaseCallback))]
    static void OnNativeAppleFirebase(int ok, IntPtr uid, IntPtr error, int code)
    {
        string u = uid == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(uid);
        string e = error == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(error);
        if (ok == 0 && code != 0) e = $"{e} (code {code})";
        var done = s_appleFirebaseDone;
        s_appleFirebaseDone = null;
        done?.Invoke(ok != 0, u, e);
    }
#endif

    /// <summary>
    /// 用 Apple 的 ID token＋原始 nonce 登入 Firebase（link＝true：綁到目前的帳號）。done 在主執行緒：(成功, 失敗原因)。
    /// </summary>
    void AppleToFirebase(string idToken, string rawNonce, bool link, Action<bool, string> done)
    {
#if UNITY_IOS && !UNITY_EDITOR
        s_appleFirebaseDone = (ok, uid, err) =>
        {
            lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() =>
            {
                if (!ok) { done?.Invoke(false, err); return; }
                StartCoroutine(WaitForAuthUser(uid, () => done?.Invoke(true, null)));
            });
        };
        _BlockPet_FirebaseAppleCredential(idToken, rawNonce, link ? 1 : 0, OnNativeAppleFirebase);
#else
        // 其他平台（目前沒有）：C# 寫法
        if (auth == null) { done?.Invoke(false, "Firebase Auth 還沒初始化"); return; }
        var cred = OAuthProvider.GetCredential("apple.com", idToken, rawNonce, null);
        if (link) { LinkCredential(cred, done); return; }
        auth.SignInWithCredentialAsync(cred).ContinueWith(task =>
        {
            bool ok = task.IsCompleted && !task.IsFaulted && !task.IsCanceled;
            string err = ok ? null : task.Exception?.GetBaseException()?.Message;
            lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() => done?.Invoke(ok, err));
        });
#endif
    }

    /// <summary>原生 Firebase 登入後，C# 的 auth.CurrentUser 是非同步跟上的：等到是這個人（或超時）再繼續。</summary>
    IEnumerator WaitForAuthUser(string uid, Action then)
    {
        float t = 0f;
        while (t < AppleUserSyncTimeout)
        {
            var user = auth?.CurrentUser;
            if (user != null && (string.IsNullOrEmpty(uid) || user.UserId == uid)) break;
            t += Time.unscaledDeltaTime;
            yield return null;
        }
        if (auth?.CurrentUser == null) Debug.LogWarning("[Apple/Firebase] 原生登入成功，但 C# 這邊還沒看到使用者");
        then();
    }
}
