using System;
using BlockPet.Feed;
using BlockPet.Hand;
using BlockPet.UI.TopBar;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlockPet.UI.Home
{
    /// <summary>
    /// 進化流程（設計文件 5.17 ④-2、⑤，2026-11-14）：
    /// - 滿 100 張：點寵物（HandController）或進化條（EvoBarView）→ Request()：用營地照片算出型／主色／副色，
    ///   Firebase 交易寫 Rooms/{營地}/evolution（別人先點了就用那個結果）→ 播進化動畫；點的人那台記圖鑑。
    /// - 其他成員：第一次看到進化後的寵物時補播一次（每人一次，記在手機上）。
    /// - 80～99 張：寵物旁邊發光的剪影（預告的一句話在寵物泡泡，HandController）。
    /// - 牧羊犬照型換圖（一般＝黑、極致＝茶、彩虹＝花）；小丑魚一般＝fish00、極致＝fish01、彩虹＝fish02。
    /// 執行時自動建立，只在首頁顯示。
    /// </summary>
    public class EvolutionFlow : MonoBehaviour
    {
        const float DesignW = 390f, DesignH = 772f;
        const string PrefsSeen = "BlockPet.Evo.Seen.";
        const float OkAfter = 1.2f; // 破開後幾秒出現「好」

        static readonly Color Ink = new Color(0x3A / 255f, 0x2E / 255f, 0x22 / 255f);
        static readonly Color Paper = new Color(1f, 248f / 255f, 236f / 255f);
        static readonly Color Yellow = new Color(0xF6 / 255f, 0xC9 / 255f, 0x45 / 255f);
        static readonly Color YellowEdge = new Color(0xD9 / 255f, 0xA9 / 255f, 0x2C / 255f);

        static EvolutionFlow _instance;

        /// <summary>進化動畫正在播。</summary>
        public static bool Playing => _instance != null && _instance._playing;

        Canvas _canvas;
        CanvasGroup _group;
        RectTransform _root, _anim, _design, _petRt, _glowRt, _textRt, _okRt;
        Image _dim, _pet, _glow, _flash, _silhouette;
        TMP_Text _title, _sub;
        TMP_FontAsset _font;
        bool _playing, _claiming;
        float _t;
        // 敲光繭（2026-12-06）：敲開之前寵物、字、「好」都不出現
        TapReveal _reveal;
        Image _halo;
        bool _cracked;
        float _openedAt;
        string _playRoom;
        FirebaseManager.EvolutionRecord _rec;
        // 畫面 B（圖鑑新增）等畫面 A 按「好」之後才顯示（設計文件 5.17 ④-2 第 4 點：一次只顯示一個畫面）
        FirebaseManager.DexRecordResult? _pendingDex;
        string _pendingDexType;
        string _pendingDexSeries;
        string _pendingDexKey; // 營地＋進化時間：敲到一半換營地也留著，回來看完再跳（2026-12-06）
        EvoBarView _hookedBar;
        PageManager _pages;
        CameraUIManager _cameraUI;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (_instance != null) return;
            var go = new GameObject("EvolutionFlow (runtime)", typeof(RectTransform));
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<EvolutionFlow>();
        }

        /// <summary>
        /// 按「✦ 進化」：可以進化就先確認（2026-12-07，5.17 ④-2）「要讓 ○○ 進化嗎？…」→「進化」／「再等等」。
        /// 已經進化、還不夠 100 張、正在處理中都不做。
        /// </summary>
        public static void Request() => _instance?.AskThenRequest();

        void AskThenRequest()
        {
            var pcm = PetCollectionManager.Instance;
            if (pcm == null || _claiming || _playing || PetCollectionManager.IsEvolved || !EvolutionRules.CanEvolve(pcm.FedCount)) return;
            if (BlockPet.UI.Common.PetDialog.IsOpen) return;
            string name = pcm.GetPetDisplayName();
            BlockPet.UI.Common.PetDialog.Ask($"要讓 {name} 進化嗎？", "進化只有一次，之後長相就固定了",
                new[] { "進化", "再等等" }, i => { if (i == 0) DoRequest(); });
        }

        void Awake()
        {
            _font = BlockPet.UI.Decorate.DecorateSkin.Load()?.font;
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 13; // 首頁旅行彈出（12）之上，相簿／拍立得等全頁畫面之下
            gameObject.AddComponent<GraphicRaycaster>();
            _group = gameObject.AddComponent<CanvasGroup>();
            _root = (RectTransform)transform;
            EvoBarView.IsEvolved = () => PetCollectionManager.IsEvolved;
            FirebaseManager.OnEvolutionChanged += OnEvolutionChanged;
            BuildSilhouette();
            BuildAnim();
        }

        void OnDestroy()
        {
            FirebaseManager.OnEvolutionChanged -= OnEvolutionChanged;
            if (_hookedBar != null) _hookedBar.OnEvolveRequested -= Request;
            if (_instance == this) _instance = null;
        }

        void OnEvolutionChanged()
        {
            if (_hookedBar != null) _hookedBar.Refresh();
        }

        bool IsHome()
        {
            if (_pages == null) _pages = FindObjectOfType<PageManager>(true);
            if (_cameraUI == null) _cameraUI = FindObjectOfType<CameraUIManager>(true);
            return (_cameraUI == null || _cameraUI.CurrentMode == UIMode.Home) && _pages != null && _pages.IsHomePageActive;
        }

        // ─── 每一格 ─────────────────────────────────────────────────────

        void Update()
        {
            var fb = FirebaseManager.Instance;
            HookEvoBar();
            bool home = IsHome();
            _group.alpha = home || _playing ? 1f : 0f;
            _group.blocksRaycasts = _playing;

            var rec = fb != null ? fb.CurrentEvolution : null;
            ApplyLook(rec);

            if (_playing)
            {
                if (fb == null || fb.RoomId != _playRoom) { Finish(false); return; } // 換空間：不播了
                Animate();
                return;
            }

            // 別人進化的：第一次看到時補播（每人一次）。
            // 換主角（2026-12-07）：換上來之前就進化過的寵物不補播，直接記成看過。
            if (rec != null && home && fb != null && !string.IsNullOrEmpty(fb.RoomId)
                && PlayerPrefs.GetString(PrefsSeen + fb.RoomId, "") != rec.at.ToString())
            {
                if (fb.MainSince > 0 && rec.at < fb.MainSince) PlayerPrefs.SetString(PrefsSeen + fb.RoomId, rec.at.ToString());
                else Play(rec);
            }

            UpdateSilhouette(home && rec == null);
        }

        void HookEvoBar()
        {
            if (_hookedBar != null) return;
            var top = FindObjectOfType<TopBarView>(true);
            if (top == null || top.EvoBar == null) return;
            _hookedBar = top.EvoBar;
            _hookedBar.OnEvolveRequested += Request;
            _hookedBar.Refresh();
        }

        Sprite _shellSprite;

        void ApplyLook(FirebaseManager.EvolutionRecord rec)
        {
            var pet = AIController.Instance;
            if (pet == null) return;
            if (pet.GetComponent<BlockPet.Decoration.PetFurnitureVisits>() == null) pet.gameObject.AddComponent<BlockPet.Decoration.PetFurnitureVisits>();
            var look = pet.GetComponent<EvolvedLook>();
            if (look == null) look = pet.gameObject.AddComponent<EvolvedLook>();
            // 動畫播完才換樣子（播的時候寵物還是原本的樣子）
            look.Record = _playing ? null : rec;
        }

        // ─── 進化 ──────────────────────────────────────────────────────

        void DoRequest()
        {
            var fb = FirebaseManager.Instance;
            var pcm = PetCollectionManager.Instance;
            if (fb == null || pcm == null || _claiming || _playing || PetCollectionManager.IsEvolved) return;
            if (!EvolutionRules.CanEvolve(pcm.FedCount)) return;
            _claiming = true;
            string room = fb.RoomId;
            var result = EvolutionRules.Decide(pcm.Palette(), pcm.LastFed());
            int days = DaysRaised(pcm);
            fb.ClaimEvolution(result, (rec, mine) =>
            {
                _claiming = false;
                if (rec == null || fb.RoomId != room) { Debug.LogWarning("[Evolution] 進化沒有寫進營地（網路或 Firebase 規則）"); return; }
                Play(rec);
                if (!mine) return;
                var entry = new DexEntry { evolvedAt = rec.at, days = days, palette = (int[])rec.palette.Clone() };
                var main = fb.PetView(fb.MainPetId);
                string series = DexRules.SeriesForBreed(main != null ? main.breed : 0); // 狗記牧羊犬、魚記小丑魚（2026-12-10）
                fb.RecordDex(series, rec.type, entry, fb.MainPetId, r =>
                {
                    if (!r.isNewCell) return;
                    if (_playing || FirebaseManager.Instance?.RoomId != room) { _pendingDex = r; _pendingDexType = rec.type; _pendingDexSeries = series; _pendingDexKey = room + "@" + rec.at; } // 等「好」
                    else BlockPet.UI.Dex.DexScreen.ShowNew(series, rec.type, r);
                });
            });
        }

        /// <summary>養了幾天：這隻寵物的第一張照片到現在。</summary>
        static int DaysRaised(PetCollectionManager pcm)
        {
            var first = pcm.FirstPhoto(); // 這隻寵物的第一張（2026-12-07 多寵物）
            if (first == null || !DateTime.TryParse(first.timestamp, out var t)) return 0;
            return Mathf.Max(0, (int)(DateTime.Now - t).TotalDays);
        }

        // ─── 動畫（約 2.5 秒，【暫定，待美術】）────────────────────────

        void Play(FirebaseManager.EvolutionRecord rec)
        {
            var fb = FirebaseManager.Instance;
            // 同一個結果已經在敲了（監聽比交易回呼先到）：不要重來，不然敲的次數歸零
            if (_playing && _rec != null && rec != null && _rec.at == rec.at && _playRoom == (fb != null ? fb.RoomId : null)) return;
            _rec = rec;
            _playRoom = fb != null ? fb.RoomId : null;
            _playing = true;
            _t = 0f;
            var sr = AIController.Instance != null ? AIController.Instance.GetComponentInChildren<SpriteRenderer>() : null;
            _pet.sprite = sr != null ? sr.sprite : null;
            _shellSprite = _pet.sprite;
            // 敲開後現身的是進化後的品種與型：PetBreeds.ArtIndex 決定圖。
            int breed = fb != null ? fb.CurrentBreed : 0;
            var evolved = BlockPet.UI.PetBreedArt.ForLook(breed, rec.type);
            if (evolved != null) _pet.sprite = evolved;
            _glow.enabled = false;
            _pet.enabled = false; // 敲開才現身
            _pet.color = Color.white;
            _reveal.Shell.sprite = _shellSprite;
            _reveal.Shell.enabled = _shellSprite != null;
            _cracked = false;
            _openedAt = 0f;
            _reveal.Begin(() => EvolvedLook.CrackLightFor(_rec, Time.unscaledTime), () => { _cracked = true; _openedAt = _t; });
            _title.text = EvolutionRules.ResultTitle(rec.type);
            _sub.text = rec.type == DexRules.Rainbow ? "五種顏色都有" : $"偏{PetPreferences.Categories[Mathf.Clamp(rec.main, 0, 4)]}";
            _silhouette.enabled = false;
            _anim.gameObject.SetActive(true);
            Animate();
        }

        void Animate()
        {
            _t += Time.unscaledDeltaTime;
            float k = _root.rect.width / DesignW;
            float top = (Screen.height - Screen.safeArea.yMax) * (_canvas.scaleFactor > 0f ? 1f / _canvas.scaleFactor : 1f);
            _design.localScale = Vector3.one * k;
            _design.anchoredPosition = new Vector2(0f, -top);

            _dim.color = new Color(20f / 255f, 24f / 255f, 14f / 255f, 0.6f * Mathf.Clamp01(_t / 0.3f));
            if (!_cracked)
            {
                // 敲光繭中：光暈脈動，越敲越亮（TapReveal 自己管殼和裂痕）
                float inten = TapRevealRules.Intensity(_reveal.TapCount);
                float pulse = 0.5f + 0.5f * Mathf.Sin(_t * 4f);
                _halo.enabled = true;
                _halo.color = new Color(1f, 1f, 0.9f, (0.2f + 0.25f * inten + 0.1f * pulse) * Mathf.Clamp01(_t / 0.3f));
                _pet.enabled = false;
                _flash.color = new Color(1f, 1f, 1f, 0f);
                _title.alpha = _sub.alpha = 0f;
                _okRt.gameObject.SetActive(false);
                return;
            }
            // 第 20 下之後：白光一閃 → 寵物現身彈跳 → 字淡入 → 「好」
            float u = _t - _openedAt;
            _halo.enabled = false;
            float flash = u < 0.1f ? u / 0.1f : Mathf.Clamp01(1f - (u - 0.1f) / 0.3f);
            _flash.color = new Color(1f, 1f, 1f, flash);
            _pet.enabled = _pet.sprite != null && u >= 0.1f;
            float bounce = u > 0.1f && u < 1.1f ? Mathf.Abs(Mathf.Sin((u - 0.1f) * Mathf.PI * 2f)) * 18f : 0f;
            _petRt.anchoredPosition = new Vector2(0f, -280f + bounce);
            _pet.color = Color.white;
            float textA = Mathf.Clamp01((u - 0.2f) / 0.5f);
            _title.alpha = _sub.alpha = textA;
            _okRt.gameObject.SetActive(u >= OkAfter);
        }

        void Finish(bool seen)
        {
            var fb = FirebaseManager.Instance;
            if (seen && _rec != null && !string.IsNullOrEmpty(_playRoom))
            {
                PlayerPrefs.SetString(PrefsSeen + _playRoom, _rec.at.ToString());
                PlayerPrefs.Save();
            }
            _playing = false;
            _reveal.Hide();
            _halo.enabled = false;
            _anim.gameObject.SetActive(false);
            // 圖鑑新增：同一個營地、同一次進化看完才跳；敲到一半離開就留著等回來
            if (seen && _pendingDex.HasValue && _rec != null && _pendingDexKey == _playRoom + "@" + _rec.at)
            {
                BlockPet.UI.Dex.DexScreen.ShowNew(_pendingDexSeries ?? DexRules.DefaultSeries, _pendingDexType, _pendingDex.Value);
                _pendingDex = null;
                _pendingDexType = null;
                _pendingDexSeries = null;
                _pendingDexKey = null;
            }
            if (seen && AIController.Instance != null) PetHop.Play(AIController.Instance.gameObject, 2);
            if (fb != null && fb.RoomId != _playRoom) _rec = null;
        }

        // ─── 80% 預告：發光的剪影 ──────────────────────────────────────

        void UpdateSilhouette(bool show)
        {
            var pcm = PetCollectionManager.Instance;
            var pet = AIController.Instance;
            var cam = Camera.main;
            var sr = pet != null ? pet.GetComponentInChildren<SpriteRenderer>() : null;
            bool on = show && LandSwitcher.ViewingMainLand && pcm != null && sr != null && sr.enabled && sr.sprite != null && cam != null
                      && EvolutionRules.ShowPreview(pcm.FedCount) && !BlockPet.UI.TopBar.DecorModeSettings.IsDecorating;
            _silhouette.enabled = on;
            if (!on) return;
            var r = EvolutionRules.Decide(pcm.Palette(), pcm.LastFed());
            var color = r.type == DexRules.Rainbow
                ? EvolvedLook.TintFor(new FirebaseManager.EvolutionRecord { type = DexRules.Rainbow }, Time.unscaledTime)
                : Color.Lerp(Color.white, EvolvedLook.CategoryColors[r.main], 0.6f);
            float pulse = 0.4f + 0.4f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime / 1.6f * Mathf.PI * 2f));
            _silhouette.sprite = sr.sprite;
            _silhouette.color = new Color(color.r, color.g, color.b, pulse);
            // 放在寵物左邊，和寵物一樣大
            var b = sr.bounds;
            Vector2 a = cam.WorldToScreenPoint(b.min), z = cam.WorldToScreenPoint(b.max);
            float px = _canvas.scaleFactor > 0f ? 1f / _canvas.scaleFactor : 1f;
            var size = new Vector2(Mathf.Abs(z.x - a.x), Mathf.Abs(z.y - a.y)) * px;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, cam.WorldToScreenPoint(b.center), null, out var local);
            var rt = _silhouette.rectTransform;
            rt.sizeDelta = size;
            rt.anchoredPosition = local - _root.rect.min - new Vector2(size.x * 0.95f, 0f);
            rt.localScale = new Vector3(sr.flipX ? -1f : 1f, 1f, 1f);
        }

        // ─── 建立 ──────────────────────────────────────────────────────

        void BuildSilhouette()
        {
            var rt = NewRect(_root, "Silhouette");
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            _silhouette = rt.gameObject.AddComponent<Image>();
            _silhouette.preserveAspect = true;
            _silhouette.raycastTarget = false;
            _silhouette.material = WhiteMaterial();
            _silhouette.enabled = false;
        }

        void BuildAnim()
        {
            _anim = NewRect(_root, "Evolve");
            Stretch(_anim);
            _dim = _anim.gameObject.AddComponent<Image>();
            _dim.raycastTarget = true; // 播的時候擋住後面
            _design = NewRect(_anim, "Design");
            _design.anchorMin = _design.anchorMax = new Vector2(0.5f, 1f);
            _design.pivot = new Vector2(0.5f, 1f);
            _design.sizeDelta = new Vector2(DesignW, DesignH);

            _glowRt = Place(_design, "Glow", 0, 0, 240, 210);
            _glowRt.anchorMin = _glowRt.anchorMax = new Vector2(0.5f, 1f);
            _glowRt.pivot = new Vector2(0.5f, 0.5f);
            _glowRt.anchoredPosition = new Vector2(0f, -280f);
            _glow = _glowRt.gameObject.AddComponent<Image>();
            _glow.preserveAspect = true;
            _glow.raycastTarget = false;
            _glow.material = WhiteMaterial();

            _petRt = Place(_design, "Pet", 0, 0, 200, 175);
            _petRt.anchorMin = _petRt.anchorMax = new Vector2(0.5f, 1f);
            _petRt.pivot = new Vector2(0.5f, 0.5f);
            _pet = _petRt.gameObject.AddComponent<Image>();
            _pet.preserveAspect = true;
            _pet.raycastTarget = false;

            // 光繭（2026-12-06）：圓形光暈＋寵物白色剪影當殼，連點 20 下敲開
            var haloRt = Place(_design, "Halo", 0, 0, 210, 210);
            haloRt.anchorMin = haloRt.anchorMax = new Vector2(0.5f, 1f);
            haloRt.pivot = new Vector2(0.5f, 0.5f);
            haloRt.anchoredPosition = new Vector2(0f, -280f);
            _halo = UIShapes.AddRounded(haloRt.gameObject, new Color(1f, 1f, 0.9f, 0.35f), 105f);
            _halo.raycastTarget = false;
            _halo.enabled = false;
            _reveal = TapReveal.Create(_anim, _design, new Vector2(0f, -280f), new Vector2(240f, 210f), "敲開牠！", _font);
            _reveal.Shell.material = WhiteMaterial();

            _textRt = Place(_design, "Text", 0, 400, DesignW, 70);
            _title = Label(_textRt, 0, 0, DesignW, 34, "", 26, Color.white);
            _sub = Label(_textRt, 0, 38, DesignW, 22, "", 15, new Color(1f, 1f, 1f, 0.85f));

            _okRt = Place(_design, "OK", (DesignW - 200f) / 2f, 490, 200, 53);
            UIShapes.AddRounded(Place(_okRt, "Edge", 0, 3, 200, 50).gameObject, YellowEdge, 15).raycastTarget = false;
            var fill = UIShapes.AddRounded(Place(_okRt, "Fill", 0, 0, 200, 50).gameObject, Yellow, 15);
            Label(_okRt, 0, 0, 200, 50, "好", 16, Ink);
            var b = _okRt.gameObject.AddComponent<Button>();
            b.targetGraphic = fill;
            b.onClick.AddListener(() => Finish(true));

            var flashRt = NewRect(_anim, "Flash");
            Stretch(flashRt);
            _flash = flashRt.gameObject.AddComponent<Image>();
            _flash.raycastTarget = false;
            _flash.color = new Color(1f, 1f, 1f, 0f);
            _anim.gameObject.SetActive(false);
        }

        static Material _white;

        /// <summary>把圖畫成純白（剪影、光暈）：UI/Default 改不了，用頂點色乘在白色上——這裡用 Sprites 的 "GUI/Text Shader" 只取 alpha。</summary>
        static Material WhiteMaterial()
        {
            if (_white != null) return _white;
            var sh = Shader.Find("GUI/Text Shader");
            if (sh == null) return null;
            _white = new Material(sh) { hideFlags = HideFlags.DontSave };
            return _white;
        }

        TMP_Text Label(RectTransform parent, float left, float top, float w, float h, string value, float size, Color color)
        {
            var t = Place(parent, "Text", left, top, w, h).gameObject.AddComponent<TextMeshProUGUI>();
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
    }
}
