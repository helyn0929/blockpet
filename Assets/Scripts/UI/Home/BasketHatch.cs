using System;
using BlockPet.Feed;
using BlockPet.UI.Common;
using UnityEngine;

namespace BlockPet.UI.Home
{
    /// <summary>
    /// 孵蛋籃的蛋（設計 5.24、5.18 ⓪，2026-12-07）：商店買完「現在孵」、圖鑑蛋籃「孵這顆」都走這裡。
    /// 蛋放到第 1 塊地當主角；只有一塊地時原本的寵物去休息，有空地就搬過去；地都滿了問要讓誰休息還是去蓋地。
    /// 魚最多 10 隻。
    /// </summary>
    public static class BasketHatch
    {
        public static void Hatch(FirebaseManager.BasketEgg egg, Action<bool> done = null)
        {
            var fb = FirebaseManager.Instance;
            if (fb == null || egg == null) { done?.Invoke(false); return; }
            fb.HatchBasketEgg(egg, null, (ok, why) => Handle(egg, ok, why, done));
        }

        static void Handle(FirebaseManager.BasketEgg egg, bool ok, string why, Action<bool> done)
        {
            var fb = FirebaseManager.Instance;
            if (ok)
            {
                PetDialog.Toast(FirebaseManager.EggName(egg.egg) + "放到第 1 塊地了，餵一張照片就會開始孵");
                var pm = UnityEngine.Object.FindObjectOfType<PageManager>(true);
                pm?.ShowHomePage();
                LandSwitcher.Show(PetRosterRules.MainLand);
                done?.Invoke(true);
                return;
            }
            if (why == "fish") { PetDialog.Toast($"魚最多 {PetRosterRules.FishCap} 隻"); done?.Invoke(false); return; }
            if (why == "full" && fb != null)
            {
                string main = fb.PetView(fb.MainPetId)?.DisplayName ?? "寵物";
                PetDialog.Ask("地都滿了", $"新的蛋要放到第 1 塊地。要讓 {main} 去休息，還是去商店多蓋一塊地？",
                    new[] { $"讓 {main} 去休息", "去商店蓋一塊地", "先不要" }, pick =>
                    {
                        if (pick == 0) fb.HatchBasketEgg(egg, "", (ok2, why2) => Handle(egg, ok2, why2, done));
                        else
                        {
                            if (pick == 1) BlockPet.UI.Market.MarketScreenController.OpenAt(FirebaseManager.MeadowEnvId);
                            done?.Invoke(false);
                        }
                    });
                return;
            }
            PetDialog.Toast(string.IsNullOrEmpty(why) ? "沒有成功，請再試一次" : why);
            done?.Invoke(false);
        }

        /// <summary>剛買的蛋在蛋籃裡的那一顆（自己買的、這種蛋、最新的）；還沒同步到回 null。</summary>
        public static FirebaseManager.BasketEgg NewestOf(string eggType)
        {
            var fb = FirebaseManager.Instance;
            if (fb == null) return null;
            FirebaseManager.BasketEgg best = null;
            string me = fb.GetUserId();
            foreach (var b in fb.Basket)
            {
                if (b.egg != eggType || b.legacy) continue;
                if (best == null || (b.by == me && (best.by != me || b.at >= best.at)) || (best.by != me && b.at >= best.at)) best = b;
            }
            return best;
        }
    }
}
