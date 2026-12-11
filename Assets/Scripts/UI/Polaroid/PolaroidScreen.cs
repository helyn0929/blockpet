using System;
using System.Collections;
using System.Collections.Generic;
using BlockPet.Hand;
using BlockPet.Polaroid;
using BlockPet.UI.Chat;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlockPet.UI.Polaroid
{
    /// <summary>
    /// 拍立得分割畫面（設計文件 5.26；docs/polaroid/polaroid_spec.json）：取代 5.16 分割畫面與 5.14 ⑥ 照片檢視。
    /// 入口：首頁最新照片貼紙、相簿點照片、聊天室點照片（都打開這裡，左右滑換張）。
    /// - 上：返回、「小美拍的・3 分鐘前」、右上辨識類別。
    /// - 中：拍立得卡片（畫框、照片＋濾鏡、照片左下的留言（2026-12-11：疊到照片 2/3 高、最多約 6 則）、標題、大家的貼紙）。
    /// - 下：分頁「貼紙／畫框／濾鏡」＋分享、下載；工具區；短滑動條；最底下整條留言框（打字時移到鍵盤上方）。
    /// 貼紙、畫框、濾鏡、標題存在 Rooms/{room}/polaroid（FirebaseManager.Polaroid），營地成員都看得到；規則在 PolaroidRules。
    /// 執行時自己建一個最上層的 Screen Space Overlay（sortingOrder 37），390 × 772 設計框等比縮放、放在安全區裡。
    /// </summary>
    public partial class PolaroidScreen : MonoBehaviour
    {
        const float DesignW = 390f, DesignH = 772f;
        const float CardX = 18f, CardY = 54f;
        const float InputY = 706f, InputH = 46f;
        const float CaptionX = 22f, CaptionY = 352f, CaptionW = 310f, CaptionH = 70f; // 卡片上的標題區（同 PolaroidCard）

        static readonly Color Bg = PUI.Hex(0xF1ECE3);
        static readonly Color Ink = PUI.Hex(0x3A2E22);
        static readonly Color Sub = PUI.Hex(0x6B5D4E);
        static readonly Color Note = PUI.Hex(0x8A7B68);
        static readonly Color Cream = PUI.Hex(0xFFFCF4);
        static readonly Color Coral = PUI.Hex(0xE86B4F);
        static readonly Color Yellow = PUI.Hex(0xF6C945);
        static readonly Color MeAvatar = PUI.Hex(0xD9A92C);

        static PolaroidScreen _instance;

        PolaroidSkin _skin;
        TMP_FontAsset _font;

        readonly List<PhotoMeta> _photos = new List<PhotoMeta>();
        int _index;
        bool _open;
        float _openT, _enterT = 1f;

        Canvas _canvas;
        CanvasGroup _group;
        RectTransform _root, _design, _cardHolder;
        CanvasGroup _cardGroup;
        PolaroidCard _card;
        Image _flash;
        float _flashT = -1f;

        // 上方
        RectTransform _ownerAvatar, _category;
        Image _ownerAvatarBg, _categoryBg, _categoryDot;
        TMP_Text _ownerInitial, _ownerLabel, _ownerTime, _categoryText;
        AvatarPhoto _ownerPhoto;

        // 照片
        Texture2D _square, _thumbBase, _filtered;
        readonly Dictionary<string, Texture2D> _filterThumbs = new Dictionary<string, Texture2D>();
        string _filteredKey;
        Coroutine _loader;

        // 留言
        bool _commentsDirty;
        int _shownComments = -1;
        // 照片上的留言：裁切層（上緣淡出）、新留言進場動畫
        RectMask2D _commentMask;
        bool _commentFade;
        readonly List<RectTransform> _commentPills = new List<RectTransform>();
        CanvasGroup _riseIn, _riseOut;
        float _riseT = 1f;

        // 輸入
        enum InputMode { Comment, Caption }
        InputMode _mode;
        RectTransform _inputBar;
        TMP_InputField _input;
        TMP_Text _placeholder;
        bool _captionDraftDirty;
        // 標題直接在拍立得照片下面的空白處寫（2026-12-10 使用者決定）：卡片上的輸入框，平常藏著，寫的時候蓋住卡片的標題字
        TMP_InputField _capInput;
        Image _editIcon;               // 卡片右下的鉛筆：提示這裡可以寫標題，點了也開始寫
        bool _lastCapFocus;
        bool CapFocused => _capInput != null && _capInput.isFocused;
        string _captionSavePendingFile;
        int _captionSaveVersion;
        float _lastW = -1f, _lastH = -1f, _lastKb = -1f, _k = 1f;
        Rect _lastSafe;

        PolaroidStyle _style = new PolaroidStyle();
        readonly List<PolaroidSticker> _stickers = new List<PolaroidSticker>();

        PhotoMeta Current => _photos.Count > 0 ? _photos[Mathf.Clamp(_index, 0, _photos.Count - 1)] : null;
        static string Me => _captureMe ?? (FirebaseManager.Instance != null ? FirebaseManager.Instance.GetUserId() : null);
        static string _captureMe;                                   // Editor 截圖用
        static System.Func<PhotoMeta, List<ChatEntry>> _captureComments;
        bool IsOwner => Current != null && PolaroidRules.CanStyle(Current.takerUserId, Me);
        string OwnerName(PhotoMeta m) =>
            m == null ? "" : (IsMine(m) ? "我" : (string.IsNullOrEmpty(m.takerName) ? "營地" : m.takerName));
        static bool IsMine(PhotoMeta m) => m != null && !string.IsNullOrEmpty(Me) && m.takerUserId == Me;

        // ─── 入口 ──────────────────────────────────────────────────────

        /// <summary>相簿：照相簿的順序，從 photos[index] 開始。</summary>
        public static void Open(IList<PhotoMeta> photos, int index)
        {
            if (photos == null || photos.Count == 0) return;
            Instance().Show(photos, index);
        }

        /// <summary>首頁（最新照片貼紙）、推播：今天的新照片（新到舊），從 fileName 開始（null＝最新一張）。沒有照片回傳 false。</summary>
        public static bool OpenToday(string fileName = null)
        {
            var all = AllPhotosNewestFirst();
            if (all.Count == 0) return false;
            var target = string.IsNullOrEmpty(fileName) ? all[0] : all.Find(p => p.fileName == fileName);
            if (target == null) return false;
            var today = all.FindAll(p => DateTime.TryParse(p.timestamp, out var t) && t.Date == DateTime.Today);
            if (!today.Contains(target)) today.Insert(0, target);
            Instance().Show(today, today.IndexOf(target));
            return true;
        }

        /// <summary>聊天室點照片：營地全部照片（新到舊），從這張開始。照片還沒同步到相簿時回傳 false。</summary>
        public static bool OpenPhoto(string fileName)
        {
            var all = AllPhotosNewestFirst();
            int i = all.FindIndex(p => p.fileName == fileName);
            if (i < 0) return false;
            Instance().Show(all, i);
            return true;
        }

        /// <summary>聊天室右上「營地照片」：營地全部照片（新到舊），從最新一張開始。沒有照片回傳 false。</summary>
        public static bool OpenLatest()
        {
            var all = AllPhotosNewestFirst();
            if (all.Count == 0) return false;
            Instance().Show(all, 0);
            return true;
        }

        static List<PhotoMeta> AllPhotosNewestFirst()
        {
            var list = new List<PhotoMeta>();
            var photos = SaveManager.Instance?.data?.photos;
            if (photos != null) foreach (var p in photos) if (p != null && !string.IsNullOrEmpty(p.fileName)) list.Add(p);
            list.Sort((a, b) => string.CompareOrdinal(b.timestamp ?? "", a.timestamp ?? ""));
            return list;
        }

        static PolaroidScreen Instance()
        {
            if (_instance == null)
            {
                var go = new GameObject("PolaroidScreen (runtime)", typeof(RectTransform));
                _instance = go.AddComponent<PolaroidScreen>();
                _instance.Build();
            }
            return _instance;
        }

        void Show(IList<PhotoMeta> photos, int index)
        {
            _photos.Clear();
            foreach (var p in photos) if (p != null && !string.IsNullOrEmpty(p.fileName)) _photos.Add(p);
            if (_photos.Count == 0) return;
            _index = Mathf.Clamp(index, 0, _photos.Count - 1);
            gameObject.SetActive(true);
            if (!_open)
            {
                FirebaseManager.OnChatEntryAdded += OnChat;
                FirebaseManager.OnChatEntryChanged += OnChat;
                FirebaseManager.OnChatEntryRemoved += OnChatRemoved;
                FirebaseManager.OnChatEntriesReset += OnChatReset;
                FirebaseManager.OnPolaroidChanged += OnPolaroidData;
            }
            _open = true;
            _tab = Tab.Stickers;
            Deselect();
            ShowPhoto(false);
        }

        void Close()
        {
            if (!_open) return;
            _open = false;
            EndTyping();
            EndSendMode();
            FirebaseManager.OnChatEntryAdded -= OnChat;
            FirebaseManager.OnChatEntryChanged -= OnChat;
            FirebaseManager.OnChatEntryRemoved -= OnChatRemoved;
            FirebaseManager.OnChatEntriesReset -= OnChatReset;
            FirebaseManager.OnPolaroidChanged -= OnPolaroidData;
            FirebaseManager.Instance?.StopPolaroid();
            // 看過的照片不再算新（同原本分割畫面，與相簿共用同一個記錄）
            var fb = FirebaseManager.Instance;
            if (fb != null && !string.IsNullOrEmpty(fb.RoomId)) PlayerPrefs.SetString("BlockPet.AlbumSeen." + fb.RoomId, DateTime.Now.ToString("o"));
        }

        void OnChat(ChatEntry e) => _commentsDirty = true;
        void OnChatRemoved(string key) => _commentsDirty = true;
        void OnChatReset() => _commentsDirty = true;

        void Kill(UnityEngine.Object o) => PUI.Kill(o);

        void OnDestroy()
        {
            Close();
            ReleasePhoto();
            if (_instance == this) _instance = null;
        }

        // ─── 每幀 ──────────────────────────────────────────────────────

        void Update()
        {
            Relayout();
            float dt = Time.unscaledDeltaTime;
            _openT = Mathf.MoveTowards(_openT, _open ? 1f : 0f, dt / 0.2f);
            _group.alpha = _openT;
            _group.blocksRaycasts = _open;
            if (!_open && _openT <= 0f)
            {
                ReleasePhoto();
                gameObject.SetActive(false);
                return;
            }

            // 換張：0.3 秒由下 8 淡入
            if (_enterT < 1f)
            {
                _enterT = Mathf.MoveTowards(_enterT, 1f, dt / 0.3f);
                float e = 1f - (1f - _enterT) * (1f - _enterT);
                _cardHolder.anchoredPosition = new Vector2(CardX, -CardY - 8f * (1f - e));
                _cardGroup.alpha = e;
            }

            // 下載完成：卡片閃一下白（0.9 → 0，0.5 秒）
            if (_flashT >= 0f)
            {
                _flashT += dt;
                _flash.color = new Color(1f, 1f, 1f, Mathf.Lerp(0.9f, 0f, _flashT / 0.5f));
                if (_flashT >= 0.5f) { _flashT = -1f; _flash.enabled = false; }
            }

            // 新留言送出（0.35 秒）：新的在最下面淡入，舊的往上推一格，最上面那則從裁切層上緣淡出
            if (_riseT < 1f && _commentPills.Count > 0)
            {
                _riseT = Mathf.MoveTowards(_riseT, 1f, dt / 0.35f);
                LayoutCommentPills(1f - (1f - _riseT) * (1f - _riseT));
            }
            UpdateCommentFade();

            if (_commentsDirty) { _commentsDirty = false; BuildComments(); }
            UpdateStickers(dt);
            UpdatePanel(dt);
        }


        // ─── 換張 ──────────────────────────────────────────────────────

        void Go(int delta)
        {
            int next = _index + delta;
            if (next < 0 || next >= _photos.Count) return; // 不循環
            _index = next;
            ShowPhoto(true);
        }

        void ShowPhoto(bool animate)
        {
            var m = Current;
            if (m == null) { Close(); return; }
            EndTyping();
            Deselect();
            _enterT = animate ? 0f : 1f;
            _cardGroup.alpha = animate ? 0f : 1f;
            _cardHolder.anchoredPosition = new Vector2(CardX, -CardY - (animate ? 8f : 0f));

            // 上方：誰拍的（兩行：「小美拍的」／時間）、類別小標籤
            string who = OwnerName(m);
            DateTime.TryParse(m.timestamp, out var t);
            _ownerLabel.text = who + "拍的";
            _ownerTime.text = t == default ? "" : Ago(t);
            _ownerAvatarBg.color = IsMine(m) ? MeAvatar : ChatScreenController.PersonColor(who, false);
            _ownerInitial.text = ChatScreenController.Initial(who, IsMine(m));
            _ownerPhoto?.SetUser(m.takerUserId);
            SetCategory(m.category);

            // 拍立得資料：先用 Firebase 已經有的（同一張），沒有就預設，等監聽回來再更新
            var fb = FirebaseManager.Instance;
            fb?.WatchPolaroid(m.fileName);
            bool have = fb != null && fb.PolaroidFileNow == m.fileName;
            _style = have ? Copy(fb.PolaroidStyleNow) : new PolaroidStyle();
            _stickers.Clear();
            if (have) _stickers.AddRange(fb.PolaroidStickersNow);

            _placeholder.text = PlaceholderFor(m);
            _input.text = "";
            // 換張了（寫標題時不能滑換張，所以這裡通常沒有草稿）：收起卡片上的標題輸入框，不存到新的這張
            if (CapFocused) _capInput.DeactivateInputField();
            _captionDraftDirty = false;
            _mode = InputMode.Comment;
            ShowCaptionEditor(false);

            ReleasePhoto();
            _card.SetPhoto(null, false);
            ApplyStyle();
            RebuildStickers();
            _shownComments = -1;
            BuildComments();
            BuildTray(true);

            if (_loader != null) StopCoroutine(_loader);
            _loader = StartCoroutine(LoadPhoto(m));
        }

        string PlaceholderFor(PhotoMeta m) => IsMine(m) ? "留言…" : $"留言給{OwnerName(m)}…";

        static PolaroidStyle Copy(PolaroidStyle s) => s == null ? new PolaroidStyle() :
            new PolaroidStyle { frame = s.frame, filter = s.filter, caption = s.caption, by = s.by, at = s.at };

        /// <summary>Firebase 送來這張照片的貼紙／畫框／濾鏡／標題。</summary>
        void OnPolaroidData(string file)
        {
            var m = Current;
            var fb = FirebaseManager.Instance;
            if (m == null || fb == null || file != m.fileName) return;
            string oldFilter = _style.filter;
            bool keepCaptionDraft = _mode == InputMode.Caption &&
                                    (_captionDraftDirty || _captionSavePendingFile == m.fileName);
            _style = Copy(fb.PolaroidStyleNow);
            ApplyStyle();
            if (_mode == InputMode.Caption && !CapFocused && !keepCaptionDraft)
            {
                _capInput.text = _style.caption ?? "";
                _captionDraftDirty = false;
            }
            if ((oldFilter ?? "none") != (_style.filter ?? "none")) RefreshFiltered();
            _stickers.Clear();
            _stickers.AddRange(fb.PolaroidStickersNow);
            if (!_draggingSticker) RebuildStickers();
            BuildTray();
        }

        void ApplyStyle()
        {
            _card.ApplyStyle(_style, false, PhotoTime(Current)); // 標題旁不放筆（2026-11-08）；鉛筆在卡片右下
            // 鉛筆、寫標題的字跟畫框字色：鉛筆 70%
            var ink = PolaroidRules.Frame(_style.frame).ink;
            if (_editIcon != null)
            {
                _editIcon.color = new Color(ink.r, ink.g, ink.b, 0.7f);
                _editIcon.enabled = IsOwner && _mode != InputMode.Caption;
            }
            if (_capInput != null)
            {
                _capInput.textComponent.color = ink;
                _capInput.placeholder.color = new Color(ink.r, ink.g, ink.b, 0.4f);
            }
        }

        static DateTime PhotoTime(PhotoMeta m) => m != null && DateTime.TryParse(m.timestamp, out var t) ? t : default;

        // ─── 照片 ──────────────────────────────────────────────────────

        IEnumerator LoadPhoto(PhotoMeta m)
        {
            yield return null; // 先讓卡片和工具區畫出來（讀大圖要一點時間）
            var sq = PolaroidPhoto.LoadSquare(m, PolaroidPhoto.PhotoPx);
            if (this == null) yield break;
            if (Current != m) { if (sq != null) Kill(sq); yield break; }
            _square = sq;
            if (_square != null) _thumbBase = PolaroidPhoto.Square(_square, PolaroidPhoto.ThumbPx);
            RefreshFiltered();
            yield return null;
            // 濾鏡縮圖（用這張照片套每一種濾鏡）
            if (_thumbBase != null)
                foreach (var f in PolaroidRules.Filters)
                {
                    if (Current != m) yield break;
                    _filterThumbs[f.key] = PolaroidPhoto.Filtered(_thumbBase, f.key);
                }
            if (_tab == Tab.Filters) BuildTray();
            _loader = null;
        }

        void RefreshFiltered()
        {
            if (_square == null) return;
            string key = _style.filter ?? PolaroidRules.DefaultFilter;
            if (key == _filteredKey && _filtered != null) return;
            if (_filtered != null) Kill(_filtered);
            _filtered = PolaroidPhoto.Filtered(_square, key);
            _filteredKey = key;
            _card.SetPhoto(_filtered, Current != null && Current.fisheye); // 先裁正方形、套顏色濾鏡，再套魚眼
        }

        void ReleasePhoto()
        {
            if (_loader != null) { StopCoroutine(_loader); _loader = null; }
            if (_square != null) Kill(_square);
            if (_thumbBase != null) Kill(_thumbBase);
            if (_filtered != null) Kill(_filtered);
            foreach (var t in _filterThumbs.Values) if (t != null) Kill(t);
            _filterThumbs.Clear();
            _square = _thumbBase = _filtered = null;
            _filteredKey = null;
        }

        // ─── 上方 ──────────────────────────────────────────────────────

        /// <summary>
        /// 辨識類別小膠囊：接在「誰拍的」後面；高 22、圓角 11、內距 0 9 0 7；色點 8（白圈 2）＋類別名 12 Black（顏色同 5.5 想吃膠囊）。
        /// </summary>
        void SetCategory(string category)
        {
            bool has = CategoryColors(category, out var bg, out var fg, out var dot);
            _category.gameObject.SetActive(has);
            if (!has) return;
            _categoryText.text = category;
            _categoryText.color = fg;
            _categoryBg.color = bg;
            _categoryDot.color = dot;
            float tw = Mathf.Ceil(_categoryText.GetPreferredValues(category).x);
            _categoryText.rectTransform.sizeDelta = new Vector2(tw + 2f, 22f);
            _category.sizeDelta = new Vector2(7f + 12f + 5f + tw + 9f, 22f);
            // 放在兩行字的右邊（取比較寬的那一行），和兩行字一起垂直置中
            float textW = Mathf.Max(_ownerLabel.GetPreferredValues(_ownerLabel.text).x, _ownerTime.GetPreferredValues(_ownerTime.text).x);
            float x = 48f + 24f + 7f + Mathf.Min(150f, Mathf.Ceil(textW)) + 8f;
            _category.anchoredPosition = new Vector2(x, -(10f + (36f - 22f) / 2f));
        }

        /// <summary>類別顏色（polaroid_spec.json category_tag.colors）。</summary>
        static bool CategoryColors(string category, out Color bg, out Color fg, out Color dot)
        {
            switch (category)
            {
                case "美食": bg = PUI.Hex(0xFFE3C7); fg = PUI.Hex(0xA4511B); dot = PUI.Hex(0xF29A3A); return true;
                case "自然": bg = PUI.Hex(0xDDEFD6); fg = PUI.Hex(0x3F6E33); dot = PUI.Hex(0x6FA45F); return true;
                case "城市": bg = PUI.Hex(0xDCE5FA); fg = PUI.Hex(0x3E5CA8); dot = PUI.Hex(0x6F8FE0); return true;
                case "生活人物": bg = PUI.Hex(0xF6E2F4); fg = PUI.Hex(0x8A3F84); dot = PUI.Hex(0xD78AD0); return true;
                case "寵物": bg = PUI.Hex(0xFBF0C4); fg = PUI.Hex(0x8A6A12); dot = PUI.Hex(0xE8C33A); return true;
            }
            bg = fg = dot = Ink;
            return false;
        }

        static string Ago(DateTime t)
        {
            var d = DateTime.Now - t;
            if (d.TotalMinutes < 1) return "剛剛";
            if (d.TotalHours < 1) return $"{(int)d.TotalMinutes} 分鐘前";
            if (d.TotalDays < 1) return $"{(int)d.TotalHours} 小時前";
            if (t.Date == DateTime.Today.AddDays(-1)) return "昨天";
            return t.Year == DateTime.Today.Year ? $"{t.Month}/{t.Day}" : $"{t.Year}/{t.Month}/{t.Day}";
        }

        // ─── 留言（照片左下；2026-12-11 設計 5.26 ②：疊到照片 2/3 高）──────

        /// <summary>
        /// 最新的在最下面（離照片底 10），往上疊到照片高度的 2/3（最多 6 則，<see cref="PolaroidRules.CommentsFit"/>），放不下的舊留言不顯示。
        /// 超過時裁切層的上緣放在最上面那則的上緣、淡出 28（RectMask2D softness），表示上面還有；沒超過時不淡出。
        /// </summary>
        void BuildComments()
        {
            var m = Current;
            var layer = _card.commentLayer;
            for (int i = layer.childCount - 1; i >= 0; i--) Kill(layer.GetChild(i).gameObject);
            _commentPills.Clear();
            _commentMask = null;
            _riseIn = _riseOut = null;
            _riseT = 1f;
            if (m == null) return;
            var list = _captureComments != null ? _captureComments(m) : PhotoComments.Of(m);
            bool grew = _shownComments >= 0 && list.Count > _shownComments;
            _shownComments = list.Count;

            int total = list.Count;
            int shown = PolaroidRules.CommentsShown(total);
            _commentFade = PolaroidRules.CommentsOverflow(total);
            if (shown == 0) return;

            // 裁切層：下緣往照片外多放 28（淡出只要出現在上緣），上緣＝最上面一則的上緣（超過時）或照片 2/3 高（沒超過時）
            const float fade = PolaroidRules.CommentFade;
            float clipTop = _commentFade ? PolaroidRules.CommentY(shown - 1) + PolaroidRules.CommentPillH : PolaroidRules.CommentAreaTop;
            var clip = PUI.Place(layer, "CommentClip", 0, 0, PolaroidRules.PhotoSize, clipTop + fade);
            clip.anchorMin = clip.anchorMax = clip.pivot = new Vector2(0f, 0f);
            clip.anchoredPosition = new Vector2(0f, -fade);
            _commentMask = clip.gameObject.AddComponent<RectMask2D>();
            _lastSoftness = -1;

            // 新留言：多建一則「要離開的」舊留言放在最上面那格的上面，推上去時從上緣淡出
            bool leaving = grew && total > shown;
            int count = shown + (leaving ? 1 : 0);
            for (int j = 0; j < count; j++)
            {
                var e = list[total - 1 - j];
                var pill = BuildCommentPill(clip, e);
                _commentPills.Add(pill);
            }
            if (grew)
            {
                _riseIn = _commentPills[0].gameObject.AddComponent<CanvasGroup>();
                if (leaving) _riseOut = _commentPills[count - 1].gameObject.AddComponent<CanvasGroup>();
                _riseT = 0f;
                LayoutCommentPills(0f);
            }
            else LayoutCommentPills(1f);
        }

        /// <summary>一則留言膠囊（樣式照舊：深色半透明、頭像 22＋「名字：內容」13 白、一行截斷；左右各留 10；高 26）。</summary>
        RectTransform BuildCommentPill(RectTransform parent, ChatEntry e)
        {
            const float h = PolaroidRules.CommentPillH;
            bool mine = !string.IsNullOrEmpty(Me) && e.msg.senderId == Me;
            string name = mine ? "我" : ChatMessage.GetBestDisplayName(e.msg);
            if (string.IsNullOrEmpty(name)) name = "?";
            string text = name + "：" + (e.msg.message ?? "").Replace("\n", " ");

            var pill = PUI.Place(parent, "Comment", 10, 0, 100, h);
            pill.anchorMin = pill.anchorMax = pill.pivot = new Vector2(0f, 0f);
            var bg = PUI.Fill(PUI.Stretch(pill, "Bg"), _skin?.pillComment, true, new Color(27f / 255f, 23f / 255f, 18f / 255f, 0.55f), h / 2f);
            bg.raycastTarget = false;
            var av = PUI.Place(pill, "Avatar", 4, (h - 22f) / 2f, 22, 22);
            UIShapes.AddRounded(av.gameObject, mine ? MeAvatar : ChatScreenController.PersonColor(name, false), 11).raycastTarget = false;
            PUI.Label(_font, av, 0, 0, 22, 22, ChatScreenController.Initial(name, mine), 10, Color.white, TextAlignmentOptions.Center);
            AvatarPhoto.Attach(av, e.msg.senderId);
            var label = PUI.Label(_font, pill, 32, 0, 260, h, text, 13, Color.white, TextAlignmentOptions.Left);
            float tw = Mathf.Min(PolaroidRules.PhotoSize - 20f - 32f - 10f, Mathf.Ceil(label.GetPreferredValues(text).x));
            label.rectTransform.sizeDelta = new Vector2(tw, h);
            pill.sizeDelta = new Vector2(32f + tw + 10f, h);
            return pill;
        }

        /// <summary>t＝0：送出前的位置（舊的都低一格、新的透明）；t＝1：最後的位置。</summary>
        void LayoutCommentPills(float t)
        {
            const float step = PolaroidRules.CommentPillH + PolaroidRules.CommentGap;
            for (int j = 0; j < _commentPills.Count; j++)
            {
                var pill = _commentPills[j];
                if (pill == null) continue;
                // 位置在裁切層裡（裁切層的底在照片底下方 28）
                float y = PolaroidRules.CommentFade + PolaroidRules.CommentY(j);
                if (j == 0) y -= 8f * (1f - t);   // 新的在原地稍微浮上來
                else y -= step * (1f - t);         // 舊的從下一格推上來
                pill.anchoredPosition = new Vector2(10f, y);
            }
            if (_riseIn != null) _riseIn.alpha = t;
            if (_riseOut != null) _riseOut.alpha = 1f - t;
        }

        int _lastSoftness = -1;

        /// <summary>淡出寬度 28 是設計單位；RectMask2D 的 softness 用畫布單位，照卡片目前的縮放換算。</summary>
        void UpdateCommentFade()
        {
            if (_commentMask == null) return;
            int soft = 0;
            if (_commentFade)
            {
                var canvas = _commentMask.GetComponentInParent<Canvas>();
                float root = canvas != null ? canvas.rootCanvas.transform.lossyScale.y : 1f;
                float k = root > 0f ? _commentMask.transform.lossyScale.y / root : 1f;
                soft = Mathf.RoundToInt(PolaroidRules.CommentFade * k);
            }
            if (soft == _lastSoftness) return;
            _lastSoftness = soft;
            _commentMask.softness = new Vector2Int(0, soft);
        }

        // ─── 輸入（留言／標題）──────────────────────────────────────────

        void Submit()
        {
            var m = Current;
            if (m == null) return;
            if (PhotoComments.Send(m, OwnerName(m), _input.text)) _input.text = ""; // 下面的輸入框只留言（2026-12-10）
        }

        /// <summary>點拍立得照片下面的空白處（或右下鉛筆）：直接在卡片上寫標題、打開鍵盤（2026-12-10 使用者決定）。</summary>
        void BeginCaption()
        {
            if (!IsOwner || _capInput == null) return; // 沒登入點了沒反應（2026-12-07 起別人的照片也能寫）
            Deselect();
            if (_input.isFocused) _input.DeactivateInputField();
            if (_mode != InputMode.Caption)
            {
                _mode = InputMode.Caption;
                _capInput.text = _style.caption ?? "";
                _captionDraftDirty = false;
            }
            ShowCaptionEditor(true);
            _capInput.ActivateInputField();
        }

        /// <summary>卡片上的標題輸入框：寫的時候蓋住卡片的標題字、藏起鉛筆；不寫時藏起來。</summary>
        void ShowCaptionEditor(bool on)
        {
            if (_capInput == null) return;
            _capInput.gameObject.SetActive(on);
            _card.caption.enabled = !on;
            if (_editIcon != null) _editIcon.enabled = !on && IsOwner;
        }

        bool _endingTyping;

        bool SaveCaption()
        {
            var m = Current;
            if (m == null || !IsOwner || _capInput == null) return true;
            string caption = PolaroidRules.CleanCaption(_capInput.text);
            string previous = _style.caption ?? "";
            if (caption == previous)
            {
                _captionDraftDirty = false;
                return true;
            }

            var fb = FirebaseManager.Instance;
            if (fb == null || string.IsNullOrEmpty(fb.RoomId))
            {
                ShowHint("標題儲存失敗，請再試一次", 2f);
                return false;
            }

            _style.caption = caption;
            _captionDraftDirty = false;
            ApplyStyle();
            int saveVersion = ++_captionSaveVersion;
            _captionSavePendingFile = m.fileName;
            bool callbackResolved = false;
            bool callbackOk = false;
            fb.SetPolaroidStyle(m.fileName, Copy(_style), ok =>
            {
                callbackResolved = true;
                callbackOk = ok;
                if (this == null || saveVersion != _captionSaveVersion) return;
                _captionSavePendingFile = null;
                if (!_open || Current != m || ok) return;

                bool hasNewerDraft = _mode == InputMode.Caption &&
                                     PolaroidRules.CleanCaption(_capInput.text) != caption;
                if (_style.caption == caption)
                {
                    _style.caption = previous;
                    ApplyStyle();
                }
                _mode = InputMode.Caption;
                ShowCaptionEditor(true); // 卡片上留著沒存成功的標題，點一下再試
                if (!hasNewerDraft) _capInput.text = caption;
                _captionDraftDirty = true;
                ShowHint("標題儲存失敗，請再試一次", 2f);
            });
            return !callbackResolved || callbackOk;
        }

        void EndTyping()
        {
            if (_input == null || _endingTyping) return;
            _endingTyping = true;
            if (_mode == InputMode.Caption && !SaveCaption())
            {
                if (CapFocused) _capInput.DeactivateInputField();
                _endingTyping = false;
                return;
            }
            if (_input.isFocused) _input.DeactivateInputField();
            if (CapFocused) _capInput.DeactivateInputField();
            if (_mode == InputMode.Caption)
            {
                _mode = InputMode.Comment;
                _captionDraftDirty = false;
                ShowCaptionEditor(false);
            }
            _endingTyping = false;
        }

        /// <summary>點拍立得空白處：收起鍵盤、取消選取貼紙。</summary>
        void OnCardTapped()
        {
            if (_mode == InputMode.Caption) { EndTyping(); return; }
            if (_input.isFocused) { EndTyping(); return; }
            Deselect();
        }

        // ─── 版面 ──────────────────────────────────────────────────────

        void Relayout()
        {
            float w = _root.rect.width, h = _root.rect.height;
            if (w <= 0f || h <= 0f) return;
            var safe = Screen.safeArea;
            float scale = _canvas.rootCanvas.scaleFactor;
            float px = scale > 0f ? 1f / scale : 1f;
            bool capFocus = CapFocused;
            float kb = (_input.isFocused || capFocus) && TouchScreenKeyboard.visible ? TouchScreenKeyboard.area.height * px : 0f;
            if (Mathf.Approximately(w, _lastW) && Mathf.Approximately(h, _lastH) && safe == _lastSafe && Mathf.Approximately(kb, _lastKb) && capFocus == _lastCapFocus) return;
            _lastW = w; _lastH = h; _lastSafe = safe; _lastKb = kb; _lastCapFocus = capFocus;

            float top = (Screen.height - safe.yMax) * px, bottom = safe.yMin * px; // 畫布單位
            // 設計框 390 × 772 放進安全區：寬、高都要放得下
            _k = Mathf.Min(w / DesignW, Mathf.Max(1f, h - top - bottom) / DesignH);
            _design.localScale = Vector3.one * _k;
            _design.anchoredPosition = new Vector2(0f, -top);
            // 在卡片上寫標題時：整個畫面往上推，讓標題那一塊在鍵盤上方（2026-12-10）
            if (capFocus && kb > 0f)
            {
                float capBottom = top + (CardY + CaptionY + CaptionH + 12f) * _k;
                float lift = Mathf.Max(0f, capBottom - (h - kb));
                _design.anchoredPosition = new Vector2(0f, -top + lift);
            }

            // 打字時留言框移到鍵盤正上方；沒有鍵盤（Editor）就留在原位
            float y = InputY;
            if (kb > 0f) y = Mathf.Min(InputY, (h - top - kb) / _k - InputH - 8f);
            _inputBar.anchoredPosition = new Vector2(14f, -y);
        }

        // ─── 建立介面 ──────────────────────────────────────────────────

        void Build(bool capture = false)
        {
            _skin = PolaroidSkin.Load();
            if (_skin == null) Debug.LogWarning("[Polaroid] 找不到 Resources/UI/PolaroidSkin，先用程式畫的形狀（執行 BlockPet/Polaroid/Build Polaroid Skin）");
            _font = _skin != null ? _skin.font : null;

            if (!capture)
            {
                _canvas = gameObject.AddComponent<Canvas>();
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.sortingOrder = 37; // 聊天室 33、相簿 34 之上
                var scaler = gameObject.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                gameObject.AddComponent<GraphicRaycaster>();
            }
            _group = gameObject.AddComponent<CanvasGroup>();
            _root = (RectTransform)transform;

            var bg = PUI.Stretch(_root, "Bg").gameObject.AddComponent<Image>();
            bg.color = Bg;
            PUI.MakeButton(bg.gameObject, bg, OnCardTapped); // 點空白處收起鍵盤

            _design = new GameObject("Design", typeof(RectTransform)).GetComponent<RectTransform>();
            _design.SetParent(_root, false);
            _design.anchorMin = _design.anchorMax = new Vector2(0.5f, 1f);
            _design.pivot = new Vector2(0.5f, 1f);
            _design.sizeDelta = new Vector2(DesignW, DesignH);

            BuildTop();
            BuildCard();
            BuildPanel();
            BuildInput();
            BuildToasts();
            gameObject.SetActive(false);
        }

#if UNITY_EDITOR
        /// <summary>
        /// Editor 截圖用（BlockPet/Debug/拍立得截圖，不按 Play）：在 parent 裡建整個畫面，用給的照片、樣式、貼紙、留言。
        /// tab 0 貼紙／1 畫框／2 濾鏡；selectId＝要選取的自己的貼紙。
        /// </summary>
        public static GameObject BuildForCapture(RectTransform parent, PhotoMeta meta, Texture2D photo, PolaroidStyle style,
            List<PolaroidSticker> stickers, List<ChatEntry> comments, string me, int tab, string selectId, float scale)
        {
            _captureMe = me;
            _captureComments = _ => comments ?? new List<ChatEntry>();
            var go = new GameObject("PolaroidCapture", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            var s = go.AddComponent<PolaroidScreen>();
            s.Build(capture: true); // 截圖畫在截圖用的畫布上，不建自己的最上層畫布
            go.SetActive(true);
            s._design.localScale = Vector3.one * scale;
            s._design.anchoredPosition = Vector2.zero;
            s._photos.Add(meta);
            s._index = 0;
            s._tab = (Tab)tab;
            s.ShowPhoto(false);
            if (s._loader != null) { s.StopCoroutine(s._loader); s._loader = null; }
            s._style = Copy(style);
            s._stickers.AddRange(stickers);
            s.ApplyStyle();
            s.RebuildStickers();
            s._square = PolaroidPhoto.Square(photo, PolaroidPhoto.PhotoPx);
            s._thumbBase = PolaroidPhoto.Square(photo, PolaroidPhoto.ThumbPx);
            s.RefreshFiltered();
            foreach (var f in PolaroidRules.Filters) s._filterThumbs[f.key] = PolaroidPhoto.Filtered(s._thumbBase, f.key);
            s.BuildTray(true);
            if (!string.IsNullOrEmpty(selectId)) s.ShowSelection(selectId);
            _captureMe = null;
            _captureComments = null;
            return go;
        }
#endif

        void BuildTop()
        {
            // 返回：(6, 6) 點擊範圍 44；‹ 線條 28，沒有底
            var back = PUI.Place(_design, "Back", 6, 6, 44, 44);
            var hit = PUI.Hit(back);
            var icon = PUI.Icon(back, _skin?.iconBack, 8, 8, 28, Color.white);
            if (icon.sprite == null) PUI.Label(_font, back, 0, 0, 44, 44, "‹", 30, Ink, TextAlignmentOptions.Center);
            Glow(icon);
            PUI.MakeButton(back.gameObject, hit, Close);

            // 誰拍的：(48, 10) 高 36、間距 7；頭像 24＋「小美拍的」13 Black／「3 分鐘前」11 Bold #8A7B68
            _ownerAvatar = PUI.Place(_design, "OwnerAvatar", 48, 16, 24, 24);
            _ownerAvatarBg = UIShapes.AddRounded(_ownerAvatar.gameObject, MeAvatar, 12);
            _ownerAvatarBg.raycastTarget = false;
            _ownerInitial = PUI.Label(_font, _ownerAvatar, 0, 0, 24, 24, "", 11, Color.white, TextAlignmentOptions.Center);
            _ownerPhoto = AvatarPhoto.Attach(_ownerAvatar, null);
            _ownerLabel = PUI.Label(_font, _design, 48f + 24f + 7f, 9, 150, 20, "", 13, Ink, TextAlignmentOptions.BottomLeft);
            _ownerLabel.overflowMode = TextOverflowModes.Overflow; // 一行；太長時 SetCategory 會限制寬度
            _ownerTime = PUI.Label(_font, _design, 48f + 24f + 7f, 29, 150, 18, "", 11, Note, TextAlignmentOptions.TopLeft);
            _ownerTime.overflowMode = TextOverflowModes.Overflow;

            // 辨識類別小膠囊（位置在 SetCategory 依名字寬度放）
            _category = PUI.Place(_design, "Category", 160, 17, 80, 22);
            _categoryBg = PUI.Fill(PUI.Stretch(_category, "Bg"), _skin?.tagCat, true, Color.white, 11);
            _categoryBg.raycastTarget = false;
            var dotRt = PUI.Place(_category, "Dot", 7, 5, 12, 12);
            var ring = UIShapes.AddRounded(dotRt.gameObject, Color.white, 6);
            ring.raycastTarget = false;
            _categoryDot = UIShapes.AddRounded(PUI.Place(dotRt, "Fill", 2, 2, 8, 8).gameObject, Color.white, 4);
            _categoryDot.raycastTarget = false;
            _categoryText = PUI.Label(_font, _category, 7f + 12f + 5f, 0, 60, 22, "", 12, Ink, TextAlignmentOptions.Left);

            // 右上：分享、下載（右 4、上 6；每顆點擊範圍 38 × 44；沒有底的線條圖示 23，白光）
            TopIcon("Download", DesignW - 4f - 38f, _skin?.iconDownload, "↓", () => Export(false));
            TopIcon("Share", DesignW - 4f - 38f - 38f, _skin?.iconShare, "↑", () => Export(true));
        }

        void TopIcon(string name, float x, Sprite sprite, string fallback, UnityEngine.Events.UnityAction onClick)
        {
            var b = PUI.Place(_design, name, x, 6, 38, 44);
            var hit = PUI.Hit(b);
            var icon = PUI.Icon(b, sprite, (38f - 23f) / 2f, (44f - 23f) / 2f, 23, Color.white);
            if (icon.sprite == null) PUI.Label(_font, b, 0, 0, 38, 44, fallback, 20, Ink, TextAlignmentOptions.Center);
            Glow(icon);
            PUI.MakeButton(b.gameObject, hit, onClick);
        }

        /// <summary>線條圖示的淡白光（同 5.25 Home 鍵）：圖示後面墊一層放大一點的白色半透明複本。</summary>
        static void Glow(Image icon)
        {
            if (icon == null || icon.sprite == null) return;
            var g = PUI.Stretch(icon.rectTransform, "Glow");
            g.offsetMin = new Vector2(-1.5f, -1.5f);
            g.offsetMax = new Vector2(1.5f, 1.5f);
            g.SetAsFirstSibling();
            var img = g.gameObject.AddComponent<Image>();
            img.sprite = PUI.White(icon.sprite);
            img.preserveAspect = true;
            img.color = new Color(1f, 252f / 255f, 244f / 255f, 0.75f);
            img.raycastTarget = false;
            // 子物件畫在父物件上面：把圖示本身的圖換到最上層
            var top = PUI.Stretch(icon.rectTransform, "Line");
            var line = top.gameObject.AddComponent<Image>();
            line.sprite = icon.sprite;
            line.preserveAspect = true;
            line.color = icon.color;
            line.raycastTarget = false;
            icon.color = new Color(0, 0, 0, 0);
        }

        void BuildCard()
        {
            _cardHolder = PUI.Place(_design, "CardHolder", CardX, CardY, PolaroidRules.CardW, PolaroidRules.CardH);
            _cardGroup = _cardHolder.gameObject.AddComponent<CanvasGroup>();
            _card = new PolaroidCard(_cardHolder, _skin, _font, true);

            // 整張卡片：左右滑換張（拖自己的貼紙時不換，見 StickerHandle）、點空白處取消選取／收鍵盤
            var hitImg = _card.root.gameObject.AddComponent<Image>();
            hitImg.color = new Color(0, 0, 0, 0);
            var swipe = _card.root.gameObject.AddComponent<HandSwipe>();
            swipe.space = _design;
            swipe.canSwipe = () => !_draggingSticker && !_input.isFocused && !CapFocused;
            swipe.onEnd = dx => { if (dx < -40f) Go(1); else if (dx > 40f) Go(-1); };
            PUI.MakeButton(_card.root.gameObject, hitImg, OnCardTapped);

            // 標題：點照片下面的空白處，直接在卡片上寫（2026-12-10 使用者決定）
            var capHit = PUI.Place(_card.root, "CaptionHit", CaptionX, CaptionY, CaptionW, CaptionH);
            var capImg = PUI.Hit(capHit);
            PUI.MakeButton(capHit.gameObject, capImg, BeginCaption);
            capHit.SetSiblingIndex(_card.stickerLayer.GetSiblingIndex()); // 在貼紙下面
            BuildCaptionInput();

            // 鉛筆：卡片右下（右 8、下 8），點擊範圍 34；透明、只有鉛筆線條 20。提示空白處可以寫標題，點了也開始寫
            // （2026-12-10 使用者決定放回來；以前是切換寵物頁／裝飾頁的編輯鈕）
            var edit = PUI.Place(_card.root, "Edit", PolaroidRules.CardW - 8f - 34f, PolaroidRules.CardH - 8f - 34f, 34, 34);
            var editHit = PUI.Hit(edit);
            _editIcon = PUI.Icon(edit, PUI.White(_skin?.iconEdit), 7, 5, 20, Ink);
            if (_editIcon.sprite == null) { _editIcon.enabled = true; _editIcon.color = Ink; }
            PUI.MakeButton(edit.gameObject, editHit, BeginCaption);

            // 下載完成時閃白
            _flash = PUI.Stretch(_card.root, "Flash").gameObject.AddComponent<Image>();
            _flash.raycastTarget = false;
            _flash.enabled = false;
        }

        /// <summary>卡片上的標題輸入框：和卡片的標題字同位置、同字型大小、置中、轉 −2°；平常藏著。</summary>
        void BuildCaptionInput()
        {
            var box = PUI.PlaceCentered(_card.root, "CaptionInput", CaptionX, CaptionY, CaptionW, CaptionH);
            box.localRotation = Quaternion.Euler(0f, 0f, 2f);
            box.gameObject.SetActive(false); // 先設定好 TMP_InputField 的欄位再啟用
            var hit = PUI.Hit(box);
            var area = PUI.Place(box, "Text Area", 0, 0, CaptionW, CaptionH);
            area.gameObject.AddComponent<RectMask2D>();
            var ph = PUI.Label(_font, area, 0, 0, CaptionW, CaptionH, "寫一句標題…", 24, new Color(0f, 0f, 0f, 0.4f), TextAlignmentOptions.Center);
            var text = PUI.Label(_font, area, 0, 0, CaptionW, CaptionH, "", 24, Color.black, TextAlignmentOptions.Center);
            _capInput = box.gameObject.AddComponent<TMP_InputField>();
            _capInput.targetGraphic = hit;
            _capInput.textViewport = area;
            _capInput.textComponent = text;
            _capInput.placeholder = ph;
            _capInput.lineType = TMP_InputField.LineType.SingleLine;
            _capInput.characterLimit = PolaroidRules.CaptionMax;
            _capInput.shouldHideMobileInput = true; // 直接在卡片上看到字
            if (_font != null) _capInput.fontAsset = _font;
            _capInput.onSubmit.AddListener(_ => EndTyping());
            _capInput.onValueChanged.AddListener(_ => { if (_mode == InputMode.Caption) _captionDraftDirty = true; });
            _capInput.onDeselect.AddListener(_ =>
            {
                // 點到別的地方（不是送出）：存起來、收起輸入框
                if (!_endingTyping && _mode == InputMode.Caption && !CapFocused) EndTyping();
            });
            box.gameObject.SetActive(true);
            box.gameObject.SetActive(false);
            box.SetSiblingIndex(_card.stickerLayer.GetSiblingIndex()); // 在貼紙下面
        }

        void BuildInput()
        {
            // 左右 14、y 706、高 46：底 #FFFCF4、圓角 23、陰影；內距 0 5 0 14；送出 36 圓 #E86B4F＋白紙飛機
            float bw = DesignW - 28f;
            _inputBar = PUI.Place(_design, "InputBar", 14, InputY, bw, InputH);
            UIShapes.AddShadow(_inputBar, new Color(60f / 255f, 45f / 255f, 25f / 255f, 0.16f), 23, 10, 3);
            var barImg = PUI.Fill(PUI.Stretch(_inputBar, "Bg"), _skin?.inputBar, true, Cream, 23);

            float iw = bw - 14f - 5f - 36f - 8f;
            var field = PUI.Place(_inputBar, "Input", 14, 0, iw, InputH);
            field.gameObject.SetActive(false); // 先設定好 TMP_InputField 的欄位再啟用
            var fieldImg = PUI.Hit(field);
            var area = PUI.Place(field, "Text Area", 0, 0, iw, InputH);
            area.gameObject.AddComponent<RectMask2D>();
            _placeholder = PUI.Label(_font, area, 0, 0, iw, InputH, "留言…", 15, new Color(Note.r, Note.g, Note.b, 0.85f), TextAlignmentOptions.Left);
            var text = PUI.Label(_font, area, 0, 0, iw, InputH, "", 15, Ink, TextAlignmentOptions.Left);
            text.overflowMode = TextOverflowModes.Overflow;
            _input = field.gameObject.AddComponent<TMP_InputField>();
            _input.targetGraphic = fieldImg;
            _input.textViewport = area;
            _input.textComponent = text;
            _input.placeholder = _placeholder;
            _input.lineType = TMP_InputField.LineType.SingleLine;
            _input.characterLimit = 200;
            _input.shouldHideMobileInput = true; // 留言框自己會移到鍵盤上方
            _input.onSubmit.AddListener(_ => Submit());
            if (_font != null) _input.fontAsset = _font;
            field.gameObject.SetActive(true);

            var send = PUI.Place(_inputBar, "Send", bw - 5f - 36f, 5, 36, 36);
            var sendImg = PUI.Fill(send, _skin?.btnSend, false, Coral, 18);
            PUI.Icon(send, _skin?.iconSend, 10.5f, 10.5f, 15, Color.white);
            PUI.MakeButton(send.gameObject, sendImg, Submit);
            barImg.raycastTarget = true;
        }
    }
}
