using System.Collections.Generic;
using BlockPet.Decoration;
using BlockPet.Travel;
using UnityEngine;
using UnityEngine.UI;

namespace BlockPet.UI.Travel
{
    // 在那邊：看對方真的營地（設計文件 5.21 ⑥-3，2026-12-07）
    // - 只有寵物待在對方營地的 30 分鐘內能打開（Phase＝There；時間到自動關掉）。
    // - 對方目前那個空間的底圖：白天／晚上跟著自己手機的時間（5.20：各自看自己的），晚上換夜晚版底圖＋月亮（5.20 ⑦）。
    // - 家具照對方擺的位置（CampFriendView/{對方}/layout，只有好友讀得到），用底圖座標（CampGrid.ToBackground）；不顯示照片貼紙、拍立得、手牌。
    // - 舊營地（還沒有新版營地資料）沿用原本的上色畫法、沒有家具。
    public partial class TravelScreen
    {
        /// <summary>滿版對方營地底圖（等比填滿，跟首頁背景一樣）；回傳底圖（家具、月亮放在它旁邊／底下）。</summary>
        RawImage BuildThereCamp(RectTransform layer, FirebaseManager.TravelTrip trip, CampArt art)
        {
            var fb = FirebaseManager.Instance;
            var profile = !_capture && fb != null ? fb.FriendProfile(trip.to) : null;
            var grid = art.real && profile != null ? CampGrid.Load(profile.scene) : null;
            bool night = grid != null && grid.nightBackground != null && BlockPet.Weather.WeatherService.IsNight;
            Texture camp = night ? grid.nightBackground.texture : art.scene;

            var bg = Stretch(layer, "Camp").gameObject.AddComponent<RawImage>();
            bg.raycastTarget = false;
            if (camp != null)
            {
                bg.texture = camp;
                bg.color = art.sceneTint;
                var fit = bg.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = (float)camp.width / Mathf.Max(1, camp.height);
                if (night && grid.moonSize > 0f)
                    CampMoon.CreateUI(bg.rectTransform, grid.moonPosition, grid.moonSize, fit.aspectRatio);
            }
            else bg.color = SceneGreen;

            if (art.real && fb != null && !_capture && camp != null)
            {
                var bgRt = bg.rectTransform;
                float ar = (float)camp.width / Mathf.Max(1, camp.height);
                fb.LoadFriendLayout(trip.to, layout =>
                {
                    if (bgRt == null || layout == null) return;
                    var g = CampGrid.Load(!string.IsNullOrEmpty(layout.scene) ? layout.scene : profile?.scene);
                    BuildThereFurniture(bgRt, g, layout, ar);
                });
            }
            return bg;
        }

        /// <summary>
        /// 把對方的家具畫在底圖上（2026-12-07 使用者決定：用跟營地一樣的底圖座標，不用螢幕比例）：
        /// CampGrid.ToBackground 把格子換成「底圖上的位置」（首頁的格子也釘在底圖上），所以兩邊看到的位置一樣。
        /// 大小、底部對齊同 DecorationLayout.PlaceSprite；遠的先畫。bgAspect＝底圖寬／高。
        /// </summary>
        void BuildThereFurniture(RectTransform bgRect, CampGrid grid, CampLayout layout, float bgAspect)
        {
            var db = DecorationManager.Instance != null ? DecorationManager.Instance.Database : null;
            if (grid == null || db == null || layout.items == null) return;

            var list = new List<(DecorationItem item, Cell anchor, float depth)>();
            foreach (var li in layout.items)
            {
                if (li == null || string.IsNullOrEmpty(li.item)) continue;
                var item = db.GetById(li.item);
                if (item == null || item.worldSprite == null || item.hangPoint) continue;
                var anchor = new Cell(li.gi, li.gj);
                int w = Mathf.Max(1, item.footprintW), d = Mathf.Max(1, item.footprintD);
                var foot = GridMath.ImagePlacement(anchor, w, d, Vector2.zero);
                list.Add((item, anchor, foot.bottom)); // 設計座標 y 越大越前面
            }
            list.Sort((a, b) => a.depth.CompareTo(b.depth));

            foreach (var (item, anchor, _) in list)
            {
                var sprite = item.worldSprite;
                int w = Mathf.Max(1, item.footprintW), d = Mathf.Max(1, item.footprintD);
                var place = GridMath.ImagePlacement(anchor, w, d, Vector2.zero, item.imageScale);
                if (!grid.ToBackground(new Vector2(place.centerX, place.bottom), out var bottom, out float pxToBg)) continue;
                float fw = place.width * pxToBg; // 佔底圖寬的比例
                float fh = sprite.bounds.size.x > 0f ? fw * sprite.bounds.size.y / sprite.bounds.size.x : fw; // 也是以底圖寬為 1
                float yBottom = 1f - bottom.y * bgAspect, yTop = yBottom + fh * bgAspect; // 換成底圖高的比例（UI 由下往上）
                var rt = new GameObject(item.itemId ?? "Item", typeof(RectTransform)).GetComponent<RectTransform>();
                rt.SetParent(bgRect, false);
                rt.anchorMin = new Vector2(bottom.x - fw / 2f, yBottom);
                rt.anchorMax = new Vector2(bottom.x + fw / 2f, yTop);
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                var img = rt.gameObject.AddComponent<Image>();
                img.sprite = sprite;
                img.raycastTarget = false;
            }
        }
    }
}
