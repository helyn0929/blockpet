using UnityEditor;
using UnityEditor.Callbacks;
#if UNITY_IOS
using UnityEditor.iOS.Xcode;
#endif
using System.IO;
using UnityEngine;

// 用 Google 登入（iOS，2026-12-10）：每次 Build iOS 時把 GoogleService-Info.plist 的 REVERSED_CLIENT_ID 加進 Info.plist 的網址 scheme，
// Google 登入完成後才能把結果交回 App（原生：Assets/Plugins/iOS/BlockPetGoogleSignIn.mm）。
// 讀的是專案裡的 Assets/GoogleService-Info.plist，換了 Firebase 設定檔會自動跟著換；Append 模式重複 build 也只加一次。
public static class iOSGoogleSignInPostBuild
{
#if UNITY_IOS
    const string UrlName = "GoogleSignIn";

    [PostProcessBuild(1002)]
    public static void OnPostProcessBuild(BuildTarget target, string buildPath)
    {
        if (target != BuildTarget.iOS) return;

        string scheme = ReadReversedClientId();
        if (string.IsNullOrEmpty(scheme))
        {
            Debug.LogError("[iOSGoogleSignIn] Assets/GoogleService-Info.plist 沒有 REVERSED_CLIENT_ID：Google 登入會失敗。到 Firebase 主控台重新下載 iOS 的設定檔（要先開 Google 登入）。");
            return;
        }

        string plistPath = Path.Combine(buildPath, "Info.plist");
        var plist = new PlistDocument();
        plist.ReadFromFile(plistPath);

        var types = plist.root["CFBundleURLTypes"] as PlistElementArray ?? plist.root.CreateArray("CFBundleURLTypes");
        // 已經有這個 scheme（重複 build、或 client ID 換過）：先拿掉舊的 GoogleSignIn 那一筆再加，別的 App 的 scheme 不動
        for (int i = types.values.Count - 1; i >= 0; i--)
        {
            if (!(types.values[i] is PlistElementDict d)) continue;
            bool ours = d["CFBundleURLName"] is PlistElementString n && n.value == UrlName;
            bool same = d["CFBundleURLSchemes"] is PlistElementArray arr && arr.values.Exists(v => v is PlistElementString s && s.value == scheme);
            if (ours || same) types.values.RemoveAt(i);
        }
        var entry = types.AddDict();
        entry.SetString("CFBundleURLName", UrlName);
        entry.SetString("CFBundleTypeRole", "Editor");
        entry.CreateArray("CFBundleURLSchemes").AddString(scheme);

        plist.WriteToFile(plistPath);
        Debug.Log("[iOSGoogleSignIn] 已加入網址 scheme：" + scheme);
    }

    static string ReadReversedClientId()
    {
        string path = Path.Combine(Application.dataPath, "GoogleService-Info.plist");
        if (!File.Exists(path)) return null;
        var doc = new PlistDocument();
        doc.ReadFromFile(path);
        return doc.root["REVERSED_CLIENT_ID"] is PlistElementString s ? s.value : null;
    }
#endif
}
