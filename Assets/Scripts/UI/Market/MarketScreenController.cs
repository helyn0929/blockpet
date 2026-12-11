using System.Collections.Generic;
using BlockPet.Decoration;
using BlockPet.Hand;
using BlockPet.Outfit;
using BlockPet.UI.Home;
using BlockPet.UI.Room;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BlockPet.UI.Market
{
    /// <summary>
    /// 商店（設計文件 5.11；設計稿「商店 A 營地試擺」MarketA.dc.html、A-2 寵物蛋）：
    /// - 2026-12-11 改成圖鑑式版面（設計文件 5.11 ①）：米色底，頂部同圖鑑（距安全區域頂端 12、高 48：返回、「商店」、
    ///   「金幣是營地共用的」、金幣膠囊），營地試擺是頂部下面的一張卡（14, 68）362 × 236、圓角 18。
    /// - 試擺卡：營地預覽。家具／環境放進虛線框「試擺」（可拖曳），寵物在旁邊說喜不喜歡；寵物蛋放在窩裡搖。
    ///   卡裡沿用原本 390 × 330 預覽的座標，整塊往左上移 (−14, −50) 再裁成卡片（設計稿 MarketA 也是這樣做）。
    /// - 下方（沒有底板）：家具／環境／穿搭／寵物蛋四個分頁（2026-11-06：「裝飾」「道具」刪除；復活改成在復活視窗直接付金幣；
    ///   11-07 新增「穿搭」：寵物穿戴的東西，只是打扮、不影響數值，見 OutfitRules），三欄商品卡；最下方購買列。
    /// - 全部用空間金幣買（FirebaseManager.SpendRoomCoins），買過的記在 Rooms/{roomId}/shop。
    ///   家具買過後「去擺放」→ 回首頁進佈置模式直接開始擺。
    /// 介面在執行時以 390×772 設計座標建立：從安全區域頂端開始（不會被動態島擋到），下方延伸到底部，依螢幕寬度等比縮放。
    /// 由「BlockPet/Build Market Screen」掛到 MarketPage，並關掉舊的商店頁。
    /// </summary>
    public class MarketScreenController : MonoBehaviour
    {
        const float DesignW = 390f;
        const float PreviewH = 330f;           // 卡片裡預覽層的高度（沿用原本座標）
        const float PreviewCardX = 14f, PreviewCardY = 68f, PreviewCardW = 362f, PreviewCardH = 236f;
        const float PreviewShiftX = -14f, PreviewShiftY = -50f; // 預覽層在卡片裡的位置（設計稿 MarketA）
        const float HeaderTop = 12f, HeaderH = 48f; // 頂部：距安全區域頂端 12、高 48（同圖鑑）
        const float PanelTop = PreviewCardY + PreviewCardH + 12f; // 316：分頁列從卡片下方 12 開始
        const float ListTop = 44f + 10f;       // 分頁列 44＋下方 10 之後是商品清單
        const float BuyBarH = 88f;
        const float GridGap = 10f;
        const float PadX = 14f;
        const float CardW = (DesignW - PadX * 2f - GridGap * 2f) / 3f;
        // 穿搭試穿：寵物放大置中（設計稿還沒畫，先放在預覽中間）
        const float OutfitPetW = 168f, OutfitPetH = 145f;
        const float OutfitPetX = (DesignW - OutfitPetW) / 2f, OutfitPetY = 104f;

        static readonly Color Ink = Hex(0x3A2E22);
        static readonly Color Paper = Hex(0xFFF8EC);
        static readonly Color Card = Hex(0xFFFCF4);
        static readonly Color Line = Hex(0xE2D6C0);
        static readonly Color Divider = Hex(0xEFE6D4);
        static readonly Color Muted = Hex(0x6B5D4E);
        static readonly Color Muted2 = Hex(0x8A6A4E);
        static readonly Color Yellow = Hex(0xF6C945);
        static readonly Color YellowEdge = Hex(0xD9A92C);
        static readonly Color Green = Hex(0x6FA45F);
        static readonly Color GreenEdge = Hex(0x4A7A3F);
        static readonly Color Coral = Hex(0xE86B4F);
        static readonly Color CoralEdge = Hex(0xB44A33);
        static readonly Color Grass = Hex(0x8FA868);
        static readonly Color PageBg = Hex(0xF3EBDD);
        static readonly Color TabTrack = Hex(0xE9DFCC);
        static readonly Color NoteText = Hex(0x8A7A66);

        [Header("Style")]
        [SerializeField] HandSkin skin;
        [Tooltip("營地圖（預覽背景）")]
        [SerializeField] Texture background;
        [SerializeField] Sprite[] petSprites;
        [Tooltip("Assets/Art/UI/Market/Sprites 全部（依檔名找）")]
        [SerializeField] List<Sprite> sprites = new List<Sprite>();
        [SerializeField] int sortingOrder = 32;

        [Header("Links")]
        [SerializeField] PageManager pageManager;
        [Tooltip("商店家具的 DecorationItem（itemId 與商品 id 相同）")]
        [SerializeField] DecorationDatabase decorationDatabase;
        [SerializeField] RoomEditorController roomEditor;

        class CardView
        {
            public MarketEntry entry;
            public RectTransform rt;
            public Image ring;
        }

        // 狀態
        MarketTab _tab = MarketTab.Furniture;
        readonly Dictionary<MarketTab, int> _sel = new Dictionary<MarketTab, int>
        {
            { MarketTab.Furniture, 0 }, { MarketTab.Environment, 0 }, { MarketTab.Outfit, 0 }, { MarketTab.Egg, 0 },
        };
        Dictionary<string, int> _owned = new Dictionary<string, int>();
        bool _busy;
        int _coins = int.MinValue;
        float _nextPoll;
        float _popT;

        // 版面
        Canvas _canvas;
        RectTransform _root, _top, _panel, _viewport, _content, _buyBar;
        float _lastW = -1f, _lastH = -1f;
        Rect _lastSafe;
        bool _dirty = true;
        float _k = 1f;

        // 預覽
        RectTransform _placeLayer, _eggLayer, _outfitLayer;
        RectTransform _outfitPet, _outfitWear, _outfitTag;
        TMP_Text _outfitTagText;
        RectTransform _placePet, _eggImgRt;
        GameObject _eggNest;
        Image _placePetImg, _tryImg, _eggImg;
        RectTransform _tryBox;
        Image _tryDash;
        TMP_Text _tryLabel;
        RectTransform _bubble;
        TMP_Text _bubbleText;
        TMP_Text _previewNote;

        // 頂部
        TMP_Text _coinText;
        RectTransform _coinPill;
        TMP_Text _sharedNote;

        // 面板
        readonly List<GameObject> _tabOn = new List<GameObject>();
        readonly List<TMP_Text> _tabTexts = new List<TMP_Text>();
        TMP_Text _section, _sectionRight;
        RectTransform _grid;
        RectTransform _footNote;
        TMP_Text _footText;
        readonly List<CardView> _cards = new List<CardView>();

        // 購買列
        TMP_Text _buyName, _buyDesc;
        RectTransform _btnMain, _btnSecond;
        Image _btnMainBg, _btnMainEdge, _btnMainBorder, _btnSecondBg, _btnSecondBorder;
        TMP_Text _btnMainText, _btnSecondText;
        Image _btnMainCoin, _btnSecondCoin;
        Button _btnMainButton, _btnSecondButton;

        // 提示
        RectTransform _toast;
        CanvasGroup _toastGroup;
        TMP_Text _toastText;
        float _toastUntil;

        // ─── Lifecycle ─────────────────────────────────────────────────

        void Awake()
        {
            if (pageManager == null) pageManager = FindObjectOfType<PageManager>(true);
            if (roomEditor == null) roomEditor = FindObjectOfType<RoomEditorController>(true);
            HideOldMarket();
            Build();
        }

        /// <summary>
        /// 舊商店頁的介面（TopBar、PetPreviewPanel、CategoryTabBar、ShopScrollView…）還掛在 MarketPage 底下，
        /// 舊的腳本雖然關掉了，畫面元件還是開著，新版沒蓋滿時就會露出來。新版是自己的 Canvas，不在這底下，全部關掉即可（不刪除）。
        /// </summary>
        void HideOldMarket()
        {
            foreach (Transform child in transform)
                if (child.gameObject.activeSelf) child.gameObject.SetActive(false);
        }

        void OnEnable()
        {
            if (_canvas != null) _canvas.gameObject.SetActive(true);
            _busy = false;
            _coins = int.MinValue;
            _toastGroup.alpha = 0f;
            RefreshSharedNote();
            ApplyPendingItem();
            LoadOwned();
            FirebaseManager.Instance?.StartOutfit();
            FirebaseManager.OnOutfitChanged += OnOutfitChanged;
            ShowTab(_tab);
        }

        void OnDisable()
        {
            FirebaseManager.OnOutfitChanged -= OnOutfitChanged;
            if (_canvas != null) _canvas.gameObject.SetActive(false);
        }

        /// <summary>營地寵物的穿著變了（自己或其他成員換穿）：穿搭分頁重畫。</summary>
        void OnOutfitChanged()
        {
            if (_tab == MarketTab.Outfit) ShowTab(_tab);
        }

        void OnDestroy()
        {
            if (_canvas != null) Destroy(_canvas.gameObject);
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            Relayout();

            if (Time.unscaledTime >= _nextPoll)
            {
                _nextPoll = Time.unscaledTime + 0.25f;
                int coins = EconomyManager.Instance != null ? EconomyManager.Instance.CurrentMoney : 0;
                if (coins != _coins)
                {
                    _coins = coins;
                    _coinText.text = coins.ToString("N0");
                    float w = _coinText.GetPreferredValues(_coinText.text).x + 6f + 16f + 5f + 10f;
                    _coinPill.sizeDelta = new Vector2(w, 30f);
                    _coinPill.anchoredPosition = new Vector2(DesignW - 12f - w, _coinPill.anchoredPosition.y);
                    LayoutSharedNote();
                }
            }

            // 寵物上下跳（mBob 2.4s 8px）、蛋左右搖（mWob ±6°）、新選的東西彈出（mPop 0.3s）、虛線框閃（mDash 1.6s）
            float t = Time.unscaledTime;
            float bob = 8f * (0.5f - 0.5f * Mathf.Cos(t / 2.4f * Mathf.PI * 2f));
            _placePet.anchoredPosition = new Vector2(52f, -128f + bob);
            _outfitPet.anchoredPosition = new Vector2(OutfitPetX, -(OutfitPetY - bob));
            _eggImgRt.localRotation = Quaternion.Euler(0f, 0f, 6f * Mathf.Sin(t / 2.4f * Mathf.PI * 2f));
            _popT = Mathf.Min(1f, _popT + dt / 0.3f);
            float pop = Mathf.Lerp(0.6f, 1f, 1f - (1f - _popT) * (1f - _popT));
            _tryImg.rectTransform.localScale = Vector3.one * pop;
            _bubble.localScale = Vector3.one * pop;
            _outfitWear.localScale = Vector3.one * Mathf.Lerp(0.85f, 1f, pop);
            _tryDash.color = new Color(1f, 1f, 1f, Mathf.Lerp(1f, 0.45f, 0.5f - 0.5f * Mathf.Cos(t / 1.6f * Mathf.PI * 2f)));

            _toastGroup.alpha = Mathf.MoveTowards(_toastGroup.alpha, Time.unscaledTime < _toastUntil ? 1f : 0f, dt / 0.2f);
        }

        // ─── 資料 ──────────────────────────────────────────────────────

        void LoadOwned()
        {
            var fb = FirebaseManager.Instance;
            if (fb == null) return;
            fb.GetRoomShop(owned =>
            {
                if (this == null) return;
                _owned = owned ?? new Dictionary<string, int>();
                ShowTab(_tab);
            });
        }

        void RefreshSharedNote()
        {
            // 2026-12-11 固定文字（設計 5.11 ①）：放營地名字會太長、撞到金幣膠囊
            _sharedNote.text = "金幣是營地共用的";
        }

        static bool IsLandEntry(MarketEntry e) => e != null && e.id == FirebaseManager.LandItemId;

        static bool LandsFull()
        {
            var fb = FirebaseManager.Instance;
            return fb != null && !BlockPet.Feed.PetRosterRules.CanAddLand(fb.Lands.Count);
        }

        bool Owned(MarketEntry e) => e != null && _owned.TryGetValue(e.id, out var n) && n > 0;
        int OwnedCount(string id)
        {
            // 蛋：數蛋籃（新買的紀錄＋以前買的數量，2026-12-04）
            if (BlockPet.Feed.EggRules.IsBasketEgg(id))
            {
                var fb = FirebaseManager.Instance;
                if (fb == null) return 0;
                int c = 0;
                foreach (var b in fb.Basket) if (b.egg == id) c++;
                return c;
            }
            return _owned.TryGetValue(id, out var n) ? n : 0;
        }
        bool Locked(MarketEntry e) =>
            e != null && (e.tab == MarketTab.Outfit ? StateOf(e) == OutfitState.NotOnSale
                                                    : !string.IsNullOrEmpty(e.requires) && !_owned.ContainsKey(e.requires));

        // ─── 穿搭 ──────────────────────────────────────────────────────

        static IReadOnlyDictionary<string, string> Worn =>
            FirebaseManager.Instance != null ? FirebaseManager.Instance.WornOutfit : new Dictionary<string, string>();

        OutfitState StateOf(MarketEntry e) =>
            OutfitRules.StateOf(OutfitArt.Get(e?.id), Owned(e), Worn, System.DateTime.Now);

        MarketEntry Current
        {
            get
            {
                var list = MarketCatalog.InTab(_tab, PetKind(_tab));
                if (list.Count == 0) return null;
                return list[Mathf.Clamp(_sel[_tab], 0, list.Count - 1)];
            }
        }

        // ─── 分頁與商品 ────────────────────────────────────────────────

        void ShowTab(MarketTab tab)
        {
            _tab = tab;
            for (int i = 0; i < _tabOn.Count; i++)
            {
                bool on = i == (int)tab;
                _tabOn[i].SetActive(on);
                _tabTexts[i].color = on ? Ink : Muted2;
            }

            foreach (var c in _cards) Destroy(c.rt.gameObject);
            _cards.Clear();
            var list = MarketCatalog.InTab(tab, PetKind(tab));
            // 家具左上紅色愛心＝這隻寵物現在喜歡（5.18 ⑤；進化後依主色會換）
            var likes = PetFurnitureVisits.CurrentLikes();
            foreach (var e in list) if (e.tab == MarketTab.Furniture) e.petLikes = BlockPet.Feed.FurnitureLikeRules.Likes(likes, e.id);
            for (int i = 0; i < list.Count; i++) _cards.Add(BuildCard(list[i], i));

            int slots = MarketCatalog.Slots(_owned);
            int placed = DecorationManager.Instance != null ? DecorationManager.Instance.PlacedCount : 0;
            switch (tab)
            {
                case MarketTab.Furniture:
                    _section.text = "營地家具";
                    _sectionRight.text = $"營地空位 {Mathf.Max(0, slots - placed)} / {slots}";
                    break;
                case MarketTab.Environment:
                    _section.text = "營地環境";
                    _sectionRight.text = "新環境可以放更多家具";
                    break;
                case MarketTab.Outfit:
                    _section.text = PetName() + " 的穿搭";
                    _sectionRight.text = "只是打扮，不影響數值";
                    break;
                default:
                    _section.text = "寵物蛋";
                    _sectionRight.text = $"1 顆 {list[0].price:N0} 金幣";
                    break;
            }

            if (tab == MarketTab.Egg)
            {
                var have = new List<string>();
                foreach (var e in list) if (OwnedCount(e.id) > 0) have.Add($"{e.name} {OwnedCount(e.id)} 顆");
                _footText.text = "・買到的蛋要餵照片才會孵化，進化方向看你餵什麼\n・這個空間有：" + (have.Count > 0 ? string.Join("、", have) : "還沒有蛋");
                SetFootCard(true);
                _footNote.gameObject.SetActive(true);
            }
            else if (tab == MarketTab.Outfit)
            {
                // 清單下方一段說明（12 Bold #6B5D4E，不放白卡）
                _footText.text = "穿搭只是打扮：隨時可以穿上、脫下，不影響進化、愛心和金幣。寵物身體的長相還是靠餵照片決定。";
                SetFootCard(false);
                _footNote.gameObject.SetActive(true);
            }
            else _footNote.gameObject.SetActive(false);

            _dirty = true;
            Select(_sel[tab]);
        }

        void SetFootCard(bool card)
        {
            foreach (Transform c in _footNote)
                if (c.name == "Shadow" || c.name == "Fill") c.gameObject.SetActive(card);
        }

        void Select(int index)
        {
            var list = MarketCatalog.InTab(_tab, PetKind(_tab));
            if (list.Count == 0) return;
            index = Mathf.Clamp(index, 0, list.Count - 1);
            _sel[_tab] = index;
            for (int i = 0; i < _cards.Count; i++) _cards[i].ring.enabled = i == index;
            var e = list[index];
            _popT = 0f;
            UpdatePreview(e);
            UpdateBuyBar(e);
        }

        void UpdatePreview(MarketEntry e)
        {
            bool place = _tab == MarketTab.Furniture || _tab == MarketTab.Environment;
            _placeLayer.gameObject.SetActive(place);
            _eggLayer.gameObject.SetActive(_tab == MarketTab.Egg);
            _outfitLayer.gameObject.SetActive(_tab == MarketTab.Outfit);
            _eggNest.SetActive(true);
            _bubble.gameObject.SetActive(_tab != MarketTab.Egg);
            if (_tab == MarketTab.Outfit) { UpdateOutfitPreview(e); return; }
            var sprite = SpriteOf(e);
            string pet = PetName();

            if (place)
            {
                _tryImg.sprite = sprite;
                _tryLabel.text = _tab == MarketTab.Environment ? "環境預覽" : (Owned(e) ? "已擁有" : "試擺");
                float lw = _tryLabel.GetPreferredValues(_tryLabel.text).x + 16f;
                ((RectTransform)_tryLabel.transform.parent).sizeDelta = new Vector2(lw, 18f);
                _bubbleText.text = e.petLikes ? pet + "：好喜歡！" : (Locked(e) ? pet + "：那是什麼？" : pet + "：嗯…還好");
                SetBubble(34f, 86f, 56f);
                _previewNote.gameObject.SetActive(false);
            }
            else
            {
                _eggImg.sprite = sprite;
                _previewNote.text = "孵出來的樣子每次都不一樣，之後靠餵照片決定進化";
                _previewNote.gameObject.SetActive(true);
            }
        }

        /// <summary>
        /// 穿搭的試穿預覽（5.11 ⑧）：寵物放大置中、上下輕輕跳，選中的穿搭直接穿上（同部位換掉、其他部位照現在穿的）；
        /// 頭上黃色小標籤、旁邊泡泡、下方一行白字依狀態（試穿／已擁有／穿著）。
        /// </summary>
        void UpdateOutfitPreview(MarketEntry e)
        {
            var item = OutfitArt.Get(e.id);
            var state = StateOf(e);
            var tryOn = state == OutfitState.Wearing ? new Dictionary<string, string>(DictOf(Worn)) : OutfitRules.Wear(Worn, item);
            OutfitArt.Dress(_outfitWear, tryOn, OutfitPetW, OutfitPetH, false);

            string tag = state == OutfitState.Wearing ? "穿著" : (state == OutfitState.Owned ? "已擁有" : "試穿");
            _outfitTagText.text = tag;
            float tw = _outfitTagText.GetPreferredValues(tag).x + 16f;
            _outfitTag.sizeDelta = new Vector2(tw, 18f);
            _outfitTag.anchoredPosition = new Vector2(OutfitPetX + OutfitPetW / 2f - tw / 2f, -(OutfitPetY - 28f));

            _bubbleText.text = state == OutfitState.Wearing ? "好看嗎？" : (state == OutfitState.Owned ? "要穿這個嗎？" : "這個好可愛…");
            SetBubble(OutfitPetX + OutfitPetW - 6f, OutfitPetY - 6f, 10f);

            _previewNote.text = state == OutfitState.Wearing ? "穿著呢！大家在營地都看得到"
                : state == OutfitState.Owned ? "已擁有：按「穿上」就換上"
                : state == OutfitState.NotOnSale ? (string.IsNullOrEmpty(e.lockText) ? "還沒開賣" : "還沒開賣：" + e.lockText)
                : "試穿看看：買了才會一直穿著";
            _previewNote.gameObject.SetActive(true);
        }

        static Dictionary<string, string> DictOf(IReadOnlyDictionary<string, string> d)
        {
            var r = new Dictionary<string, string>();
            if (d != null) foreach (var kv in d) r[kv.Key] = kv.Value;
            return r;
        }

        void SetBubble(float x, float y, float tailX)
        {
            float w = _bubbleText.GetPreferredValues(_bubbleText.text).x + 22f;
            _bubble.sizeDelta = new Vector2(w, 28f);
            _bubble.anchoredPosition = new Vector2(x + w / 2f, -(y + 14f));
            var tail = (RectTransform)_bubble.Find("Tail");
            tail.anchoredPosition = new Vector2(-w / 2f + tailX + 6f, -14f);
        }

        void UpdateBuyBar(MarketEntry e)
        {
            _buyName.text = e.name;
            _buyDesc.text = e.desc;
            _btnSecond.gameObject.SetActive(false);
            _btnMainCoin.gameObject.SetActive(false);

            if (_tab == MarketTab.Egg)
            {
                SetMain("買 10 顆", Yellow, YellowEdge, Ink, true, MarketCatalog.EggTenPrice);
                _btnSecond.gameObject.SetActive(true);
                _btnSecondText.text = "買 1 顆";
                _btnSecondCoin.gameObject.SetActive(true);
                SetPriceText(_btnSecondText, "買 1 顆", e.price);
            }
            else if (_tab == MarketTab.Outfit)
            {
                switch (StateOf(e))
                {
                    case OutfitState.Wearing: SetMain("脫下來", Color.white, Line, Ink, true, border: true); break;
                    case OutfitState.Owned: SetMain("穿上", Green, GreenEdge, Color.white, true); break;
                    case OutfitState.NotOnSale: SetMain("還沒開賣", Line, Line, Muted2, false); break;
                    default: SetMain("買下", Yellow, YellowEdge, Ink, true, e.price); break;
                }
            }
            else if (IsLandEntry(e))
            {
                // 大草地（2026-12-07）：買一次多一塊地，可以重複買，最多 5 塊（含第 1 塊）
                if (LandsFull()) SetMain("地已經 " + BlockPet.Feed.PetRosterRules.MaxLands + " 塊了", Line, Line, Muted2, false);
                else SetMain("多蓋一塊地", Yellow, YellowEdge, Ink, true, e.price);
            }
            else if (Locked(e)) SetMain("還沒解鎖", Line, Line, Muted2, false);
            else if (Owned(e))
            {
                if (_tab == MarketTab.Environment) SetMain("已擁有", Line, Line, Muted2, false);
                else SetMain("去擺放", Green, GreenEdge, Color.white, true);
            }
            else SetMain("買下", Yellow, YellowEdge, Ink, true, e.price);
            LayoutBuyButtons();
        }

        void SetMain(string label, Color bg, Color edge, Color fg, bool interactable, int price = -1, bool border = false)
        {
            _btnMainBg.color = bg;
            _btnMainEdge.color = edge;
            _btnMainEdge.enabled = bg != Line && !border;
            // 白色「脫下來」：邊 1.5 #E2D6C0、沒有下緣立體
            _btnMainBorder.enabled = border;
            StretchIn(_btnMainBg.rectTransform, border ? 1.5f : 0f, border ? 1.5f : 0f, border ? 1.5f : 0f, border ? 1.5f : 0f);
            _btnMainText.color = fg;
            _btnMainButton.interactable = interactable;
            _btnMainCoin.gameObject.SetActive(price >= 0);
            if (price >= 0) SetPriceText(_btnMainText, label, price);
            else _btnMainText.text = label;
        }

        static void SetPriceText(TMP_Text t, string label, int price) =>
            t.text = label + "  <space=20>" + price.ToString("N0");

        void LayoutBuyButtons()
        {
            // 主按鈕靠右，寬度隨文字（至少 128）；蛋的「買 1 顆」在主按鈕左邊
            float mw = Mathf.Max(128f, _btnMainText.GetPreferredValues(_btnMainText.text).x + 36f);
            _btnMain.sizeDelta = new Vector2(mw, 50f);
            _btnMain.anchoredPosition = new Vector2(DesignW - PadX - mw, -12f);
            PlaceCoin(_btnMainCoin, _btnMainText, mw);
            float right = DesignW - PadX - mw;
            if (_btnSecond.gameObject.activeSelf)
            {
                float sw = _btnSecondText.GetPreferredValues(_btnSecondText.text).x + 28f;
                _btnSecond.sizeDelta = new Vector2(sw, 50f);
                _btnSecond.anchoredPosition = new Vector2(right - 8f - sw, -12f);
                PlaceCoin(_btnSecondCoin, _btnSecondText, sw);
                right -= 8f + sw;
            }
            float textW = right - PadX - 12f;
            _buyName.rectTransform.sizeDelta = new Vector2(textW, 20f);
            _buyDesc.rectTransform.sizeDelta = new Vector2(textW, 16f);
        }

        static void PlaceCoin(Image coin, TMP_Text text, float buttonW)
        {
            if (!coin.gameObject.activeSelf) return;
            // 金幣圖放在「<space>」留出的空位上
            string label = text.text.Substring(0, text.text.IndexOf("  <space"));
            float full = text.GetPreferredValues(text.text).x;
            float before = text.GetPreferredValues(label).x;
            float x = (buttonW - full) / 2f + before + 4f;
            coin.rectTransform.anchoredPosition = new Vector2(x, -17f);
        }

        // ─── 操作 ──────────────────────────────────────────────────────

        void OnMain()
        {
            var e = Current;
            if (e == null || _busy) return;
            if (_tab == MarketTab.Egg) { Buy(e, 10, MarketCatalog.EggTenPrice); return; }
            if (_tab == MarketTab.Outfit) { OnOutfitMain(e); return; }
            if (IsLandEntry(e))
            {
                if (LandsFull()) Toast("地最多 " + BlockPet.Feed.PetRosterRules.MaxLands + " 塊");
                else Buy(e, 1, e.price);
                return;
            }
            if (Locked(e)) return;
            if (Owned(e))
            {
                if (_tab == MarketTab.Furniture) GoPlace(e);
                return;
            }
            Buy(e, 1, e.price);
        }

        /// <summary>穿搭：買下／穿上（同部位換掉）／脫下來；還沒開賣不能按。只換打扮，不動任何數值。</summary>
        void OnOutfitMain(MarketEntry e)
        {
            var item = OutfitArt.Get(e.id);
            var fb = FirebaseManager.Instance;
            switch (StateOf(e))
            {
                case OutfitState.Buyable: Buy(e, 1, e.price); return;
                case OutfitState.NotOnSale: return;
                case OutfitState.Owned:
                    if (fb == null) return;
                    fb.SetWornOutfit(OutfitRules.Wear(Worn, item));
                    Toast("換上" + e.name + "了！");
                    break;
                case OutfitState.Wearing:
                    if (fb == null) return;
                    fb.SetWornOutfit(OutfitRules.TakeOff(Worn, item));
                    Toast("脫下" + e.name + "了");
                    break;
            }
            ShowTab(_tab);
        }

        void OnSecond()
        {
            var e = Current;
            if (e == null || _busy || _tab != MarketTab.Egg) return;
            Buy(e, 1, e.price);
        }

        void Buy(MarketEntry e, int count, int price)
        {
            var fb = FirebaseManager.Instance;
            if (fb == null || string.IsNullOrEmpty(fb.RoomId)) { Toast("先進入一個空間再來買"); return; }
            if (_coins != int.MinValue && _coins < price) { Toast("金幣不夠，再多餵幾張照片吧"); return; }
            _busy = true;
            fb.SpendRoomCoins(price, "shop:" + e.id + (count > 1 ? "x" + count : ""), ok =>
            {
                if (this == null) return;
                if (!ok) { _busy = false; Toast("金幣不夠或連線不穩，沒有扣款"); return; }
                if (e.tab == MarketTab.Egg)
                {
                    // 蛋放進營地的蛋籃（誰買的、日期），送寵物出發時挑（2026-12-04，設計文件 5.24 ①-2）
                    _busy = false;
                    fb.AddEggsToBasket(e.id, count);
                    Toast($"買到 {count} 顆{e.name}！放進蛋籃了");
                    ShowTab(_tab);
                    AfterEggBought(e);
                    return;
                }
                if (IsLandEntry(e))
                {
                    // 多蓋一塊地；沒蓋成（滿了或連線不穩）把錢退回去
                    fb.AddLand((ok3, n) =>
                    {
                        _busy = false;
                        if (this == null) return;
                        if (!ok3)
                        {
                            fb.AddRoomCoins(price, "refund:" + e.id);
                            Toast(LandsFull() ? "地最多 " + BlockPet.Feed.PetRosterRules.MaxLands + " 塊，金幣已退回" : "沒有蓋成，金幣已退回");
                            ShowTab(_tab);
                            return;
                        }
                        Toast($"多了第 {n} 塊地！到首頁左右滑過去看看");
                        ShowTab(_tab);
                    });
                    return;
                }
                fb.AddRoomShopItem(e.id, count, ok2 =>
                {
                    _busy = false;
                    if (this == null) return;
                    if (!ok2)
                    {
                        // 記錄失敗：把錢退回去
                        fb.AddRoomCoins(price, "refund:" + e.id);
                        Toast("購買失敗，金幣已退回");
                        return;
                    }
                    _owned[e.id] = OwnedCount(e.id) + count;
                    Toast(e.tab == MarketTab.Egg ? $"買到 {count} 顆{e.name}！"
                        : e.tab == MarketTab.Environment ? "新環境解鎖了！"
                        : e.tab == MarketTab.Outfit ? "買好了！按「穿上」就換上"
                        : PlaceableNow(e) ? "買好了！可以去擺放" : "買好了！開蛋後就能擺");
                    ShowTab(_tab);
                });
            });
        }

        /// <summary>買完蛋（設計 5.24，2026-12-07）：「要現在孵嗎？」→「現在孵」／「先放進蛋籃」。</summary>
        void AfterEggBought(MarketEntry e)
        {
            BlockPet.UI.Common.PetDialog.Ask("要現在孵嗎？", "現在孵的話，蛋會放到第 1 塊地，餵一張照片就開始孵",
                new[] { "現在孵", "先放進蛋籃" }, pick =>
                {
                    if (pick != 0) return;
                    var egg = BasketHatch.NewestOf(e.id);
                    if (egg == null) { Toast("蛋還在路上，等一下到圖鑑的蛋籃孵"); return; }
                    BasketHatch.Hatch(egg);
                });
        }

        /// <summary>打開商店並選好某個商品（例如復活確認窗的「去商店買」）。</summary>
        public static void OpenAt(string itemId)
        {
            _pendingItem = itemId;
            var pm = FindObjectOfType<PageManager>(true);
            pm?.ShowMarketPage();
        }

        static string _pendingItem;

        void ApplyPendingItem()
        {
            if (string.IsNullOrEmpty(_pendingItem)) return;
            var e = MarketCatalog.Get(_pendingItem);
            _pendingItem = null;
            if (e == null) return;
            _sel[e.tab] = Mathf.Max(0, MarketCatalog.InTab(e.tab, PetKind(e.tab)).IndexOf(e));
            _tab = e.tab;
        }

        void GoPlace(MarketEntry e)
        {
            var item = decorationDatabase != null ? decorationDatabase.GetById(e.id) : null;
            if (item == null) { Toast("這件家具還沒有擺放用的圖，請重新執行 Build Market Screen"); return; }
            if (!PlaceableNow(e)) { Toast("開蛋後才知道住哪裡，開了再來擺"); return; }
            if (pageManager == null) pageManager = FindObjectOfType<PageManager>(true);
            pageManager?.ShowHomePage();
            if (roomEditor == null) roomEditor = FindObjectOfType<RoomEditorController>(true);
            roomEditor?.EnterEditModeAndPlace(item);
        }

        void Back()
        {
            if (pageManager == null) pageManager = FindObjectOfType<PageManager>(true);
            pageManager?.ShowHomePage();
        }

        void Toast(string msg)
        {
            _toastText.text = msg;
            float w = Mathf.Min(DesignW - 40f, _toastText.GetPreferredValues(msg).x + 32f);
            _toast.sizeDelta = new Vector2(w, 40f);
            _toast.anchoredPosition = new Vector2((DesignW - w) / 2f, _toast.anchoredPosition.y);
            _toastUntil = Time.unscaledTime + 2.4f;
        }

        Sprite SpriteOf(MarketEntry e) => e == null ? null : SpriteByName(e.sprite);

        /// <summary>商店圖（Art/UI/Market/Sprites 的檔名，例如 egg_forest）；場景裡沒有商店或沒這張回 null。新手導覽選蛋用。</summary>
        public static Sprite FindSprite(string n)
        {
            var m = FindObjectOfType<MarketScreenController>(true);
            return m != null ? m.SpriteByName(n) : null;
        }

        Sprite SpriteByName(string n)
        {
            foreach (var s in sprites) if (s != null && s.name == n) return s;
            // 場景清單裡沒有的新圖放 Resources/Shop/（例：貓蛋 egg_cat，2026-12-11），不用改場景
            return string.IsNullOrEmpty(n) ? null : Resources.Load<Sprite>("Shop/" + n);
        }

        /// <summary>目前寵物的種類：家具、環境照寵物分（2026-11-15）。</summary>
        static string PetKind() => BlockPet.Decoration.DecorationManager.PetKind();

        /// <summary>
        /// 現在能不能擺：蛋還沒開時商店狗和魚的家具都賣，但營地照目前的種類（還沒開＝狗）分格子，
        /// 不是這種的先不讓擺，免得魚的家具擺進森林的格子（開蛋後佈置模式就看得到）。
        /// </summary>
        static bool PlaceableNow(MarketEntry e) => BlockPet.Feed.PetBreeds.KindMatches(e.petKind, PetKind());

        /// <summary>這個分頁要看的種類：蛋還沒開時家具分頁狗和魚的都給看（2026-11-26 使用者決定）；環境照舊。</summary>
        static string PetKind(MarketTab tab)
        {
            if (tab != MarketTab.Furniture) return PetKind();
            var fb = FirebaseManager.Instance;
            return BlockPet.Feed.PetBreeds.ShopFurnitureKind(fb != null && fb.IsEgg, PetKind());
        }

        Sprite PetSprite()
        {
            if (petSprites == null || petSprites.Length == 0) return null;
            int i = PetCollectionManager.Instance != null ? PetCollectionManager.Instance.CurrentPetIndex : 0;
            return BlockPet.UI.PetBreedArt.ForCurrentRoom(i) ?? petSprites[Mathf.Abs(i) % petSprites.Length];
        }

        static string PetName()
        {
            string n = PetCollectionManager.Instance != null ? PetCollectionManager.Instance.GetPetDisplayName() : null;
            return string.IsNullOrEmpty(n) ? "寵物" : n;
        }

        // ─── 版面 ──────────────────────────────────────────────────────

        void Relayout()
        {
            float w = _root.rect.width, h = _root.rect.height;
            var safe = Screen.safeArea;
            if (w <= 0f || h <= 0f) return;
            if (!_dirty && Mathf.Approximately(w, _lastW) && Mathf.Approximately(h, _lastH) && safe == _lastSafe) return;
            _dirty = false;
            _lastW = w; _lastH = h; _lastSafe = safe;

            _k = w / DesignW;
            float scale = _canvas.rootCanvas.scaleFactor;
            float px = scale > 0f ? 1f / scale : 1f;
            float topInset = (Screen.height - safe.yMax) * px / _k;
            float bottomInset = safe.yMin * px / _k;
            // 2026-12-11 圖鑑式版面：整頁從安全區域頂端開始（取代 12-08「頂部對齊動態島」），米色底延伸到瀏海後面
            float screenH = h / _k - topInset;

            _top.localScale = Vector3.one * _k;
            _top.sizeDelta = new Vector2(DesignW, screenH);
            _top.anchoredPosition = new Vector2(0f, -topInset * _k); // 位移是畫布單位

            float panelH = Mathf.Max(ListTop + BuyBarH, screenH - PanelTop);
            _panel.sizeDelta = new Vector2(DesignW, panelH);
            float bar = BuyBarH + bottomInset;
            _buyBar.sizeDelta = new Vector2(DesignW, bar);
            _viewport.sizeDelta = new Vector2(DesignW, panelH - ListTop);

            // 商品格：三欄、間距 10；最後留出購買列的高度
            const float rowH = 128f;
            int rows = Mathf.CeilToInt(_cards.Count / 3f);
            for (int i = 0; i < _cards.Count; i++)
            {
                int r = i / 3, c = i % 3;
                _cards[i].rt.anchoredPosition = new Vector2(c * (CardW + GridGap), -r * (rowH + GridGap));
                _cards[i].rt.sizeDelta = new Vector2(CardW, rowH);
            }
            float gridH = rows * rowH + Mathf.Max(0, rows - 1) * GridGap;
            _grid.sizeDelta = new Vector2(DesignW - PadX * 2f, gridH);
            float y = 4f + 24f + gridH;
            if (_footNote.gameObject.activeSelf)
            {
                float fh = Mathf.Ceil(_footText.GetPreferredValues(_footText.text, _footText.rectTransform.rect.width, 0f).y) + 24f;
                _footNote.sizeDelta = new Vector2(DesignW - PadX * 2f, fh);
                _footNote.anchoredPosition = new Vector2(PadX, -(y + 14f));
                y += 14f + fh;
            }
            _content.sizeDelta = new Vector2(DesignW, y + bar + 16f);

            _toast.anchoredPosition = new Vector2(_toast.anchoredPosition.x, -(screenH - bar - 52f));
        }

        // ─── 建立介面 ──────────────────────────────────────────────────

        void Build()
        {
            // 獨立的最上層 Canvas（不受頁面上層 CanvasGroup 影響），顯示／隱藏由 OnEnable／OnDisable 同步
            var go = new GameObject("MarketScreen (runtime)", typeof(RectTransform));
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = sortingOrder;
            go.AddComponent<GraphicRaycaster>();
            _root = (RectTransform)go.transform;

            Stretch(_root, "Background").gameObject.AddComponent<Image>().color = PageBg; // 2026-12-11 滿版米色（拿掉滿版營地圖）

            _top = new GameObject("Design", typeof(RectTransform)).GetComponent<RectTransform>();
            _top.SetParent(_root, false);
            _top.anchorMin = _top.anchorMax = new Vector2(0.5f, 1f);
            _top.pivot = new Vector2(0.5f, 1f);
            _top.sizeDelta = new Vector2(DesignW, 772f);

            BuildPreview();
            BuildHeader();
            BuildPanel();
            BuildToast();
            go.SetActive(false); // 元件啟用時（OnEnable）才顯示
        }

        void BuildPreview()
        {
            // 試擺卡（2026-12-11）：圓角 18、陰影 0 2 8 rgba(90,70,40,0.08)；圓角用 Mask 裁，卡片底色同營地草地
            var card = Place(_top, "PreviewCard", PreviewCardX, PreviewCardY, PreviewCardW, PreviewCardH);
            UIShapes.AddShadow(card, new Color(90f / 255f, 70f / 255f, 40f / 255f, 0.08f), 18, 8, 2);
            var clip = Place(card, "Clip", 0, 0, PreviewCardW, PreviewCardH);
            UIShapes.AddRounded(clip.gameObject, Grass, 18).raycastTarget = false;
            clip.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var pv = Place(clip, "Preview", PreviewShiftX, -PreviewShiftY, DesignW, PreviewH);
            // 營地圖：等比填滿 390×772，往上移 250（設計稿 top:-250）
            var img = Place(pv, "Camp", 0, -250, DesignW, 772).gameObject.AddComponent<RawImage>();
            img.texture = background;
            img.raycastTarget = false;
            if (background != null) img.uvRect = AspectFill(background.width, background.height, DesignW, 772f);
            // 營地換背景時跟著換（2026-11-15）
            var follow = img.gameObject.AddComponent<BlockPet.Decoration.CampTextureFollower>();
            follow.fallback = background;
            follow.uv = tex => AspectFill(tex.width, tex.height, DesignW, 772f);
            // 上方的暗色漸層 2026-12-11 拿掉（頂部不再壓在營地圖上）

            // 家具／環境：寵物在左邊、試擺的東西在右邊虛線框（可拖曳）
            _placeLayer = Place(pv, "Place", 0, 0, DesignW, PreviewH);
            // 寵物腳下的陰影 2026-12-07 使用者決定全部拿掉
            _placePet = Place(_placeLayer, "Pet", 52, 128, 134, 116);
            _placePetImg = PetImage(_placePet);
            _tryBox = Place(_placeLayer, "Try", 200, 120, 150, 130);
            var hit = _tryBox.gameObject.AddComponent<Image>();
            hit.color = new Color(1, 1, 1, 0);
            _tryDash = UIShapes.AddRing(Place(_tryBox, "Dash", 0, 0, 0, 0).gameObject, Color.white, 14);
            StretchIn(_tryDash.rectTransform);
            var tryImgRt = Place(_tryBox, "Item", 10, 14, 130, 104);
            tryImgRt.pivot = new Vector2(0.5f, 0.5f);
            tryImgRt.anchoredPosition = new Vector2(75f, -66f);
            _tryImg = tryImgRt.gameObject.AddComponent<Image>();
            _tryImg.preserveAspect = true;
            _tryImg.raycastTarget = false;
            var tag = Place(_tryBox, "Tag", 10, -12, 40, 18);
            UIShapes.AddRounded(Place(tag, "Edge", 0, 2, 0, 0).gameObject, YellowEdge, 8).raycastTarget = false;
            StretchIn((RectTransform)tag.GetChild(0), 0, 2, 0, -2);
            StretchIn(UIShapes.AddRounded(Place(tag, "Fill", 0, 0, 0, 0).gameObject, Yellow, 8).rectTransform);
            _tryLabel = Label(tag, 0, 0, 0, 0, "", 11, Ink, TextAlignmentOptions.Center);
            StretchIn(_tryLabel.rectTransform);
            MakeDraggable(_tryBox, new Rect(0f, 70f, DesignW - 150f, PreviewH - 130f - 70f));
            var hint = Label(_placeLayer, 212, 262, 160, 16, "拖曳換位置", 11, Color.white, TextAlignmentOptions.Left, onScene: true);
            hint.enableWordWrapping = false;

            // 寵物蛋：窩裡的蛋左右搖
            _eggLayer = Place(pv, "Egg", 0, 0, DesignW, PreviewH);
            var eglow = Place(_eggLayer, "Glow", 105, 70, 180, 180);
            UIShapes.AddShadow(eglow, new Color(1f, 0.925f, 0.667f, 0.55f), 90, 60, 0);
            UIShapes.AddRounded(Place(eglow, "Disc", 0, 0, 180, 180).gameObject, new Color(1f, 0.973f, 0.925f, 0.4f), 90).raycastTarget = false;
            var nest = Place(_eggLayer, "NestGroup", 0, 0, DesignW, PreviewH);
            _eggNest = nest.gameObject;
            UIShapes.AddRounded(Place(nest, "NestShade", 130, 234, 130, 24).gameObject, Hex(0x6E4A2E), 12).raycastTarget = false;
            UIShapes.AddRounded(Place(nest, "Nest", 130, 228, 130, 24).gameObject, Hex(0x8B5E3C), 12).raycastTarget = false;
            _eggImgRt = Place(_eggLayer, "EggImg", 135, 108, 120, 128);
            _eggImgRt.pivot = new Vector2(0.5f, 0.1f);
            _eggImgRt.anchoredPosition = new Vector2(195f, -108f - 128f * 0.9f);
            _eggImg = _eggImgRt.gameObject.AddComponent<Image>();
            _eggImg.preserveAspect = true;
            _eggImg.raycastTarget = false;

            // 穿搭：寵物放大置中、上下輕輕跳，穿搭直接穿在身上；頭上黃色小標籤（試穿／已擁有／穿著）
            _outfitLayer = Place(pv, "Outfit", 0, 0, DesignW, PreviewH);
            // 寵物腳下的陰影 2026-12-07 使用者決定全部拿掉
            _outfitPet = Place(_outfitLayer, "Pet", OutfitPetX, OutfitPetY, OutfitPetW, OutfitPetH);
            PetImage(_outfitPet);
            _outfitWear = Place(_outfitPet, "Wear", 0, 0, OutfitPetW, OutfitPetH);
            _outfitWear.pivot = new Vector2(0.5f, 0.5f);
            _outfitWear.anchoredPosition = new Vector2(OutfitPetW / 2f, -OutfitPetH / 2f);
            _outfitTag = Place(_outfitLayer, "Tag", 0, 0, 40, 18);
            UIShapes.AddRounded(Place(_outfitTag, "Edge", 0, 2, 0, 0).gameObject, YellowEdge, 8).raycastTarget = false;
            StretchIn((RectTransform)_outfitTag.GetChild(0), 0, 2, 0, -2);
            StretchIn(UIShapes.AddRounded(Place(_outfitTag, "Fill", 0, 0, 0, 0).gameObject, Yellow, 8).rectTransform);
            _outfitTagText = Label(_outfitTag, 0, 0, 0, 0, "", 11, Ink, TextAlignmentOptions.Center);
            StretchIn(_outfitTagText.rectTransform);
            _outfitLayer.gameObject.SetActive(false);

            // 寵物說話的泡泡（家具／環境在左上、裝飾在右上）
            _bubble = Place(pv, "Bubble", 0, 0, 100, 28);
            _bubble.pivot = new Vector2(0.5f, 0.5f);
            UIShapes.AddShadow(_bubble, new Color(0, 0, 0, 0.2f), 14, 10, 4);
            var tail = Place(_bubble, "Tail", 0, 0, 12, 12);
            tail.anchorMin = tail.anchorMax = new Vector2(0.5f, 0.5f);
            tail.pivot = new Vector2(0.5f, 0.5f);
            tail.localRotation = Quaternion.Euler(0, 0, 45);
            tail.gameObject.AddComponent<Image>().color = Card;
            StretchIn(UIShapes.AddRounded(Place(_bubble, "Fill", 0, 0, 0, 0).gameObject, Card, 14).rectTransform);
            _bubbleText = Label(_bubble, 0, 0, 0, 0, "", 12, Ink, TextAlignmentOptions.Center);
            StretchIn(_bubbleText.rectTransform);
            _bubbleText.enableWordWrapping = false;

            _previewNote = Label(pv, 0, 268, DesignW, 18, "", 12, Color.white, TextAlignmentOptions.Center, onScene: true);
        }

        Image PetImage(RectTransform rt)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = PetSprite();
            img.enabled = img.sprite != null;
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        void BuildHeader()
        {
            // 2026-12-11 照圖鑑（設計 5.11 ①）：距安全區域頂端 12、高 48；左起 ‹ 返回 → 「商店」→ 說明，右邊金幣膠囊
            var header = Place(_top, "Header", 0, HeaderTop, DesignW, HeaderH);
            var back = Place(header, "Back", 6, (HeaderH - 40f) / 2f, 40, 40);
            var hit = back.gameObject.AddComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0f); // 透明底，只當點擊範圍
            var icon = Place(back, "Icon", 9, 9, 22, 22).gameObject.AddComponent<Image>();
            var pl = BlockPet.UI.Polaroid.PolaroidSkin.Load();
            icon.sprite = pl != null ? pl.iconBack : null; // 線條 ‹（#3A2E22），和拍立得返回同一張
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            if (icon.sprite == null) { icon.enabled = false; Label(back, 0, 0, 40, 40, "‹", 22, Ink, TextAlignmentOptions.Center); }
            var bb = back.gameObject.AddComponent<Button>();
            bb.targetGraphic = hit;
            bb.onClick.AddListener(Back);

            // 設計是 Huninn 26；專案沒有 Huninn，照其他頁先用 Noto Sans Black
            _title = Label(header, 46, 0, 80, HeaderH, "商店", 26, Ink, TextAlignmentOptions.Left);
            _title.enableWordWrapping = false;
            _title.rectTransform.sizeDelta = new Vector2(Mathf.Ceil(_title.GetPreferredValues("商店").x), HeaderH);
            _sharedNote = Label(header, 0, 0, 160, HeaderH, "", 12, NoteText, TextAlignmentOptions.Left);
            _sharedNote.enableWordWrapping = false;
            _sharedNote.overflowMode = TextOverflowModes.Ellipsis;

            // 金幣膠囊：白底、邊 1.5 #EFE6D4、陰影 0 2 6 rgba(90,70,40,0.1)；點整顆開買金幣（5.11 補充）；右邊留 12
            _coinPill = Place(header, "Coins", DesignW - 12f - 90f, (HeaderH - 30f) / 2f, 90, 30);
            UIShapes.AddShadow(_coinPill, new Color(90f / 255f, 70f / 255f, 40f / 255f, 0.1f), 15, 6, 2);
            var pillBg = UIShapes.AddRounded(Place(_coinPill, "Border", 0, 0, 0, 0).gameObject, Divider, 15);
            StretchIn(pillBg.rectTransform);
            var pillBtn = _coinPill.gameObject.AddComponent<Button>();
            pillBtn.targetGraphic = pillBg;
            pillBtn.onClick.AddListener(() => BlockPet.UI.CoinShop.CoinShopScreen.Open(skin != null ? skin.font : null));
            var pillFill = UIShapes.AddRounded(Place(_coinPill, "Fill", 0, 0, 0, 0).gameObject, Color.white, 13.5f);
            StretchIn(pillFill.rectTransform, 1.5f, 1.5f, 1.5f, 1.5f);
            pillFill.raycastTarget = false;
            var coin = Place(_coinPill, "Icon", 6, 7, 16, 16).gameObject.AddComponent<Image>();
            coin.sprite = SpriteByName("ui_coin");
            coin.raycastTarget = false;
            _coinText = Label(_coinPill, 27, 0, 80, 30, "", 13, Ink, TextAlignmentOptions.Left);
            _coinText.enableWordWrapping = false;
            LayoutSharedNote();
        }

        TMP_Text _title;

        /// <summary>「金幣是營地共用的」緊接在「商店」右邊 10；金幣數字變長時讓出空間（放不下用「…」）。</summary>
        void LayoutSharedNote()
        {
            if (_sharedNote == null || _title == null || _coinPill == null) return;
            float x = _title.rectTransform.anchoredPosition.x + _title.rectTransform.sizeDelta.x + 10f;
            float w = Mathf.Max(0f, _coinPill.anchoredPosition.x - 8f - x);
            _sharedNote.rectTransform.anchoredPosition = new Vector2(x, 0f);
            _sharedNote.rectTransform.sizeDelta = new Vector2(w, HeaderH);
        }

        void BuildPanel()
        {
            // 2026-12-11：拿掉白色底部面板、圓角和把手，分頁列直接放在米色底上（卡片下方 12）
            _panel = Place(_top, "Panel", 0, PanelTop, DesignW, 472);

            // 分頁：家具／環境／穿搭／寵物蛋（順序和 MarketTab 一樣），四個平分寬度；高 44、圓角 15、底 #E9DFCC，左右各留 14
            var tabs = Place(_panel, "Tabs", PadX, 0, DesignW - PadX * 2f, 44);
            UIShapes.AddRounded(tabs.gameObject, TabTrack, 15).raycastTarget = false;
            string[] labels = { "家具", "環境", "穿搭", "寵物蛋" };
            float tw = (DesignW - PadX * 2f - 8f - 4f * (labels.Length - 1)) / labels.Length;
            for (int i = 0; i < labels.Length; i++)
            {
                var t = Place(tabs, labels[i], 4f + i * (tw + 4f), 4, tw, 36);
                var hit = t.gameObject.AddComponent<Image>();
                hit.color = new Color(1, 1, 1, 0);
                var on = Place(t, "On", 0, 0, tw, 36);
                UIShapes.AddShadow(on, new Color(30f / 255f, 30f / 255f, 20f / 255f, 0.12f), 11, 6, 2);
                UIShapes.AddRounded(Place(on, "Fill", 0, 0, tw, 36).gameObject, Card, 11).raycastTarget = false;
                _tabOn.Add(on.gameObject);
                _tabTexts.Add(Label(t, 0, 0, tw, 36, labels[i], 14, Muted2, TextAlignmentOptions.Center));
                var b = t.gameObject.AddComponent<Button>();
                b.targetGraphic = hit;
                b.transition = Selectable.Transition.None;
                var tab = (MarketTab)i;
                b.onClick.AddListener(() => ShowTab(tab));
            }

            // 可捲動的商品區
            _viewport = Place(_panel, "Viewport", 0, ListTop, DesignW, 400);
            _viewport.gameObject.AddComponent<RectMask2D>();
            var vpImg = _viewport.gameObject.AddComponent<Image>();
            vpImg.color = new Color(1, 1, 1, 0);
            _content = Place(_viewport, "Content", 0, 0, DesignW, 800);
            var scroll = _viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = _viewport;
            scroll.content = _content;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.scrollSensitivity = 20f;

            _section = Label(_content, PadX + 4f, 4, 200, 18, "", 12, Muted, TextAlignmentOptions.Left);
            _sectionRight = Label(_content, DesignW / 2f, 4, DesignW / 2f - PadX - 4f, 18, "", 11, Muted2, TextAlignmentOptions.Right);
            _grid = Place(_content, "Grid", PadX, 4 + 24, DesignW - PadX * 2f, 300);

            _footNote = Place(_content, "Foot", PadX, 0, DesignW - PadX * 2f, 60);
            UIShapes.AddShadow(_footNote, new Color(30f / 255f, 30f / 255f, 20f / 255f, 0.08f), 16, 10, 3);
            StretchIn(UIShapes.AddRounded(Place(_footNote, "Fill", 0, 0, 0, 0).gameObject, Card, 16).rectTransform);
            _footText = Label(_footNote, 14, 12, DesignW - PadX * 2f - 28f, 40, "", 12, Muted, TextAlignmentOptions.TopLeft);
            _footText.lineSpacing = 12f;
            var ftr = _footText.rectTransform;
            ftr.anchorMin = Vector2.zero;
            ftr.anchorMax = Vector2.one;
            ftr.offsetMin = new Vector2(14f, 12f);
            ftr.offsetMax = new Vector2(-14f, -12f);

            BuildBuyBar();
        }

        CardView BuildCard(MarketEntry e, int index)
        {
            var rt = Place(_grid, e.id, 0, 0, CardW, 128);
            var view = new CardView { entry = e, rt = rt };
            UIShapes.AddShadow(rt, new Color(30f / 255f, 30f / 255f, 20f / 255f, 0.08f), 16, 10, 3);
            // 選中：3px 黃框
            view.ring = UIShapes.AddRounded(Place(rt, "Ring", 0, 0, 0, 0).gameObject, Yellow, 19);
            StretchIn(view.ring.rectTransform, -3, -3, -3, -3);
            view.ring.raycastTarget = false;
            var bg = UIShapes.AddRounded(Place(rt, "Fill", 0, 0, 0, 0).gameObject, Card, 16);
            StretchIn(bg.rectTransform);

            bool locked = Locked(e);
            bool outfit = e.tab == MarketTab.Outfit;
            var group = rt.gameObject.AddComponent<CanvasGroup>();
            group.alpha = locked ? (outfit ? 0.55f : 0.62f) : 1f;

            float iw = CardW - 14f;
            var imgBox = Place(rt, "ImageBox", 7, 7, iw, 70);
            UIShapes.AddRounded(imgBox.gameObject, e.tone, 12).raycastTarget = false;
            if (outfit) OutfitArt.Thumbnail(imgBox, e.id, 64f, 52f); // 正式美術還沒出：佔位圖
            else
            {
                var imgRt = Place(imgBox, "Image", (iw - 72f) / 2f, 6, 72, 58);
                // 等比縮放的圖會貼著 pivot 那一邊：pivot 放中間，直的圖（熊熊）才會在框的正中間（2026-12-11）
                imgRt.pivot = new Vector2(0.5f, 0.5f);
                imgRt.anchoredPosition = new Vector2(iw / 2f, -6f - 29f);
                var img = imgRt.gameObject.AddComponent<Image>();
                img.sprite = SpriteOf(e);
                img.preserveAspect = true;
                img.raycastTarget = false;
            }
            if (outfit && StateOf(e) == OutfitState.Wearing)
            {
                // 正在穿：卡片右上黃色「穿著」
                var worn = Place(rt, "Wearing", CardW - 7f - 38f, 4, 38, 18);
                UIShapes.AddRounded(worn.gameObject, Yellow, 8).raycastTarget = false;
                Label(worn, 0, 0, 38, 18, "穿著", 11, Ink, TextAlignmentOptions.Center);
            }
            if (e.petLikes)
            {
                // 寵物喜歡：紅底圓圈裡一顆白色愛心（兩個圓＋轉 45° 的方塊）
                var like = Place(imgBox, "Like", 5, 5, 20, 20);
                UIShapes.AddRounded(like.gameObject, Coral, 10).raycastTarget = false;
                UIShapes.AddRounded(Place(like, "L", 4.5f, 5.5f, 6, 6).gameObject, Color.white, 3).raycastTarget = false;
                UIShapes.AddRounded(Place(like, "R", 9.5f, 5.5f, 6, 6).gameObject, Color.white, 3).raycastTarget = false;
                var tip = Place(like, "Tip", 0, 0, 6.4f, 6.4f);
                tip.pivot = new Vector2(0.5f, 0.5f);
                tip.anchoredPosition = new Vector2(10f, -10.2f);
                tip.localRotation = Quaternion.Euler(0, 0, 45);
                tip.gameObject.AddComponent<Image>().raycastTarget = false;
            }

            // 框要比一行字高：思源黑體一行約字級 × 1.48，框太矮時「…」截斷會把整行藏起來（2026-12-11 商品名字全不見）
            var name = Label(rt, 7, 80, iw, 20, e.name, 13, Ink, TextAlignmentOptions.Left);
            name.enableWordWrapping = false;
            name.overflowMode = TextOverflowModes.Ellipsis;

            float y = 103f;
            if (Locked(e) && outfit)
            {
                // 還沒開賣：鎖頭＋原因
                LockIcon(Place(rt, "Lock", 7, y + 2, 11, 12));
                Label(rt, 21, y, iw - 14f, 16, string.IsNullOrEmpty(e.lockText) ? "還沒開賣" : e.lockText, 11, Muted2, TextAlignmentOptions.Left).enableWordWrapping = false;
            }
            else if (Locked(e))
            {
                Label(rt, 7, y, iw, 16, "未解鎖・" + e.lockText, 11, Muted2, TextAlignmentOptions.Left).enableWordWrapping = false;
            }
            else if (Owned(e) && e.tab != MarketTab.Egg && !IsLandEntry(e))
            {
                var chip = Place(rt, "Owned", 7, y, 52, 18);
                UIShapes.AddRounded(chip.gameObject, Hex(0xE3EED9), 8).raycastTarget = false;
                Label(chip, 0, 0, 52, 18, "已擁有", 11, GreenEdge, TextAlignmentOptions.Center);
            }
            else
            {
                var coin = Place(rt, "Coin", 7, y + 1, 14, 14).gameObject.AddComponent<Image>();
                coin.sprite = SpriteByName("ui_coin");
                coin.raycastTarget = false;
                string price = e.price.ToString("N0") + (e.tab == MarketTab.Egg && OwnedCount(e.id) > 0 ? $"  有 {OwnedCount(e.id)} 顆" : "")
                    + (IsLandEntry(e) && FirebaseManager.Instance != null ? $"  有 {FirebaseManager.Instance.Lands.Count} 塊地" : "");
                Label(rt, 25, y, iw - 18f, 16, price, 12, Ink, TextAlignmentOptions.Left).enableWordWrapping = false;
            }

            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => Select(index));
            return view;
        }

        /// <summary>小鎖頭（11 × 12）：鎖環＋鎖身。</summary>
        static void LockIcon(RectTransform rt)
        {
            UIShapes.AddRing(Place(rt, "Shackle", 2, 0, 7, 8).gameObject, Muted2, 3.5f).raycastTarget = false;
            UIShapes.AddRounded(Place(rt, "Body", 0, 5, 11, 7).gameObject, Muted2, 2f).raycastTarget = false;
        }

        void BuildBuyBar()
        {
            _buyBar = Place(_panel, "BuyBar", 0, 0, DesignW, BuyBarH);
            _buyBar.anchorMin = _buyBar.anchorMax = new Vector2(0f, 0f);
            _buyBar.pivot = new Vector2(0f, 0f);
            _buyBar.anchoredPosition = Vector2.zero;
            _buyBar.gameObject.AddComponent<Image>().color = Card;
            var line = Place(_buyBar, "Line", 0, 0, DesignW, 1).gameObject.AddComponent<Image>();
            line.color = Divider;
            line.raycastTarget = false;

            _buyName = Label(_buyBar, PadX, 14.5f, 200, 23, "", 15, Ink, TextAlignmentOptions.Left); // 15 號一行約 22.2（原本框 20 會整行不見）
            _buyName.enableWordWrapping = false;
            _buyName.overflowMode = TextOverflowModes.Ellipsis;
            _buyDesc = Label(_buyBar, PadX, 38.5f, 200, 17, "", 11, Muted, TextAlignmentOptions.Left); // 11 號一行約 16.3
            _buyDesc.enableWordWrapping = false;
            _buyDesc.overflowMode = TextOverflowModes.Ellipsis;

            _btnMain = Place(_buyBar, "Main", DesignW - PadX - 128f, 12, 128, 50);
            _btnMainEdge = UIShapes.AddRounded(Place(_btnMain, "Edge", 0, 3, 0, 0).gameObject, YellowEdge, 15);
            StretchIn(_btnMainEdge.rectTransform, 0, 3, 0, -3);
            _btnMainEdge.raycastTarget = false;
            _btnMainBorder = UIShapes.AddRounded(Place(_btnMain, "Border", 0, 0, 0, 0).gameObject, Line, 15);
            StretchIn(_btnMainBorder.rectTransform);
            _btnMainBorder.raycastTarget = false;
            _btnMainBorder.enabled = false;
            _btnMainBg = UIShapes.AddRounded(Place(_btnMain, "Fill", 0, 0, 0, 0).gameObject, Yellow, 15);
            StretchIn(_btnMainBg.rectTransform);
            _btnMainText = Label(_btnMain, 0, 0, 0, 0, "", 15, Ink, TextAlignmentOptions.Center);
            StretchIn(_btnMainText.rectTransform);
            _btnMainText.enableWordWrapping = false;
            _btnMainCoin = Place(_btnMain, "Coin", 0, 17, 16, 16).gameObject.AddComponent<Image>();
            _btnMainCoin.sprite = SpriteByName("ui_coin");
            _btnMainCoin.raycastTarget = false;
            _btnMainButton = _btnMain.gameObject.AddComponent<Button>();
            _btnMainButton.targetGraphic = _btnMainBg;
            _btnMainButton.transition = Selectable.Transition.None;
            _btnMainButton.onClick.AddListener(OnMain);
            _btnMain.gameObject.AddComponent<ButtonScalePress>();

            _btnSecond = Place(_buyBar, "Second", 0, 12, 100, 50);
            _btnSecondBorder = UIShapes.AddRounded(Place(_btnSecond, "Border", 0, 0, 0, 0).gameObject, Line, 15);
            StretchIn(_btnSecondBorder.rectTransform);
            _btnSecondBorder.raycastTarget = false;
            _btnSecondBg = UIShapes.AddRounded(Place(_btnSecond, "Fill", 0, 0, 0, 0).gameObject, Color.white, 13.5f);
            StretchIn(_btnSecondBg.rectTransform, 1.5f, 1.5f, 1.5f, 1.5f);
            _btnSecondText = Label(_btnSecond, 0, 0, 0, 0, "", 13, Ink, TextAlignmentOptions.Center);
            StretchIn(_btnSecondText.rectTransform);
            _btnSecondText.enableWordWrapping = false;
            _btnSecondCoin = Place(_btnSecond, "Coin", 0, 18, 14, 14).gameObject.AddComponent<Image>();
            _btnSecondCoin.sprite = SpriteByName("ui_coin");
            _btnSecondCoin.raycastTarget = false;
            _btnSecondButton = _btnSecond.gameObject.AddComponent<Button>();
            _btnSecondButton.targetGraphic = _btnSecondBg;
            _btnSecondButton.onClick.AddListener(OnSecond);
            _btnSecond.gameObject.SetActive(false);
        }

        void BuildToast()
        {
            _toast = Place(_top, "Toast", 20, 600, DesignW - 40f, 40);
            _toastGroup = _toast.gameObject.AddComponent<CanvasGroup>();
            _toastGroup.blocksRaycasts = false;
            _toastGroup.alpha = 0f;
            UIShapes.AddRounded(_toast.gameObject, new Color(Ink.r, Ink.g, Ink.b, 0.92f), 20).raycastTarget = false;
            _toastText = Label(_toast, 0, 0, 0, 0, "", 13, Paper, TextAlignmentOptions.Center);
            StretchIn(_toastText.rectTransform, 16, 0, 16, 0);
        }

        /// <summary>試擺框可以在預覽區裡拖來拖去（只是看看，不會真的放進營地）。</summary>
        void MakeDraggable(RectTransform rt, Rect bounds)
        {
            var trigger = rt.gameObject.AddComponent<EventTrigger>();
            Vector2 grab = Vector2.zero;
            void Add(EventTriggerType type, System.Action<PointerEventData> cb)
            {
                var entry = new EventTrigger.Entry { eventID = type };
                entry.callback.AddListener(d => cb((PointerEventData)d));
                trigger.triggers.Add(entry);
            }
            Vector2 Local(PointerEventData e)
            {
                RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)rt.parent, e.position, e.pressEventCamera, out var p);
                return p;
            }
            Add(EventTriggerType.BeginDrag, e => grab = rt.anchoredPosition - Local(e));
            Add(EventTriggerType.Drag, e =>
            {
                var p = Local(e) + grab;
                p.x = Mathf.Clamp(p.x, bounds.xMin, bounds.xMax);
                p.y = Mathf.Clamp(p.y, -bounds.yMax, -bounds.yMin);
                rt.anchoredPosition = p;
            });
        }

        // ─── UI helpers（與其他新版頁面相同的設計座標寫法）────────────

        TMP_Text Label(RectTransform parent, float left, float top, float w, float h, string value, float size,
                       Color color, TextAlignmentOptions align, bool onScene = false)
        {
            var rt = Place(parent, "Text", left, top, w, h);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            var f = skin != null ? skin.font : null;
            if (f != null) t.font = f;
            t.text = value;
            t.fontSize = size;
            t.color = color;
            t.fontStyle = f != null ? FontStyles.Normal : FontStyles.Bold;
            t.alignment = align;
            t.raycastTarget = false;
            t.richText = true;
            t.enableWordWrapping = true;
            if (onScene && skin != null && skin.labelShadowMaterial != null) t.fontSharedMaterial = skin.labelShadowMaterial;
            return t;
        }

        static T AddGraphic<T>(RectTransform rt) where T : Graphic
        {
            if (rt.GetComponent<CanvasRenderer>() == null) rt.gameObject.AddComponent<CanvasRenderer>();
            return rt.gameObject.AddComponent<T>();
        }

        static RectTransform Place(Transform parent, string name, float left, float top, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(left, -top);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        static RectTransform Stretch(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            StretchIn(rt);
            return rt;
        }

        static void StretchIn(RectTransform rt, float l = 0, float t = 0, float r = 0, float b = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b);
            rt.offsetMax = new Vector2(-r, -t);
        }

        static Rect AspectFill(float texW, float texH, float boxW, float boxH)
        {
            if (texW <= 0 || texH <= 0) return new Rect(0, 0, 1, 1);
            float texAspect = texW / texH, boxAspect = boxW / boxH;
            if (texAspect > boxAspect)
            {
                float w = boxAspect / texAspect;
                return new Rect((1f - w) / 2f, 0f, w, 1f);
            }
            float h = texAspect / boxAspect;
            return new Rect(0f, (1f - h) / 2f, 1f, h);
        }

        static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
    }
}
