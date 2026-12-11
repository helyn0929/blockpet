using UnityEditor;
using UnityEditor.Callbacks;
#if UNITY_IOS
using UnityEditor.iOS.Xcode;
using UnityEditor.iOS.Xcode.Extensions; // AddAppExtension
#endif
using System.IO;
using UnityEngine;

/// <summary>
/// iOS 手機桌面小工具（設計文件 5.22，靜態版）：每次 Build iOS 時把 ios-widget/BlockPetWidget/ 複製進 Xcode 專案，
/// 加成 App Extension target「BlockPetWidget」並嵌入主 App。排在 iOSPostBuildSigning（999）之後。
/// Append 模式重複 Build 時，target 已經存在就只更新檔案和設定，不會再加一次。
/// </summary>
public class iOSWidgetPostBuild
{
#if UNITY_IOS
    const string TargetName = "BlockPetWidget";
    const string BundleId = "com.linnTech.blockpet.widget";
    const string TeamId = "9A62SU769D";            // 同 iOSPostBuildSigning
    const string MinIOS = "15.0";                  // 同專案最低 iOS；containerBackground 在 Swift 裡依版本判斷
    const string SwiftVersion = "5.0";
    /// <summary>App 和小工具共用資料的 App Group（同 WidgetSync.AppGroupId、BlockPetWidget.swift 的 appGroupId）</summary>
    const string AppGroup = "group.com.linnTech.blockpet";
    /// <summary>動態島 App 這邊的檔案（ios-widget/MainApp/）在 Xcode 專案裡的資料夾</summary>
    const string AppFolder = "BlockPetIsland";
    /// <summary>點小工具、動態島、通知打開 App 的網址（設計文件 5.30 ⑥，DeepLinkRules.Scheme）</summary>
    const string LinkScheme = "picpals";

    [PostProcessBuild(1000)]
    public static void OnPostProcessBuild(BuildTarget target, string buildPath)
    {
        if (target != BuildTarget.iOS) return;

        string src = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "ios-widget", TargetName));
        if (!Directory.Exists(src))
        {
            Debug.LogWarning("[iOSWidget] 找不到小工具原始檔：" + src + "，略過。");
            return;
        }

        // ── 複製小工具檔案（每次覆蓋）──────────────────────────────
        string dst = Path.Combine(buildPath, TargetName);
        if (Directory.Exists(dst)) Directory.Delete(dst, true);
        CopyDirectory(src, dst);

        // 動態島 App 這邊的 Swift 橋接（編進主 App，不是小工具）
        string appSrc = Path.GetFullPath(Path.Combine(src, "..", "MainApp"));
        string appDst = Path.Combine(buildPath, AppFolder);
        if (Directory.Exists(appDst)) Directory.Delete(appDst, true);
        if (Directory.Exists(appSrc)) CopyDirectory(appSrc, appDst);

        // 小工具的版本號要跟主 App 一樣（不一樣 Xcode 會警告、上架會被擋）
        SyncVersion(Path.Combine(buildPath, "Info.plist"), Path.Combine(dst, "Info.plist"));

        // ── Xcode target ──────────────────────────────────────────
        string pbxPath = PBXProject.GetPBXProjectPath(buildPath);
        var proj = new PBXProject();
        proj.ReadFromFile(pbxPath);

        string mainTarget = proj.GetUnityMainTargetGuid();
        string ext = FindTargetGuid(File.ReadAllText(pbxPath), TargetName);
        if (string.IsNullOrEmpty(ext))
        {
            ext = proj.AddAppExtension(mainTarget, TargetName, BundleId, TargetName + "/Info.plist");

            proj.AddSourcesBuildPhase(ext);
            proj.AddResourcesBuildPhase(ext);
            proj.AddFrameworksBuildPhase(ext);

            string swift = proj.AddFile(TargetName + "/BlockPetWidget.swift", TargetName + "/BlockPetWidget.swift");
            proj.AddFileToBuild(ext, swift);
            string assets = proj.AddFile(TargetName + "/Assets.xcassets", TargetName + "/Assets.xcassets");
            proj.AddFileToBuild(ext, assets);
            proj.AddFile(TargetName + "/Info.plist", TargetName + "/Info.plist"); // 只放進專案，不加進 build
            proj.AddFile(TargetName + "/BlockPetWidget.entitlements", TargetName + "/BlockPetWidget.entitlements");

            proj.AddFrameworkToProject(ext, "WidgetKit.framework", false);
            proj.AddFrameworkToProject(ext, "SwiftUI.framework", false);
            Debug.Log("[iOSWidget] 已加入 App Extension target：" + TargetName);
        }
        else
        {
            Debug.Log("[iOSWidget] " + TargetName + " target 已存在（Append），只更新檔案和設定。");
        }

        // ── 動態島（設計文件 5.30）：新檔案 Append 模式也要加進 target；已經在專案裡就不再加 ──
        AddSource(proj, TargetName + "/PetIsland.swift", ext);
        AddSource(proj, TargetName + "/PetIslandShared.swift", ext, mainTarget); // 兩邊都要：App 開即時動態、摸寵物在 App 裡執行
        AddSource(proj, AppFolder + "/PetIslandApp.swift", mainTarget);
        AddSource(proj, AppFolder + "/PetIslandLoader.m", mainTarget);
        if (string.IsNullOrEmpty(proj.GetBuildPropertyForAnyConfig(mainTarget, "SWIFT_VERSION")))
            proj.SetBuildProperty(mainTarget, "SWIFT_VERSION", SwiftVersion);
        // ActivityKit 16.1、AppIntents 16 以上才有，最低版本 15 要弱連結
        var appWeak = new[] { "-Wl,-weak_framework,ActivityKit", "-Wl,-weak_framework,AppIntents" };
        proj.UpdateBuildProperty(mainTarget, "OTHER_LDFLAGS", appWeak, appWeak);

        // ── Build settings（每次都設，重複設不會出事）───────────────
        try { proj.SetTeamId(ext, TeamId); }
        catch (System.ArgumentException) { } // Append 模式已有 TargetAttributes 時會丟 duplicate key，DEVELOPMENT_TEAM 已足夠
        proj.SetBuildProperty(ext, "CODE_SIGN_STYLE", "Automatic");
        proj.SetBuildProperty(ext, "DEVELOPMENT_TEAM", TeamId);
        proj.SetBuildProperty(ext, "PRODUCT_BUNDLE_IDENTIFIER", BundleId);
        proj.SetBuildProperty(ext, "INFOPLIST_FILE", TargetName + "/Info.plist");
        proj.SetBuildProperty(ext, "GENERATE_INFOPLIST_FILE", "NO");
        proj.SetBuildProperty(ext, "SWIFT_VERSION", SwiftVersion);
        proj.SetBuildProperty(ext, "IPHONEOS_DEPLOYMENT_TARGET", MinIOS);
        proj.SetBuildProperty(ext, "TARGETED_DEVICE_FAMILY", "1,2");
        proj.SetBuildProperty(ext, "SKIP_INSTALL", "YES");
        proj.SetBuildProperty(ext, "ENABLE_BITCODE", "NO");
        proj.SetBuildProperty(ext, "LD_RUNPATH_SEARCH_PATHS", "$(inherited) @executable_path/Frameworks @executable_path/../../Frameworks");
        proj.SetBuildProperty(ext, "ASSETCATALOG_COMPILER_GENERATE_SWIFT_ASSET_SYMBOL_EXTENSIONS", "NO");
        proj.SetBuildProperty(ext, "ENABLE_USER_SCRIPT_SANDBOXING", "NO");
        proj.SetBuildProperty(ext, "ALWAYS_SEARCH_USER_PATHS", "NO");
        proj.SetBuildProperty(ext, "CODE_SIGN_ENTITLEMENTS", TargetName + "/BlockPetWidget.entitlements");
        // 選營地用 AppIntents（iOS 16 以上才有），最低版本 15，要弱連結，iOS 15 才不會一開就閃退
        proj.UpdateBuildProperty(ext, "OTHER_LDFLAGS",
            new[] { "-Wl,-weak_framework,AppIntents", "-Wl,-weak_framework,ActivityKit" },
            new[] { "-Wl,-weak_framework,AppIntents", "-Wl,-weak_framework,ActivityKit" });

        // Unity 的 Swift 外掛（Assets/Plugins/iOS/BlockPetWidgetReload.swift）編在 UnityFramework
        string framework = proj.GetUnityFrameworkTargetGuid();
        if (string.IsNullOrEmpty(proj.GetBuildPropertyForAnyConfig(framework, "SWIFT_VERSION")))
            proj.SetBuildProperty(framework, "SWIFT_VERSION", SwiftVersion);

        proj.WriteToFile(pbxPath);

        // 放小工具要排在 Crashlytics 腳本前面，不然 Xcode 說「Cycle inside Unity-iPhone」不能 build（2026-12-06）
        string text = File.ReadAllText(pbxPath);
        string fixedText = MoveEmbedBeforeCrashlytics(text, mainTarget);
        if (fixedText != text)
        {
            File.WriteAllText(pbxPath, fixedText);
            Debug.Log("[iOSWidget] 已把「Embed App Extensions」移到 Crashlytics 腳本前面、拿掉腳本等 dSYM 的設定。");
        }

        // 主 App 也要有同一個 App Group（iOSPostBuildSigning 已經建好 entitlements 檔，這裡只加這一項）
        AddAppGroup(Path.Combine(buildPath, "Unity-iPhone", "Unity-iPhone.entitlements"));

        // 動態島要 NSSupportsLiveActivities；picpals:// 網址加在後面，不動 Google 登入的 scheme
        UpdateAppPlist(Path.Combine(buildPath, "Info.plist"));
    }

    /// <summary>把檔案加進專案和 target；已經在專案裡（Append 模式重複 Build）就不動，避免重複加進 build。</summary>
    static void AddSource(PBXProject proj, string path, params string[] targets)
    {
        if (!string.IsNullOrEmpty(proj.FindFileGuidByProjectPath(path))) return;
        string guid = proj.AddFile(path, path);
        foreach (var t in targets) proj.AddFileToBuild(t, guid);
        Debug.Log("[iOSWidget] 已加入 " + path);
    }

    static void UpdateAppPlist(string plistPath)
    {
        if (!File.Exists(plistPath)) return;
        var doc = new PlistDocument();
        doc.ReadFromFile(plistPath);
        doc.root.SetBoolean("NSSupportsLiveActivities", true);

        var types = doc.root["CFBundleURLTypes"] as PlistElementArray ?? doc.root.CreateArray("CFBundleURLTypes");
        bool has = false;
        foreach (var v in types.values)
            if (v is PlistElementDict d && d["CFBundleURLSchemes"] is PlistElementArray arr
                && arr.values.Exists(x => x is PlistElementString str && str.value == LinkScheme))
                has = true;
        if (!has)
        {
            var entry = types.AddDict();
            entry.SetString("CFBundleTypeRole", "Editor");
            entry.SetString("CFBundleURLName", "com.linnTech.blockpet.picpals");
            entry.CreateArray("CFBundleURLSchemes").AddString(LinkScheme);
        }
        doc.WriteToFile(plistPath);
    }

    static void AddAppGroup(string entitlementsPath)
    {
        var doc = new PlistDocument();
        if (File.Exists(entitlementsPath)) doc.ReadFromFile(entitlementsPath);
        var groups = doc.root["com.apple.security.application-groups"] as PlistElementArray
                     ?? doc.root.CreateArray("com.apple.security.application-groups");
        foreach (var v in groups.values)
            if (v.AsString() == AppGroup) return;
        groups.AddString(AppGroup);
        doc.WriteToFile(entitlementsPath);
    }

    /// <summary>
    /// 找已經存在的 target（Append 模式）。這版 Unity 的 PBXProject 沒有公開的「依名稱找 target」，
    /// 所以直接在 project.pbxproj 裡找「GUID /* 名稱 */ = { isa = PBXNativeTarget;」。找不到回傳 null。
    /// </summary>
    /// <summary>
    /// 主 App 的 build 步驟裡，Firebase 加的 Crashlytics 腳本要等 App 做完（要 dSYM）；
    /// 如果「Embed App Extensions」排在它後面，Xcode 會繞成一圈（放小工具 → 等腳本 → 等 App 做完 → 等放小工具）。
    /// 把放小工具那一步移到第一個 Crashlytics 腳本前面，並拿掉主 App 的 Crashlytics 腳本等 dSYM 的設定；找不到就原樣回傳。
    /// </summary>
    static string MoveEmbedBeforeCrashlytics(string pbx, string mainTarget)
    {
        var crash = new System.Collections.Generic.HashSet<string>();
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(pbx,
                     @"([0-9A-F]{24}) /\* [^*]* \*/ = \{\s*isa = PBXShellScriptBuildPhase;(?:(?!isa = ).)*?name = ""Crashlytics Run Script"";",
                     System.Text.RegularExpressions.RegexOptions.Singleline))
            crash.Add(m.Groups[1].Value);
        if (crash.Count == 0) return pbx;

        int t = pbx.IndexOf(mainTarget + " /* ", System.StringComparison.Ordinal);
        if (t < 0) return pbx;
        int start = pbx.IndexOf("buildPhases = (", t, System.StringComparison.Ordinal);
        if (start < 0) return pbx;
        start = pbx.IndexOf('\n', start) + 1;
        int end = pbx.IndexOf(");", start, System.StringComparison.Ordinal);
        if (start <= 0 || end < 0) return pbx;

        var lines = new System.Collections.Generic.List<string>(pbx.Substring(start, end - start).Split('\n'));
        int embed = lines.FindIndex(l => l.Contains("/* Embed App Extensions */"));
        int first = lines.FindIndex(l => { var g = l.Trim(); return g.Length >= 24 && crash.Contains(g.Substring(0, 24)); });
        if (embed < 0 || first < 0) return pbx;

        if (embed > first)
        {
            string line = lines[embed];
            lines.RemoveAt(embed);
            lines.Insert(first, line);
            pbx = pbx.Substring(0, start) + string.Join("\n", lines) + pbx.Substring(end);
        }

        // 只調順序還是會繞圈（2026-12-06 實測）：Crashlytics 腳本的 inputPaths 有 dSYM，dSYM 要等 App 的 Info.plist，
        // Info.plist 又要等小工具放進 App。主 App 的 Crashlytics 腳本拿掉 dSYM 那幾行（腳本排最後，照樣會跑）。
        foreach (var g in crash)
        {
            if (!lines.Exists(l => l.Trim().StartsWith(g, System.StringComparison.Ordinal))) continue; // 只改主 App 的
            var def = System.Text.RegularExpressions.Regex.Match(pbx, g + @" /\* [^*]* \*/ = \{"); // 腳本的定義（不是步驟清單裡那一行）
            int b = def.Success ? def.Index : -1;
            int e = b >= 0 ? pbx.IndexOf("shellScript =", b, System.StringComparison.Ordinal) : -1;
            if (b < 0 || e < 0) continue;
            var kept = new System.Collections.Generic.List<string>();
            foreach (var l in pbx.Substring(b, e - b).Split('\n'))
                if (!l.Contains("DWARF_DSYM")) kept.Add(l);
            pbx = pbx.Substring(0, b) + string.Join("\n", kept) + pbx.Substring(e);
        }
        return pbx;
    }

    static string FindTargetGuid(string pbxText, string name)
    {
        var m = System.Text.RegularExpressions.Regex.Match(pbxText,
            @"([0-9A-F]{24}) /\* " + System.Text.RegularExpressions.Regex.Escape(name) + @" \*/ = \{\s*isa = PBXNativeTarget;");
        return m.Success ? m.Groups[1].Value : null;
    }

    static void CopyDirectory(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from))
        {
            string name = Path.GetFileName(file);
            if (name == ".DS_Store" || name.EndsWith(".meta")) continue;
            File.Copy(file, Path.Combine(to, name), true);
        }
        foreach (var dir in Directory.GetDirectories(from))
            CopyDirectory(dir, Path.Combine(to, Path.GetFileName(dir)));
    }

    static void SyncVersion(string appPlistPath, string extPlistPath)
    {
        if (!File.Exists(appPlistPath) || !File.Exists(extPlistPath)) return;
        var app = new PlistDocument();
        app.ReadFromFile(appPlistPath);
        var ext = new PlistDocument();
        ext.ReadFromFile(extPlistPath);
        foreach (var key in new[] { "CFBundleShortVersionString", "CFBundleVersion" })
        {
            var v = app.root[key];
            if (v != null) ext.root.SetString(key, v.AsString());
        }
        ext.WriteToFile(extPlistPath);
    }
#endif
}
