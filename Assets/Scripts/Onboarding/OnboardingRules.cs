using System;
using System.Collections.Generic;
using System.Text;
using BlockPet.Feed;

namespace BlockPet.Onboarding
{
    /// <summary>新手導覽的每一步（docs/design/blockpet-onboarding-spec.md 第 2、3 節）。</summary>
    public enum OnbStep { Intro, Login, Profile, Start, Egg, Camera, Hatch, PetName, TapPet, Feed, Clean, Done, Invite, JoinCode, JoinPreview, Home }

    /// <summary>登入後要去哪：轉盤（舊玩家、做完導覽）或新手導覽。</summary>
    public enum LaunchRoute { Carousel, Onboarding }

    /// <summary>④ 開始方式的兩張卡。</summary>
    public enum StartChoice { Hatch, Join }

    /// <summary>教學時畫面上可以點的東西。</summary>
    public enum TutorialTarget { Pet, HandCard, FeedButton, DemoPolaroid, Album, Camera, Chat, Menu, Home, Other }

    /// <summary>
    /// 玩家帳號上的進度 <c>Users/{uid}/onboarding = { step, done, roomId }</c>（規格第 4 節）。
    /// step 只記「回來要從哪裡繼續」的存檔點，不是每一個畫面。
    /// </summary>
    public sealed class OnboardingProgress
    {
        public const string StepProfile = "profile";          // 登入完，還沒取名字
        public const string StepStart = "start";              // 取好名字，還沒建立或加入營地
        public const string StepCamera = "camera";            // 營地建好了，還沒孵（回到拍照孵蛋）
        public const string StepPetName = "petName";          // 孵出來了，還沒取名
        public const string StepTutorial = "tutorial";        // 取好名字，教學中（建立營地的玩家）
        public const string StepJoinTutorial = "joinTutorial"; // 加入營地，教學中

        public string step;
        public bool done;
        public string roomId;

        /// <summary>教學完成。</summary>
        public static OnboardingProgress Finished(string roomId) => new OnboardingProgress { step = null, done = true, roomId = roomId };

        public static string PathFor(string uid) => "Users/" + uid + "/onboarding";

        public Dictionary<string, object> ToData()
        {
            var d = new Dictionary<string, object> { ["done"] = done };
            if (!string.IsNullOrEmpty(step)) d["step"] = step;
            if (!string.IsNullOrEmpty(roomId)) d["roomId"] = roomId;
            return d;
        }

        /// <summary>從資料庫讀回來；沒有資料是 null。</summary>
        public static OnboardingProgress FromData(IDictionary<string, object> data)
        {
            if (data == null) return null;
            var p = new OnboardingProgress();
            if (data.TryGetValue("step", out var s) && s is string str) p.step = str;
            if (data.TryGetValue("roomId", out var r) && r != null) p.roomId = r.ToString();
            if (data.TryGetValue("done", out var d) && d != null)
                p.done = d is bool b ? b : string.Equals(d.ToString(), "true", StringComparison.OrdinalIgnoreCase);
            return p;
        }
    }

    /// <summary>教學③ 的 5 張示範拍立得：只在畫面上，不寫進資料庫。</summary>
    public sealed class CleanDemo
    {
        readonly bool[] _torn = new bool[OnboardingRules.DemoPolaroids];

        public int Left
        {
            get { int n = 0; foreach (bool t in _torn) if (!t) n++; return n; }
        }

        public bool Finished => Left == 0;

        /// <summary>撕掉第 index 張；已經撕過、超出範圍回傳 false。</summary>
        public bool Tear(int index)
        {
            if (index < 0 || index >= _torn.Length || _torn[index]) return false;
            _torn[index] = true;
            return true;
        }
    }

    /// <summary>新手導覽的純規則（好寫單元測試；畫面在 UI/Onboarding）。</summary>
    public static class OnboardingRules
    {
        public const int NameMax = 12;
        public const int CodeLength = 6;
        public const int DemoPolaroids = 5;
        public const string LoginFailed = "登入沒有成功，再試一次";
        public const string RoomNotFound = "找不到這個營地，再確認一次邀請碼";

        /// <summary>⑤ 三顆蛋的圖（Art/UI/Market/Sprites/）和名字。只是外觀，跟品種無關。</summary>
        public static readonly string[] EggLooks = { "egg_forest", "egg_city", "egg_star" };
        public static readonly string[] EggNames = { "森林蛋", "城市蛋", "星空蛋" };

        // 和 RoomRingController 建立空間用的同一組字（不用 0/O/1/I）
        const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

        /// <summary>登入後去哪：做完導覽 → 轉盤；導覽做到一半 → 繼續；沒有紀錄時有營地是舊玩家 → 轉盤，沒營地 → 導覽。</summary>
        public static LaunchRoute Route(bool hasRooms, OnboardingProgress p)
        {
            if (p != null && p.done) return LaunchRoute.Carousel;
            if (p != null && !string.IsNullOrEmpty(p.step)) return LaunchRoute.Onboarding;
            return hasRooms ? LaunchRoute.Carousel : LaunchRoute.Onboarding;
        }

        /// <summary>
        /// 這次判斷是直接進空間（做完導覽、或沒有進度紀錄的舊玩家），手機就記住，下次開 App 不用再上網問。
        /// 2026-12-10 修：以前只有 done 才記，舊玩家沒有進度紀錄，每次開 App 都要等網路（Editor 要 5～10 秒），
        /// 等太久先跳出轉盤、再跳進上次的空間。
        /// </summary>
        public static bool RememberSkip(bool hasRooms, OnboardingProgress p) => Route(hasRooms, p) == LaunchRoute.Carousel;

        /// <summary>導覽從哪一步開始（登入之後）。</summary>
        public static OnbStep StartStep(OnboardingProgress p)
        {
            switch (p?.step)
            {
                case OnboardingProgress.StepStart: return OnbStep.Start;
                case OnboardingProgress.StepCamera: return OnbStep.Camera;
                case OnboardingProgress.StepPetName: return OnbStep.PetName;
                case OnboardingProgress.StepTutorial:
                case OnboardingProgress.StepJoinTutorial: return OnbStep.TapPet;
                default: return OnbStep.Profile;
            }
        }

        /// <summary>存檔點是「拍照孵蛋」時，看營地現在的樣子決定：還是蛋 → 拍照；孵了但敲蛋畫面沒看完 → 敲蛋；都好了 → 取名。</summary>
        public static OnbStep ResumeCamera(bool roomIsEgg, bool hatchPending)
        {
            if (roomIsEgg) return OnbStep.Camera;
            return hatchPending ? OnbStep.Hatch : OnbStep.PetName;
        }

        public static bool IsJoinPath(OnboardingProgress p) => p != null && p.step == OnboardingProgress.StepJoinTutorial;

        /// <summary>到了這一步要存的 step（存檔點）。</summary>
        public static string SavedStep(OnbStep s, bool joined)
        {
            switch (s)
            {
                case OnbStep.Profile: return OnboardingProgress.StepProfile;
                case OnbStep.Start:
                case OnbStep.Egg:
                case OnbStep.JoinCode:
                case OnbStep.JoinPreview: return OnboardingProgress.StepStart;
                case OnbStep.Camera:
                case OnbStep.Hatch: return OnboardingProgress.StepCamera;
                case OnbStep.PetName: return OnboardingProgress.StepPetName;
                case OnbStep.TapPet:
                case OnbStep.Feed:
                case OnbStep.Clean: return joined ? OnboardingProgress.StepJoinTutorial : OnboardingProgress.StepTutorial;
                default: return null;
            }
        }

        /// <summary>下一步（④ 開始方式用 <see cref="AfterStart"/>）。加入營地的玩家沒有教學③、邀請朋友。</summary>
        public static OnbStep Next(OnbStep s, bool joined)
        {
            switch (s)
            {
                case OnbStep.Intro: return OnbStep.Login;
                case OnbStep.Login: return OnbStep.Profile;
                case OnbStep.Profile: return OnbStep.Start;
                case OnbStep.Start: return OnbStep.Egg;
                case OnbStep.Egg: return OnbStep.Camera;
                case OnbStep.Camera: return OnbStep.Hatch;
                case OnbStep.Hatch: return OnbStep.PetName;
                case OnbStep.PetName: return OnbStep.TapPet;
                case OnbStep.TapPet: return OnbStep.Feed;
                case OnbStep.Feed: return joined ? OnbStep.Done : OnbStep.Clean;
                case OnbStep.Clean: return OnbStep.Done;
                case OnbStep.Done: return joined ? OnbStep.Home : OnbStep.Invite;
                case OnbStep.JoinCode: return OnbStep.JoinPreview;
                case OnbStep.JoinPreview: return OnbStep.TapPet;
                default: return OnbStep.Home;
            }
        }

        public static OnbStep AfterStart(StartChoice c) => c == StartChoice.Join ? OnbStep.JoinCode : OnbStep.Egg;

        /// <summary>登入後要不要問暱稱：新手導覽由 ③ 取代，不問。</summary>
        public static bool AskNicknameAfterLogin(bool onboarding, bool hasNickname) => !onboarding && !hasNickname;

        public static bool NameReady(string name) => !string.IsNullOrWhiteSpace(name);

        /// <summary>最多 12 個字，多的打不進去。</summary>
        public static string ClampName(string name)
        {
            if (string.IsNullOrEmpty(name)) return name ?? "";
            return name.Length > NameMax ? name.Substring(0, NameMax) : name;
        }

        public static string NewInviteCode(Random rng)
        {
            var c = new char[CodeLength];
            for (int i = 0; i < c.Length; i++) c[i] = CodeAlphabet[rng.Next(CodeAlphabet.Length)];
            return new string(c);
        }

        /// <summary>只留英數、轉大寫、最多 6 碼。</summary>
        public static string NormalizeCode(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            var sb = new StringBuilder(CodeLength);
            foreach (char ch in code)
            {
                if (sb.Length >= CodeLength) break;
                if (ch < 128 && char.IsLetterOrDigit(ch)) sb.Append(char.ToUpperInvariant(ch));
            }
            return sb.ToString();
        }

        public static bool CodeReady(string code) => code != null && code.Length == CodeLength && NormalizeCode(code) == code;

        /// <summary>建立營地時寫的蛋：不管選哪顆外觀，都是新空間的蛋，開蛋時才用 PetBreeds.Roll 抽品種（不用 EggRules.BreedForEgg）。</summary>
        public static string RoomEgg(int look) => EggRules.EggValue;

        /// <summary>還沒建立過營地才建（回來繼續時不能多建一個）。</summary>
        public static bool ShouldCreateRoom(OnboardingProgress p) => p == null || string.IsNullOrEmpty(p.roomId);

        /// <summary>⑦ 敲蛋時的提示。</summary>
        public static string TapHint(int taps)
        {
            string head = $"點蛋 {TapRevealRules.Taps} 下，把牠敲出來！";
            int left = TapRevealRules.Taps - taps;
            return taps <= 0 || left <= 0 ? head : head + $"還剩 {left} 下";
        }

        public static string CampName(string playerName) => (playerName ?? "").Trim() + "的營地";

        /// <summary>教學中哪些東西能點：①只有寵物；②手牌和「餵給」；③示範拍立得。</summary>
        public static bool TutorialAllows(OnbStep step, TutorialTarget target)
        {
            switch (step)
            {
                case OnbStep.TapPet: return target == TutorialTarget.Pet;
                case OnbStep.Feed: return target == TutorialTarget.HandCard || target == TutorialTarget.FeedButton;
                case OnbStep.Clean: return target == TutorialTarget.DemoPolaroid;
                default: return true;
            }
        }

        public static int TutorialDots(bool joined) => joined ? 2 : 3;

        public static int TutorialIndex(OnbStep step) =>
            step == OnbStep.TapPet ? 0 : step == OnbStep.Feed ? 1 : step == OnbStep.Clean ? 2 : -1;

        public static string CleanLeft(int left) => $"還有 {left} 張";
        /// <summary>JoinRoom 找不到營地時的錯誤碼（FirebaseManager.JoinRoom 用的字串）。</summary>
        public const string JoinErrNotFound = "room not found";
        const string JoinErrEggPrefix = "egg:";

        // ── 範例照片（2026-12-10 使用者決定，規格沒寫）：不給相機／相簿權限也能走完教學，餵完再提醒開權限 ──

        const string DemoPrefix = "onb-demo-";

        /// <summary>教學② 的手牌要不要換成範例照片：沒給相簿權限，或相簿最近沒有照片（不然手牌是空的、卡住）。</summary>
        public static bool UseDemoPhotos(bool albumDenied, int handCount) => albumDenied || handCount <= 0;

        public static string DemoPhotoId(int i) => DemoPrefix + i;

        public static bool IsDemoPhoto(string id) => id != null && id.StartsWith(DemoPrefix, StringComparison.Ordinal);

        /// <summary>用範例照片餵完之後要不要提醒開權限（手牌只是沒照片、權限有給就不用提醒）。</summary>
        public static bool RemindPermission(bool usedDemo, bool denied) => usedDemo && denied;

        /// <summary>【未定】文字，暫用。</summary>
        public static string CameraPermissionText(string pet) => "要打開相機權限，才能拍照餵 " + pet;

        /// <summary>【未定】文字，暫用。</summary>
        public static string AlbumPermissionText(string pet) => "要打開相簿權限，才能用你的照片餵 " + pet;

        /// <summary>孵蛋那張照片要不要啟動拍照冷卻：只有新手導覽這一次不啟動（第三版定案），之後開新空間照舊。</summary>
        public static bool HatchStartsCooldown(bool onboardingHatch) => !onboardingHatch;

        /// <summary>營地的主角還是蛋就不能加入（所有加入營地的入口都一樣，第三版定案）。</summary>
        public static bool JoinAllowed(bool roomIsEgg) => !roomIsEgg;

        public static string EggNotHatched(string owner) =>
            $"這個營地的蛋還沒孵出來，等{(string.IsNullOrWhiteSpace(owner) ? "建立營地的人" : owner.Trim())}孵出來再加入吧";

        /// <summary>JoinRoom 因為還是蛋被擋下的錯誤碼（帶建立的人名字）。</summary>
        public static string JoinEggError(string owner) => JoinErrEggPrefix + (owner ?? "");

        public static bool IsEggError(string err) => err != null && err.StartsWith(JoinErrEggPrefix, StringComparison.Ordinal);

        /// <summary>JoinRoom 的錯誤 → 給玩家看的字。</summary>
        public static string JoinErrorText(string err)
        {
            if (err == JoinErrNotFound) return RoomNotFound;
            if (IsEggError(err)) return EggNotHatched(err.Substring(JoinErrEggPrefix.Length));
            return "加入失敗，請再試一次";
        }
    }
}
