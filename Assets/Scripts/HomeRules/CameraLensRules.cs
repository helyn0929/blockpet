using System;
using System.Collections.Generic;
using System.Globalization;

namespace BlockPet.Home
{
    /// <summary>實體鏡頭：超廣角（0.5）、廣角（1）、長焦（手機自己的倍率）。</summary>
    public enum CamLens { UltraWide, Wide, Tele }

    /// <summary>一邊（後鏡頭或前鏡頭）有哪些鏡頭。tele＝長焦倍率，0＝沒有長焦。</summary>
    public struct CamLensSet
    {
        public bool front, ultraWide;
        public float tele;
        public static CamLensSet Back(bool ultraWide, float tele) => new CamLensSet { ultraWide = ultraWide, tele = tele };
        public static CamLensSet Front() => new CamLensSet { front = true };
        public bool HasTele => !front && tele > 1f;
        public bool HasUltraWide => !front && ultraWide;
    }

    /// <summary>iOS 原生（BlockPetCameraLenses.mm）回傳的鏡頭資訊：各實體鏡頭的名字（對 WebCamTexture.devices 的 name）、
    /// 多鏡頭虛擬裝置的切換點、機型代號。</summary>
    public struct NativeLensInfo
    {
        public string ultraWide, wide, tele, front, machine;
        public bool virtualHasUltraWide;
        public float[] switchOver;
    }

    /// <summary>
    /// 相機縮放鈕與鏡頭（設計文件 5.27 的 2026-12-11 改版；設計稿「拍照畫面」CameraView）：
    /// - 按鈕照手機實際有的鏡頭：有超廣角 →「0.5」；一定有「1」；有長焦 → 那支手機的倍率（2.5、3、4、5 都照實際）。前鏡頭只有「1」。
    /// - 選到的寫「1×」，沒選到的只寫數字；兩指縮放時選到的那顆顯示目前倍率（往下取到小數一位）。
    /// - 範圍：有超廣角從 0.5 開始；最大＝長焦 ×2，沒長焦 5×，前鏡頭 3×（沒長焦一律 5×，2026-12-11 使用者確認）。
    /// - 放開手指／點按鈕才切鏡頭；縮放中用目前的鏡頭數字縮放（2026-12-11 使用者決定），所以 <see cref="Digital"/> 最小是 1。
    /// - 存照片：取景框的正方形，和預覽一樣旋轉／翻轉（看到什麼存什麼）。
    /// </summary>
    public static class CameraLensRules
    {
        public const float UltraWideZoom = 0.5f;
        public const float NoTeleMaxZoom = 5f;
        public const float FrontMaxZoom = 3f;
        public const float TeleMaxMultiplier = 2f;
        /// <summary>知道有長焦、但 AVFoundation 和機型表都查不到倍率時顯示的數字。</summary>
        public const float FallbackTele = 2f;
        const float Eps = 0.005f;

        public static float[] Presets(CamLensSet s)
        {
            var list = new List<float>(3);
            if (s.HasUltraWide) list.Add(UltraWideZoom);
            list.Add(1f);
            if (s.HasTele) list.Add(s.tele);
            return list.ToArray();
        }

        public static float MinZoom(CamLensSet s) => s.HasUltraWide ? UltraWideZoom : 1f;

        public static float MaxZoom(CamLensSet s)
        {
            if (s.front) return FrontMaxZoom;
            return s.HasTele ? s.tele * TeleMaxMultiplier : NoTeleMaxZoom;
        }

        public static float ClampZoom(CamLensSet s, float z) => Math.Max(MinZoom(s), Math.Min(MaxZoom(s), z));

        /// <summary>目前倍率落在哪顆按鈕：不超過倍率的最大那顆。</summary>
        public static int Selected(CamLensSet s, float zoom)
        {
            var p = Presets(s);
            int sel = 0;
            for (int i = 0; i < p.Length; i++) if (zoom >= p[i] - Eps) sel = i;
            return sel;
        }

        public static string Label(CamLensSet s, int index, float zoom)
        {
            var p = Presets(s);
            if (index < 0 || index >= p.Length) return "";
            return index == Selected(s, zoom) ? FormatZoom(zoom) + "×" : FormatZoom(p[index]);
        }

        /// <summary>小數一位、往下取，整數不寫 .0（「1」「0.5」「2.5」「1.6」）。</summary>
        public static string FormatZoom(float z)
        {
            double v = Math.Floor(z * 10.0 + 0.001) / 10.0;
            return v.ToString("0.#", CultureInfo.InvariantCulture);
        }

        /// <summary>這個倍率該用哪顆實體鏡頭（點按鈕、放開手指時用）。</summary>
        public static CamLens LensFor(CamLensSet s, float zoom)
        {
            if (s.HasUltraWide && zoom < 1f - Eps) return CamLens.UltraWide;
            if (s.HasTele && zoom >= s.tele - Eps) return CamLens.Tele;
            return CamLens.Wide;
        }

        public static float LensBase(CamLensSet s, CamLens lens)
        {
            switch (lens)
            {
                case CamLens.UltraWide: return UltraWideZoom;
                case CamLens.Tele: return s.HasTele ? s.tele : 1f;
                default: return 1f;
            }
        }

        /// <summary>在這顆鏡頭上要數字縮放幾倍（最小 1：不會比鏡頭整個畫面還廣）。</summary>
        public static float Digital(CamLensSet s, CamLens lens, float zoom) => Math.Max(1f, zoom / LensBase(s, lens));

        // ── 長焦倍率：AVFoundation → 機型表 → 2 ──

        /// <summary>
        /// 從多鏡頭虛擬裝置的切換點算長焦倍率。切換點以虛擬裝置最廣的那顆為 1：
        /// 三鏡頭（超廣角起算）[2, 6] → 廣角在 2、長焦在 6 → 長焦 6/2＝3；廣角＋長焦雙鏡頭 [2] → 2。
        /// 拿不到或沒有長焦回 0。
        /// </summary>
        public static float TeleFromSwitchOver(bool virtualHasUltraWide, float[] factors)
        {
            if (factors == null) return 0f;
            if (virtualHasUltraWide)
                return factors.Length >= 2 && factors[0] > 0f ? factors[factors.Length - 1] / factors[0] : 0f;
            return factors.Length >= 1 && factors[0] > 1f ? factors[0] : 0f;
        }

        /// <summary>機型表（AVFoundation 查不到時才用）：有長焦的 iPhone 機型代號 → 長焦倍率。</summary>
        static readonly Dictionary<string, float> TeleModels = new Dictionary<string, float>
        {
            { "iPhone9,2", 2f }, { "iPhone9,4", 2f },                         // 7 Plus
            { "iPhone10,2", 2f }, { "iPhone10,5", 2f },                       // 8 Plus
            { "iPhone10,3", 2f }, { "iPhone10,6", 2f },                       // X
            { "iPhone11,2", 2f }, { "iPhone11,4", 2f }, { "iPhone11,6", 2f }, // XS、XS Max
            { "iPhone12,3", 2f }, { "iPhone12,5", 2f },                       // 11 Pro、11 Pro Max
            { "iPhone13,3", 2f }, { "iPhone13,4", 2.5f },                     // 12 Pro、12 Pro Max
            { "iPhone14,2", 3f }, { "iPhone14,3", 3f },                       // 13 Pro、13 Pro Max
            { "iPhone15,2", 3f }, { "iPhone15,3", 3f },                       // 14 Pro、14 Pro Max
            { "iPhone16,1", 3f }, { "iPhone16,2", 5f },                       // 15 Pro、15 Pro Max
            { "iPhone17,1", 5f }, { "iPhone17,2", 5f },                       // 16 Pro、16 Pro Max
            { "iPhone18,1", 4f }, { "iPhone18,2", 4f },                       // 17 Pro、17 Pro Max
        };

        public static float TeleForModel(string machine) =>
            machine != null && TeleModels.TryGetValue(machine, out float t) ? t : 0f;

        public static float ResolveTele(bool hasTele, float fromAv, string machine)
        {
            if (!hasTele) return 0f;
            if (fromAv > 1f) return fromAv;
            float m = TeleForModel(machine);
            return m > 0f ? m : FallbackTele;
        }

        /// <summary>
        /// 解析原生回傳：一行一筆、tab 分隔。u/w/t/f＋名字＝超廣角／廣角／長焦／前鏡頭；
        /// v＋（1＝虛擬裝置含超廣角）＋切換點（逗號分隔）；m＋機型代號。看不懂的行略過。
        /// </summary>
        public static NativeLensInfo ParseNative(string text)
        {
            var info = new NativeLensInfo { switchOver = new float[0] };
            if (string.IsNullOrEmpty(text)) return info;
            foreach (var raw in text.Split('\n'))
            {
                var parts = raw.TrimEnd('\r').Split('\t');
                if (parts.Length < 2 || string.IsNullOrEmpty(parts[1])) continue;
                switch (parts[0])
                {
                    case "u": info.ultraWide = parts[1]; break;
                    case "w": info.wide = parts[1]; break;
                    case "t": info.tele = parts[1]; break;
                    case "f": info.front = parts[1]; break;
                    case "m": info.machine = parts[1]; break;
                    case "v":
                        if (parts.Length < 3) break;
                        var list = new List<float>();
                        foreach (var f in parts[2].Split(','))
                            if (float.TryParse(f, NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) list.Add(v);
                        if (list.Count == 0) break;
                        info.virtualHasUltraWide = parts[1] == "1";
                        info.switchOver = list.ToArray();
                        break;
                }
            }
            return info;
        }

        // ── 正方形取景與存照片 ──

        /// <summary>相機畫面中間的正方形（再依數字縮放縮小），單位是相機貼圖像素。</summary>
        public static void SquareCrop(int w, int h, float digital, out int x, out int y, out int size)
        {
            size = Math.Max(1, (int)Math.Round(Math.Min(w, h) / Math.Max(1f, digital)));
            x = (w - size) / 2;
            y = (h - size) / 2;
        }

        /// <summary>預覽 RawImage.uvRect：和 <see cref="SquareCrop"/> 同一塊。</summary>
        public static (float x, float y, float w, float h) PreviewUv(int w, int h, float digital)
        {
            if (w <= 0 || h <= 0) return (0f, 0f, 1f, 1f);
            SquareCrop(w, h, digital, out int x, out int y, out int size);
            return (x / (float)w, y / (float)h, size / (float)w, size / (float)h);
        }

        /// <summary>
        /// 存照片時，正方形輸出的 (ox, oy) 要拿裁切塊裡哪個像素（左下為 0，n＝邊長）。
        /// 和預覽一樣：預覽先上下翻（videoVerticallyMirrored）、再順時針轉 angle 度（videoRotationAngle），
        /// 所以這裡反過來：以中心逆時針轉 angle、再上下翻。angle 只會是 0／90／180／270。
        /// </summary>
        public static void SourcePixel(int n, int angle, bool verticallyMirrored, int ox, int oy, out int sx, out int sy)
        {
            // 以兩倍座標算，避免半像素
            int px = 2 * ox + 1 - n, py = 2 * oy + 1 - n;
            int qx, qy;
            switch (((angle % 360) + 360) % 360)
            {
                case 90: qx = -py; qy = px; break;
                case 180: qx = -px; qy = -py; break;
                case 270: qx = py; qy = -px; break;
                default: qx = px; qy = py; break;
            }
            if (verticallyMirrored) qy = -qy;
            sx = (qx + n - 1) / 2;
            sy = (qy + n - 1) / 2;
        }
    }

    /// <summary>切鏡頭的鎖：切換中再點不會開始第二次；新鏡頭一直沒畫面時，逾時後自動放開，不會卡住。</summary>
    public sealed class LensSwitchGate
    {
        public const float Timeout = 3f;
        bool _busy;
        float _start;

        public bool IsBusy(float now) => _busy && now - _start < Timeout;

        public bool TryBegin(float now)
        {
            if (IsBusy(now)) return false;
            _busy = true;
            _start = now;
            return true;
        }

        public void Finish() => _busy = false;
    }
}
