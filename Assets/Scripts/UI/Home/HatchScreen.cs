using BlockPet.Feed;
using BlockPet.Hand;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlockPet.UI.Home
{
    /// <summary>
    /// 新空間開蛋（2026-11-15，docs/superpowers/specs/2026-11-15-new-room-egg-hatch-design.md）：
    /// 開房間的人餵第一張照片 → <see cref="EggHatchFlow"/> 抽品種、寫進房間 → 這個畫面。
    /// 暖色暗背景（徑向 #6B4A2E → #2A1E14）；蛋 130 × 150 搖 1.4 秒 → 裂開 →「孵出來了！」→ 寵物 180 × 170 上下輕跳 → 品種名 34 →「好」。
    /// 其他家人不播（使用者決定）。裂開素材還沒有，先用蛋放大淡出＋兩片碎片飛開＋白光。
    /// </summary>
    public class HatchScreen : MonoBehaviour
    {
        const float DesignW = 390f, DesignH = 772f;
        const float ShakeEnd = 1.4f, CrackEnd = 1.8f, RevealEnd = 2.4f;
        static readonly Color Ink = new Color32(0x3A, 0x2E, 0x22, 0xFF);
        static readonly Color Yellow = new Color32(0xF6, 0xC9, 0x45, 0xFF);
        static readonly Color YellowEdge = new Color32(0xD9, 0xA9, 0x2C, 0xFF);
        static readonly Color Inner = new Color32(0x6B, 0x4A, 0x2E, 0xFF);
        static readonly Color Outer = new Color32(0x2A, 0x1E, 0x14, 0xFF);

        static HatchScreen _instance;

        /// <summary>開蛋畫面開著（首頁的餵食泡泡先不要冒出來）。</summary>
        public static bool IsOpen => _instance != null && _instance._open;

        /// <summary>新手導覽：敲蛋提示「點蛋 20 下，把牠敲出來！還剩 N 下」、按鈕「幫牠取名字」（2026-12-10）。</summary>
        public static bool OnboardingMode;

        /// <summary>按下按鈕看完了（新手導覽接著去寵物取名）。</summary>
        public static event System.Action OnClosed;

        public static void Show(int breed)
        {
            if (_instance == null)
            {
                var go = new GameObject("HatchScreen (runtime)", typeof(RectTransform));
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<HatchScreen>();
            }
            _instance.Play(breed);
        }

        RectTransform _root, _design, _eggRt, _petRt, _okRt, _shardL, _shardR;
        Image _egg, _pet, _flash;
        CanvasGroup _titleGroup, _nameGroup, _okGroup;
        TMP_Text _name, _okText;
        TMP_FontAsset _font;
        bool _open;
        float _t;
        // 敲蛋（2026-12-06）：連點 20 下才破開；破開前時間軸停住。待開記錄讓中途關掉 App 下次再出現
        const string PrefsPending = "BlockPet.Hatch.Pending.";
        static readonly Color CrackInk = new Color(0x5A / 255f, 0x40 / 255f, 0x2A / 255f);
        TapReveal _reveal;
        bool _cracked;
        float _openedAt;
        string _room;

        /// <summary>這個營地有沒有「開蛋畫面還沒按好」的蛋；有的話回傳品種。</summary>
        public static bool TryGetPending(string room, out int breed)
        {
            breed = -1;
            if (string.IsNullOrEmpty(room) || !PlayerPrefs.HasKey(PrefsPending + room)) return false;
            breed = PlayerPrefs.GetInt(PrefsPending + room, -1);
            return breed >= 0;
        }

        /// <summary>刪掉待開記錄（過期了）。</summary>
        public static void ClearPending(string room)
        {
            if (string.IsNullOrEmpty(room)) return;
            PlayerPrefs.DeleteKey(PrefsPending + room);
            PlayerPrefs.Save();
        }

        void Awake()
        {
            _font = BlockPet.UI.Decorate.DecorateSkin.Load()?.font;
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 14; // 進化畫面（13）之上
            gameObject.AddComponent<GraphicRaycaster>();
            _root = (RectTransform)transform;
            Build();
            gameObject.SetActive(false);
        }

        void Play(int breed)
        {
            _pet.sprite = PetBreedArt.For(breed);
            _pet.enabled = _pet.sprite != null;
            _egg.enabled = false; // 殼改由 TapReveal 顯示
            _reveal.Shell.sprite = PetBreedArt.Egg();
            _reveal.Shell.enabled = _reveal.Shell.sprite != null;
            _name.text = PetBreeds.Name(breed);
            _okText.text = OnboardingMode ? "幫牠取名字" : "好";
            _reveal.HintFor = OnboardingMode ? BlockPet.Onboarding.OnboardingRules.TapHint : (System.Func<int, string>)null;
            _room = FirebaseManager.Instance != null ? FirebaseManager.Instance.RoomId : null;
            if (!string.IsNullOrEmpty(_room)) { PlayerPrefs.SetInt(PrefsPending + _room, breed); PlayerPrefs.Save(); }
            _t = 0f;
            _cracked = false;
            _openedAt = 0f;
            _open = true;
            gameObject.SetActive(true);
            _reveal.Begin(() => CrackInk, () => { _cracked = true; _openedAt = _t; }); // 蛋的裂痕不透顏色（深色，蛋圖是淺色）
            Tick();
        }

        /// <summary>按「好」：看完了，刪掉待開記錄。</summary>
        void Close()
        {
            if (!string.IsNullOrEmpty(_room)) { PlayerPrefs.DeleteKey(PrefsPending + _room); PlayerPrefs.Save(); }
            Hide();
            OnClosed?.Invoke();
        }

        /// <summary>關掉但不算看過（換營地）：待開記錄留著，回到那個營地再出現。</summary>
        void Hide()
        {
            _open = false;
            _reveal.Hide();
            gameObject.SetActive(false);
        }

        void Update()
        {
            if (!_open) return;
            var fb = FirebaseManager.Instance;
            if (fb == null || fb.RoomId != _room) { Hide(); return; }
            _t += Time.unscaledDeltaTime;
            Tick();
        }

        void Tick()
        {
            if (_cracked) { Animate(_t - _openedAt + ShakeEnd); return; } // 破開後接原本的碎片、白光、揭曉
            float k = _root.rect.width > 0f ? _root.rect.width / DesignW : 1f;
            _design.localScale = Vector3.one * k;
            _shardL.gameObject.SetActive(false);
            _shardR.gameObject.SetActive(false);
            _flash.color = new Color(1f, 1f, 1f, 0f);
            _petRt.localScale = Vector3.zero;
            _titleGroup.alpha = _nameGroup.alpha = _okGroup.alpha = 0f;
            _okGroup.interactable = _okGroup.blocksRaycasts = false;
        }

        void Animate(float t)
        {
            float k = _root.rect.width > 0f ? _root.rect.width / DesignW : 1f;
            _design.localScale = Vector3.one * k;

            // 1. 蛋搖（越搖越大）
            float shake = Mathf.Clamp01(t / ShakeEnd);
            float amp = Mathf.Lerp(4f, 12f, shake);
            float rock = t < ShakeEnd ? Mathf.Sin(t * Mathf.PI * 2f / 0.35f) * amp : 0f;
            _eggRt.localRotation = Quaternion.Euler(0f, 0f, rock);

            // 2. 裂開：蛋放大淡出、兩片碎片飛開、白光
            float crack = Mathf.Clamp01((t - ShakeEnd) / (CrackEnd - ShakeEnd));
            _eggRt.localScale = Vector3.one * (1f + 0.15f * crack);
            _egg.color = new Color(1f, 1f, 1f, 1f - crack);
            bool shards = t >= ShakeEnd && t < RevealEnd;
            _shardL.gameObject.SetActive(shards);
            _shardR.gameObject.SetActive(shards);
            float fly = Mathf.Clamp01((t - ShakeEnd) / (RevealEnd - ShakeEnd));
            _shardL.anchoredPosition = new Vector2(-30f - 90f * fly, -300f + 60f * fly - 120f * fly * fly);
            _shardR.anchoredPosition = new Vector2(30f + 90f * fly, -300f + 60f * fly - 120f * fly * fly);
            _shardL.localRotation = Quaternion.Euler(0f, 0f, 200f * fly);
            _shardR.localRotation = Quaternion.Euler(0f, 0f, -200f * fly);
            var sc = new Color(1f, 1f, 1f, 1f - fly);
            _shardL.GetComponent<Image>().color = sc;
            _shardR.GetComponent<Image>().color = sc;
            float flash = t < ShakeEnd ? 0f : Mathf.Clamp01(1f - Mathf.Abs(t - (ShakeEnd + 0.2f)) / 0.25f);
            _flash.color = new Color(1f, 1f, 1f, 0.8f * flash);

            // 3. 揭曉：寵物彈出來、字和按鈕淡入；之後上下輕跳
            float pop = Mathf.Clamp01((t - CrackEnd) / 0.35f);
            float s = pop <= 0f ? 0f : pop < 1f ? EaseOutBack(pop) : 1f;
            _petRt.localScale = Vector3.one * s;
            float bob = t > CrackEnd + 0.35f ? Mathf.Abs(Mathf.Sin((t - CrackEnd) * Mathf.PI / 0.8f)) * 8f : 0f;
            _petRt.anchoredPosition = new Vector2(0f, -300f + bob);
            float text = Mathf.Clamp01((t - CrackEnd) / (RevealEnd - CrackEnd));
            _titleGroup.alpha = text;
            _nameGroup.alpha = Mathf.Clamp01((t - CrackEnd - 0.2f) / 0.4f);
            _okGroup.alpha = Mathf.Clamp01((t - RevealEnd) / 0.3f);
            _okGroup.interactable = _okGroup.blocksRaycasts = t >= RevealEnd;
        }

        static float EaseOutBack(float x)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            float u = x - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        // ─── 建畫面 ─────────────────────────────────────────────────────

        void Build()
        {
            var bg = NewRect(_root, "Background");
            Stretch(bg);
            var bgImg = bg.gameObject.AddComponent<RawImage>();
            bgImg.texture = RadialTexture(Inner, Outer);
            bgImg.raycastTarget = true; // 擋住後面

            _design = NewRect(_root, "Design");
            _design.anchorMin = _design.anchorMax = new Vector2(0.5f, 1f);
            _design.pivot = new Vector2(0.5f, 1f);
            _design.sizeDelta = new Vector2(DesignW, DesignH);

            // 柔光
            var glow = Centered(_design, "Glow", 0f, -300f, 260f, 260f);
            var glowImg = glow.gameObject.AddComponent<RawImage>();
            glowImg.texture = RadialTexture(new Color(1f, 0.9f, 0.6f, 0.45f), new Color(1f, 0.9f, 0.6f, 0f));
            glowImg.raycastTarget = false;

            _titleGroup = Group(Place(_design, "Title", 0, 150, DesignW, 30), out var titleRt);
            Label(titleRt, "孵出來了！", 20, Color.white);

            _eggRt = Centered(_design, "Egg", 0f, -375f, 130f, 150f);
            _eggRt.pivot = new Vector2(0.5f, 0f); // 以底部為軸搖
            _egg = _eggRt.gameObject.AddComponent<Image>();
            _egg.preserveAspect = true;
            _egg.raycastTarget = false;

            _reveal = TapReveal.Create(_root, _design, new Vector2(0f, -300f), new Vector2(130f, 150f), "敲開蛋！", _font);

            _shardL = Centered(_design, "ShardL", -30f, -300f, 34f, 26f);
            UIShapes.AddRounded(_shardL.gameObject, Color.white, 8f).raycastTarget = false;
            _shardR = Centered(_design, "ShardR", 30f, -300f, 30f, 24f);
            UIShapes.AddRounded(_shardR.gameObject, Color.white, 8f).raycastTarget = false;

            _petRt = Centered(_design, "Pet", 0f, -300f, 180f, 170f);
            _pet = _petRt.gameObject.AddComponent<Image>();
            _pet.preserveAspect = true;
            _pet.raycastTarget = false;

            _nameGroup = Group(Place(_design, "Name", 0, 400, DesignW, 46), out var nameRt);
            _name = Label(nameRt, "", 34, Color.white);

            _okGroup = Group(Place(_design, "OK", (DesignW - 200f) / 2f, 490, 200, 53), out _okRt);
            UIShapes.AddRounded(Place(_okRt, "Edge", 0, 3, 200, 50).gameObject, YellowEdge, 15).raycastTarget = false;
            var fill = UIShapes.AddRounded(Place(_okRt, "Fill", 0, 0, 200, 50).gameObject, Yellow, 15);
            var okLabel = Place(_okRt, "Label", 0, 0, 200, 50);
            _okText = Label(okLabel, "好", 16, Ink);
            var b = _okRt.gameObject.AddComponent<Button>();
            b.targetGraphic = fill;
            b.onClick.AddListener(Close);

            var flashRt = NewRect(_root, "Flash");
            Stretch(flashRt);
            _flash = flashRt.gameObject.AddComponent<Image>();
            _flash.raycastTarget = false;
            _flash.color = new Color(1f, 1f, 1f, 0f);
        }

        static Texture2D RadialTexture(Color inner, Color outer)
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n - 0.5f, dy = (y + 0.5f) / n - 0.5f;
                    float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / 0.6f);
                    px[y * n + x] = Color.Lerp(inner, outer, d);
                }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        CanvasGroup Group(RectTransform rt, out RectTransform outRt)
        {
            outRt = rt;
            var g = rt.gameObject.AddComponent<CanvasGroup>();
            g.alpha = 0f;
            return g;
        }

        TMP_Text Label(RectTransform parent, string value, float size, Color color)
        {
            var rt = NewRect(parent, "Text");
            Stretch(rt);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (_font != null) t.font = _font;
            t.text = value;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            t.enableWordWrapping = false;
            return t;
        }

        static RectTransform NewRect(Transform parent, string name)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        static RectTransform Place(Transform parent, string name, float left, float top, float w, float h)
        {
            var rt = NewRect(parent, name);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(left, -top);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        /// <summary>以設計稿頂部中間為原點、中心點擺放（y 往下是負的）。</summary>
        static RectTransform Centered(Transform parent, string name, float x, float y, float w, float h)
        {
            var rt = NewRect(parent, name);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }
    }
}
