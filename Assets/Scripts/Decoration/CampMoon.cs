using BlockPet.Weather;
using UnityEngine;

namespace BlockPet.Decoration
{
    /// <summary>
    /// 夜晚營地的月亮（2026-12-07）：圓缺照真實月相（MoonPhase）。
    /// - 由 CampBackground 在背景圖底下自動建立；位置、大小看格子表的 moonPosition／moonSize（以底圖比例表示），
    ///   所以跟著背景一起縮放（FitWidth）。
    /// - 插畫筆觸（2026-12-07 使用者要求）：米黃到淡蜜桃的漸層、紙張顆粒、邊緣微微不規則、明暗交界柔和；
    ///   外面一圈稍微錯位的暖色光暈（像水彩／膠彩疊色），再外面一層很淡的光。沒有隕石坑。
    ///   全部用程式畫（雜訊是固定種子，每次一樣）；美術出圖後可換。
    /// - 台灣在北半球：盈月（上弦）右邊亮，虧月（下弦）左邊亮。暗面只留很淡的影子，新月時幾乎看不到。
    /// - 只換圓缺，不模擬月亮升落的位置。
    /// </summary>
    public class CampMoon : MonoBehaviour
    {
        const int TexSize = 256;
        const int HaloSize = 256;
        const float HaloScale = 1.55f;
        static readonly Vector2 HaloOffset = new Vector2(-0.05f, -0.04f); // 光暈往左下偏一點（以月亮直徑為 1）
        const float GlowScale = 3.4f;

        static readonly Color CenterColor = new Color32(0xFF, 0xF4, 0xD8, 0xFF);
        static readonly Color EdgeColor = new Color32(0xF6, 0xD4, 0x9E, 0xFF);
        static readonly Color BlotColor = new Color32(0xFA, 0xE2, 0xBA, 0xFF);
        static readonly Color DarkColor = new Color32(0x3A, 0x44, 0x64, 0xFF);
        const float DarkAlpha = 0.07f; // 暗面幾乎看不到（12-07：弦月背後的圓不要太明顯）
        static readonly Color HaloColor = new Color32(0xFA, 0xE4, 0xBA, 0xFF);
        static readonly Color GlowColor = new Color32(0xFF, 0xF0, 0xC8, 0xFF);

        SpriteRenderer _moon, _halo, _glow;
        UnityEngine.UI.Image _haloImg, _glowImg; // UI 版（明信片「在那邊」畫面，2026-12-07）
        Texture2D _tex;
        Color32[] _px;
        // 不隨月相改變的部分先算好（顏色、透明度、每列的明暗交界抖動）
        Color[] _baseCol;
        float[] _baseAlpha, _u, _rowHalf, _rowJitter;
        float _R;
        float _drawnIllum = -1f;
        bool _drawnWaxing;
        float _nextCheck;

        /// <summary>建立在背景（SpriteRenderer）底下。</summary>
        public static CampMoon Create(SpriteRenderer background)
        {
            var go = new GameObject("Moon (auto)");
            go.transform.SetParent(background.transform, false);
            var m = go.AddComponent<CampMoon>();
            m.Build(background);
            return m;
        }

        void Build(SpriteRenderer bg)
        {
            _tex = NewTex(TexSize);
            _px = new Color32[TexSize * TexSize];
            Precompute();
            var moonSprite = Sprite.Create(_tex, new Rect(0, 0, TexSize, TexSize), new Vector2(0.5f, 0.5f), TexSize);
            moonSprite.hideFlags = HideFlags.DontSave;

            _glow = Child("Glow", MakeGlow(), bg, 1);
            _glow.transform.localScale = Vector3.one * GlowScale;
            _halo = Child("Halo", MakeHalo(), bg, 2);
            _halo.transform.localScale = Vector3.one * HaloScale;
            _halo.transform.localPosition = HaloOffset;
            _moon = Child("Disc", moonSprite, bg, 3);
        }

        /// <summary>
        /// UI 版（5.21 ⑥-3 在那邊畫面）：放在營地底圖（RawImage，等比填滿）底下；pos／size 同格子表（以底圖比例），
        /// bgAspect＝底圖寬／高。畫法、月相和場景裡的月亮一樣。
        /// </summary>
        public static CampMoon CreateUI(RectTransform background, Vector2 pos, float size, float bgAspect)
        {
            var go = new GameObject("Moon (UI)", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(background, false);
            float sy = size * Mathf.Max(0.01f, bgAspect); // 寬高一樣：高度佔底圖高的比例＝size × 寬／高
            rt.anchorMin = new Vector2(pos.x - size / 2f, 1f - pos.y - sy / 2f);
            rt.anchorMax = new Vector2(pos.x + size / 2f, 1f - pos.y + sy / 2f);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var m = go.AddComponent<CampMoon>();
            m._tex = NewTex(TexSize);
            m._px = new Color32[TexSize * TexSize];
            m.Precompute();
            var moonSprite = Sprite.Create(m._tex, new Rect(0, 0, TexSize, TexSize), new Vector2(0.5f, 0.5f), TexSize);
            moonSprite.hideFlags = HideFlags.DontSave;
            m._glowImg = UiChild(rt, "Glow", MakeGlow(), GlowScale, Vector2.zero);
            m._haloImg = UiChild(rt, "Halo", MakeHalo(), HaloScale, HaloOffset);
            UiChild(rt, "Disc", moonSprite, 1f, Vector2.zero);
            return m;
        }

        static UnityEngine.UI.Image UiChild(RectTransform parent, string name, Sprite sprite, float scale, Vector2 offset)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = offset;
            rt.anchorMax = Vector2.one + offset;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            rt.localScale = Vector3.one * scale;
            var img = rt.gameObject.AddComponent<UnityEngine.UI.Image>();
            img.sprite = sprite;
            img.raycastTarget = false;
            return img;
        }

        SpriteRenderer Child(string name, Sprite sprite, SpriteRenderer bg, int orderOffset)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingLayerID = bg.sortingLayerID;
            sr.sortingOrder = bg.sortingOrder + orderOffset;
            return sr;
        }

        /// <summary>放到底圖上的位置。pos＝(0,0) 左上、(1,1) 右下；size＝月亮直徑佔底圖寬度的比例。</summary>
        public void Place(Sprite background, Vector2 pos, float size)
        {
            if (background == null) return;
            var b = background.bounds; // 背景的本地座標（父物件縮放會一起套上）
            transform.localPosition = new Vector3(b.min.x + pos.x * b.size.x, b.max.y - pos.y * b.size.y, 0f);
            transform.localScale = Vector3.one * (size * b.size.x);
        }

        void OnEnable() => _nextCheck = 0f;

        void Update()
        {
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + (MoonPhase.CycleOverride.HasValue ? 0.2f : 60f); // 月相變很慢，一分鐘看一次
            MoonPhase.Get(out float k, out bool waxing);
            if (Mathf.Abs(k - _drawnIllum) < 0.002f && waxing == _drawnWaxing) return;
            Draw(k, waxing);
            // 光暈跟著亮面變：滿月最明顯，弦月淡很多，新月幾乎沒有（12-07）
            var halo = new Color(HaloColor.r, HaloColor.g, HaloColor.b, 0.30f * Mathf.Pow(k, 1.6f));
            var glow = new Color(GlowColor.r, GlowColor.g, GlowColor.b, 0.24f * Mathf.Pow(k, 1.3f));
            if (_halo != null) _halo.color = halo;
            if (_glow != null) _glow.color = glow;
            if (_haloImg != null) _haloImg.color = halo;
            if (_glowImg != null) _glowImg.color = glow;
        }

        // ─── 月亮本體 ───────────────────────────────────────────────

        void Precompute()
        {
            int n = TexSize * TexSize;
            _baseCol = new Color[n];
            _baseAlpha = new float[n];
            _u = new float[n];
            _rowHalf = new float[TexSize];
            _rowJitter = new float[TexSize];
            _R = TexSize * 0.5f - 6f; // 留邊給不規則的邊緣
            float c = TexSize * 0.5f - 0.5f;

            for (int y = 0; y < TexSize; y++)
            {
                float v = (y - c) / _R;
                _rowHalf[y] = Mathf.Sqrt(Mathf.Max(0f, 1.05f * 1.05f - v * v)); // 1.05：比手繪的邊（最多 1.035）大一點，新月時上下兩端才不會露出亮線
                _rowJitter[y] = (Fbm(v * 3f + 5f, 1.7f, 23) - 0.5f) * 0.08f * _rowHalf[y]; // 明暗交界像筆刷一樣微微抖（上下兩端不抖，新月才不會露出細線）
                for (int x = 0; x < TexSize; x++)
                {
                    int i = y * TexSize + x;
                    float u = (x - c) / _R;
                    float r = Mathf.Sqrt(u * u + v * v);
                    _u[i] = u;

                    float edge = 1f + (Fbm(u * 2.2f + 7f, v * 2.2f + 3f, 11) - 0.5f) * 0.07f; // 手繪的邊
                    float disc = Mathf.Clamp01((edge - r) * _R / 2.2f + 0.5f);

                    Color col = Color.Lerp(CenterColor, EdgeColor, SmoothStep(0.15f, 1.05f, r));
                    float blot = Mathf.Clamp01((Fbm(u * 3.2f + 1f, v * 3.2f + 9f, 31) - 0.45f) * 1.6f);
                    col = Color.Lerp(col, BlotColor, blot * 0.5f);
                    float grain = Fbm(u * 16f, v * 16f, 41) - 0.5f; // 紙張顆粒
                    col *= 1f + grain * 0.10f;

                    _baseCol[i] = col;
                    _baseAlpha[i] = disc * (1f + grain * 0.25f);
                }
            }
        }

        void Draw(float k, bool waxing)
        {
            _drawnIllum = k;
            _drawnWaxing = waxing;
            float cosI = 2f * k - 1f; // 相位角的 cos（1＝滿月、-1＝新月）

            for (int y = 0; y < TexSize; y++)
            {
                // 明暗交界：每一列的半寬 × cos(相位角)；盈月右邊亮、虧月左邊亮
                float xt = -_rowHalf[y] * cosI + _rowJitter[y];
                for (int x = 0; x < TexSize; x++)
                {
                    int i = y * TexSize + x;
                    float a0 = _baseAlpha[i];
                    if (a0 <= 0f) { _px[i] = new Color32(0, 0, 0, 0); continue; }
                    float side = waxing ? _u[i] : -_u[i];
                    float lit = Mathf.Clamp01((side - xt) * _R / 6f + 0.5f); // 柔和的交界
                    Color col = Color.Lerp(DarkColor, _baseCol[i], lit);
                    col.a = Mathf.Clamp01(a0 * Mathf.Lerp(DarkAlpha, 1f, lit));
                    _px[i] = col;
                }
            }
            _tex.SetPixels32(_px);
            _tex.Apply(false);
        }

        // ─── 光暈 ───────────────────────────────────────────────────

        /// <summary>稍微不規則、帶顆粒的一圈暖色光暈（白色，顏色由 SpriteRenderer.color 決定）。</summary>
        static Sprite MakeHalo()
        {
            var tex = NewTex(HaloSize);
            var px = new Color32[HaloSize * HaloSize];
            float c = HaloSize * 0.5f - 0.5f, half = HaloSize * 0.5f;
            for (int y = 0; y < HaloSize; y++)
                for (int x = 0; x < HaloSize; x++)
                {
                    float u = (x - c) / half, v = (y - c) / half;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float edge = 0.92f + (Fbm(u * 2.5f + 2f, v * 2.5f + 8f, 51) - 0.5f) * 0.08f;
                    float a = Mathf.Clamp01((edge - r) / 0.16f) * (0.75f + 0.25f * (1f - r));
                    a = Mathf.Clamp01(a * (1f + (Fbm(u * 12f, v * 12f, 61) - 0.5f) * 0.35f));
                    px[y * HaloSize + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            return ToSprite(tex, px, HaloSize);
        }

        static Sprite MakeGlow()
        {
            const int n = 128;
            var tex = NewTex(n);
            var px = new Color32[n * n];
            float c = n * 0.5f - 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / (n * 0.5f);
                    float a = Mathf.Clamp01(1f - r);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * a * 255f));
                }
            return ToSprite(tex, px, n);
        }

        // ─── 工具 ───────────────────────────────────────────────────

        static Texture2D NewTex(int n) => new Texture2D(n, n, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.DontSave,
        };

        static Sprite ToSprite(Texture2D tex, Color32[] px, int n)
        {
            tex.SetPixels32(px);
            tex.Apply(false, true);
            var s = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
            s.hideFlags = HideFlags.DontSave;
            return s;
        }

        static float SmoothStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        /// <summary>固定種子的值雜訊（0～1），三層疊加。</summary>
        static float Fbm(float x, float y, int seed) =>
            0.5f * VNoise(x, y, seed) + 0.3f * VNoise(x * 2.03f, y * 2.03f, seed + 1) + 0.2f * VNoise(x * 4.1f, y * 4.1f, seed + 2);

        static float VNoise(float x, float y, int seed)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            float sx = fx * fx * (3f - 2f * fx), sy = fy * fy * (3f - 2f * fy);
            float a = Hash(ix, iy, seed), b = Hash(ix + 1, iy, seed);
            float c = Hash(ix, iy + 1, seed), d = Hash(ix + 1, iy + 1, seed);
            float top = a + (b - a) * sx, bottom = c + (d - c) * sx;
            return top + (bottom - top) * sy;
        }

        static float Hash(int ix, int iy, int seed)
        {
            unchecked
            {
                uint n = (uint)ix * 374761393u + (uint)iy * 668265263u + (uint)seed * 982451653u;
                n = (n ^ (n >> 13)) * 1274126177u;
                return ((n ^ (n >> 16)) & 0xffffu) / 65535f;
            }
        }

        void OnDestroy()
        {
            if (_tex != null) Destroy(_tex);
        }
    }
}
