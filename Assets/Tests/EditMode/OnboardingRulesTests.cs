using System.Collections.Generic;
using BlockPet.Feed;
using BlockPet.Onboarding;
using NUnit.Framework;

namespace BlockPet.Tests
{
    /// <summary>新手導覽（docs/design/blockpet-onboarding-spec.md 第 5 節驗收條件，純邏輯部分）。</summary>
    public class OnboardingRulesTests
    {
        static OnboardingProgress P(string step, bool done = false, string room = null) =>
            new OnboardingProgress { step = step, done = done, roomId = room };

        [Test]
        public void 直接進空間的手機就記住_下次不用等網路()
        {
            Assert.IsTrue(OnboardingRules.RememberSkip(true, null), "舊玩家沒有進度紀錄（2026-12-10 修：以前沒記，每次開都等網路）");
            Assert.IsTrue(OnboardingRules.RememberSkip(false, P(OnboardingProgress.StepTutorial, done: true)), "做完導覽");
            Assert.IsFalse(OnboardingRules.RememberSkip(false, null), "新帳號要走導覽");
            Assert.IsFalse(OnboardingRules.RememberSkip(true, P(OnboardingProgress.StepCamera)), "導覽做到一半");
        }

        // ─── 帳號 ─────────────────────────────────────────────────────

        [Test]
        public void 新帳號登入_進入名字和頭像()
        {
            Assert.AreEqual(LaunchRoute.Onboarding, OnboardingRules.Route(false, null));
            Assert.AreEqual(OnbStep.Profile, OnboardingRules.StartStep(null));
        }

        [Test]
        public void 有營地的舊帳號登入_直接進轉盤()
        {
            Assert.AreEqual(LaunchRoute.Carousel, OnboardingRules.Route(true, null));
        }

        [Test]
        public void 教學做完的帳號_直接進轉盤()
        {
            Assert.AreEqual(LaunchRoute.Carousel, OnboardingRules.Route(true, P(OnboardingProgress.StepTutorial, done: true)));
            Assert.AreEqual(LaunchRoute.Carousel, OnboardingRules.Route(false, P(null, done: true)));
        }

        [Test]
        public void 取消或失敗登入_顯示登入沒有成功()
        {
            Assert.AreEqual("登入沒有成功，再試一次", OnboardingRules.LoginFailed);
        }

        [Test]
        public void 新手導覽登入後_不問暱稱()
        {
            Assert.IsFalse(OnboardingRules.AskNicknameAfterLogin(onboarding: true, hasNickname: false));
            Assert.IsTrue(OnboardingRules.AskNicknameAfterLogin(onboarding: false, hasNickname: false));
            Assert.IsFalse(OnboardingRules.AskNicknameAfterLogin(onboarding: false, hasNickname: true));
        }

        [Test]
        public void 用Email註冊完_回到名字和頭像()
        {
            // Email 註冊完和 Apple／Google 一樣走登入後的分流：沒營地、沒進度 → 名字和頭像
            Assert.AreEqual(OnbStep.Profile, OnboardingRules.Next(OnbStep.Login, joined: false));
        }

        // ─── 名字 ─────────────────────────────────────────────────────

        [Test]
        public void 名字空白_下一步不能按()
        {
            Assert.IsFalse(OnboardingRules.NameReady(null));
            Assert.IsFalse(OnboardingRules.NameReady(""));
            Assert.IsFalse(OnboardingRules.NameReady("   "));
            Assert.IsTrue(OnboardingRules.NameReady("小美"));
        }

        [Test]
        public void 名字第13個字_輸入不進去()
        {
            Assert.AreEqual(12, OnboardingRules.NameMax);
            Assert.AreEqual("一二三四五六七八九十一二", OnboardingRules.ClampName("一二三四五六七八九十一二三"));
            Assert.AreEqual("小美", OnboardingRules.ClampName("小美"));
        }

        // ─── 建立營地 ─────────────────────────────────────────────────

        [Test]
        public void 點孵一顆自己的蛋_進入選蛋()
        {
            Assert.AreEqual(OnbStep.Egg, OnboardingRules.AfterStart(StartChoice.Hatch));
            Assert.AreEqual(OnbStep.JoinCode, OnboardingRules.AfterStart(StartChoice.Join));
        }

        [Test]
        public void 新的邀請碼_6碼大寫英數()
        {
            var rng = new System.Random(1);
            for (int i = 0; i < 50; i++)
            {
                string code = OnboardingRules.NewInviteCode(rng);
                Assert.AreEqual(6, code.Length);
                Assert.IsTrue(OnboardingRules.CodeReady(code), code);
                Assert.AreEqual(code, OnboardingRules.NormalizeCode(code));
            }
        }

        [Test]
        public void 選任何一顆蛋_營地的蛋都一樣_品種開蛋時才隨機()
        {
            for (int look = 0; look < OnboardingRules.EggLooks.Length; look++)
            {
                string egg = OnboardingRules.RoomEgg(look);
                Assert.AreEqual(EggRules.EggValue, egg);
                Assert.IsFalse(EggRules.IsBasketEgg(egg), "不能用 EggRules.BreedForEgg 的對應");
                Assert.AreEqual(-1, EggRules.BreedForEgg(egg));
            }
        }

        [Test]
        public void 三顆蛋的外觀和名字()
        {
            CollectionAssert.AreEqual(new[] { "egg_forest", "egg_city", "egg_star" }, OnboardingRules.EggLooks);
            CollectionAssert.AreEqual(new[] { "森林蛋", "城市蛋", "星空蛋" }, OnboardingRules.EggNames);
        }

        [Test]
        public void 已經建立過營地_不會再建一個()
        {
            Assert.IsTrue(OnboardingRules.ShouldCreateRoom(null));
            Assert.IsTrue(OnboardingRules.ShouldCreateRoom(P(OnboardingProgress.StepStart)));
            Assert.IsFalse(OnboardingRules.ShouldCreateRoom(P(OnboardingProgress.StepCamera, room: "K7Q2PM")));
        }

        [Test]
        public void 孵出來的是一般型_背景照品種()
        {
            Assert.AreEqual(PetBreeds.ArtBlack, PetBreeds.ArtIndex(0, null));
            Assert.AreEqual(PetBreeds.ArtFish, PetBreeds.ArtIndex(2, null));
            Assert.AreEqual("meadow", PetBreeds.DefaultScene(0));
            Assert.AreEqual("aquarium", PetBreeds.DefaultScene(2));
        }

        [Test]
        public void 敲蛋提示_顯示剩幾下()
        {
            Assert.AreEqual("點蛋 20 下，把牠敲出來！", OnboardingRules.TapHint(0));
            Assert.AreEqual("點蛋 20 下，把牠敲出來！還剩 13 下", OnboardingRules.TapHint(7));
            Assert.AreEqual("點蛋 20 下，把牠敲出來！還剩 1 下", OnboardingRules.TapHint(19));
        }

        [Test]
        public void 敲不到20下不會孵_第20下孵出來()
        {
            Assert.IsFalse(TapRevealRules.IsOpen(19));
            Assert.IsTrue(TapRevealRules.IsOpen(20));
        }

        [Test]
        public void 寵物名字空白_就叫這個名字不能按()
        {
            Assert.IsFalse(OnboardingRules.NameReady(" "));
            Assert.IsTrue(OnboardingRules.NameReady("BowBow"));
        }

        [Test]
        public void 取名完成_營地名稱是玩家名字的營地()
        {
            Assert.AreEqual("小美的營地", OnboardingRules.CampName("小美"));
            Assert.AreEqual("小美的營地", OnboardingRules.CampName("  小美 "));
        }

        // ─── 教學 ─────────────────────────────────────────────────────

        [Test]
        public void 教學一_只有寵物能點()
        {
            Assert.IsTrue(OnboardingRules.TutorialAllows(OnbStep.TapPet, TutorialTarget.Pet));
            foreach (var t in new[] { TutorialTarget.Album, TutorialTarget.Camera, TutorialTarget.Chat, TutorialTarget.Menu, TutorialTarget.Home, TutorialTarget.HandCard, TutorialTarget.Other })
                Assert.IsFalse(OnboardingRules.TutorialAllows(OnbStep.TapPet, t), t.ToString());
        }

        [Test]
        public void 教學二_只有手牌和餵給按鈕能點()
        {
            Assert.IsTrue(OnboardingRules.TutorialAllows(OnbStep.Feed, TutorialTarget.HandCard));
            Assert.IsTrue(OnboardingRules.TutorialAllows(OnbStep.Feed, TutorialTarget.FeedButton));
            Assert.IsFalse(OnboardingRules.TutorialAllows(OnbStep.Feed, TutorialTarget.Pet));
            Assert.IsFalse(OnboardingRules.TutorialAllows(OnbStep.Feed, TutorialTarget.Camera));
        }

        [Test]
        public void 教學三_撕掉一張_還有N張減1_資料不寫入()
        {
            var demo = new CleanDemo();
            Assert.AreEqual(5, demo.Left);
            Assert.AreEqual("還有 5 張", OnboardingRules.CleanLeft(demo.Left));
            Assert.IsTrue(demo.Tear(2));
            Assert.AreEqual(4, demo.Left);
            Assert.IsFalse(demo.Tear(2), "同一張撕兩次不算");
            Assert.AreEqual(4, demo.Left);
            Assert.IsFalse(demo.Finished);
        }

        [Test]
        public void 教學三_撕完5張_出現下一步()
        {
            var demo = new CleanDemo();
            for (int i = 0; i < 5; i++) demo.Tear(i);
            Assert.AreEqual(0, demo.Left);
            Assert.IsTrue(demo.Finished);
        }

        [Test]
        public void 教學進度點_建立3個_加入2個()
        {
            Assert.AreEqual(3, OnboardingRules.TutorialDots(joined: false));
            Assert.AreEqual(2, OnboardingRules.TutorialDots(joined: true));
            Assert.AreEqual(0, OnboardingRules.TutorialIndex(OnbStep.TapPet));
            Assert.AreEqual(1, OnboardingRules.TutorialIndex(OnbStep.Feed));
            Assert.AreEqual(2, OnboardingRules.TutorialIndex(OnbStep.Clean));
        }

        [Test]
        public void 教學完成_done是true()
        {
            var p = OnboardingProgress.Finished("K7Q2PM");
            var d = p.ToData();
            Assert.AreEqual(true, d["done"]);
            Assert.AreEqual("K7Q2PM", d["roomId"]);
            Assert.AreEqual("Users/abc/onboarding", OnboardingProgress.PathFor("abc"));
        }

        [Test]
        public void 教學完成後建立第二個營地_不再出現教學()
        {
            Assert.AreEqual(LaunchRoute.Carousel, OnboardingRules.Route(true, OnboardingProgress.Finished("K7Q2PM")));
        }

        [Test]
        public void 建立營地的流程順序()
        {
            var seq = Walk(OnbStep.Intro, joined: false);
            CollectionAssert.AreEqual(new[]
            {
                OnbStep.Intro, OnbStep.Login, OnbStep.Profile, OnbStep.Start, OnbStep.Egg, OnbStep.Camera, OnbStep.Hatch,
                OnbStep.PetName, OnbStep.TapPet, OnbStep.Feed, OnbStep.Clean, OnbStep.Done, OnbStep.Invite, OnbStep.Home,
            }, seq);
        }

        // ─── 中途離開 ─────────────────────────────────────────────────

        [Test]
        public void 選蛋後拍照前關App_回到拍照孵蛋()
        {
            var p = P(OnboardingProgress.StepCamera, room: "K7Q2PM");
            Assert.AreEqual(LaunchRoute.Onboarding, OnboardingRules.Route(true, p));
            Assert.AreEqual(OnbStep.Camera, OnboardingRules.StartStep(p));
            Assert.AreEqual(OnbStep.Camera, OnboardingRules.ResumeCamera(roomIsEgg: true, hatchPending: false));
            Assert.IsFalse(OnboardingRules.ShouldCreateRoom(p));
        }

        [Test]
        public void 拍照後還沒敲開就關App_回到敲蛋()
        {
            Assert.AreEqual(OnbStep.Hatch, OnboardingRules.ResumeCamera(roomIsEgg: false, hatchPending: true));
        }

        [Test]
        public void 孵化後取名前關App_回到寵物取名_蛋不再孵()
        {
            Assert.AreEqual(OnbStep.PetName, OnboardingRules.StartStep(P(OnboardingProgress.StepPetName, room: "K7Q2PM")));
            Assert.AreEqual(OnbStep.PetName, OnboardingRules.ResumeCamera(roomIsEgg: false, hatchPending: false));
        }

        [Test]
        public void 取名後教學中關App_從教學一繼續()
        {
            Assert.AreEqual(OnbStep.TapPet, OnboardingRules.StartStep(P(OnboardingProgress.StepTutorial, room: "K7Q2PM")));
            Assert.AreEqual(OnbStep.TapPet, OnboardingRules.StartStep(P(OnboardingProgress.StepJoinTutorial, room: "K7Q2PM")));
            Assert.IsTrue(OnboardingRules.IsJoinPath(P(OnboardingProgress.StepJoinTutorial)));
            Assert.IsFalse(OnboardingRules.IsJoinPath(P(OnboardingProgress.StepTutorial)));
        }

        [Test]
        public void 每一步存檔的step()
        {
            Assert.AreEqual(OnboardingProgress.StepProfile, OnboardingRules.SavedStep(OnbStep.Profile, false));
            Assert.AreEqual(OnboardingProgress.StepStart, OnboardingRules.SavedStep(OnbStep.Egg, false));
            Assert.AreEqual(OnboardingProgress.StepStart, OnboardingRules.SavedStep(OnbStep.JoinCode, true));
            Assert.AreEqual(OnboardingProgress.StepCamera, OnboardingRules.SavedStep(OnbStep.Camera, false));
            Assert.AreEqual(OnboardingProgress.StepCamera, OnboardingRules.SavedStep(OnbStep.Hatch, false));
            Assert.AreEqual(OnboardingProgress.StepPetName, OnboardingRules.SavedStep(OnbStep.PetName, false));
            Assert.AreEqual(OnboardingProgress.StepTutorial, OnboardingRules.SavedStep(OnbStep.Clean, false));
            Assert.AreEqual(OnboardingProgress.StepJoinTutorial, OnboardingRules.SavedStep(OnbStep.Feed, true));
        }

        [Test]
        public void 進度讀寫_來回一樣()
        {
            var p = P(OnboardingProgress.StepPetName, room: "K7Q2PM");
            var back = OnboardingProgress.FromData(p.ToData());
            Assert.AreEqual(p.step, back.step);
            Assert.AreEqual(p.done, back.done);
            Assert.AreEqual(p.roomId, back.roomId);
            Assert.IsNull(OnboardingProgress.FromData(null));
            var odd = OnboardingProgress.FromData(new Dictionary<string, object> { ["done"] = "true", ["step"] = 3L });
            Assert.IsTrue(odd.done);
        }

        // ─── 加入營地 ─────────────────────────────────────────────────

        [Test]
        public void 找不到營地的提示()
        {
            Assert.AreEqual("找不到這個營地，再確認一次邀請碼", OnboardingRules.RoomNotFound);
        }

        [Test]
        public void 邀請碼不滿6碼_找營地不能按()
        {
            Assert.IsFalse(OnboardingRules.CodeReady(""));
            Assert.IsFalse(OnboardingRules.CodeReady("K7Q2P"));
            Assert.IsTrue(OnboardingRules.CodeReady("K7Q2PM"));
        }

        [Test]
        public void 輸入小寫_自動變大寫()
        {
            Assert.AreEqual("K7Q2PM", OnboardingRules.NormalizeCode("k7q2pm"));
            Assert.AreEqual("K7Q2PM", OnboardingRules.NormalizeCode(" k7-q2 pm "));
            Assert.AreEqual("K7Q2PM", OnboardingRules.NormalizeCode("k7q2pmxyz"));
        }

        [Test]
        public void 加入營地的玩家_不出現選蛋孵化取名教學三邀請朋友()
        {
            var seq = Walk(OnbStep.JoinCode, joined: true);
            CollectionAssert.AreEqual(new[] { OnbStep.JoinCode, OnbStep.JoinPreview, OnbStep.TapPet, OnbStep.Feed, OnbStep.Done, OnbStep.Home }, seq);
            foreach (var s in new[] { OnbStep.Egg, OnbStep.Camera, OnbStep.Hatch, OnbStep.PetName, OnbStep.Clean, OnbStep.Invite })
                CollectionAssert.DoesNotContain(seq, s);
        }

        // ─── 第三版定案（2026-12-10）────────────────────────────────

        [Test]
        public void 新手導覽孵蛋照片_不啟動冷卻_之後開蛋照舊()
        {
            Assert.IsFalse(OnboardingRules.HatchStartsCooldown(onboardingHatch: true));
            Assert.IsTrue(OnboardingRules.HatchStartsCooldown(onboardingHatch: false));
        }

        [Test]
        public void 加入還是蛋的營地_不能加入()
        {
            Assert.IsFalse(OnboardingRules.JoinAllowed(roomIsEgg: true));
            Assert.IsTrue(OnboardingRules.JoinAllowed(roomIsEgg: false));
        }

        [Test]
        public void 蛋還沒孵的提示_帶建立的人名字()
        {
            Assert.AreEqual("這個營地的蛋還沒孵出來，等阿哲孵出來再加入吧", OnboardingRules.EggNotHatched("阿哲"));
            Assert.AreEqual("這個營地的蛋還沒孵出來，等建立營地的人孵出來再加入吧", OnboardingRules.EggNotHatched(" "));
        }

        [Test]
        public void 加入失敗的原因_轉成給玩家看的字()
        {
            Assert.AreEqual(OnboardingRules.RoomNotFound, OnboardingRules.JoinErrorText(OnboardingRules.JoinErrNotFound));
            Assert.AreEqual(OnboardingRules.EggNotHatched("阿哲"), OnboardingRules.JoinErrorText(OnboardingRules.JoinEggError("阿哲")));
            Assert.AreEqual(OnboardingRules.EggNotHatched(""), OnboardingRules.JoinErrorText(OnboardingRules.JoinEggError(null)));
            Assert.AreEqual("加入失敗，請再試一次", OnboardingRules.JoinErrorText("permission denied"));
            Assert.IsTrue(OnboardingRules.IsEggError(OnboardingRules.JoinEggError("阿哲")));
            Assert.IsFalse(OnboardingRules.IsEggError(OnboardingRules.JoinErrNotFound));
        }

        [Test]
        public void 相簿不給或手牌是空的_教學改用範例照片()
        {
            Assert.IsTrue(OnboardingRules.UseDemoPhotos(albumDenied: true, handCount: 5));
            Assert.IsTrue(OnboardingRules.UseDemoPhotos(albumDenied: false, handCount: 0));
            Assert.IsFalse(OnboardingRules.UseDemoPhotos(albumDenied: false, handCount: 1));
        }

        [Test]
        public void 範例照片的編號_認得出來()
        {
            Assert.IsTrue(OnboardingRules.IsDemoPhoto(OnboardingRules.DemoPhotoId(0)));
            Assert.AreNotEqual(OnboardingRules.DemoPhotoId(0), OnboardingRules.DemoPhotoId(1));
            Assert.IsFalse(OnboardingRules.IsDemoPhoto("ABC-123"));
            Assert.IsFalse(OnboardingRules.IsDemoPhoto(null));
        }

        [Test]
        public void 用了範例照片又沒給權限_才提醒開權限()
        {
            Assert.IsTrue(OnboardingRules.RemindPermission(usedDemo: true, denied: true));
            Assert.IsFalse(OnboardingRules.RemindPermission(usedDemo: true, denied: false));
            Assert.IsFalse(OnboardingRules.RemindPermission(usedDemo: false, denied: true));
        }

        [Test]
        public void 開權限提醒的字_帶寵物名字()
        {
            Assert.AreEqual("要打開相機權限，才能拍照餵 小黑", OnboardingRules.CameraPermissionText("小黑"));
            Assert.AreEqual("要打開相簿權限，才能用你的照片餵 小黑", OnboardingRules.AlbumPermissionText("小黑"));
        }

        static List<OnbStep> Walk(OnbStep from, bool joined)
        {
            var seq = new List<OnbStep> { from };
            var s = from;
            for (int i = 0; i < 30 && s != OnbStep.Home; i++)
            {
                s = s == OnbStep.Start ? OnboardingRules.AfterStart(StartChoice.Hatch) : OnboardingRules.Next(s, joined);
                seq.Add(s);
            }
            return seq;
        }
    }
}
