using UnityEditor;
using UnityEditor.Callbacks;
#if UNITY_IOS
using UnityEditor.iOS.Xcode;
#endif
using System.IO;
using UnityEngine;

// 2026-12-07：Xcode 27（iOS 27 SDK）編譯的 App 一定要用 UIScene 生命週期，不然啟動就被擋
// （「UIScene life cycle is required for apps built with this SDK」）。Unity 2022.3 還是舊寫法，這裡補兩件事：
// 1. Info.plist 宣告 UIApplicationSceneManifest，場景代理是 Assets/Plugins/iOS/BlockPetSceneDelegate.mm
// 2. didFinishLaunching 時還沒有場景，Unity 不能在那裡建視窗；改成等場景作用中（sceneDidBecomeActive）再初始化
public static class iOSScenePostBuild
{
#if UNITY_IOS
    const string DelegateClass = "BlockPetSceneDelegate";
    const string LaunchInit = "    [self initUnityWithApplication: application];\n    return YES;\n}";
    const string Guard = "    if (application.connectedScenes.count == 0) return YES; // UIScene：等 BlockPetSceneDelegate 的 sceneDidBecomeActive 再初始化\n";

    [PostProcessBuild(1001)]
    public static void OnPostProcessBuild(BuildTarget target, string buildPath)
    {
        if (target != BuildTarget.iOS) return;

        // ── Info.plist：場景設定 ─────────────────────────────────────
        string plistPath = Path.Combine(buildPath, "Info.plist");
        var plist = new PlistDocument();
        plist.ReadFromFile(plistPath);
        var manifest = plist.root.CreateDict("UIApplicationSceneManifest"); // CreateDict 會覆蓋舊的，重複 build 也只有一份
        manifest.SetBoolean("UIApplicationSupportsMultipleScenes", false);
        var configs = manifest.CreateDict("UISceneConfigurations");
        var role = configs.CreateArray("UIWindowSceneSessionRoleApplication");
        var cfg = role.AddDict();
        cfg.SetString("UISceneConfigurationName", "Default Configuration");
        cfg.SetString("UISceneDelegateClassName", DelegateClass);
        plist.WriteToFile(plistPath);

        // ── UnityAppController.mm：啟動時沒有場景就先不初始化 ─────────
        string mm = Path.Combine(buildPath, "Classes", "UnityAppController.mm");
        string text = File.ReadAllText(mm).Replace("\r\n", "\n");
        if (text.Contains(Guard)) return; // Append 模式重複 build
        int at = text.IndexOf("didFinishLaunchingWithOptions:(NSDictionary*)launchOptions", System.StringComparison.Ordinal);
        int init = at < 0 ? -1 : text.IndexOf(LaunchInit, at, System.StringComparison.Ordinal);
        if (init < 0)
        {
            Debug.LogError("[iOSScene] 找不到 UnityAppController 的 didFinishLaunching 初始化那行，Unity 版本變了？App 可能會在 iOS 27 啟動失敗，要手動檢查。");
            return;
        }
        File.WriteAllText(mm, text.Insert(init, Guard));
        Debug.Log("[iOSScene] 已加上 UIScene 設定（BlockPetSceneDelegate），Unity 改成場景作用中才初始化。");
    }
#endif
}
