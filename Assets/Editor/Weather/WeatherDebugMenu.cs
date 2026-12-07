using BlockPet.Weather;
using UnityEditor;
using UnityEngine;

namespace BlockPet.EditorTools.Weather
{
    /// <summary>
    /// 天氣測試（設計文件 5.20）：Play 時強制切換天氣／白天晚上，或用台北座標查一次真的天氣。
    /// Editor 沒有定位，平常一直是晴天。
    /// </summary>
    public static class WeatherDebugMenu
    {
        const string Root = "BlockPet/Debug/天氣/";

        [MenuItem(Root + "用真的天氣（取消覆寫）", false, 0)]
        static void UseReal() { WeatherService.Override = null; WeatherService.NightOverride = null; Log(); }

        [MenuItem(Root + "晴天", false, 20)] static void Clear() => Set(WeatherKind.Clear);
        [MenuItem(Root + "多雲", false, 21)] static void Cloudy() => Set(WeatherKind.Cloudy);
        [MenuItem(Root + "下雨", false, 22)] static void Rain() => Set(WeatherKind.Rain);
        [MenuItem(Root + "雷雨", false, 23)] static void Thunder() => Set(WeatherKind.Thunder);
        [MenuItem(Root + "下雪", false, 24)] static void Snow() => Set(WeatherKind.Snow);
        [MenuItem(Root + "起霧", false, 25)] static void Fog() => Set(WeatherKind.Fog);

        [MenuItem(Root + "白天", false, 40)] static void Day() { WeatherService.NightOverride = false; Log(); }
        [MenuItem(Root + "晚上", false, 41)] static void Night() { WeatherService.NightOverride = true; Log(); }

        // 月相（只有大草地這種有夜晚版的場景看得到月亮；先選「晚上」）
        [MenuItem(Root + "月相/用真的月相", false, 50)] static void MoonReal() => Moon(null);
        [MenuItem(Root + "月相/新月", false, 51)] static void Moon0() => Moon(0f);
        [MenuItem(Root + "月相/眉月", false, 52)] static void Moon1() => Moon(0.125f);
        [MenuItem(Root + "月相/上弦", false, 53)] static void Moon2() => Moon(0.25f);
        [MenuItem(Root + "月相/盈凸", false, 54)] static void Moon3() => Moon(0.375f);
        [MenuItem(Root + "月相/滿月", false, 55)] static void Moon4() => Moon(0.5f);
        [MenuItem(Root + "月相/虧凸", false, 56)] static void Moon5() => Moon(0.625f);
        [MenuItem(Root + "月相/下弦", false, 57)] static void Moon6() => Moon(0.75f);
        [MenuItem(Root + "月相/殘月", false, 58)] static void Moon7() => Moon(0.875f);

        static void Moon(float? cycle)
        {
            MoonPhase.CycleOverride = cycle;
            MoonPhase.Get(out float k, out bool waxing);
            Debug.Log($"[Weather] 月相：亮 {k:P0}・{(waxing ? "盈" : "虧")}{(cycle.HasValue ? "（測試）" : "（真的）")}");
        }

        [MenuItem(Root + "用台北座標查一次真的天氣", false, 60)]
        static void FetchTaipei()
        {
            if (!Application.isPlaying || WeatherService.Instance == null) { Debug.LogWarning("[Weather] 先按 Play"); return; }
            WeatherService.Override = null;
            WeatherService.Instance.DebugFetchAt(25.03f, 121.56f);
            Debug.Log("[Weather] 已送出查詢，幾秒後用「顯示目前天氣」看結果");
        }

        [MenuItem(Root + "顯示目前天氣", false, 61)]
        static void Log() => Debug.Log($"[Weather] 目前：{WeatherService.Current}・{(WeatherService.IsNight ? "晚上" : "白天")}　狀態：{WeatherService.Status}");

        static void Set(WeatherKind kind)
        {
            if (!Application.isPlaying) { Debug.LogWarning("[Weather] 先按 Play"); return; }
            WeatherService.Override = kind;
            Log();
        }
    }
}
