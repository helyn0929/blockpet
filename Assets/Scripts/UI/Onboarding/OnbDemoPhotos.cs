using UnityEngine;

namespace BlockPet.UI.Onboarding
{
    /// <summary>
    /// 新手導覽的範例照片（2026-12-10 使用者決定）：不給相機／相簿權限時，先用這幾張孵蛋、餵寵物。
    /// 有美術時放在 Resources/Onboarding/DemoPhotos/demo_0～demo_4（任何大小，不用勾 Read/Write）；
    /// 沒有就用程式畫的佔位圖（自然、美食、城市、寵物、生活）。每次都回傳新的貼圖，用的人負責 Destroy。
    /// </summary>
    public static class OnbDemoPhotos
    {
        public const int Count = 5;
        const int N = 256;

        public static Texture2D Make(int i)
        {
            i = ((i % Count) + Count) % Count;
            var art = Resources.Load<Texture2D>("Onboarding/DemoPhotos/demo_" + i);
            if (art != null) return Copy(art);
            return Draw(i);
        }

        public static Texture2D[] MakeAll()
        {
            var a = new Texture2D[Count];
            for (int i = 0; i < Count; i++) a[i] = Make(i);
            return a;
        }

        /// <summary>匯入的圖通常不能讀像素；照片辨識、存相簿都要讀，所以先畫到一張可讀的貼圖。</summary>
        static Texture2D Copy(Texture2D src)
        {
            var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32);
            var prev = RenderTexture.active;
            Graphics.Blit(src, rt);
            RenderTexture.active = rt;
            var tex = new Texture2D(src.width, src.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            return tex;
        }

        // ─── 佔位圖 ─────────────────────────────────────────────

        static Texture2D Draw(int i)
        {
            var px = new Color[N * N];
            switch (i)
            {
                case 0: // 自然：藍天、太陽、綠色山丘
                    Gradient(px, C(0x9FD3F2), C(0xE6F4FB));
                    Circle(px, 190, 196, 30, C(0xFFD966));
                    Circle(px, 70, -60, 150, C(0x8CC97A));
                    Circle(px, 210, -90, 150, C(0x6FB35E));
                    break;
                case 1: // 美食：木桌、盤子、蛋糕
                    Gradient(px, C(0xE8B98A), C(0xF6DEC2));
                    Circle(px, 128, 118, 92, C(0xFFFFFF));
                    Circle(px, 128, 118, 78, C(0xF4EFE6));
                    Rect(px, 82, 90, 92, 52, C(0xF2C6A0));
                    Rect(px, 82, 136, 92, 14, C(0xF7F2EA));
                    Circle(px, 128, 162, 12, C(0xE0474C));
                    break;
                case 2: // 城市：黃昏、樓房
                    Gradient(px, C(0xF2A97E), C(0xB9A7DB));
                    Rect(px, 14, 0, 50, 140, C(0x5B5F86));
                    Rect(px, 70, 0, 44, 190, C(0x4A4E73));
                    Rect(px, 120, 0, 60, 120, C(0x666A92));
                    Rect(px, 186, 0, 56, 168, C(0x50547A));
                    for (int y = 20; y < 170; y += 26)
                        for (int x = 80; x < 108; x += 16) Rect(px, x, y, 8, 10, C(0xFFE08A));
                    break;
                case 3: // 寵物：小狗的頭
                    Gradient(px, C(0xF7E3C3), C(0xFCF4E6));
                    Circle(px, 78, 176, 30, C(0x8A5A3B));
                    Circle(px, 178, 176, 30, C(0x8A5A3B));
                    Circle(px, 128, 120, 74, C(0xC98F62));
                    Circle(px, 128, 96, 34, C(0xF1D9BE));
                    Circle(px, 100, 136, 8, C(0x2E2320));
                    Circle(px, 156, 136, 8, C(0x2E2320));
                    Circle(px, 128, 106, 10, C(0x2E2320));
                    break;
                default: // 生活：粉色桌面、咖啡杯
                    Gradient(px, C(0xF4C9D2), C(0xFBEAEE));
                    Circle(px, 128, 96, 70, C(0xFFFFFF));
                    Rect(px, 92, 86, 72, 80, C(0xFFFFFF));
                    Circle(px, 170, 130, 20, C(0xFFFFFF));
                    Circle(px, 170, 130, 10, C(0xF4C9D2));
                    Rect(px, 98, 150, 60, 12, C(0x8B5E3C));
                    break;
            }
            var tex = new Texture2D(N, N, TextureFormat.RGB24, false);
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        static Color C(int hex) => new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f);

        /// <summary>下到上的漸層（y=0 是底）。</summary>
        static void Gradient(Color[] px, Color bottom, Color top)
        {
            for (int y = 0; y < N; y++)
            {
                var c = Color.Lerp(bottom, top, y / (float)(N - 1));
                for (int x = 0; x < N; x++) px[y * N + x] = c;
            }
        }

        static void Circle(Color[] px, int cx, int cy, int r, Color c)
        {
            for (int y = Mathf.Max(0, cy - r); y < Mathf.Min(N, cy + r + 1); y++)
                for (int x = Mathf.Max(0, cx - r); x < Mathf.Min(N, cx + r + 1); x++)
                {
                    int dx = x - cx, dy = y - cy;
                    if (dx * dx + dy * dy <= r * r) px[y * N + x] = c;
                }
        }

        static void Rect(Color[] px, int x0, int y0, int w, int h, Color c)
        {
            for (int y = Mathf.Max(0, y0); y < Mathf.Min(N, y0 + h); y++)
                for (int x = Mathf.Max(0, x0); x < Mathf.Min(N, x0 + w); x++) px[y * N + x] = c;
        }
    }
}
