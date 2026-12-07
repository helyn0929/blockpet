using BlockPet.Hand;
using BlockPet.Polaroid;
using BlockPet.Travel;
using BlockPet.UI.Polaroid;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlockPet.UI.Travel
{
    /// <summary>
    /// 寄明信片共用的圖（設計文件 5.21）：
    /// - 紀念合照：寵物回家帶回的對方營地明信片＋我們寵物貼圖＋對方郵戳（2026-12-07 取代自動產生的風景明信片）。
    /// - 營地郵戳：線條頭像＋營地自己選的顏色＋營地名＋日期（寄出的明信片、紀念合照、護照都用）。
    /// - 明信片圖（整張拍立得 JPG）裡照片那一塊的 uv（小拍立得、帶回來的明信片只露照片）。
    /// - 舊營地（還沒有新版營地資料）的上色：地圖、面板、在那邊畫面沿用。
    /// </summary>
    public static class PostcardArt
    {
        public static readonly Color[] FriendPetTint = { new Color(0.8f, 0.8f, 0.8f), new Color(1f, 0.82f, 0.72f), new Color(0.7f, 0.8f, 1f), new Color(0.85f, 1f, 0.78f), new Color(0.78f, 0.95f, 1f) };
        public static readonly Color[] FriendSceneTint = { new Color(0.95f, 0.95f, 0.9f), new Color(1f, 0.95f, 0.85f), new Color(0.85f, 0.95f, 1f), new Color(1f, 1f, 0.92f), new Color(0.9f, 1f, 0.95f) };
        public static readonly Color PostmarkRed = new Color(201f / 255f, 60f / 255f, 50f / 255f, 0.9f);


        /// <summary>明信片 JPG（整張拍立得 354 × 431）裡照片那一塊（318 正方形）的 uv。</summary>
        public static Rect PhotoUv()
        {
            float w = PolaroidRules.CardW, h = PolaroidRules.CardH;
            return new Rect(PolaroidRules.PhotoX / w, 1f - (PolaroidRules.PhotoY + PolaroidRules.PhotoSize) / h,
                            PolaroidRules.PhotoSize / w, PolaroidRules.PhotoSize / h);
        }

        /// <summary>
        /// 紀念合照（5.21 ⑥-2，2026-12-07）：對方的營地明信片（整張拍立得 JPG）＋我們寵物的貼圖固定在照片右下（約照片寬 1/3）
        /// ＋右上蓋對方營地的郵戳和日期。回到家那一刻畫好、存成 JPG 就固定，之後對方換明信片或郵戳都不會變。
        /// </summary>
        public static byte[] RenderMemorial(byte[] campJpg, Sprite pet, string stampArt, string stampColor, string camp, long at)
        {
            if (campJpg == null || campJpg.Length == 0) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGB24, false);
            if (!tex.LoadImage(campJpg)) { Object.Destroy(tex); return null; }
            var skin = TravelSkin.Load();
            var pc = PostcardSkin.Load();
            int k = PolaroidScreen.PostcardScale;
            int w = Mathf.RoundToInt(PolaroidRules.CardW * k), h = Mathf.RoundToInt(PolaroidRules.CardH * k);
            try
            {
                return PolaroidExport.RenderUI(w, h, holder =>
                {
                    var card = PUI.Stretch(holder, "Card");
                    var raw = card.gameObject.AddComponent<RawImage>();
                    raw.texture = tex;
                    float px = PolaroidRules.PhotoX * k, py = PolaroidRules.PhotoY * k, ps = PolaroidRules.PhotoSize * k;
                    if (pet != null)
                    {
                        float s = ps * PostcardRules.MemorialPetFraction, pad = 8f * k;
                        var img = PUI.Place(card, "Pet", px + ps - s - pad, py + ps - s - pad, s, s).gameObject.AddComponent<Image>();
                        img.sprite = pet;
                        img.preserveAspect = true;
                        img.raycastTarget = false;
                    }
                    float ms = 84f * k;
                    CampStamp(card, pc, skin != null ? skin.font : null, px + ps - ms - 6f * k, py + 6f * k, ms, stampArt, stampColor, camp, PostcardRules.PostmarkDate(at));
                }, 85);
            }
            finally { Object.Destroy(tex); }
        }

        /// <summary>郵戳的顏色（#RRGGBB；壞掉用預設紅），蓋章感留一點透明。</summary>
        public static Color StampColor(string hex)
        {
            if (!ColorUtility.TryParseHtmlString(PostcardRules.StampColorOr(hex), out var c)) c = PostmarkRed;
            c.a = 0.92f;
            return c;
        }

        /// <summary>
        /// 營地郵戳（5.21 ⑥-5）：圓框、外圈營地名（沿上半圈排）、中間狗頭／魚頭線條、下面日期；轉 −14°，顏色營地自己選。
        /// 回傳整個郵戳（pivot 中心）。art／color 空的時候用預設（狗頭、郵戳紅）。
        /// </summary>
        public static RectTransform CampStamp(RectTransform parent, PostcardSkin pc, TMP_FontAsset font, float x, float y, float size,
                                              string art, string color, string camp, string date)
        {
            var col = StampColor(color);
            var rt = PUI.Place(parent, "CampStamp", x, y, size, size);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x + size / 2f, -(y + size / 2f));
            rt.localRotation = Quaternion.Euler(0f, 0f, 14f); // CSS rotate(-14deg)：逆時針
            UIShapes.AddRing(rt.gameObject, col, size / 2f);
            float k = size / 92f;
            // 外圈：營地名沿上半圈，一字一字排（2026-12-07 使用者決定：超過 8 個字用「…」截斷）
            string name = PostcardRules.StampName(camp);
            int n = name.Length;
            float r = 33f * k, step = Mathf.Min(20f, 130f / Mathf.Max(1, n));
            for (int i = 0; i < n; i++)
            {
                float deg = (i - (n - 1) / 2f) * step;
                var ch = PUI.Label(font, rt, 0, 0, 14f * k, 14f * k, name[i].ToString(), 10f * k, col, TextAlignmentOptions.Center);
                var cr = ch.rectTransform;
                cr.anchorMin = cr.anchorMax = cr.pivot = new Vector2(0.5f, 0.5f);
                float rad = deg * Mathf.Deg2Rad;
                cr.anchoredPosition = new Vector2(Mathf.Sin(rad) * r, Mathf.Cos(rad) * r);
                cr.localRotation = Quaternion.Euler(0f, 0f, -deg);
            }
            // 中間：線條頭像
            var sprite = pc != null ? pc.StampArt(art) : null;
            if (sprite != null)
            {
                var head = PUI.Place(rt, "Head", 46f * k - 15f * k, 28f * k, 30f * k, 30f * k).gameObject.AddComponent<Image>();
                head.sprite = sprite;
                head.preserveAspect = true;
                head.color = col;
                head.raycastTarget = false;
            }
            // 下面：日期
            PUI.Label(font, rt, 0, 60f * k, size, 14f * k, date ?? "", 9f * k, col, TextAlignmentOptions.Center);
            return rt;
        }

        /// <summary>郵戳（pc_postmark 圓框，上：營地名、下：日期；轉 −14°）。回傳整個郵戳（pivot 中心）。</summary>
        public static RectTransform Postmark(RectTransform parent, PostcardSkin pc, TMP_FontAsset font, float x, float y, float size, string camp, string date)
        {
            var rt = PUI.Place(parent, "Postmark", x, y, size, size);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x + size / 2f, -(y + size / 2f));
            rt.localRotation = Quaternion.Euler(0f, 0f, 14f); // CSS rotate(-14deg)：逆時針
            if (pc != null && pc.postmark != null) { var img = rt.gameObject.AddComponent<Image>(); img.sprite = pc.postmark; img.raycastTarget = false; }
            else UIShapes.AddRing(rt.gameObject, PostmarkRed, size / 2f).raycastTarget = false;
            float k = size / 92f;
            string shortName = camp != null && camp.Length > 6 ? camp.Substring(0, 6) : camp;
            PUI.Label(font, rt, 0, 22f * k, size, 18f * k, shortName ?? "", 11f * k, PostmarkRed, TextAlignmentOptions.Center);
            PUI.Label(font, rt, 0, 52f * k, size, 16f * k, date ?? "", 10f * k, PostmarkRed, TextAlignmentOptions.Center);
            return rt;
        }
    }
}
