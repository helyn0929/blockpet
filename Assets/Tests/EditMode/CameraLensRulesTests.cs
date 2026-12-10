using BlockPet.Home;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>相機縮放鈕與鏡頭（設計文件 5.27 的 2026-12-11 改版）：倍率照手機實際有的鏡頭。</summary>
    public class CameraLensRulesTests
    {
        static readonly CamLensSet Triple3 = CamLensSet.Back(ultraWide: true, tele: 3f);
        static readonly CamLensSet DualWide = CamLensSet.Back(ultraWide: true, tele: 0f);
        static readonly CamLensSet Single = CamLensSet.Back(ultraWide: false, tele: 0f);
        static readonly CamLensSet Front = CamLensSet.Front();

        static string[] Labels(CamLensSet s, float zoom)
        {
            var p = CameraLensRules.Presets(s);
            var r = new string[p.Length];
            for (int i = 0; i < p.Length; i++) r[i] = CameraLensRules.Label(s, i, zoom);
            return r;
        }

        // ── 要顯示哪些按鈕、按鈕文字 ──

        [Test]
        public void 超廣角加長焦3倍_按鈕是0點5_1倍_3()
        {
            CollectionAssert.AreEqual(new[] { 0.5f, 1f, 3f }, CameraLensRules.Presets(Triple3));
            CollectionAssert.AreEqual(new[] { "0.5", "1×", "3" }, Labels(Triple3, 1f));
        }

        [Test]
        public void 只有超廣角加廣角_按鈕是0點5_1倍()
        {
            CollectionAssert.AreEqual(new[] { "0.5", "1×" }, Labels(DualWide, 1f));
        }

        [Test]
        public void 只有一顆鏡頭_只有1倍()
        {
            CollectionAssert.AreEqual(new[] { "1×" }, Labels(Single, 1f));
        }

        [Test]
        public void 前鏡頭_只有1倍()
        {
            CollectionAssert.AreEqual(new[] { "1×" }, Labels(Front, 1f));
        }

        [Test]
        public void 長焦倍率照手機真的_2點5和4()
        {
            CollectionAssert.AreEqual(new[] { "0.5", "1×", "2.5" }, Labels(CamLensSet.Back(true, 2.5f), 1f));
            CollectionAssert.AreEqual(new[] { "0.5", "1×", "4" }, Labels(CamLensSet.Back(true, 4f), 1f));
        }

        [Test]
        public void 選到超廣角_寫0點5倍_其他只寫數字()
        {
            CollectionAssert.AreEqual(new[] { "0.5×", "1", "3" }, Labels(Triple3, 0.5f));
        }

        [Test]
        public void 兩指縮放到2點5_選到1那顆顯示2點5倍()
        {
            Assert.AreEqual(1, CameraLensRules.Selected(Triple3, 2.5f));
            CollectionAssert.AreEqual(new[] { "0.5", "2.5×", "3" }, Labels(Triple3, 2.5f));
        }

        [Test]
        public void 兩指縮放_倍率往下取到小數一位()
        {
            Assert.AreEqual("1.6×", CameraLensRules.Label(Single, 0, 1.63f));
            Assert.AreEqual("2.9×", CameraLensRules.Label(Triple3, 1, 2.96f));
            Assert.AreEqual("0.7×", CameraLensRules.Label(Triple3, 0, 0.74f));
        }

        [Test]
        public void 超過長焦倍率_選到長焦那顆()
        {
            Assert.AreEqual(2, CameraLensRules.Selected(Triple3, 3f));
            Assert.AreEqual("4.5×", CameraLensRules.Label(Triple3, 2, 4.5f));
        }

        // ── 縮放範圍 ──

        [Test]
        public void 最大倍率_有長焦是長焦2倍_沒長焦是5_前鏡頭是3()
        {
            Assert.AreEqual(6f, CameraLensRules.MaxZoom(Triple3));
            Assert.AreEqual(10f, CameraLensRules.MaxZoom(CamLensSet.Back(true, 5f)));
            Assert.AreEqual(5f, CameraLensRules.MaxZoom(DualWide));
            Assert.AreEqual(5f, CameraLensRules.MaxZoom(Single));
            Assert.AreEqual(3f, CameraLensRules.MaxZoom(Front));
        }

        [Test]
        public void 最小倍率_有超廣角是0點5_其他是1()
        {
            Assert.AreEqual(0.5f, CameraLensRules.MinZoom(Triple3));
            Assert.AreEqual(1f, CameraLensRules.MinZoom(Single));
            Assert.AreEqual(1f, CameraLensRules.MinZoom(Front));
        }

        [Test]
        public void 夾在範圍內()
        {
            Assert.AreEqual(6f, CameraLensRules.ClampZoom(Triple3, 9f));
            Assert.AreEqual(0.5f, CameraLensRules.ClampZoom(Triple3, 0.2f));
            Assert.AreEqual(3f, CameraLensRules.ClampZoom(Front, 4f));
        }

        // ── 對應到哪顆鏡頭＋多少數字縮放 ──

        [Test]
        public void 放大到2點5_長焦3倍_用廣角數字縮放2點5()
        {
            Assert.AreEqual(CamLens.Wide, CameraLensRules.LensFor(Triple3, 2.5f));
            Assert.AreEqual(2.5f, CameraLensRules.Digital(Triple3, CamLens.Wide, 2.5f), 1e-4f);
        }

        [Test]
        public void 放大到3以上_切到長焦_數字縮放是倍率除以3()
        {
            Assert.AreEqual(CamLens.Tele, CameraLensRules.LensFor(Triple3, 3f));
            Assert.AreEqual(CamLens.Tele, CameraLensRules.LensFor(Triple3, 4.5f));
            Assert.AreEqual(1.5f, CameraLensRules.Digital(Triple3, CamLens.Tele, 4.5f), 1e-4f);
        }

        [Test]
        public void 小於1_用超廣角_數字縮放是倍率除以0點5()
        {
            Assert.AreEqual(CamLens.UltraWide, CameraLensRules.LensFor(Triple3, 0.5f));
            Assert.AreEqual(CamLens.UltraWide, CameraLensRules.LensFor(Triple3, 0.8f));
            Assert.AreEqual(1.6f, CameraLensRules.Digital(Triple3, CamLens.UltraWide, 0.8f), 1e-4f);
            Assert.AreEqual(CamLens.Wide, CameraLensRules.LensFor(Triple3, 1f));
        }

        [Test]
        public void 縮放中停在目前鏡頭_廣角放大過3倍還是廣角數字縮放()
        {
            // 放開手指才切鏡頭（2026-12-11 使用者決定）：縮放中用目前的鏡頭數字縮放
            Assert.AreEqual(4f, CameraLensRules.Digital(Triple3, CamLens.Wide, 4f), 1e-4f);
        }

        [Test]
        public void 長焦縮小到3以下_數字縮放最小是1_不會小於整個畫面()
        {
            Assert.AreEqual(1f, CameraLensRules.Digital(Triple3, CamLens.Tele, 2f), 1e-4f);
        }

        [Test]
        public void 前鏡頭一律是廣角()
        {
            Assert.AreEqual(CamLens.Wide, CameraLensRules.LensFor(Front, 2f));
            Assert.AreEqual(2f, CameraLensRules.Digital(Front, CamLens.Wide, 2f), 1e-4f);
        }

        [Test]
        public void 沒有長焦_放大到5還是廣角()
        {
            Assert.AreEqual(CamLens.Wide, CameraLensRules.LensFor(DualWide, 5f));
            Assert.AreEqual(5f, CameraLensRules.Digital(DualWide, CamLens.Wide, 5f), 1e-4f);
        }

        // ── 長焦倍率：AVFoundation → 機型表 → 2 ──

        [Test]
        public void 三鏡頭切換點2和6_長焦是3()
        {
            Assert.AreEqual(3f, CameraLensRules.TeleFromSwitchOver(virtualHasUltraWide: true, new[] { 2f, 6f }), 1e-4f);
            Assert.AreEqual(5f, CameraLensRules.TeleFromSwitchOver(true, new[] { 2f, 10f }), 1e-4f);
            Assert.AreEqual(2.5f, CameraLensRules.TeleFromSwitchOver(true, new[] { 2f, 5f }), 1e-4f);
        }

        [Test]
        public void 廣角加長焦雙鏡頭切換點2_長焦是2()
        {
            Assert.AreEqual(2f, CameraLensRules.TeleFromSwitchOver(false, new[] { 2f }), 1e-4f);
        }

        [Test]
        public void 切換點拿不到_回0()
        {
            Assert.AreEqual(0f, CameraLensRules.TeleFromSwitchOver(true, new float[0]));
            Assert.AreEqual(0f, CameraLensRules.TeleFromSwitchOver(true, null));
            Assert.AreEqual(0f, CameraLensRules.TeleFromSwitchOver(true, new[] { 2f })); // 超廣角＋廣角，沒有長焦
        }

        [Test]
        public void 機型表()
        {
            Assert.AreEqual(2.5f, CameraLensRules.TeleForModel("iPhone13,4"));  // 12 Pro Max
            Assert.AreEqual(3f, CameraLensRules.TeleForModel("iPhone14,2"));    // 13 Pro
            Assert.AreEqual(5f, CameraLensRules.TeleForModel("iPhone16,2"));    // 15 Pro Max
            Assert.AreEqual(0f, CameraLensRules.TeleForModel("iPhone99,9"));
            Assert.AreEqual(0f, CameraLensRules.TeleForModel(null));
        }

        [Test]
        public void 長焦倍率_先用AVFoundation_再查機型_都不行顯示2()
        {
            Assert.AreEqual(0f, CameraLensRules.ResolveTele(hasTele: false, fromAv: 3f, machine: "iPhone14,2"));
            Assert.AreEqual(3f, CameraLensRules.ResolveTele(true, 3f, "iPhone16,2"));
            Assert.AreEqual(5f, CameraLensRules.ResolveTele(true, 0f, "iPhone16,2"));
            Assert.AreEqual(2f, CameraLensRules.ResolveTele(true, 0f, "iPhone99,9"));
        }

        [Test]
        public void 解析原生回傳的鏡頭清單()
        {
            var info = CameraLensRules.ParseNative("u\tBack Ultra Wide Camera\nw\tBack Camera\nt\tBack Telephoto Camera\nf\tFront Camera\nv\t1\t2,6\nm\tiPhone14,2\n");
            Assert.AreEqual("Back Ultra Wide Camera", info.ultraWide);
            Assert.AreEqual("Back Camera", info.wide);
            Assert.AreEqual("Back Telephoto Camera", info.tele);
            Assert.AreEqual("Front Camera", info.front);
            Assert.IsTrue(info.virtualHasUltraWide);
            CollectionAssert.AreEqual(new[] { 2f, 6f }, info.switchOver);
            Assert.AreEqual("iPhone14,2", info.machine);
        }

        [Test]
        public void 解析原生回傳_空的或亂的不會壞()
        {
            var a = CameraLensRules.ParseNative(null);
            Assert.IsNull(a.wide);
            var b = CameraLensRules.ParseNative("亂七八糟\nv\tx\ty,z\n");
            Assert.IsNull(b.wide);
            Assert.AreEqual(0, b.switchOver.Length);
        }

        // ── 存照片：正方形、跟預覽一樣旋轉／翻轉 ──

        [Test]
        public void 正方形裁切_取中間_數字縮放再縮小()
        {
            CameraLensRules.SquareCrop(1920, 1080, 1f, out int x, out int y, out int size);
            Assert.AreEqual((420, 0, 1080), (x, y, size));
            CameraLensRules.SquareCrop(1920, 1080, 2f, out x, out y, out size);
            Assert.AreEqual((690, 270, 540), (x, y, size));
        }

        [Test]
        public void 預覽的uv和裁切一樣()
        {
            var uv = CameraLensRules.PreviewUv(1920, 1080, 2f);
            Assert.AreEqual(690f / 1920f, uv.x, 1e-5f);
            Assert.AreEqual(270f / 1080f, uv.y, 1e-5f);
            Assert.AreEqual(540f / 1920f, uv.w, 1e-5f);
            Assert.AreEqual(540f / 1080f, uv.h, 1e-5f);
        }

        [Test]
        public void 不轉不翻_原樣()
        {
            CameraLensRules.SourcePixel(4, 0, false, 1, 2, out int sx, out int sy);
            Assert.AreEqual((1, 2), (sx, sy));
        }

        [Test]
        public void 轉90度_和預覽一樣()
        {
            // 預覽順時針轉 90：畫面左下角是原圖右下角
            CameraLensRules.SourcePixel(4, 90, false, 0, 0, out int sx, out int sy);
            Assert.AreEqual((3, 0), (sx, sy));
            // 畫面右上角是原圖左上角
            CameraLensRules.SourcePixel(4, 90, false, 3, 3, out sx, out sy);
            Assert.AreEqual((0, 3), (sx, sy));
        }

        [Test]
        public void 轉180和270()
        {
            CameraLensRules.SourcePixel(4, 180, false, 0, 0, out int sx, out int sy);
            Assert.AreEqual((3, 3), (sx, sy));
            CameraLensRules.SourcePixel(4, 270, false, 0, 0, out sx, out sy);
            Assert.AreEqual((0, 3), (sx, sy));
        }

        [Test]
        public void 上下翻轉()
        {
            CameraLensRules.SourcePixel(4, 0, true, 1, 0, out int sx, out int sy);
            Assert.AreEqual((1, 3), (sx, sy));
            // 先翻再轉（和預覽的 localScale y=-1、再旋轉一樣）
            CameraLensRules.SourcePixel(4, 90, true, 0, 0, out sx, out sy);
            Assert.AreEqual((3, 3), (sx, sy));
        }

        // ── 切鏡頭時連點 ──

        [Test]
        public void 切換中再點_不會開始第二次()
        {
            var g = new LensSwitchGate();
            Assert.IsTrue(g.TryBegin(0f));
            Assert.IsTrue(g.IsBusy(0.5f));
            Assert.IsFalse(g.TryBegin(0.5f));
            g.Finish();
            Assert.IsFalse(g.IsBusy(0.6f));
            Assert.IsTrue(g.TryBegin(0.6f));
        }

        [Test]
        public void 新鏡頭一直沒畫面_逾時後不卡住()
        {
            var g = new LensSwitchGate();
            g.TryBegin(0f);
            Assert.IsTrue(g.IsBusy(LensSwitchGate.Timeout - 0.1f));
            Assert.IsFalse(g.IsBusy(LensSwitchGate.Timeout + 0.1f));
            Assert.IsTrue(g.TryBegin(LensSwitchGate.Timeout + 0.1f));
        }
    }
}
