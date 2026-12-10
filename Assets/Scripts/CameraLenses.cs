using BlockPet.Home;
using UnityEngine;
#if UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

/// <summary>
/// 手機有哪些鏡頭（設計文件 5.27 的 2026-12-11 改版）：把 WebCamTexture.devices 對到超廣角／廣角／長焦／前鏡頭。
/// - iOS：用原生 <c>_BlockPet_CameraLenses</c>（AVFoundation 的鏡頭種類，名字對 WebCamDevice.name）。
///   多鏡頭手機 Unity 也會列出「雙鏡頭」「三鏡頭」這種合體裝置，種類不一定分得清，所以以原生為準。
/// - 原生拿不到（Editor、Android、舊版）時才看 WebCamDevice.kind；長焦倍率查不到就照機型表，再不行顯示 2。
/// </summary>
public sealed class CameraLenses
{
    public string ultraWide, wide, tele, front;
    public CamLensSet back, frontSet;

#if UNITY_IOS && !UNITY_EDITOR
    [DllImport("__Internal")] static extern string _BlockPet_CameraLenses();
#endif

    static CameraLenses _cached;

    /// <summary>鏡頭清單（查過就記住；每次打開相機時 <see cref="Refresh"/> 重查一次）。</summary>
    public static CameraLenses Get() => _cached ?? (_cached = Detect());

    /// <summary>打開相機時重查（還沒給相機權限時清單可能是空的）。</summary>
    public static void Refresh() => _cached = Detect();

    public string NameFor(bool isFront, CamLens lens)
    {
        if (isFront) return !string.IsNullOrEmpty(front) ? front : wide;
        switch (lens)
        {
            case CamLens.UltraWide: return !string.IsNullOrEmpty(ultraWide) ? ultraWide : wide;
            case CamLens.Tele: return !string.IsNullOrEmpty(tele) ? tele : wide;
            default: return wide;
        }
    }

    static CameraLenses Detect()
    {
        var devices = WebCamTexture.devices;
        var r = new CameraLenses();
        NativeLensInfo info = default;
#if UNITY_IOS && !UNITY_EDITOR
        try { info = CameraLensRules.ParseNative(_BlockPet_CameraLenses()); }
        catch (System.Exception e) { Debug.LogWarning("[CameraLenses] 原生查鏡頭失敗：" + e.Message); }
#endif
        // 原生給的名字要真的在 WebCamTexture.devices 裡才用
        r.ultraWide = Has(devices, info.ultraWide, false);
        r.wide = Has(devices, info.wide, false);
        r.tele = Has(devices, info.tele, false);
        r.front = Has(devices, info.front, true);

        // 備援：WebCamDevice.kind。Unity 2022.3 的 WebCamKind 沒有 UltraWideZoom（只有 WideAngle／Telephoto／ColorAndDepth），
        // 用名字比對，之後升級 Unity 有這個值時也會認得
        if (r.wide == null)
        {
            foreach (var d in devices)
            {
                if (d.isFrontFacing) continue;
                if (d.kind.ToString() == "UltraWideZoom" && r.ultraWide == null) r.ultraWide = d.name;
                else if (d.kind == WebCamKind.WideAngle && r.wide == null) r.wide = d.name;
                else if (d.kind == WebCamKind.Telephoto && r.tele == null) r.tele = d.name;
            }
            if (r.wide == null)
                foreach (var d in devices) if (!d.isFrontFacing) { r.wide = d.name; break; }
            if (r.wide == null) { r.ultraWide = r.tele = null; } // 沒有後鏡頭就不切鏡頭
        }
        if (r.front == null)
            foreach (var d in devices) if (d.isFrontFacing) { r.front = d.name; break; }
        if (r.wide == null && devices.Length > 0) r.wide = devices[0].name;

        bool hasTele = r.tele != null && r.tele != r.wide;
        float avTele = CameraLensRules.TeleFromSwitchOver(info.virtualHasUltraWide, info.switchOver);
        float tele = CameraLensRules.ResolveTele(hasTele, avTele, info.machine ?? SystemInfo.deviceModel);
        bool hasUltra = r.ultraWide != null && r.ultraWide != r.wide;
        r.back = CamLensSet.Back(hasUltra, tele);
        r.frontSet = CamLensSet.Front();
        Debug.Log($"[CameraLenses] 超廣角={r.ultraWide ?? "無"} 廣角={r.wide ?? "無"} 長焦={r.tele ?? "無"}（{tele}×，AV {avTele}）前={r.front ?? "無"} 機型={info.machine ?? SystemInfo.deviceModel}");
        return r;
    }

    static string Has(WebCamDevice[] devices, string name, bool frontFacing)
    {
        if (string.IsNullOrEmpty(name)) return null;
        foreach (var d in devices) if (d.name == name && d.isFrontFacing == frontFacing) return d.name;
        return null;
    }
}
