using System;
using BlockPet.Feed;
using BlockPet.Onboarding;
using BlockPet.UI.Home;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BlockPet.UI.Onboarding
{
    /// <summary>新手導覽的一般畫面：① 開場 ② 綁帳號 ③ 名字頭像 ④ 開始方式 ⑤ 選蛋 ⑧ 寵物取名、J1 邀請碼、J2 營地預覽。</summary>
    public partial class OnboardingFlow
    {
        string _playerName;
        TMP_Text _loginStatus;
        CanvasGroup _loginButtons;
        bool _loginBusy;
        RectTransform _lift; // 鍵盤出來時往上推的面板

        string PlayerName()
        {
            if (!string.IsNullOrWhiteSpace(_playerName)) return _playerName;
            var fb = FirebaseManager.Instance;
            string n = fb != null ? fb.GetDisplayName() : "";
            return n == "Guest" ? "" : n;
        }

        string PetName()
        {
            var fb = FirebaseManager.Instance;
            return fb != null && !string.IsNullOrWhiteSpace(fb.CurrentPetName) ? fb.CurrentPetName : "寵物";
        }

        // ─── ① 開場 ───────────────────────────────────────────────

        void ShowIntro()
        {
            _step = OnbStep.Intro;
            var s = NewScreen(Bg);
            Round(Place(s, "Halo", 45, 150, 300, 300), Halo, 150);
            Text(Place(s, "Logo", 0, 150, W, 60), "PicPals", 46, Ink);
            Round(Place(s, "PetShadow", 135, 368, 120, 16), new Color(0.23f, 0.18f, 0.13f, 0.12f), 8);
            var pet = Picture(s, "Pet", PetBreedArt.For(0), 110, 215, 170, 150);
            pet.gameObject.AddComponent<OnbAnim>().Bob(8f, 2.4f);
            var story = Text(Place(s, "Story", 22, 400, W - 44, 100), "小狗在家等你。\n牠只有看到你的生活，\n才會開心。", 19, Muted);
            story.lineSpacing = 20f;
            BottomButton(s, "開始養寵物", ShowLogin);
        }

        // ─── ② 綁帳號 ─────────────────────────────────────────────

        void ShowLoginScreen(string error)
        {
            _step = OnbStep.Login;
            _loginBusy = false;
            // 換帳號：上一個帳號的導覽狀態不能帶過來
            _progress = null;
            _playerName = null;
            _joined = false;
            var s = NewScreen(Bg);
            Text(Place(s, "Logo", 0, 110, W, 46), "PicPals", 34, Ink);
            Picture(s, "Pet", PetBreedArt.For(0), 135, 170, 120, 106);

            var terms = Text(PlaceBottom(s, "Terms", 22, 22, W - 44, 30),
                "繼續即表示你同意 <link=terms><color=#2F5BC0>服務條款</color></link> 與 <link=privacy><color=#2F5BC0>隱私權政策</color></link>", 11, Muted);
            terms.raycastTarget = true;
            terms.gameObject.AddComponent<OnbLinks>().Open = id => Application.OpenURL(id == "privacy"
                ? BlockPet.UI.Settings.SettingsScreenController.PrivacyPolicyUrl
                : BlockPet.UI.Settings.SettingsScreenController.TermsUrl);

            var buttons = NewRect(s, "Buttons");
            Stretch(buttons);
            _loginButtons = buttons.gameObject.AddComponent<CanvasGroup>();

            float b = 62f;
            Secondary(PlaceBottom(buttons, "Email", 22, b, W - 44, 48), "用 Email 開始", Color.white, Ink, 14, OpenEmail);
            b += 58f;
            if (FirebaseManager.GoogleSignInAvailable)
            {
                Secondary(PlaceBottom(buttons, "Google", 22, b, W - 44, 48), "用 Google 開始", Color.white, Ink, 14,
                    () => DoLogin(() => FirebaseManager.Instance?.SignInWithGoogle()));
                b += 58f;
            }
            if (Application.platform != RuntimePlatform.Android)
            {
                Secondary(PlaceBottom(buttons, "Apple", 22, b, W - 44, 56), "用 Apple 開始", Hex(0x1C1C1C), Color.white, 16,
                    () => DoLogin(() => FirebaseManager.Instance?.SignInWithApple()));
                b += 66f;
            }
            Text(PlaceBottom(s, "Sub", 22, b + 6, W - 44, 20), "換手機也找得回你的寵物和營地", 13, Muted);
            Text(PlaceBottom(s, "Title", 22, b + 30, W - 44, 36), "先登入，寵物才不會不見", 26, Ink);
            _loginStatus = Text(PlaceBottom(s, "Status", 22, b + 72, W - 44, 22), error ?? "", 13, Red);
        }

        void DoLogin(Action signIn)
        {
            if (_loginBusy) return;
            _loginBusy = true;
            if (_loginButtons != null) _loginButtons.interactable = false;
            if (_loginStatus != null) { _loginStatus.text = "登入中…"; _loginStatus.color = Muted; }
            signIn?.Invoke();
        }

        void OnLoginResult(bool ok)
        {
            if (_step != OnbStep.Login || !_loginBusy) return;
            if (!ok) { LoginFailed(); return; }
            if (_loginStatus != null) _loginStatus.text = "登入成功，準備中…";
            // 接下來由 PageManager → LoginUIHandler.RouteAfterLogin → 這裡的 RouteAfterLogin 帶去 ③
            StartCoroutine(RouteFallback());
        }

        /// <summary>登出後 PageManager 在關著的頁面容器底下收不到登入事件：1.5 秒還沒分流就自己叫 LoginUIHandler 分流。</summary>
        System.Collections.IEnumerator RouteFallback()
        {
            yield return new WaitForSecondsRealtime(1.5f);
            if (_step != OnbStep.Login || _routing) yield break;
            var fb = FirebaseManager.Instance;
            if (fb == null || string.IsNullOrEmpty(fb.GetUserId())) yield break;
            var pages = FindObjectOfType<PageManager>(true);
            FindObjectOfType<LoginUIHandler>(true)?.ResumeLastRoomOnLaunch(pages);
        }

        void OnLoginCanceled()
        {
            if (_step == OnbStep.Login && _loginBusy) LoginFailed();
        }

        void LoginFailed()
        {
            _loginBusy = false;
            if (_loginButtons != null) _loginButtons.interactable = true;
            if (_loginStatus != null) { _loginStatus.text = OnboardingRules.LoginFailed; _loginStatus.color = Red; }
        }

        /// <summary>Email：用現有的登入畫面（AuthScreenController），導覽模式不問暱稱；返回回到這頁。</summary>
        void OpenEmail()
        {
            if (_loginBusy) return;
            ClearScreen();
            _step = OnbStep.Login;
            BlockPet.UI.Auth.AuthScreenController.OpenForOnboarding(ShowLogin);
        }

        // ─── ③ 名字和頭像 ─────────────────────────────────────────

        void ShowProfile()
        {
            Save(OnbStep.Profile);
            var s = NewScreen(Bg);
            Title(s, "你叫什麼名字？", 64);

            // 頭像：點了從相簿選（AvatarManager），可以跳過（用預設頭像）
            var ring = Place(s, "Avatar", 137, 124, 116, 116);
            AvatarRing(ring);
            var mask = Place(ring, "Mask", 4, 4, 108, 108);
            var maskImg = Round(mask, Disabled, 54);
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var photoRt = NewRect(mask, "Photo");
            Stretch(photoRt);
            var photo = photoRt.gameObject.AddComponent<RawImage>();
            photo.raycastTarget = false;
            var plus = Text(Place(mask, "Plus", 0, 0, 108, 108), "＋\n<size=12>加照片</size>", 30, Muted);
            void RefreshAvatar()
            {
                var tex = AvatarManager.Instance != null ? AvatarManager.Instance.CurrentAvatar : null;
                photo.texture = tex;
                photo.enabled = tex != null;
                plus.enabled = tex == null;
            }
            RefreshAvatar();
            maskImg.raycastTarget = true;
            var pick = ring.gameObject.AddComponent<Button>();
            pick.targetGraphic = maskImg;
            pick.onClick.AddListener(() => AvatarManager.Instance?.PickAvatarFromGallery(_ => { if (this != null && ring != null) RefreshAvatar(); }));
            Text(Place(s, "AvatarHint", 22, 248, W - 44, 18), "點一下從相簿選頭貼，也可以跳過", 12, Muted);

            Text(Place(s, "Label", 22, 284, W - 44, 20), "名字（營地成員會看到）", 13, Muted, TextAlignmentOptions.Left);
            var input = Input(s, 22, 308, W - 44, 50, "例如 小美", OnboardingRules.NameMax, 16, TextAlignmentOptions.Left, out _);
            string pre = OnboardingRules.ClampName(PlayerName());
            input.text = pre;
            var hint = Text(Place(s, "Hint", 22, 366, W - 44, 18),
                string.IsNullOrEmpty(pre) ? $"最多 {OnboardingRules.NameMax} 個字" : $"已帶入帳號的名字，可以改（最多 {OnboardingRules.NameMax} 個字）",
                12, Muted, TextAlignmentOptions.Left);

            MainButton next = null;
            next = BottomButton(s, "下一步", () =>
            {
                string name = OnboardingRules.ClampName((input.text ?? "").Trim());
                if (!OnboardingRules.NameReady(name)) return;
                var fb = FirebaseManager.Instance;
                if (fb == null) return;
                next.SetReady(false);
                fb.SetDisplayName(name, ok =>
                {
                    if (this == null || next.button == null) return;
                    if (!ok)
                    {
                        hint.text = "名字沒有存成功，再試一次";
                        hint.color = Red;
                        next.SetReady(true);
                        return;
                    }
                    _playerName = name;
                    ShowStart();
                });
            });
            next.SetReady(OnboardingRules.NameReady(input.text));
            input.onValueChanged.AddListener(v => next.SetReady(OnboardingRules.NameReady(v)));
        }

        /// <summary>頭像外圈：白邊＋淡陰影。</summary>
        static void AvatarRing(RectTransform ring)
        {
            BlockPet.Hand.UIShapes.AddShadow(ring, new Color(0.12f, 0.16f, 0.08f, 0.2f), 58, 8, 4);
            Round(Place(ring, "White", 0, 0, ring.sizeDelta.x, ring.sizeDelta.y), Color.white, ring.sizeDelta.x / 2f);
        }

        // ─── ④ 開始方式 ───────────────────────────────────────────

        void ShowStart()
        {
            Save(OnbStep.Start);
            var s = NewScreen(Bg);
            BackButton(s, ShowProfile);
            Title(s, "你想怎麼開始？", 70);
            StartCard(s, 136, Halo, BlockPet.UI.Market.MarketScreenController.FindSprite(OnboardingRules.EggLooks[0]), null,
                "孵一顆自己的蛋", "建立新營地，再邀朋友一起養", () => { if (OnboardingRules.AfterStart(StartChoice.Hatch) == OnbStep.Egg) ShowEgg(); });
            StartCard(s, 272, Hex(0xDCE7FA), null, "碼",
                "我有朋友的邀請碼", "加入朋友的營地，一起養牠", () => { if (OnboardingRules.AfterStart(StartChoice.Join) == OnbStep.JoinCode) ShowJoinCode(); });
        }

        void StartCard(RectTransform s, float top, Color tile, Sprite icon, string iconText, string title, string sub, Action onClick)
        {
            const float w = W - 44f, h = 120f;
            var card = Place(s, "Card", 22, top, w, h);
            BlockPet.Hand.UIShapes.AddShadow(card, new Color(30 / 255f, 40 / 255f, 20 / 255f, 0.25f), 22, 16, 6);
            Round(Place(card, "Line", 0, 0, w, h), Line, 22);
            var fill = Round(Place(card, "Fill", 2, 2, w - 4, h - 4), Color.white, 20);
            fill.raycastTarget = true;
            var t = Place(card, "Icon", 18, 22, 76, 76);
            Round(t, tile, 20);
            if (icon != null) Picture(t, "Egg", icon, 15, 10, 46, 56);
            else Text(t, iconText, 30, Blue);
            Text(Place(card, "Title", 110, 26, w - 128, 30), title, 21, Ink, TextAlignmentOptions.Left);
            Text(Place(card, "Sub", 110, 60, w - 128, 40), sub, 13, Muted, TextAlignmentOptions.TopLeft);
            var b = card.gameObject.AddComponent<Button>();
            b.targetGraphic = fill;
            b.onClick.AddListener(() => onClick?.Invoke());
        }

        // ─── ⑤ 選蛋 ───────────────────────────────────────────────

        void ShowEgg()
        {
            _step = OnbStep.Egg;
            var s = NewScreen(Bg);
            BackButton(s, ShowStart);
            Title(s, "選一顆蛋", 70);
            Text(Place(s, "Sub", 22, 112, W - 44, 20), "免費的第一顆蛋・選好就不能換囉", 13, Muted);

            int n = OnboardingRules.EggLooks.Length;
            var eggs = new RectTransform[n];
            var glows = new Image[n];
            var tags = new Image[n];
            var anims = new OnbAnim[n];
            int selected = 1; // 設計稿預設選中間那顆
            const float colW = 104f, rowTop = 176f, rowH = 230f;
            void Refresh()
            {
                for (int i = 0; i < n; i++)
                {
                    bool on = i == selected;
                    float ew = on ? 104f : 80f, eh = ew * 1.15f;
                    eggs[i].sizeDelta = new Vector2(ew, eh);
                    // pivot 在下緣中間：蛋的底對齊名牌上方，選中的抬高 16
                    eggs[i].anchoredPosition = new Vector2(colW / 2f, -(rowH - 40f) + (on ? 16f : 0f));
                    glows[i].enabled = on;
                    tags[i].color = on ? Yellow : Color.white;
                    anims[i].enabled = on;
                    if (!on) eggs[i].localRotation = Quaternion.identity;
                }
            }
            for (int i = 0; i < n; i++)
            {
                int idx = i;
                var col = Place(s, "Egg" + i, 22 + i * (W - 44 - colW) / (n - 1), rowTop, colW, rowH);
                var hit = col.gameObject.AddComponent<Image>();
                hit.color = new Color(0, 0, 0, 0);
                glows[i] = Round(Place(col, "Glow", -13, 40, 130, 130), new Color(Yellow.r, Yellow.g, Yellow.b, 0.35f), 65);
                var sprite = BlockPet.UI.Market.MarketScreenController.FindSprite(OnboardingRules.EggLooks[i]);
                eggs[i] = Picture(col, "Image", sprite, 0, 0, 80, 92).rectTransform;
                eggs[i].pivot = new Vector2(0.5f, 0f);
                anims[i] = eggs[i].gameObject.AddComponent<OnbAnim>().Wobble(6f, 1.6f);
                tags[i] = Round(Place(col, "Tag", 12, rowH - 28, 80, 28), Color.white, 14);
                Text(tags[i].rectTransform, OnboardingRules.EggNames[i], 13, Ink);
                col.gameObject.AddComponent<Button>().onClick.AddListener(() => { selected = idx; Refresh(); });
            }
            Refresh();

            var status = Text(PlaceBottom(s, "Status", 22, 90, W - 44, 20), "", 13, Red);
            MainButton go = null;
            go = BottomButton(s, "就是這顆！", () => CreateCamp(go, status));
        }

        /// <summary>按「就是這顆！」同時建立營地（免費、不跳付費提示；外觀只是樣子，品種開蛋時 PetBreeds.Roll）。</summary>
        void CreateCamp(MainButton go, TMP_Text status)
        {
            var fb = FirebaseManager.Instance;
            if (fb == null) return;
            if (_progress == null) _progress = new OnboardingProgress();
            if (!OnboardingRules.ShouldCreateRoom(_progress))
            {
                // 已經建過（回來繼續）：不再多建一個
                EnterRoom(_progress.roomId);
                StartCoroutine(AfterHomeShown(ShowCamera));
                return;
            }
            go.SetReady(false);
            go.label.text = "建立營地中…";
            status.text = "";
            string code = OnboardingRules.NewInviteCode(new System.Random());
            fb.CreateRoom(code, OnboardingRules.CampName(PlayerName()), (ok, err) =>
            {
                if (this == null) return;
                if (!ok)
                {
                    Debug.LogWarning("[Onboarding] 建立營地失敗：" + err);
                    if (go.button == null) return;
                    go.SetReady(true);
                    go.label.text = "就是這顆！";
                    status.text = "營地沒有建立成功，再試一次";
                    return;
                }
                _joined = false;
                _progress.roomId = code;
                Save(OnbStep.Camera);
                EnterRoom(code);
                StartCoroutine(AfterHomeShown(ShowCamera));
            });
        }

        // ─── ⑧ 寵物取名 ───────────────────────────────────────────

        void ShowPetName()
        {
            Save(OnbStep.PetName);
            HatchScreen.OnboardingMode = false;
            NewScreen(new Color(30 / 255f, 40 / 255f, 20 / 255f, 0.35f));

            float safeBottom = Screen.safeArea.yMin * W / Mathf.Max(1, Screen.width);
            float h = 330f + safeBottom;
            var sheet = PlaceBottom(_screen, "Sheet", 0, -30, W, h + 30);
            _lift = sheet;
            Round(sheet, Panel, 28).raycastTarget = true;
            var c = Place(sheet, "Content", 22, 24, W - 44, 300);
            Text(Place(c, "Title", 0, 0, W - 44, 32), "幫牠取個名字", 24, Ink);
            Text(Place(c, "Label", 0, 46, W - 44, 20), "寵物名字", 13, Muted, TextAlignmentOptions.Left);
            var input = Input(c, 0, 70, W - 44, 50, "例如 BowBow", OnboardingRules.NameMax, 16, TextAlignmentOptions.Left, out _);
            var info = Place(c, "Info", 0, 132, W - 44, 58);
            Round(info, Hex(0xF2E9D8), 14);
            Text(Place(info, "Camp", 12, 8, W - 68, 22), $"營地名稱：<b>{OnboardingRules.CampName(PlayerName())}</b>", 13, Ink, TextAlignmentOptions.Left);
            Text(Place(info, "Note", 12, 32, W - 68, 18), "之後可以在空間資訊改", 12, Muted, TextAlignmentOptions.Left);
            var status = Text(Place(c, "Status", 0, 194, W - 44, 18), "", 12, Red);
            MainButton ok = null;
            ok = Primary(Place(c, "OK", 0, 216, W - 44, 54), "就叫這個名字", () =>
            {
                var fb = FirebaseManager.Instance;
                string name = OnboardingRules.ClampName((input.text ?? "").Trim());
                if (fb == null || !OnboardingRules.NameReady(name)) return;
                ok.SetReady(false);
                fb.SetRoomPetName(fb.RoomId, name, done =>
                {
                    if (this == null) return;
                    if (!done)
                    {
                        if (ok.button == null) return;
                        status.text = "名字沒有存成功，再試一次";
                        ok.SetReady(true);
                        return;
                    }
                    _lift = null;
                    StartTutorial(OnbStep.TapPet);
                });
            });
            ok.SetReady(false);
            input.onValueChanged.AddListener(v => ok.SetReady(OnboardingRules.NameReady(v)));
        }

        /// <summary>鍵盤出來時把底部面板推上去（iOS／Android 的鍵盤蓋在畫面上）。</summary>
        void LiftForKeyboard()
        {
            if (_lift == null) return;
            float k = W / Mathf.Max(1, Screen.width);
            float kb = TouchScreenKeyboard.visible ? TouchScreenKeyboard.area.height * k : 0f;
            _lift.anchoredPosition = new Vector2(0f, -30f + kb);
        }

        // ─── J1 輸入邀請碼 ────────────────────────────────────────

        void ShowJoinCode()
        {
            _step = OnbStep.JoinCode;
            var s = NewScreen(Bg);
            BackButton(s, ShowStart);
            Title(s, "輸入朋友的邀請碼", 70);
            Text(Place(s, "Sub", 22, 112, W - 44, 20), "6 個英文字母或數字，在朋友的「空間資訊」裡", 13, Muted);
            Text(Place(s, "Label", 22, 160, W - 44, 20), "邀請碼", 13, Muted, TextAlignmentOptions.Left);
            var input = Input(s, 22, 184, W - 44, 64, "例如 K7Q2PM", OnboardingRules.CodeLength, 30, TextAlignmentOptions.Center, out var border);
            input.textComponent.characterSpacing = 12f;
            input.contentType = TMP_InputField.ContentType.Alphanumeric;
            input.onValidateInput = (t, i, ch) => ch < 128 && char.IsLetterOrDigit(ch) ? char.ToUpperInvariant(ch) : '\0';

            var err = Place(s, "Error", 22, 262, W - 44, 44);
            Round(err, Hex(0xFCE3DC), 13);
            var dot = Place(err, "Icon", 12, 12, 20, 20);
            Round(dot, Red, 10);
            Text(dot, "!", 13, Color.white);
            var errText = Text(Place(err, "Text", 40, 0, W - 44 - 52, 44), OnboardingRules.RoomNotFound, 13, Hex(0x9B3420), TextAlignmentOptions.Left);
            err.gameObject.SetActive(false);

            MainButton find = null;
            void ShowError(string text)
            {
                errText.text = text;
                err.gameObject.SetActive(true);
                border.color = Red;
            }
            find = BottomButton(s, "找營地", () =>
            {
                var fb = FirebaseManager.Instance;
                string code = OnboardingRules.NormalizeCode(input.text);
                if (fb == null || !OnboardingRules.CodeReady(code)) return;
                find.SetReady(false);
                find.label.text = "找營地中…";
                fb.GetRoomPreview(code, (preview, e) =>
                {
                    if (this == null || find.button == null) return;
                    find.label.text = "找營地";
                    find.SetReady(true);
                    // 還是蛋（第三版定案）：不能加入，停在這頁
                    if (preview == null || e != null) { ShowError(OnboardingRules.JoinErrorText(e ?? OnboardingRules.JoinErrNotFound)); return; }
                    ShowJoinPreview(preview);
                });
            });
            find.SetReady(false);
            input.onValueChanged.AddListener(v =>
            {
                string norm = OnboardingRules.NormalizeCode(v);
                if (norm != v) { input.SetTextWithoutNotify(norm); input.caretPosition = norm.Length; }
                err.gameObject.SetActive(false);
                border.color = Line;
                find.SetReady(OnboardingRules.CodeReady(norm));
            });
        }

        // ─── J2 營地預覽 ──────────────────────────────────────────

        void ShowJoinPreview(FirebaseManager.RoomPreview p)
        {
            _step = OnbStep.JoinPreview;
            var s = NewScreen(Bg);
            BackButton(s, ShowJoinCode);
            Title(s, "是這個營地嗎？", 70);

            const float w = W - 44f, h = 330f;
            var card = Place(s, "Card", 22, 124, w, h);
            BlockPet.Hand.UIShapes.AddShadow(card, new Color(30 / 255f, 40 / 255f, 20 / 255f, 0.2f), 24, 14, 5);
            Round(Place(card, "Line", 0, 0, w, h), Line, 24);
            Round(Place(card, "Fill", 1.5f, 1.5f, w - 3, h - 3), Color.white, 23);

            var prof = p.profile;
            int breed = prof != null && prof.petIndex >= 0 ? prof.petIndex : -1;
            string scene = prof != null && !string.IsNullOrEmpty(prof.scene) ? prof.scene : PetBreeds.DefaultScene(Mathf.Max(0, breed));
            var grid = Resources.Load<BlockPet.Decoration.CampGrid>("Camp/CampGrid_" + scene);

            // 營地圖（上面圓角，用遮罩裁）
            var view = Place(card, "Scene", 1.5f, 1.5f, w - 3, 210);
            var viewImg = Round(view, Color.white, 23);
            view.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var bgRt = NewRect(view, "Background");
            Stretch(bgRt);
            var bg = bgRt.gameObject.AddComponent<Image>();
            bg.sprite = grid != null ? grid.background : null;
            bg.color = bg.sprite != null ? Color.white : Hex(0xCFE3B0);
            bg.raycastTarget = false;
            if (bg.sprite != null)
            {
                var fit = bgRt.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = bg.sprite.rect.width / Mathf.Max(1f, bg.sprite.rect.height);
            }
            Picture(view, "Pet", breed >= 0 ? PetBreedArt.ForLook(breed, prof.look) : PetBreedArt.For(0), (w - 3 - 140) / 2f, 50, 140, 124);
            viewImg.raycastTarget = false;

            string campName = !string.IsNullOrWhiteSpace(p.name) ? p.name : prof?.name ?? "營地";
            string petName = !string.IsNullOrWhiteSpace(p.petName) ? p.petName : prof?.pet ?? "寵物";
            Text(Place(card, "Name", 18, 226, w - 36, 30), campName, 22, Ink, TextAlignmentOptions.Left);
            Text(Place(card, "Pet", 18, 258, w - 36, 22),
                breed >= 0 ? $"寵物：{petName}（{PetBreeds.Name(breed)}）" : $"寵物：{petName}", 14, Muted, TextAlignmentOptions.Left);

            // 成員：還不是成員讀不到成員名單 → 素色圓圈代替頭像（第三版同意），人數讀公開營地卡
            int members = prof != null ? Mathf.Max(1, prof.members) : 1;
            Color[] tints = { Hex(0xF6C945), Hex(0xA8D5A2), Hex(0x9DC3F0), Hex(0xF2A7A0) };
            int shown = Mathf.Min(members, tints.Length);
            for (int i = 0; i < shown; i++)
            {
                var a = Place(card, "Member" + i, 18 + i * 26, 288, 34, 34);
                Round(a, Color.white, 17);
                Round(Place(a, "Dot", 2.5f, 2.5f, 29, 29), tints[i], 14.5f);
            }
            Text(Place(card, "Count", 18 + shown * 26 + 16, 288, 160, 34), $"{members} 位成員", 13, Ink, TextAlignmentOptions.Left);

            var status = Text(PlaceBottom(s, "Status", 22, 90, W - 44, 20), "", 13, Red);
            MainButton join = null;
            join = BottomButton(s, "加入營地", () =>
            {
                var fb = FirebaseManager.Instance;
                if (fb == null) return;
                join.SetReady(false);
                join.label.text = "加入中…";
                fb.JoinRoom(p.roomId, (ok, err) =>
                {
                    if (this == null) return;
                    if (!ok)
                    {
                        Debug.LogWarning("[Onboarding] JoinRoom failed: " + err);
                        if (join.button == null) return;
                        join.label.text = "加入營地";
                        join.SetReady(true);
                        status.text = OnboardingRules.JoinErrorText(err);
                        return;
                    }
                    _joined = true;
                    if (_progress == null) _progress = new OnboardingProgress();
                    _progress.roomId = p.roomId;
                    Save(OnbStep.TapPet);
                    EnterRoom(p.roomId);
                    StartCoroutine(AfterHomeShown(() => StartTutorial(OnbStep.TapPet)));
                });
            });
        }
    }
}
