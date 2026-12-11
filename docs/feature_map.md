# BlockPet 功能地圖

最後掃描：2026-11-05（掃描 `Assets/` 的場景、Prefab、腳本引用）；2026-11-30 依程式盤點補上進化、資料分流、Analytics 等。
新增或搬移功能時同步更新這份文件。找不到或無法從專案確認的標「待確認」。

## 場景

| 場景 | 狀態 |
|---|---|
| `Assets/Scenes/Feed.unity` | **唯一放進 Build Settings 的場景**，所有遊戲畫面都在這裡 |
| `Assets/Scenes/Chat.unity` | 不在 Build Settings；舊版聊天／相簿／登入，用途待確認 |
| `Assets/Scenes/SampleScene.unity` | 不在 Build Settings；只掛 `FeedController`，用途待確認 |
| `Assets/Scenes/fishtest.unity` | 不在 Build Settings；只放 `PetBase.prefab`，用途待確認 |
| `Assets/Scenes/Treehouse.unity` | 不在 Build Settings；沒有掛任何專案腳本，用途待確認 |
| `Assets/Scenes/Expedition.unity` | 是空資料夾（不是場景檔），用途待確認 |

「執行時建立」：介面是程式在執行時用 uGUI 建出來的，場景裡只有掛腳本的物件，沒有對應的 Prefab。

## 功能

以下「Scene」欄都是 `Feed.unity`，除非另外註明。

### 登入與帳號
- Scene：Feed.unity（LoginPanel）
- 主要 Prefab：無（`AuthScreenController` 執行時建立；`LoginScreenController` 用 `Art/UI/Login_UI/LoginScreen.uxml`）
- 主要腳本：`Scripts/FirebaseManager.cs`（Google／Apple 登入；訪客登入的按鈕 2026-12-10 拿掉）、`Scripts/LoginUIHandler.cs`（登入後流程、自動回上次的空間；開 App 自動登入時 LoginPanel 是關著的，由 `Scripts/UI/Navigation/PageManager.cs` 收登入事件後呼叫 `ResumeLastRoomOnLaunch`）、`Scripts/UI/Auth/AuthScreenController.cs`、`Scripts/LoginScreenController.cs`
- 用 Apple 登入（iOS，2026-12-10 修）：AppleAuth 外掛拿 ID token（`FirebaseManager.RequestAppleToken`）→ 原生 `Plugins/iOS/BlockPetAppleFirebase.mm` 用 Firebase iOS SDK 的 Apple 專用憑證 `appleCredentialWithIDToken:rawNonce:fullName:` 登入（`Scripts/FirebaseManager.AppleSignIn.cs`）。不用 C# `OAuthProvider.GetCredential("apple.com", …, null)`：Firebase C++ SDK 把 null access token 送成空字串，伺服器回「Invalid OAuth response from apple.com」（firebase/firebase-cpp-sdk#1954，還沒修）
- 用 Google 登入（iOS，2026-12-10）：官方 GoogleSignIn-iOS 10.1.0，跟 Firebase 一樣走 Swift Package（`Editor/Auth/GoogleSignInDependencies.xml`）；原生 `Plugins/iOS/BlockPetGoogleSignIn.mm`（帳號選擇、token、登入網址回呼走 Unity 的 AppDelegateListener）；C# `Scripts/FirebaseManager.GoogleSignIn.cs`（token → `GoogleAuthProvider` → Firebase 登入；同一個 Email 已有帳號且 Firebase 回 AccountExists 時，切到 Email 登入，原本方式登入成功後同一個 Email 就綁 Google；訪客綁 Google）；網址 scheme（`REVERSED_CLIENT_ID`）由 `Editor/iOSGoogleSignInPostBuild.cs` 每次 build 加進 Info.plist；按鈕 `AuthScreenController.GoogleButton`（Google 規範淺色版，標誌 `Resources/UI/Auth/google_g.png` 取自官方 signin-assets）。舊的 google-signin-unity 套件（`Assets/GoogleSignIn`、`Plugins/iOS/GoogleSignIn`、`GoogleSignInStub.mm`）iOS 已停用，只剩 Android 的 `GOOGLE_SIGN_IN` 路徑（沒開）

### 新手導覽（2026-12-10，規格 `docs/design/blockpet-onboarding-spec.md` 第三版）
- Scene：Feed.unity（執行時建立，不在場景裡；`OnboardingFlow` 自己的 Canvas，sortingOrder 31：一定要比選空間轉盤的 30 高，一樣高時導覽會被蓋住看不見、卻擋住所有點擊）
- 主要 Prefab：無
- 主要腳本：`Scripts/UI/Onboarding/OnboardingFlow.cs`（啟動、分流、存檔點、畫面容器和 UI 小工具）、`OnboardingFlow.Screens.cs`（① 開場 ② 綁帳號 ③ 名字頭像 ④ 開始方式 ⑤ 選蛋 ⑧ 寵物取名、J1 邀請碼、J2 營地預覽）、`OnboardingFlow.Tutorial.cs`（⑥ 拍照孵蛋 ⑦ 等孵化 ⑨⑩ 教學遮罩 ⑪ 撕示範拍立得 ⑫ 教學完成 ⑬ 邀請朋友）、`OnbAnim.cs`（小動畫、條款連結）、`OnboardingHooks.cs`（相機孵蛋照片的開關）
- 開 App 不等網路（2026-12-10 修）：判斷是直接進空間（做完導覽，或沒有進度紀錄的舊玩家，`OnboardingRules.RememberSkip`），手機就記住 PlayerPrefs `PicPals.Onb.Done.{uid}`，下次開 App 不再上網讀導覽進度。以前只有 done 才記，舊玩家每次都要等（Editor 5～10 秒），超過 6 秒先跳出轉盤、再跳進上次的空間
- 純規則：`Scripts/Onboarding/OnboardingRules.cs`（`BlockPet.Onboarding` 組件；測試 `Tests/EditMode/OnboardingRulesTests.cs`）；進度資料層 `IOnboardingStore` ＋ `RtdbOnboardingStore`（`Users/{uid}/onboarding = { step, done, roomId }`，搬 Firestore 只換這個類別），讀寫在 `Scripts/FirebaseManager.Onboarding.cs`；做完的帳號在手機記 `PicPals.Onb.Done.{uid}`，之後開 App 不再讀
- 登入串接（2026-12-10 使用者決定）：沒登入開 App → 這支手機登出過（`FirebaseManager.UserSignedOut`）開「帳號登入／註冊」，沒登出過（第一次下載）開場；登出 → 「帳號登入／註冊」（`LoginUIHandler.OnLoggedOut` → `OnboardingFlow.ShowLogin` → `AuthScreenController.OpenAfterSignOut`，停在「登入」分頁）。所有登入畫面都沒有訪客登入。登入後 `LoginUIHandler.RouteAfterLogin` → `OnboardingFlow.RouteAfterLogin`：做完導覽或沒紀錄但有營地 → 原本的路線（`RouteToRooms`）；其他 → 從存檔點繼續。Email 用 `AuthScreenController.OpenForOnboarding`（不問暱稱、返回回綁帳號）
- 相機／孵化串接：⑥ 相機照片由 `CameraController.FeedPhoto` 問 `OnboardingHooks.TakeHatchPhoto()`：是孵蛋那張就存一份到相機膠卷（`FirebaseManager.SaveToCameraRoll` → `Plugins/iOS/BlockPetPhotoLibrary.mm` 的 `_BlockPet_SaveToCameraRoll`，不放 PicPals 相簿）、不啟動 `PhotoCooldown`（第三版定案，只有這一次）；不給相機 → 「從相簿選一張」（`FeedController.FeedWithPhoto`，同樣不啟動冷卻）；孵化照現有 `EggHatchFlow` → `HatchScreen`（`HatchScreen.OnboardingMode`：敲蛋提示 `OnboardingRules.TapHint`、按鈕「幫牠取名字」；`HatchScreen.OnClosed` → 寵物取名）
- 教學遮罩：四塊暗色擋住洞以外的地方＋中間透明橢圓的洞，洞跟著 `HandController.Tutorial.cs` 的 `TutorialPetRect`（①）、`TutorialHandArea`／`TutorialRaisedRect`（②，舉起後指「餵給」）；① 等 `HandController.IsDealt`，② 等 `OnFeedRequested`
- 範例照片（2026-12-10 使用者決定，規格沒寫）：`OnbDemoPhotos`（有美術放 `Resources/Onboarding/DemoPhotos/demo_0～4`，沒有就用程式畫的佔位圖）。⑥ 不給相機 → 「用範例照片孵蛋」或「從相簿選一張」，孵完先提醒開相機權限再取名；② 沒給相簿權限或相簿沒照片 → 手牌換成範例照片（`HandController.TutorialUseDemoPhotos`，教學結束收掉、不記成出過的牌），餵完沒給權限就提醒開相簿權限（`OnboardingRules.RemindPermission`）；提醒的「去設定打開」用 `PhotoLibrary.OpenSettings`
- 通知權限：先不問，等之後一起做推播（2026-12-10 使用者決定）
- 加入還是蛋的營地（第三版定案，所有入口）：`Rooms/{營地}/meta/egg`（建立時 true、開蛋時刪；舊營地由成員進營地時補，`FirebaseManager.SyncMetaEggFlag`）；`JoinRoom`、`GetRoomPreview`、轉盤「新增空間」輸入邀請碼都擋，顯示「這個營地的蛋還沒孵出來，等○○孵出來再加入吧」（建立的人自己不擋）

### 房間（空間）資料與選擇
- Scene：Feed.unity（RoomPage）
- 主要 Prefab：無（執行時建立）
- 主要腳本：`Scripts/UI/Room/RoomRingController.cs`（資料、進去／加入、新增空間面板、左上資訊）＋ `Scripts/UI/Room/RoomRingController.Reel.cs`（2026-12-08 半圓幻燈片轉盤，設計 5.8 定案段落：米色底、白圓盤 8 扇窗放各房間最新照片、選中的轉到 12 點鐘金框＋金三角、快餓死疊紅、窗右上 NEW／快餓死了／可進化、窗下寵物名、「＋ 新增」在背面第 floor(格數/2) 格、圓心孔洞上下印年和月日；右邊把選中房間最新照片投影成拍立得（照那張的畫框，濾鏡 2026-12-08 使用者決定拿掉，`FirebaseManager.GetPolaroidStyleIn`）＋光束；窗裡照片原色不加濾鏡、沒照片的房間放寵物頭像、空窗放淡蛋剪影（選到時寵物位置也是大蛋剪影）；寵物 160×150、拍立得 190×220（使用者放大）；頭上對話框只放最新一則留言（不放「＋N」，使用者決定）；一打開轉一圈多停在最新有照片的房間、圓盤上繞圈一次一格有震動、點窗轉過去、點圓心或已選中的窗進去）；排法規則 `Scripts/Data/RoomReelRules.cs`（測試 `Tests/EditMode/RoomReelRulesTests.cs`）；`Scripts/UI/Room/RoomRingInput.cs`、`Scripts/UI/Room/UIPolygon.cs`（光束漸層）、`Scripts/FirebaseManager.cs`（建立／加入／離開／刪除空間；刪除時只刪自己的 `Users/{uid}/rooms`，其他成員載入營地列表時發現營地不存在自己移除，`RoomIndexRules`，2026-11-30）
- 轉盤包裝紙（2026-12-08 使用者依參考圖決定）：轉盤下緣以淡米色印花包裝紙襯底，紙面標題使用目前 Firebase 帳號顯示名稱；上緣在圓心高度切過左右照片中線，中央向下凹成圓弧，年份置中在上、月日格式「MMdd」以相同字級置中排在年份下方；不放左上家人營地標誌或右上郵票圖案。
- 移除成員（2026-12-08，只有建立者）：空間資訊頁成員列「移除」（`RoomInfoScreenController.AskRemoveMember`，規則 `RoomMemberRules`）→ `FirebaseManager.RemoveMember` 只刪 `Rooms/{room}/members/{uid}`；被移除的人：在營地裡聽 `members/{自己}` 消失就拿掉自己的 `Users/{uid}/rooms/{room}`、回轉盤顯示「你已經被移出「○○」」（`FirebaseManager.Members`、`PageManager.OnRemovedFromRoom`），不在營地的下次載入列表時讀 `members/{自己}` 發現不是成員就拿掉（`FetchRoomSummary`）。資料庫規則還沒擋（任何成員都能寫整個營地），只有 App 擋
- 離開或刪除目前空間前先切出並停止該空間監聽，再移除成員權限／刪除資料，避免舊監聽繼續讀取已無權限的路徑。
- 轉盤顯示主角（2026-12-08）：牧羊犬顏色跟著進化型、沒照片的格子用第 1 塊地的底圖（還是蛋＝素色 #FFF8EC）、未孵化空間不顯示照片縮圖或投影、進化條只算主角的照片、「幾天大」從主角孵化算；別的營地的進化型和底圖讀 `CampProfiles/{營地}`（`FirebaseManager.LoadCampProfile`，有人進過那個營地才是新的）
- 舊版：`Scripts/UI/Room/RoomUIController.cs`、`Scripts/UI/Room/RoomSelectPageController.cs`、`Scripts/UI/Room/WebView/RoomWebViewBridge.cs`、`Art/UI/Room_UI/RoomScreen.uxml`；是否還在使用待確認

### 空間資訊（點寵物頭像：成員、邀請碼、營地代碼、改名、離開）
- Scene：Feed.unity（PetSettingPage）
- 主要 Prefab：無（執行時建立）
- 主要腳本：`Scripts/UI/Room/RoomInfoScreenController.cs`；營地代碼由 `FirebaseManager.EnsureCampCode` 產生（只當明信片地圖的種子，2026-11-08 起不顯示）
- 舊版：`Scripts/UI/PetSetting/PetSettingPageController.cs`（`Art/UI/PetSetting_UI/PetSettingScreen.uxml`），也還掛在場景裡，是否已停用待確認

### 首頁狀態欄（愛心、進化條、金幣、商店鈕）
- Scene：Feed.unity
- 主要 Prefab：`Assets/Prefabs/UI/TopBar.prefab`
- 主要腳本：`Scripts/UI/TopBar/TopBarView.cs`、`Scripts/UI/TopBar/HeartsView.cs`、`Scripts/UI/TopBar/EvoBarView.cs`、`Scripts/UI/TopBar/MenuToggle.cs`、`Scripts/UI/TopBar/TopBarConfig.cs`
- 2026-12-10（設計 5.5 補充，取代下面 12-08）：想吃膠囊拿掉（`wantChip` 藏起來，Build TopBar 不再建）；名字框最大 76、放不下縮小 13→9、縮到 9 還放不下才「…」（TMP Auto Size 13→9＋Ellipsis，名字框高 20，否則 13 號字一行放不進框、Ellipsis 會把名字整個藏起來；`StatusBarRules.FitName` 是同一套規則的測試版本；規則 `Scripts/HomeRules/StatusBarRules.cs`，測試 `StatusBarRulesTests.cs`）；名字和愛心間距 4；名字框跟著名字寬、最小 52、最大 76（`StatusBarRules.NameBoxWidthFor`、`TopBarView.SizeNameBox`，12-10 使用者決定）；中欄＝名字框＋4＋愛心 79（`TopBarView.MidColumnWidth`，各用 LayoutElement 固定寬）；進化條同長（`EvoBarView.SetBarWidth`），可以進化時進化條縮短、右邊放「進化」按鈕，加起來一樣長；平常不顯示「進化 N%」（`EvoBarView.ShowText = false`），可以進化時按鈕只寫「進化」（12-10 使用者決定不加 ✦）；金幣膠囊打開「買金幣」（`TopBarView.ClickCoin`）；金幣右邊新增商店鈕（`TopBarView.BuildShopButton`，32 圓，圖 `Art/UI/Home9/Sprites/topbar_btn_shop@3x.png`＝`Home9Skin.shopButton`，原稿 `docs/home9/Tools/make_home9.py`；點了走 `HomeShopButton` 進商店）；復活改成點死掉的寵物（寵物頭上「點我復活」泡泡 `HandController.Pet` 的 `Say.Dead`；點寵物 → `FeedGate.Check` → `TopBarView.RequestRevive` → `ReviveDialog`）；進到昏倒的空間自動跳一次復活視窗照舊。都是執行時處理，不用重建場景
- 2026-12-08：想吃膠囊和「進化 N%」加回來（名字＋愛心＋右邊想吃；下面進化條＋進化 N%）；可以進化時文字位置換成「✦ 進化」按鈕（`EvoBarView.ShowText`）
- 首頁 v9 的 Home 鍵、選單鈕（沒有底的線條圖示，設計文件 5.25 ②）：`Scripts/UI/Home/Home9TopIcons.cs`（`TopBarView.Awake` 執行時換樣式，不用重建場景）
- 2026-11-26：「想吃」膠囊、進化條旁文字拿掉，進化條維持原本長度、旁邊留空位不放東西，名字撐開讓愛心靠右對齊進化條右端（`TopBarView.Awake`、`EvoBarView.Awake` 執行時處理，不用重建場景）
- 舊版：`Scripts/UI/Home/HomeTopBar.cs`

### 首頁 v9：點寵物出牌、照片貼紙、底部相簿／相機／聊天（設計文件 5.25）
- Scene：Feed.unity
- 主要 Prefab：無（`HandController` 執行時建立）；`Assets/Prefabs/VFX_PhotoFly.prefab` 只在 PetBase.prefab 底下，Feed.unity 已不使用
- 主要腳本：`Scripts/Hand/HandController.cs`（發牌／收回、舉起照片、餵食飛牌、底部固定三顆鈕）、`Scripts/Hand/HandController.Pet.cs`（點寵物、餓了輕晃、寵物泡泡：好餓／飽飽的（吃飽了還點：`Haptics.Medium` 震一下＋旋轉抖動 `FullShake` 0.5 秒，2026-12-08）／餵食反應／乾淨了；餵食反應只有一行＝類別色點＋「是○○！好好吃！」／「是○○耶…」，沒命中歪頭）、`Scripts/Hand/HandController.Stickers.cs`（照片貼紙：2026-11-26 改成小工具的拍立得樣式＝奶油色卡片 #FFFCF4＋正方形照片＋下面厚底，不放頭像、名字、時間，全部 120 寬，一般 85% 半透明；最新照片貼紙：同樣式、不透明＋細黃邊（`LatestGoldEdge`，2026-11-26 使用者決定保留）、拖曳位置；在拍立得換過畫框就用那個畫框（`ApplyLatestFrame`，聽 `FirebaseManager.WatchLatestPolaroidStyle`＝`Rooms/{room}/polaroid/{照片鍵}/style`））、`Scripts/HomeRules/StickerRules.cs`（貼紙規則，獨立組件 `BlockPet.Home`）、`Scripts/Hand/PhotoLibrary.cs`（讀相簿）、`Scripts/Hand/LatestCardDrag.cs`（最新貼紙拖曳）、`Scripts/FeedController.cs`（餵食動畫）、`Scripts/PhotoCooldown.cs`（10 分鐘冷卻）
- 素材：`Assets/Art/UI/Home9/Sprites/`（由 `docs/home9/Tools/make_home9.py` 產生；`tag_latest` 已不使用）（匯入設定 `Editor/TopBar/TopBarSpriteImporter.cs`）→ `Resources/UI/Home9Skin.asset`（`Scripts/UI/Home/Home9Skin.cs`，由 `Editor/Home/Home9SkinBuilder.cs` 自動填）；規格 `docs/home9/`
- 截圖：Editor 選單 BlockPet/Debug/寵物泡泡截圖（`Assets/Editor/Home/PetBubbleSnapshot.cs`，可 batchmode；輸出 Logs/pet_bubble_hit／miss／unknown.png）
- 看過的貼紙存在手機 PlayerPrefs（`BlockPet.Home9.Seen.{空間}.{uid}`、第一次使用時間 `BlockPet.Home9.Since.…`、最新貼紙位置 `BlockPet.Home9.LatestPos`）
- 舊版：`Scripts/Hand/HandSwipe.cs`（首頁不再用；拍立得分割畫面左右滑換張還在用）

### 餵食結算（辨識、命中、金幣、愛心）
- Scene：無（純程式，由餵食流程呼叫）
- 主要 Prefab：無
- 主要腳本：`Scripts/Feed/FeedSettlement.cs`（結算流程）、`Scripts/Economy/EconomyRules.cs`（**經濟規則唯一定義處**：愛心乘數表、回復量、金幣計算、未定暫用值；依據 `docs/design/blockpet-economy-spec.md`）、`Scripts/Feed/FeedGate.cs`（昏倒時擋住餵食入口）、`Scripts/Feed/TodayWant.cs`（現在想吃：取目前空間、寵物、伺服器時間）、`Scripts/Economy/WantSchedule.cs`（現在想吃的時段與抽選：每 2 小時、台灣時間偶數整點）、`Scripts/Economy/PetPreferences.cs`（五大類別、寵物偏愛；2026-11-05 從 Feed 搬到 Economy）、`Scripts/Vision/PhotoClassifier.cs`（照片辨識）、`Scripts/Feed/PetHop.cs`、`Scripts/Feed/PetSpin.cs`（餵食特效 2026-12-11：照片飛到寵物身上被吃掉＝`HandController.AnimateFlights`，相機餵食由 `FeedController.FeedWithPhoto` 叫 `HandController.PlayCameraFeed`，回首頁才飛；吃掉後 `PetSpin` 繞身體中心翻一個跟斗 0.7 秒，翻完才冒反應泡泡）

### 愛心、死亡與復活
- Scene：Feed.unity
- 主要 Prefab：無（`ReviveDialog` 執行時建立）
- 主要腳本：`Scripts/PetHealthManager.cs`、`Scripts/Economy/PetHearts.cs`（掉心規則、星等；2026-11-05 從 Feed 搬到 Economy，獨立組件 `BlockPet.Economy` 讓測試可以引用）、`Scripts/Feed/ReviveDialog.cs`（復活視窗：直接付營地金幣，價格 `EconomyRules.RevivePrice`）、`Scripts/FirebaseManager.cs`（`petState.hearts`／`heartsAt`、`ReviveRoomPet` 扣金幣復活）

### 寵物（移動、動畫、收集）
- Scene：Feed.unity
- 主要 Prefab：無；寵物是場景物件 `Zapup`（掛 `AIController`；大小＝場景裡的 scale 0.3288，2026-11-26 使用者要求放大 1.5 倍，原本 0.2192；狗和魚都是這隻，蛋跟著寵物圖一起變大）。整隻寵物一定留在畫面裡（`AIController.KeepOnScreen`，用寵物圖範圍和主相機畫面算，位置和目的地都往內推；2026-11-26），也不走到狀態欄、底部按鈕底下（`PetWalkArea`：`TopBarView`、`HandController` 每幀回報邊緣，收起來就不限制；夾的算法 `WalkLimits.ClampY`；2026-11-30）。`Assets/Prefabs/PetBase.prefab`（狗，舊餵食動畫用）2026-11-05 已從 Feed.unity 移除，檔案保留；`shiba.prefab` 沒有被任何場景引用
- 主要腳本：`Scripts/AIController.cs`（待機移動；速度＝基本 1.5 × `EconomyRules` 愛心乘數，昏倒時停住；蛋還沒開時停住 `SetEgg`；魚用游的 `SetSwimming`：範圍換成場景的 `SwimBounds`，身體上下浮動、左右輕擺）、`Scripts/PetAnimationEvents.cs`、`Scripts/PetCollectionManager.cs`（寵物資料、進化能量；名字用品種名）、`Scripts/PetEatTest.cs`（測試用，待確認）
- 品種（新空間開蛋，2026-11-15 使用者決定，和設計 5.24 ⑦ 不同，以 `docs/superpowers/specs/2026-11-15-new-room-egg-hatch-design.md` 為準）：`Rooms/{room}/petState/petIndex`＝品種（0 牧羊犬、1 舊資料也當牧羊犬、2 小丑魚、3～9 舊資料也當牧羊犬（最早的版本隨機換成 0～9 號寵物；3 也是以前的三花）、10 貓咪 2026-12-10（原本用 4，舊房間的茶色牧羊犬變成貓，改 10）），品種表 `Scripts/Economy/PetBreeds.cs`（名字、狗或魚、預設背景、新空間開蛋牧羊犬、小丑魚、貓咪各 1/3（2026-12-10）、貓的背景家具跟狗一樣（種類算 dog）、`ArtIndex` 照品種和進化型選圖）；寵物圖 `Scripts/UI/PetBreedArt.cs`（`For`、`ForLook`）＋ `Resources/Pets/PetBreedArt.asset`（sprites：0 黑白 `character_dog_00`＝沒進化／一般型、1 茶色 `character_dog_01`＝極致型、2 一般小丑魚 `character_fish_00`＝沒進化／一般型、3 隕石 `character_dog_02`＝彩虹型、4 進化小丑魚 `character_fish_01`＝極致型、5 彩虹小丑魚 `character_fish_02`；2026-12-08；6 貓咪 `character_cat_00`，三型先用同一張，2026-12-10）（頭像、轉盤、設定、空間資訊、聊天、商店、拍立得、圖鑑、旅行路上的寵物都從這裡拿圖；各畫面原本的 petSprites 只當備用）
- 新空間開蛋：建立空間時 `petState.egg = "egg"`（沒有這個欄位＝已孵化，舊房間都是）；規則 `Scripts/Economy/EggRules.cs`（測試 `Tests/EditMode/PetBreedsTests.cs`）。蛋還沒開：營地素色底 #FFF8EC、寵物位置放一顆搖晃的蛋（`Scripts/UI/Home/CampEggView.cs`，掛在 Zapup；也負責照品種換營地寵物的圖、魚切成游的）、不能佈置、只有開房間的人能餵（`FeedGate`；其他人點蛋說「等○○來打開我」）。開房間的人餵完第一張照片 → `Scripts/UI/Home/EggHatchFlow.cs` 抽品種 → `FirebaseManager.HatchEgg`（petState transaction，已孵化就沿用）→ 開蛋畫面 `Scripts/UI/Home/HatchScreen.cs`（2026-12-06 改成連點 20 下敲開，共用 `Scripts/UI/Home/TapReveal.cs`；敲到一半離開，回首頁再出現：PlayerPrefs `BlockPet.Hatch.Pending.{room}`，`EggHatchFlow` 的首頁檢查）；其他家人不播。轉盤上還是蛋的空間顯示蛋、「還沒孵化」；目前空間還是蛋時，頭像等畫面也顯示蛋（`PetBreedArt.ForCurrentRoom`），沒取名時名字是「新蛋」；寵物狀態還沒載入時先不給餵、寵物先不顯示（不會閃一下狗）；還不知道開房間的人（營地 meta 晚到）也先擋、不說「等○○來打開我」（`EggRules.FeedBlocked`／`SayWait`）；開蛋結果回來時已經換營地就不播開蛋畫面（2026-11-30）。
- 進空間先照上次的樣子畫（2026-12-10 使用者決定）：Firebase 的寵物、進化記錄、背景還沒回來前，營地寵物和背景照手機記住的這個空間上次顯示的樣子（PlayerPrefs `Blockpet.RoomLook.{room}`，`FirebaseManager.RoomLook.cs`；規則 `Scripts/HomeRules/RoomLookRules.cs`，測試 `RoomLookRulesTests.cs`），不先閃場景裡預設的黑白牧羊犬（`character_dog_00`）和舊森林背景（`forest1`，2026-12-10 已刪，場景預設改大草地）。寵物（`CampEggView.ApplyBreed`）要寵物資料和進化記錄都讀到才照正式資料（進化記錄讀不到最多等 3 秒）；第一次進的空間沒記錄，寵物先藏起來。背景（`DecorationManager.StartListening`）先用記住的背景，`PetKind`／`PetDefaultScene` 在寵物資料讀到前照記住的品種（`FirebaseManager.LookBreed`）。蛋的空間照舊。
- 新空間孵化修復（2026-12-08）：建立流程等 `petState` 的蛋狀態寫入成功後才加入房間；孵蛋成功以交易回傳的伺服器 `petState` 確認已孵化為準；切換空間時首頁照片貼紙立即依該空間存檔刷新，空房清除舊照片貼紙。
- 房間切換孵化狀態修復（2026-12-08）：`petState` 監聽回呼帶房間與世代識別，舊監聽器延遲回呼不能覆蓋目前房間；狀態更新在主執行緒套用。
- 開蛋後回營地又變蛋的真正原因（2026-12-08）：`HatchEgg` 交易裡用 `Remove` 拿掉的 `egg` 在 desktop SDK 不會從伺服器刪掉（伺服器變成 petIndex 已換、egg 還在）。改成交易裡寫 `null`，成功後再用 `ClearHatchedEggFields`（UpdateChildren 寫 null）刪一次。
- 換營地後寵物很久才出現（2026-12-08）：轉盤摘要每次對每個營地讀 `members/{我}`，剛離開的營地還在聽同一條路徑（`TickMembership`），desktop SDK「Listen() called twice」卡住回呼（Console 一連串 String conversion error）。摘要改成不讀 members，用讀 `petState` 被安全規則拒絕判斷已被移出（`IsPermissionDenied`）；`ReadRoomMemberOnce` 刪除。轉盤摘要記住每個營地上次的 meta（`_knownRoomMeta`），meta 還沒載入時不顯示「Room 代碼」。
- 同上第二步（2026-12-08）：剩下的「Listen() called twice」都在 `GetRoomMembers` 讀上層 `Rooms/{營地}/members` 之後（讀完 desktop SDK 重新登記子路徑 `members/{我}` 的監聽），還有 `indexed_filter.cc` 斷言＝SDK 監聽表亂掉，頭像會拿到別的查詢的資料（全變小丑魚，伺服器資料是對的）。成員監聽改聽整個 `members`（`FirebaseManager.Members`），目前營地的 `GetRoomMembers` 直接用監聽的名單（`WithCurrentMemberUids`），不再讀。
- 同上第三步、真正卡死的原因（2026-12-08）：轉盤彈幕 `GetRecentChat` 對「不是目前的營地」做一次性讀聊天，之後再進那個營地，編輯器的聊天監聽開在同一個位置 → desktop SDK 記憶體壞掉（聊天 key 亂碼、一連串 String conversion error，之後 Firebase 回呼全停：寵物不出現、頭像和轉盤停在舊資料）。編輯器裡別的營地不讀聊天，改用離開營地時記下的最新 5 則（`_recentChatByRoom`、`RememberRecentChat`）；手機照舊讀。
- 新空間名額與建立（2026-12-08）：`Scripts/UI/Room/NewRoomFlow.cs`＋`Scripts/FirebaseManager.NewRoom.cs`。本人建立的前三個空間免費，第四間起每間 1,000 金幣（從目前空間的共用錢包扣款）；每個新空間都附一顆免費隨機蛋。只計 `meta.ownerUserId` 明確等於本人的空間，加入的空間不計；缺少建立者欄位的舊空間也不計。查詢名額失敗時不建立，付費空間建立失敗會退費。

### 拍照
- Scene：Feed.unity
- 主要 Prefab：無
- 主要腳本：`Scripts/CameraController.cs`（WebCamTexture 拍照；2026-12-11 改版（設計文件 5.27 最前面）：倍率照手機實際的鏡頭，點按鈕／放開手指才切實體鏡頭、縮放中用目前鏡頭數字縮放；切鏡頭先停格、新鏡頭有畫面才換上再關舊的，切換中縮放鈕和快門不能按；拍下取景框的正方形，和預覽一樣旋轉／翻轉；魚眼開關暫時拿掉，期間一律當作關、PlayerPrefs 不動）、`Scripts/CameraViewfinder.cs`（取景框 340×340＋框裡底部的縮放鈕，執行時建立，相機預覽 RawImage 搬進框裡；取代已刪的 `CameraLensBar`）、`Scripts/CameraLenses.cs`（WebCamTexture.devices 對到超廣角／廣角／長焦／前鏡頭；iOS 用 `Plugins/iOS/BlockPetCameraLenses.mm` 的 `_BlockPet_CameraLenses`（AVFoundation 鏡頭種類、三鏡頭／雙鏡頭的切換點、機型代號），拿不到才看 WebCamDevice.kind）、`Scripts/HomeRules/CameraLensRules.cs`（純邏輯：按鈕、文字、範圍、倍率對到哪顆鏡頭、長焦倍率 AVFoundation → 機型表 → 2、正方形裁切、旋轉翻轉、切鏡頭的鎖；測試 `CameraLensRulesTests`）、`Scripts/CameraUIManager.cs`（首頁／相機／相簿／聊天模式切換）
- 照片同步（2026-11-28 資料分工規格 2.2 A）：新照片圖片寫 `PhotoBlobs/{roomId}/{photoId}`（Base64 JPEG），紀錄 `Rooms/{roomId}/SharedPhotos/{photoId}` 只有文字（`CloudPhotoText`）；收到紀錄時手機上沒有才讀一次圖片，舊紀錄還帶 `imageBase64Jpg` 就直接用；照片監聽同一個營地只啟動一次。規則 `Scripts/Data/PhotoSync.cs`（測試 `Tests/EditMode/PhotoSyncTests.cs`），Firebase 實作 `Scripts/FirebaseManager.PhotoBlobs.cs`；舊照片複製選單「BlockPet/資料/複製舊照片到 PhotoBlobs」（`Editor/Data/PhotoBlobCopyMenu.cs`，Play 模式，只複製不刪）。刪除 SharedPhotos 的 `imageBase64Jpg`（2026-12-06 使用者同意）：選單「BlockPet/資料/刪除舊照片欄位（imageBase64Jpg）」（`Editor/Data/LegacyPhotoCleanupMenu.cs`，Play 模式；`FirebaseManager.PhotoCleanup.cs` 先檢查只讀、確認後每批 50 筆刪；PhotoBlobs 有同一張且內容一樣才刪，沒有或不一樣跳過並列在 Console；規則 `Scripts/Data/LegacyPhotoCleanup.cs`，測試 `LegacyPhotoCleanupTests.cs`；只處理自己所屬的營地）。照片屬於哪個營地看紀錄路徑，換營地後舊營地晚到的照片不放進新營地（`PhotoSync.BelongsToCurrentRoom`，2026-11-30）。修好之前跑錯的照片：開發工具 `Scripts/UI/Settings/WrongRoomPhotoTool.cs`（設定頁按住版本號 2 秒，只在 Development Build 和編輯器）：比對這次進營地收到的紀錄（最新 200 筆），列出跑錯的筆數；清除只從目前營地的相簿清單拿掉、先自動備份 `save_{營地}.backup-日期.json`、照片檔不刪（`PhotoSync.FindWrongRoomPhotos`、`SaveManager.RemovePhotosFromCurrentRoom`）；刪除營地時先刪 `PhotoBlobs/{roomId}` 再刪 `Rooms/{roomId}`（`DeleteRoom`）
- 魚眼（5.27 ③；11-08 改成全片幅魚眼，沒有圓形暗角）：shader `Assets/Resources/Shaders/UIFisheye.shader`＋`Scripts/UI/FisheyeImage.cs`（套在 RawImage 上）；照片存原圖＋`PhotoMeta.fisheye` 標記（同步到營地），辨識用原圖；照片貼紙、最新貼紙、相簿縮圖、拍立得（先裁正方形、套顏色濾鏡，再套魚眼；下載的圖也有）顯示魚眼版
- 相機模式的按鈕（2026-12-11 改外觀，設計文件 5.27 12-11）：`Scripts/CameraUIManager.Bar.cs` 執行時建立底部三顆（首頁同一套：50 毛玻璃圓＋72 紅色快門，中心距底 72、依螢幕寬縮放），按了走原本的處理；場景裡的舊按鈕物件 Button(album)、Button(chat)、相機鈕只在首頁模式用（相機模式藏起來），能不能按照舊由它們決定、新按鈕跟著。拍照中：左翻轉、中快門、右退出；拍完：左藏起來、中餵給寵物、右重拍。圖示在 `Resources/UI/Home9Skin`（`iconFlip`、`iconClose`、`iconRetake`、`buttonFeed`，由 `docs/home9/Tools/make_home9.py` 產生）

### 拍立得分割畫面（設計文件 5.26，2026-11-07，11-08 改版；取代 5.16 分割畫面與 5.14 ⑥ 照片檢視）
- Scene：無（執行時自動建立，sortingOrder 37）
- 主要 Prefab：無；素材 `Assets/Art/UI/Polaroid/Sprites/`（匯入設定 `Editor/TopBar/TopBarSpriteImporter.cs`）→ `Resources/UI/PolaroidSkin.asset`（`Scripts/UI/Polaroid/PolaroidSkin.cs`，由 `Editor/Polaroid/PolaroidSkinBuilder.cs` 自動填）；規格 `docs/polaroid/`
- 主要腳本：`Scripts/UI/Polaroid/PolaroidScreen.cs`（入口 `Open`／`OpenToday`／`OpenLatest`／`OpenPhoto`、上方一排（誰拍的、類別小標籤、分享、下載）、卡片、卡片右下鉛筆、照片左下留言（2026-12-11：疊到照片 2/3 高、最多 6 則，規則 `Scripts/Polaroid/PolaroidRules.cs` 的 `CommentsFit`／`CommentsShown`／`CommentsOverflow`／`CommentY`，測試 `PolaroidRulesTests.cs`；超過時用 `RectMask2D` softness 讓最上面一則上緣淡出 28；新留言 0.35 秒往上推，`BuildComments`／`LayoutCommentPills`）、留言框、卡片上的標題輸入、鍵盤）、`PolaroidScreen.Panel.cs`（下方面板只有裝飾頁：貼紙、畫框、濾鏡小分頁；下載與分享。2026-12-10 使用者決定拿掉寵物頁（營地、愛心、進化條、跳／歪頭），連同左右滑換頁、頁數小點；下面的留言框一律是留言；寫標題是點拍立得照片下面的空白處（或卡片右下的鉛筆），直接在卡片上打字（`_capInput`，鍵盤出來時整個畫面往上推），和設計 5.26 不同）、`PolaroidScreen.Stickers.cs`（卡片上的貼紙：貼、選取、拖、撕、寵物貼紙輕晃）、`PolaroidCard.cs`（卡片與貼紙的樣子，畫面和下載共用）、`PolaroidPhoto.cs`（裁正方形、套濾鏡）、`PolaroidExport.cs`（下載圖 1062 × 1293）、`PhotoComments.cs`（照片留言＝聊天室回覆這張照片，原本在 PhotoSplitView）
- 規則：`Scripts/Polaroid/PolaroidRules.cs`（獨立組件 `BlockPet.Polaroid`：每人貼紙上限、誰能換畫框／濾鏡／標題、貼上位置、標題字數、畫框清單、3 種濾鏡（萊卡暗角、富士底片、Y2K 日期戳）、再點一次取消、CSS 濾鏡算法）；待決 35 的暫定值都在這裡
- 資料：`Scripts/FirebaseManager.Polaroid.cs`，`Rooms/{room}/polaroid/{照片鍵}/style`（畫框、濾鏡、標題）與 `/stickers/{id}`
- 入口：首頁最新照片貼紙（`HandController.Stickers`）、相簿點照片（`AlbumScreenController`；舊相簿格子 `PhotoItemClick` → `AlbumUIManager`）、聊天室右上「營地照片」與點餵食照片（`ChatPhotoGesture`；「到營地看這張 ›」按鈕 2026-11-26 刪除）（`ChatScreenController`）；手機桌面小工具、推播還沒有點照片的入口
- 截圖：Editor 選單 BlockPet/Debug/拍立得截圖（`Assets/Editor/Polaroid/PolaroidSnapshot.cs`，可 batchmode；輸出 Logs/polaroid_*.png 與下載圖 polaroid_export.jpg）
- 2026-11-07 刪除：`Scripts/Hand/PhotoSplitView.cs`、`Editor/TopBar/SplitViewBuilder.cs`、`Scripts/UI/Album/PhotoViewScreen.cs`、`PhotoViewSkin.cs`（含 `Resources/UI/PhotoViewSkin.asset`）、`Editor/Album/PhotoViewSkinBuilder.cs`、`Scripts/UI/Album/PhotoDetailUIPage.cs`（場景裡的 PhotoDetailPage 物件一起刪）
- 舊版：`Scripts/BulletinManager.cs`（7 張照片看板，已不使用；2026-11-05 已在場景裡把 BulletinPhoto 物件和腳本都關掉）

### 相簿
- Scene：Feed.unity（AlbumPage）
- 主要 Prefab：`Assets/Prefabs/PhotoItem.prefab`、`Assets/Prefabs/DateHeader 1.prefab`（舊版相簿用，新版是否還用待確認）；`PhotoItem 1.prefab`、`DateHeader.prefab` 沒有被引用，待確認
- 主要腳本：`Scripts/UI/Album/AlbumScreenController.cs`（點照片開拍立得分割畫面）、`Scripts/UI/Album/PhotoExport.cs`（圖片存相簿、分享；拍立得下載用）
- 舊版：`Scripts/AlbumUI.cs`、`Scripts/AlbumUI_Legacy.cs`、`Scripts/UI/Album/AlbumUIManager.cs`、`Scripts/UI/Album/PhotoItemClick.cs`（舊相簿格子點照片，改開拍立得）、`Scripts/AlbumPanelToggle.cs`（已不使用：首頁相簿按鈕已拿掉，`CameraUIManager` 執行時會把它關掉）；`Resources/UI/watermark_blockpet.bytes`（舊照片檢視的浮水印，已不使用）

### Analytics 與 Crashlytics（2026-11-30，Firebase 13.12.0，目前只出 iOS）
- 送出：`Scripts/Analytics/GameAnalytics.cs`（`FirebaseManager` 初始化時 `Init`：開 Analytics 收集、C# 沒接住的例外當當機回報；登入設 uid）
- 事件內容：`Scripts/Data/AnalyticsEvents.cs`（測試 `Tests/EditMode/AnalyticsEventsTests.cs`）：只放 ID 和類別。room_create／room_join／room_leave（deleted）、pet_hatch（開蛋那台）、pet_evolve（判定那台）、pet_death（每台手機每次死亡記一次，`PetHealthManager`）、postcard_send、photo_feed（類別、是否命中）
- Crashlytics 測試：設定頁連點版本號 7 下（只在 Development Build 和編輯器，正式版自動拿掉）；編輯器不會上傳
- Android Resolver 還沒跑（之後做 Android 再處理）

### Firestore 搬遷（2026-12-06 進行中，還沒切換；遊戲仍用 Realtime Database）
- 對照表與決定：`docs/superpowers/specs/2026-12-06-firestore-mapping.md`（依 `docs/design/blockpet-data-split-spec.md`）
- 規則與設定：`firebase/firebase.json`、`firebase/firestore.rules`、`firebase/firestore.indexes.json`（相簿篩選三個複合索引）、`firebase/database.cutover.rules.json`（切換後 Realtime Database：舊節點唯讀、成員看 `roomMembers`）、`firebase/database.rules.current.json`（現在正式版，對照用）
- 搬遷程式：`tools/migrate/`（Node＋Firebase Admin；`migrate.mjs` 指令、`lib/transform.mjs` 對照轉換、`lib/run.mjs` 執行與保護；說明 `tools/migrate/README.md`）
- 測試：`tests/firebase/run.sh`（Firebase 模擬器，要 Java 21：`/opt/homebrew/opt/openjdk@21`）：Firestore 規則、切換後 Realtime Database 規則、成員鏡像、搬遷、對照轉換
- 資料層（RoomRepository、PhotoRepository、MembershipSync）還沒做（第二階段）

### 聊天室
- 讀多少（2026-11-28 資料分工規格 2.2 B，方案 2）：進入營地讀一次最新 50 則＋只收新訊息的小監聽（timestamp 從進入營地的時間開始）；打開聊天室監聽最新 50 則、「看更早的訊息」再從伺服器讀 50 則；離開聊天室停止聊天室監聽、保留小監聽。規則 `Scripts/Data/ChatFeed.cs`（獨立組件 `BlockPet.Data`，測試 `Tests/EditMode/ChatFeedTests.cs`），Firebase 實作 `Scripts/FirebaseManager.ChatFeed.cs`（Unity 編輯器另一種做法，2026-12-06：desktop 版 Firebase 在同一個聊天位置「先讀一次、再開監聽」會當機，所以編輯器進營地就開一個最新 50 則的監聽一直到離開營地，不做一次性讀取、沒有「看更早的訊息」；手機照原本）；轉盤彈幕只讀最新 5 則（`GetRecentChat`）
- Scene：Feed.unity（ChatPage）
- 主要 Prefab：`Assets/Prefabs/MessageRow.prefab` 只在 Chat.unity 裡被引用，Feed.unity 是否還用待確認
- 2026-12-11（設計 5.13 ③⑧）：長按選單拿掉中間的訊息預覽、emoji 列拿掉白底和陰影（emoji 30＋UGUI `Shadow`，按過的保留 42 圓淡黃底）；右下「回到最新」（`BuildToLatest`／`UpdateToLatest`／`OnToLatest`：往上捲超過一個訊息區高度出現、離底 80 內消失、捲著時別人的新訊息算紅色數字、點了 0.3 秒捲到底；在底部的判斷改成離底 80 以內）；右上相簿鈕加回（`ChatScreenController.AlbumIcon` 照設計稿 SVG 用圓角方塊和線段畫，點了 `PageManager.ShowAlbumFromChat`），相簿右上聊天鈕＋未讀數加回（`AlbumScreenController.OpenChat`）
- 主要腳本：`Scripts/UI/Chat/ChatScreenController.cs`、`Scripts/UI/Chat/ChatPhotoGesture.cs`（訊息手勢：照片點一下開拍立得分割畫面、長壓只出 emoji 列；文字訊息點一下或長壓出選單（2026-12-11）；兩種都左右滑出去回覆，上下拖交給捲動；2026-11-26）、`Scripts/ChatEntry.cs`、`Scripts/ChatMassage.cs`
- 舊版：`Scripts/ChatPanelToggle.cs`（已不使用：首頁聊天按鈕已拿掉，`CameraUIManager` 執行時會把它關掉）、`Scripts/UI/Chat/ChatUIController.cs`（場景裡已停用）、`Scripts/ChatUIHandler.cs`（是否還在使用待確認）、`Art/UI/Chat_UI/ChatScreen.uxml`

### 頭貼
- Scene：Feed.unity
- 主要 Prefab：無
- 主要腳本：`Scripts/AvatarManager.cs`（自己的頭貼、存檔、上傳）、`Scripts/UI/AvatarPhoto.cs`（成員頭貼快取、圓形頭像）、`Scripts/UI/Settings/SettingsAvatarButton.cs`（沒有被場景引用，待確認）
- 其他成員只讀可公開的 `Users/{uid}/avatarThumb`；`avatarBase64` 是本人備份，不做他人舊資料 fallback（依目前資料庫讀取規則）。

### 經濟（房間金幣）
- Scene：Feed.unity
- 主要 Prefab：無
- 主要腳本：`Scripts/EconomyManager.cs`、`Scripts/UI/Market/MarketWallet.cs`

### 買金幣（設計文件 5.29，2026-12-10）
- Scene：無（執行時建立，sortingOrder 39）
- 主要腳本：`Scripts/UI/CoinShop/CoinShopScreen.cs`（從下方滑上來的面板：×、「買金幣」、營地目前金幣、6 包 3 欄）；金幣包表 `Scripts/Economy/CoinPacks.cs`（名字、數量、多送 %、熱門／最划算、價格【未定】顯示「【價格待定】」，測試 `CoinPacksTests.cs`）
- 入口：狀態欄金幣膠囊（`TopBarView.ClickCoin`）、商店頁金幣膠囊（`MarketScreenController` 的 Coins）
- 現階段點金幣包只提示「購買功能即將開放」（`PetDialog.Toast`），不加金幣（`CoinPacks.PurchasingOpen = false`）；之後接 Apple 內購（消耗型）時改 `CoinShopScreen.TapPack`，金幣進營地共用錢包並記帳

### 商城
- Scene：Feed.unity（MarketPage）
- 主要 Prefab：`Assets/Art/Test/ShopItemCard.prefab`
- 分頁：家具／環境／穿搭／寵物蛋（2026-11-06：裝飾、道具分頁刪除；11-07 新增穿搭）
- 入口（2026-12-10 設計 5.11 補充）：狀態欄的商店鈕；金幣膠囊不再進商店（改開買金幣）
- 版面（2026-12-11，設計 5.11 ①）：圖鑑式版面，整頁從安全區域頂端開始（不會頂到動態島；取代 12-08 頂部對齊動態島）：米色底 #F3EBDD、頂部距頂 12 高 48（‹ 返回、「商店」、「金幣是營地共用的」、金幣膠囊）、營地試擺是 (14, 68) 362 × 236 的卡（`Mask` 裁圓角，卡裡沿用原本預覽座標、整塊移 (−14, −50)）、分頁列從 316 開始、沒有白色底部面板；返回鍵圖用 `PolaroidSkin.iconBack`（`MarketScreenController` 的 `BuildHeader`、`BuildPreview`、`Relayout`）
- 主要腳本：`Scripts/UI/Market/MarketScreenController.cs`、`Scripts/UI/Market/MarketCatalog.cs`（商品與價格；穿搭從設定檔讀）、`Scripts/UI/Market/MarketInventoryStore.cs`（舊版配件／裝備，新版商店沒用到）；舊版相關：`MarketPageController.cs`、`MarketUIController.cs`、`ShopGridController.cs`、`Scripts/UI/Market/WebView/MarketWebViewBridge.cs`、`Art/UI/Market_UI/MarketScreen.uxml`，哪些還在用待確認
- 下架（2026-12-11 使用者決定）：不是自己上傳美術的家具（拍立得燈串、營火、吊床、野餐墊、大照片畫架、燈籠、明信片信箱、露天投影幕）和環境（湖畔、樹屋、花田）從商店拿掉；留熊熊、骨頭、照片帳篷、15 件海底家具、寵物蛋、多一塊地、聖誕帽。買過的在進營地時刪掉（商店紀錄、營地裡擺的）、照下架前價格 × 數量退回營地帳戶（帳本「下架退款」）：規則 `Scripts/Economy/DelistRules.cs`（測試 `DelistRulesTests.cs`），執行 `Scripts/FirebaseManager.Delist.cs`；倉庫和營地也不顯示下架的（`RoomEditorController`、`DecorationManager`）

### 寵物穿搭（設計文件 5.11 ⑧，2026-11-07）
- Scene：無（商店分頁、首頁寵物身上的穿搭都是執行時建立）
- 品項與價格：`Assets/Resources/Shop/outfits.json`（設定檔，暫定價格改這裡；部位 head／face／neck／side、months＝限定月份）
- 規則：`Scripts/Outfit/OutfitRules.cs`（獨立組件 `BlockPet.Outfit`：部位、同部位只能穿一件、限定月份、商店狀態；只是打扮，沒有任何數值）
- 資料：買過的記在 `Rooms/{room}/shop`（同家具）；正在穿的 `Rooms/{room}/outfit/{部位}`（`Scripts/FirebaseManager.Outfit.cs`，待決 36 暫定營地共用）
- 畫面：商店穿搭分頁（`MarketScreenController`：試穿預覽、穿上／脫下來）；首頁寵物身上 `Scripts/UI/Home/OutfitHomeOverlay.cs`（執行時自動建立，跟著寵物位置、翻面）；佔位圖 `Scripts/UI/Market/OutfitArt.cs`（正式美術還沒出）；2026-12-10 聖誕帽以外全部下架（`outfits.json` 只剩聖誕帽；`OutfitArt` 裡其他品項的佔位畫法留著沒用到）；聖誕帽 `outfit_santa` 換成正式圖 `Art/Decoration/decor_hat_00.png`（100 金幣、12 月限定），圖表 `Resources/Shop/OutfitSprites.asset`（`OutfitSprites`），每個品種戴的位置在 `Resources/Shop/outfit_anchors.json`（中心點、寬、旋轉、鏡像；規則 `Scripts/Outfit/OutfitAnchors.cs`，測試 `OutfitAnchorsTests.cs`；品種名 `PetBreeds.AnchorKey`）；查不到品種用狗的位置＋警告，沒寫在位置表的品項照舊用部位位置；寵物轉身時位置鏡像
- 和 11-06 刪除的「從照片撿裝飾」無關

### 佈置家具（設計文件 5.28 佈置營地：斜角格子）
- Scene：Feed.unity（`RoomEditorController` 掛在 HomePage；畫面執行時建立，sortingOrder 12）；入口是右上選單「佈置」（`MenuToggle`）和商店「去擺放」
- 操作：按住家具拖（面板卡片往上拖到營地），吸附格子，白框放得下、紅框放不下；也能點家具再點綠格；場上家具往下拖到面板＝收起來（`DecorationManager.PutAway`）；家具效果要用 `DecorationManager.CountOnCamp`（收起來的不算）
- 佈置時收起狀態欄、選單、照片貼紙、底部按鈕：`Assets/Data/DecorModeSettings.asset`
- 主要 Prefab：`Assets/Art/UI/Mainroom_UI/DecorationObject.prefab`
- 主要腳本：`Scripts/Decoration/DecorationManager.cs`（`PlaceOnGrid`／`MoveOnGrid`、編輯鎖）、`Scripts/Decoration/DecorationObject.cs`、`Scripts/Decoration/DecorationDatabase.cs`、`Scripts/Decoration/DecorationLayout.cs`（家具在格子上的位置、大小、前後；腳下影子 2026-12-06 使用者決定先拿掉）、`Scripts/UI/Home/RoomEditorController.cs`（佈置畫面、拖曳與點選流程）、`Scripts/UI/TopBar/DecorModeSettings.cs`
- 格子規則：`Scripts/Decoration/Grid/CampGridRules.cs`（獨立組件 `BlockPet.CampGrid`：`GridMath` 座標、底座、放得下、前後、圖片位置；測試 `Tests/EditMode/CampGridRulesTests.cs`）
- 格子表：`Scripts/Decoration/Grid/CampGrid.cs`，檔案 `Assets/Resources/Camp/CampGrid_forest.asset`；格子釘在底圖上（2026-12-07）：存的 worldOrigin／tileWorldWidth 是參考螢幕 iPhone 9:19.5 上對的，執行時照這支手機的螢幕比例跟著底圖縮放移動（`ToWorld`／`TileWorld`），明信片在那邊畫面用 `ToBackground`；在 Unity 選到它，在 Scene 畫面用滑鼠點格子標「存在／不能放／擴建」（`Assets/Editor/Decorate/CampGridEditor.cs`，選單 BlockPet/Decorate/Create Forest Camp Grid）
- 家具底座：`DecorationItem` 的 `footprintW`／`footprintD`／`hangPoint`（`Assets/Data/Market/furn_*.asset`）
- 骨頭 `furn_bone`（2026-11-15 使用者新增，100 金幣、1×1）；照片帳篷 `furn_tent`：2026-12-06 商店卡片和營地都換成新美術 `Assets/Art/Furniture/furniture_bone_00.png`、`furniture_tent_00.png`（商店卡片的圖照 `MarketCatalog` 的 sprite 名字，在 Feed.unity `MarketScreenController.sprites` 清單裡找）
- 熊熊 `furn_bear`（2026-12-06 使用者新增，250 金幣、2×2、只有狗的房間；美術 `Assets/Art/Furniture/furniture_bear_00.png`；資料 `Assets/Data/Market/furn_bear.asset`、登記在 `Decoration Database.asset`）
- 家具在營地的大小：圖寬＝底座寬 × `DecorationItem.imageScale`（圖片大小倍率，預設 1，2026-12-06 新增），底邊對齊，高度照圖的比例（`DecorationLayout.PlaceSprite`、`GridMath.ImagePlacement`）。2026-12-06 照使用者給的比例圖：帳篷 ×1.64、熊熊 ×0.48、骨頭 ×1.06（以狗的寬度為 1：帳篷 1.47、熊熊 0.43、骨頭 0.47）。帳篷、熊熊的圖用 Tight 網格，底下的透明留白不算，才不會浮起來
- 素材：`Assets/Resources/UI/DecorateSkin.asset`（`Assets/Editor/Decorate/DecorateSkinBuilder.cs` 從 `Assets/Art/UI/Decorate/Sprites/` 自動填）
- 資料：`Rooms/{room}/decorations/{id}` 多了 `gi`、`gj`（底座最上面那格）；沒有格子座標的舊家具不顯示，佈置時列在「還沒擺出來的家具」
- 前後：家具用 `AIController.SortOrderForY`（越下面越前面）；寵物另外加 `AIController.AboveFurniture`（3000），永遠畫在家具上面（2026-12-06 使用者決定）
- 環境（換營地背景，2026-11-15 使用者決定，設計文件沒有）：佈置面板上方「家具／環境」兩個分類；環境＝免費的背景（狗和貓：大草地；魚：水族館）＋商店買過的背景，點一下換整個營地（`DecorationManager.SetScene`），新格子放不下的家具自動收起來（暫定）。每個背景是一張格子表（`CampGrid` 的 `displayName`／`background`／`unlockItemId`）：大草地 `CampGrid_meadow`（免費、狗和貓的預設，草地上全部能放）。2026-12-10 使用者決定：舊森林圖 `forest1.jpeg` 是別人的圖，刪掉；森林背景（`CampGrid_forest`）拿掉，大草地改成免費預設、商店不賣 `env_meadow`（買過的照樣留著）；存著 forest 的營地照預設顯示大草地（森林的格子都在大草地裡，家具不會被收）；場景、旅行、拍立得、圖鑑、登入等畫面原本用 forest1 當底圖的都換成大草地 `Art/Background/bg_forest.jpg`。資料 `Rooms/{room}/campScene`；背景圖由 `Scripts/Decoration/CampBackground.cs`（掛在 MainRoomBackground_world）換；規則 `CampSceneRules`（測試 `CampSceneRulesTests.cs`）。拍立得寵物頁、商店試擺預覽、圖鑑的小營地圖跟著換（`CampBackground.CurrentTexture`／`CampTextureFollower`）；旅行地圖不換（使用者決定）
- 背景與家具照寵物分（2026-11-15）：`CampGrid.petKind`、`MarketEntry.petKind`（空白算狗）。狗（和貓）＝大草地、原本的家具；魚＝水族館 `CampGrid_aquarium`（免費、沒存過背景時魚的預設；格子只在沙地上，15 格）、15 件海底家具（`MarketCatalog` 的 `Sea(...)`，50／100／150 金幣，管珊瑚和海草石頭 2×1）。沒存過背景或存的背景不是給目前寵物的，就用品種的預設背景（`DecorationManager`，寵物狀態變了會重選）。蛋還沒開時商店家具分頁狗和魚的都列出、都能買（`PetBreeds.ShopFurnitureKind`，2026-11-26），不是目前種類的不能「去擺放」（`MarketScreenController.PlaceableNow`）。佈置的環境、家具面板與商店家具／環境分頁只列出給目前寵物的
- 水族館背景小魚群：`Scripts/Decoration/AquariumFishSchool.cs`（掛在 MainRoomBackground_world；6 色 × 2 張影格 `Art/Background/AquariumFish/`，只在水族館出現、點不到）。水族館的匯入設定、格子表、小魚群、`SwimBounds` 由選單「BlockPet/Build Aquarium」（`Editor/Pets/AquariumBuilder.cs`）建立；素材原檔 `docs/aquarium/`
- 舊的自由擺放（`DecorationPickerController`、`DecorationPicker.uxml/.uss`）2026-11-08 已刪除
- `Assets/Prefabs/Livingroom.prefab` 沒有被引用，待確認

### 設定
- Scene：Feed.unity（SettingsPage）
- 主要 Prefab：無（執行時建立）
- 主要腳本：`Scripts/UI/Settings/SettingsScreenController.cs`
- 動態島開關（2026-12-11，設計 5.30 ①）：「通知」下面「動態島」區塊，開關「在動態島顯示寵物」，預設關、存在手機（PlayerPrefs `BlockPet.Island.Enabled`），切換呼叫 `PetIslandSync.SetEnabled`
- 舊版：`Scripts/UI/Settings/SettingsUIController.cs`（`Art/UI/Settings_UI/SettingsScreen.uxml`）

### 圖鑑（設計文件 5.23）
- Scene：無（執行時自動建立，sortingOrder 38）
- 主要 Prefab：無；素材 `Assets/Resources/UI/DexSkin.asset`（由 `Assets/Editor/Dex/DexSkinBuilder.cs` 從 `Assets/Art/UI/Dex/Sprites/` 自動填）
- 頂部（2026-12-11，照設計稿 Dex，和商店同一套）：距安全區域頂端 12、高 48，‹ 返回（`PolaroidSkin.iconBack`）、「圖鑑」、「家人營地・一起收集 N / M」、右邊蛋籃；米色底 #F3EBDD、沒有頂部底條，清單從 68 開始（設計文件 5.23 ② 還是舊的 0～74）
- 主要腳本：`Scripts/UI/Dex/DexScreen.cs`（主頁、詳細、還沒收到、圖鑑新增）、`Scripts/Economy/DexRules.cs`（系列與三種型目錄、格子名字 `FormName`／`FullName`（2026-12-10 起牧羊犬也用型的名字：一般型、極致型、彩虹型，不寫茶色／隕石牧羊犬，保留驚喜）、圖鑑規則、型的判斷 `TypeFor`）
- 系列（2026-12-10 使用者決定）：牧羊犬（`bowbow`）、小丑魚（`fish`，三格用型的名字，格子和剪影用魚的圖 `DexSeries.breed`）、貓咪（`cat`，同日加回：蛋名小貓蛋、底色 #F6E2F4、鋸齒線暫用 #D58BC6）；兔子、萬聖節先拿掉。孵出來／進化照品種記（`DexRules.SeriesForBreed`）；以前記在牧羊犬系列的魚，讀的時候照那隻寵物的品種歸到小丑魚（`DexRules.ShownSeries`，`FirebaseManager.ParseDex` 帶 `DexBreedMap`，資料不搬；沒記 pet 的舊紀錄留在牧羊犬）；魚進化時從牧羊犬系列那筆移到小丑魚系列（`RecordDex` 找所有系列）、`Scripts/FirebaseManager.cs`（`LoadRoomDex`、`RecordDex`：`Rooms/{room}/dex`）；入口 `Scripts/UI/TopBar/MenuToggle.cs` 的圖鑑按鈕
- 測試用：Editor 選單 BlockPet/Debug/圖鑑（`Assets/Editor/Dex/DexDebugMenu.cs`）
- 待接：進化系統（進化那一刻呼叫 `RecordDex`＋`DexScreen.ShowNew`）、收滿送蛋（抽蛋系統）、其他成員補看「圖鑑新增」；各外型寵物圖待美術（暫用 shiba.png 上色）

### 寄明信片（設計文件 5.21，2026-11-08 取代旅行）
- **2026-12-11 使用者決定：旅行先不要作用**（`UI/Travel/TravelFeature.Enabled = false`）：右上選單的「旅行」圖示留著但點了不進去；首頁的旅行畫面 `TravelHomeOverlay` 不建立，所以護照圖示、收到明信片彈窗、寵物回家結算、「帶走了你的明信片」橫幅、出門木牌、客人都不出現。程式和資料都保留，改回 true 就恢復。
- Scene：無（執行時自動建立，sortingOrder 38）；入口 `MenuToggle` 的「旅行」按鈕（選單的字維持「旅行」）
- 素材：`Assets/Resources/UI/TravelSkin.asset`（地圖，`Assets/Editor/Travel/TravelSkinBuilder.cs`）＋`Assets/Resources/UI/PostcardSkin.asset`（抽好友、選照片、護照，`Assets/Editor/Postcard/PostcardSkinBuilder.cs` 從 `Assets/Art/UI/Postcard/Sprites/` 自動填）
- 地圖：`Scripts/Travel/TravelMapGen.cs`（照設計稿 TravelGrow 移植；獨立組件 `BlockPet.Travel`）、`Scripts/UI/Travel/TravelScreen.cs`（地圖＋頂部「明信片地圖」、底部護照與狀態卡、好友營地面板）、`Scripts/UI/Travel/MapCurveGraphic.cs`；地圖種子＝營地代碼（`FirebaseManager.EnsureCampCode`，不再顯示）
- 規則：`Scripts/Travel/PostcardRules.cs`（抽好友次數與價格、台灣時間換日、好友上限與解鎖、配對、等確認期限、回家結算、郵戳顏色與圖案、在那邊能不能看）、`Scripts/Travel/TripRules.cs`（路程時間）、`Scripts/Travel/CampFriendRules.cs`（地圖格子）；數字在 `Assets/Resources/Postcard/postcard_settings.json`
- 抽好友：`Scripts/UI/Travel/TravelScreen.Draw.cs`（抽好友按鈕、配對卡、等對方確認、有營地想加你們、解鎖、封鎖・檢舉）；資料 `CampProfiles/{營地}`、`Rooms/{room}/matchIn`、`matchOut`、`postcardMeta`、`blocked`、`blockedBy`、`Reports`（`Scripts/FirebaseManager.Postcard.cs`）
- 寄明信片：`Scripts/UI/Travel/TravelScreen.Postcard.cs`（選照片、人臉、裝飾過的拍立得、寄出、護照、放大看）；拍立得寄出模式 `Scripts/UI/Polaroid/PolaroidScreen.Send.cs`；資料 `Rooms/{收件}/postcards/{id}`＋`postcardImg/{id}`（JPG base64）、`Rooms/{寄件}/sent/{id}`；寵物出門沿用 `SendPetOnTrip`（`Rooms/{room}/trip`、`guests`）
- 人臉偵測：`Scripts/Postcard/FaceDetector.cs`＋`Assets/Plugins/iOS/BlockPetFaceDetect.mm`（Vision）＋`Assets/Plugins/Android/BlockPetFaceDetect.java`（ML Kit，依賴 `Assets/Editor/Postcard/PostcardDependencies.xml`）；國家 `Scripts/Postcard/DeviceRegion.cs`
- 地圖名牌（2026-12-08 使用者決定）：自己的只寫「家」；好友營地＝國旗小圖＋寵物名字（`TravelScreen.NameLabel` 的 flag、`Resources/Flags/{國家代碼}.png`，來源見同資料夾 README；不放營地名字，營地卡還沒讀到先空著；測試好友（DEBUG_）用假的寵物名字和國家）
- 首頁：`Scripts/UI/Travel/TravelHomeOverlay.cs`（出門木牌、客人、收到明信片的彈出、寵物回家結算的彈出；按「收進護照」／「好」把已到的明信片全部記成看過、直接關掉，不再跳去護照（2026-12-08））
- 首頁護照圖示（2026-12-08 使用者決定，設計文件還沒有）：`Scripts/UI/Travel/TravelHomeOverlay.Passport.cs`（第一次收進明信片後出現在右下、聊天鈕上方；可以拖曳、位置記在手機 `BlockPet.Home.PassportPos`；點了打開護照（按返回直接回首頁、不回地圖：`TravelScreen._passportFromHome`）；按「收進護照」時明信片縮小飛進圖示、右上數字 +1；數字＝收進護照但還沒打開護照看過的張數，打開護照（首頁圖示或地圖左下）就歸零，記在 `BlockPet.Passport.Viewed.{營地}.{uid}`；佈置時藏起來）；規則 `Scripts/Data/PassportBadgeRules.cs`（測試 `Tests/EditMode/PassportBadgeRulesTests.cs`）
- 營地明信片被帶走的小橫幅（2026-12-08）：`Scripts/UI/Travel/TravelHomeOverlay.Taken.cs`（狀態欄下方淡入「○○ 營地的寵物帶走了你的明信片」（不遮狀態欄），約 4 秒收起，多個合成「○○ 等 N 個營地…」；每個成員各看一次、3 天內的才通知；點了小卡片列出國家、營地名、寵物名字、多久以前）；資料 `FirebaseManager.CampTakenList`（`campPostcardTaken` 的 from、at）
- 回家結算（2026-12-07，取代風景明信片）：`FirebaseManager.SettleTripHome`（`sent.replied` 交易佔住＝home，一趟一次）→ 每趟 +5 金幣（`PostcardSettings.tripCoins`）；對方有營地明信片 → 紀念合照 `PostcardArt.RenderMemorial`（對方明信片＋我們寵物貼圖右下約 1/3＋對方郵戳＋日期，postcards kind `memorial`，進護照）並記 `Rooms/{對方}/campPostcardTaken/{趟}`；沒有 → kind `home`（只彈「○○ 從○○回來了！」＋金幣＋「好」，不進護照，`PassportPostcards()` 濾掉）。舊的風景明信片（kind `scenery`）護照照樣顯示
- 營地公開資料（⑥-4）：`Scripts/FirebaseManager.CampPublic.cs`（`TickCampPublic` 每 3 秒比簽名、有變才寫）：`CampProfiles/{營地}` v2 多存 `petIndex`、`look`、`scene`、`stampArt`、`stampColor`；`CampFriendView/{營地}/layout`（底圖、寵物、家具 gi／gj）、`postcardImg`、`postcard`（只有好友讀得到，安全規則看 `Users/{uid}/activeRoom`）；`FriendProfile`／`RefreshFriendProfiles`／`LoadFriendLayout`／`LoadCampPostcardJpg`
- 好友真的寵物和底圖：`Scripts/UI/Travel/TravelScreen.CampArt.cs`（`ArtFor`：v2 用真的、舊營地沿用 `PostcardArt.FriendPetTint／FriendSceneTint` 上色）；用在地圖小圈圈、抽好友卡片、好友營地面板、在那邊畫面、護照頭像
- 在那邊（⑥-3）：`Scripts/UI/Travel/TravelScreen.There.cs`（對方目前空間的底圖，晚上換夜晚版＋`CampMoon.CreateUI` 月亮；家具用底圖座標 `CampGrid.ToBackground` 放在底圖上，和對方營地看到的位置一樣；只在 Phase＝There 打得開）
- 旅行設定（⑥-5、⑥-1）：`Scripts/UI/Travel/TravelScreen.Settings.cs`（「抽好友」左邊郵票圓鈕 → 面板：營地明信片縮圖＋鉛筆（拍立得寄出模式按「設成營地明信片」）、換一張（選照片面板 `PickMode.CampPostcard`）、被帶走 N 次；郵戳預覽、狗頭／魚頭、6 色）。營地明信片那張照片的拍立得有存檔（哪裡改的都算）就自動換新版：`FirebaseManager.NoteCampPostcardEdited` → 改完 2 秒由存檔的人重畫（`TickCampPostcardRerender`）；資料 `Rooms/{room}/travelSettings`、`campPostcard`、`campPostcardTaken`
- 寄出後問營地明信片（2026-12-08）：`TravelScreen.Postcard.MaybeAskCampPostcard`——營地還沒設營地明信片就問「你的營地明信片要用哪張？」：用剛寄的這張／選別張／之後再說（這個人在這個營地不再問，記在手機）；點空白處只關掉，下次寄還會問
- 郵戳：`PostcardArt.CampStamp`（圓框、外圈營地名、中間 `PostcardSkin.stampDog／stampFish` 線條上色、下面日期）；寄出的明信片記寄出當下的 `stampArt`／`stampColor`，彈出和護照用它蓋；舊資料沒有就用原本的紅色圓郵戳
- 推播還沒做（App 內通知）；測試用選單 BlockPet/Debug/寄明信片（含「假裝寵物帶回對方的營地明信片」；子選單「營地明信片」：假裝被好友帶走（只在這台）、重看被帶走的小橫幅、清掉營地明信片、重新問要用哪張）；地圖截圖 BlockPet/Travel/Snapshot Map

### 蛋籃（5.24；送寵物出發 2026-12-07 取消，設計 5.18 ②）
- 送寵物出發已拿掉（`DepartureScreen`、`DepartureFlow`、`GraduationRules`、`FirebaseManager.Departure` 刪除；空間資訊冒險卡、轉盤「準備出發」標籤、出發聊天訊息也拿掉）。舊的 `Rooms/{room}/departure`、`departures` 資料留著、不再讀寫。
- 資料：`Scripts/FirebaseManager.EggBasket.cs`：`eggBasket/{id}`（egg、by、byName、at；以前在商店買的數量也算，顯示「之前買的」）、`AddEggsToBasket`、`EggName`、`SendSystemMessage`（聊天室系統訊息 `ChatMessage.KindSystem`）；`petState` 欄位 `eggFrom`（"departure"＝任何人能餵、孵出固定品種 `eggBreed`）、`bornAt`、`genStartAt`、`generation`
- 商店的蛋（小狗蛋 `egg_forest`、星空蛋；2026-12-06 拿掉三花蛋、城市蛋不賣了但舊的照樣孵牧羊犬）買了放進蛋籃，不說會孵出什麼；蛋→品種對照 `EggRules.BreedForEgg`／`IsBasketEgg`（測試在 `PetBreedsTests`）。空間資訊「蛋籃」列顯示顆數。
- 商店的蛋（2026-12-11）：狗蛋 egg_forest、魚蛋 egg_star、貓蛋 egg_cat（`MarketCatalog`；品種 `EggRules.BreedForEgg`；貓蛋圖 `Resources/Shop/egg_cat.png`，`MarketScreenController.SpriteByName` 找不到場景清單的圖時從 `Resources/Shop/` 讀；原稿 `docs/home9/svg/egg_cat.svg`）
- 孵蛋籃的蛋（2026-12-07）：商店買完蛋問「要現在孵嗎？」（「現在孵」／「先放進蛋籃」，`MarketScreenController.AfterEggBought`）；圖鑑右上「蛋籃」鈕（紅色數字＝顆數）打開蛋籃，每顆「孵這顆」（`DexScreen.OpenBasket`）。兩邊都走 `Scripts/UI/Home/BasketHatch.cs` → `FirebaseManager.HatchBasketEgg`：蛋放到第 1 塊地當主角（任何成員餵第一張照片、連點 20 下敲開），原本的主角一塊地時去休息、有空地就搬過去、都滿了問「讓 ○○ 去休息／去商店蓋一塊地」；魚最多 10 隻

### 多隻寵物、多塊地（設計 5.18 ⓪、5.23、5.24，2026-12-07；計畫 `docs/superpowers/plans/2026-12-07-multi-pet-lands.md`）
- 資料：`Scripts/FirebaseManager.Pets.cs`：`Rooms/{room}/pets/{petId}`、`lands/{landId}`（order、scene、pet）、`schema=2`；舊營地第一次打開時在手機上搬（`EnsureRosterSchema`：p1、l1；以前買過大草地背景不多給地，2026-12-07 使用者改）。主角（第 1 塊地）照舊用 `petState`、`evolution`、`outfit`、`meta/petName`，`petState.petId` 記是哪一隻；換主角 `CallPetOut` 把舊主角存回 pets（愛心凍結）、新主角搬進來；讀寵物用 `PetView`（主角換成即時資料）
- 規則（純函式）：`Scripts/Economy/PetRosterRules.cs`（最多 5 塊地、魚 10 隻、照片歸屬、空地、叫出來換位置、孵蛋時主角去哪、滑動方向、系統訊息），測試 `PetRosterRulesTests.cs`
- 首頁切地：`Scripts/UI/Home/LandSwitcher.cs`（兩側白色箭頭、左右滑或點箭頭，整個營地畫面滑過去；陪伴寵物 `CompanionPet` 照家具愛好遊蕩、點了沒反應；主角在別塊地時藏起來）；每塊地的家具 `DecorationManager`（`decorations/{id}/land`，沒寫算 l1；`SetViewLand`、`GridItemsOn`）；每塊地都能在佈置的「環境」換背景（第 1 塊地存 `campScene`，其他存 `lands/{id}/scene`，新蓋的地先是大草地）
- 只有主角要餵：照片寫 `pet`（`SaveManager.CurrentPetId`、`PhotoMeta.pet`、`CloudPhotoRecord.pet`），進化條只算這隻的照片（`PetCollectionManager.MyPhotos`；超過 100 張照比例 `EvolutionRules.BarFill`）
- 進化不強制：點寵物照常發牌；進化條滿了右端金色「✦ 進化」（`EvoBarView`），確認視窗 `Scripts/UI/Common/PetDialog.cs`（通用的問題視窗＋提示）
- 圖鑑：孵出來記一般型（`RecordDexHatch`，不給金幣），進化時移到新格子（`RecordDex` 帶 petId）；在營地上的寵物格子黃框＋「出來玩中」，詳細有「叫牠出來」／「出來玩中・在營地的第 N 塊地」／「換到第 1 塊地」，沒空地問「○○ 也想出來玩！」（`DexScreen.CallOutFlow`）；沒進化的日期寫「還沒進化」
- 測試用選單 BlockPet/Debug/蛋（`Assets/Editor/Pets/EggDebugMenu.cs`）：蛋籃 +1 小狗蛋／星空蛋（不扣金幣）、孵蛋籃第一顆蛋、現在的蛋直接敲開、多蓋一塊地、拿掉最後一塊地（上面的寵物去休息、家具收起來）、印出寵物和地、整理：每種樣子只留一隻（先看／刪除；`FirebaseManager.DebugCleanup`：隕石牧羊犬不留（主角例外）；主角一定留、其他先留站在地上的再留最早的，蛋不動；連帶刪掉那些寵物的圖鑑紀錄，金幣不收回）
- 商店「多一塊地」`land_plus`（2026-12-07 使用者決定和大草地背景分開賣：500 金幣、可以重複買、最多 5 塊；`FirebaseManager.AddLand` 交易，沒蓋成退金幣），新的地背景是大草地（沒買過背景也能用，換掉就換不回來）；大草地 `env_meadow` 恢復成只是背景
- 收掉地（2026-12-07 使用者決定）：佈置時在第 1 塊地以外的地上方有「收掉這塊地」，確認後收掉（不退金幣、上面的寵物去休息、家具收回倉庫；`FirebaseManager.RemoveLand`、`PetRosterRules.CanRemoveLand`）

### 進化與家具愛好（設計文件 5.17、5.18 ⑤，2026-11-14）
- 規則：`Scripts/Economy/EvolutionRules.cs`（調色盤、三種型、主色副色、80% 預告句）、`Scripts/Economy/FurnitureLikeRules.cs`（喜歡哪些家具、什麼時候走過去）；測試 `EvolutionRulesTests.cs`、`FurnitureLikeRulesTests.cs`
- 規則表：`Assets/Resources/Pets/furniture_likes.json`（品種 → 主色／rainbow／juvenile → 家具、互動方式、比重；走過去的機率、停留、冷卻）
- 資料：`Rooms/{room}/evolution`（`Scripts/FirebaseManager.Evolution.cs`，交易寫入：誰先點誰決定）
- 畫面：`Scripts/UI/Home/EvolutionFlow.cs`（點寵物／進化條進化、敲光繭 20 下才揭曉（2026-12-06，共用 `Scripts/UI/Home/TapReveal.cs`，節奏規則 `Scripts/Economy/TapRevealRules.cs`、測試 `TapRevealRulesTests.cs`）、補播也要敲、80% 剪影；執行時自動建立）、`Scripts/UI/Home/EvolvedLook.cs`（記目前顯示的進化結果、光繭和剪影的顏色；2026-12-06 起不上色）；營地寵物照型換圖在 `Scripts/UI/Home/CampEggView.cs`（`ApplyBreed`）、`Scripts/Hand/HandController.Pet.cs`（「可以進化了！」、預告句、家具旁的泡泡）、`Scripts/UI/TopBar/EvoBarView.cs`（進化後「成長紀錄」）
- 走去喜歡的家具：`Scripts/Decoration/PetFurnitureVisits.cs`（掛在寵物上，用 `AIController.TryDirectedIdle`）；商店紅愛心在 `MarketScreenController`
- 測試用：Editor 選單 BlockPet/Debug/進化（`Assets/Editor/Pets/EvolutionDebugMenu.cs`：模擬 80%、滿 100 張三種型、清掉進化結果）

### 頁面切換
- Scene：Feed.unity
- 主要 Prefab：無
- 主要腳本：`Scripts/UI/Navigation/PageManager.cs`、`Scripts/UI/Navigation/HomeShopButton.cs`

### 存檔
- Scene：Feed.unity
- 主要 Prefab：無
- 主要腳本：`Scripts/Save/SaveManager.cs`（每個空間一份 save_{room}.json、全域 save_global.json）、`Scripts/Save/SaveData.cs`、`Scripts/Save/PhotoMeta.cs`

### 天氣
- Scene：無（執行時自動建立）
- 主要 Prefab：無
- 主要腳本：`Scripts/Weather/WeatherService.cs`、`Scripts/Weather/WeatherEffects.cs`；保留雨、雪、水窪、雲影等局部效果，不再使用全畫面天氣色調、霧白或閃光遮罩；Editor 選單 `Editor/Weather/WeatherDebugMenu.cs`

### iOS 桌面小工具
- Scene：無（執行時自動建立，只在 iOS 實機）
- 主要 Prefab：無
- 主要腳本：`Scripts/Widget/WidgetSync.cs`；小工具本體 `ios-widget/BlockPetWidget/`；加進 Xcode：`Assets/Editor/iOSWidgetPostBuild.cs`
- 選營地（2026-12-08）：iOS 17 以上長按小工具「編輯小工具」選要顯示哪個營地（`SelectRoomIntent`／`RoomEntity`，kind 沿用 BlockPetWidget）；iOS 15、16 是另一個基本版（kind BlockPetWidgetBasic），顯示最後進的營地。
- 2026-12-11 改版（設計 5.22「12-11」）：長方形寵物 134×112、拍立得只有照片；正方形滿版照片、寵物 56×52 在左下、不放字；iOS 17 點長方形的寵物＝`PetTapIntent` 記 App Group `petTap.{營地}` → 時間軸放跳起來那筆、3 秒後換回（`PetHop`），不開 App；其他地方 `widgetURL` → `picpals://camera?room=`
- 資料：App Group `widget/rooms.json`（`WidgetIndex`：所有營地＋最後進的）、`widget/art/`（真的寵物圖 `pet_{ArtIndex}.png`、蛋、背景 `bg_{scene}.jpg`，換版本才重寫）、`widget/photos/{room}.jpg`；營地清單每 30 分鐘和換營地時更新，寵物型、背景、照片要進過那個營地才有。

### 動態島（即時動態，設計文件 5.30，2026-12-11）
- Scene：無（執行時自動建立，只在 iOS 16.1 以上實機有作用）
- Unity：`Scripts/Widget/PetIslandSync.cs`（開關開著時，打開 App、回到前景、餵食後、換營地時更新：最後進的營地的寵物名字、台詞、寵物圖檔名；每次打開 App 輪換台詞）→ `Assets/Plugins/iOS/BlockPetIsland.mm`（發 NSNotification）；台詞規則 `Scripts/HomeRules/IslandLines.cs`（測試 `IslandLinesTests.cs`）
- iOS：App 這邊 `ios-widget/MainApp/PetIslandApp.swift`（`BlockPetIslandBridge` 開始／更新／結束，一次只有一個）＋ `PetIslandLoader.m`（啟動時裝橋接）；兩邊共用 `ios-widget/BlockPetWidget/PetIslandShared.swift`（`PetIslandAttributes`、iOS 17 摸寵物 `PetIslandTapIntent`）；樣子 `ios-widget/BlockPetWidget/PetIsland.swift`（compact、minimal、展開、鎖定畫面）。`iOSWidgetPostBuild` 把檔案加進兩個 target、弱連結 ActivityKit／AppIntents、Info.plist 加 `NSSupportsLiveActivities`
- 開關在設定頁（見「設定」）

### 點了打開 App 去哪裡（網址，設計文件 5.30 ⑥，2026-12-11）
- 網址 `picpals://camera?room=`、`picpals://photo?room=&id=`、`picpals://invite?code=`；scheme 由 `iOSWidgetPostBuild` 加進 Info.plist（加在後面，不動 Google 登入的）
- 規則 `Scripts/HomeRules/DeepLinkRules.cs`（解析、分流，測試 `DeepLinkRulesTests.cs`）；執行 `Scripts/Widget/DeepLinkRouter.cs`（冷啟動 `Application.absoluteURL`、開著時 `deepLinkActivated`；等登入和開 App 分流做完；相機權限查 `BlockPetCameraLenses.mm` 的 `_BlockPet_CameraAuthStatus`）；邀請碼交給 `RoomRingController.PendingInviteCode` → 轉盤打開輸入邀請碼面板查（`LookupInvite`）
- 通知文案 `Scripts/HomeRules/NotifyCopy.cs`（測試 `NotifyCopyTests.cs`）；推播還沒做，只有文案和網址

### 震動、分享等原生功能
- Scene：無
- 主要 Prefab：無
- 主要腳本：`Scripts/Haptics.cs`、`Scripts/ShareText.cs`；原生程式在 `Assets/Plugins/iOS/`

### iOS 啟動（UIScene）
- Scene：無（只在 iOS 實機）
- 主要 Prefab：無
- 主要腳本：`Assets/Plugins/iOS/BlockPetSceneDelegate.mm`（場景事件轉給 UnityAppController）；`Assets/Editor/iOSScenePostBuild.cs`（Info.plist 加場景設定、Unity 改成場景作用中才初始化）。2026-12-07 起 Xcode 27 編譯的 App 沒有 UIScene 會啟動失敗

### 測試
- Scene：無
- 主要腳本：`Assets/Tests/EditMode/`（`BlockPet.Tests.EditMode.asmdef`，引用 `BlockPet.Economy`、`BlockPet.Travel`、`BlockPet.Home`、`BlockPet.Polaroid`、`BlockPet.Outfit`、`BlockPet.CampGrid`、`BlockPet.Data`）：`PhotoSyncTests.cs`（照片下載、跑錯營地）、`ChatFeedTests.cs`（聊天讀取）、`AnalyticsEventsTests.cs`（Analytics 事件）、`RoomCleanupTests.cs`（營地列表善後、跑錯營地照片、寵物走路範圍）、`PetBreedsTests.cs`（品種、開蛋）、`TapRevealRulesTests.cs`（敲開揭曉的次數與節奏）、`EvolutionRulesTests.cs`、`FurnitureLikeRulesTests.cs`、`CampGridRulesTests.cs`、`CampSceneRulesTests.cs`、`SampleTest.cs`、`EconomyRulesTests.cs`（經濟規格第 2 節驗收條件）、`WantScheduleTests.cs`（現在想吃時段）、`DexRulesTests.cs`（圖鑑規則）、`TravelMapGenTests.cs`（旅行地圖生成，期望值用設計稿原程式算）、`CampFriendRulesTests.cs`（地圖格子）、`PostcardRulesTests.cs`（寄明信片）、`TripRulesTests.cs`（旅行時間與階段）、`StickerRulesTests.cs`（首頁照片貼紙）、`PolaroidRulesTests.cs`（拍立得規則與濾鏡）、`OutfitRulesTests.cs`（穿搭部位、限定月份、商店狀態）、`PetRosterRulesTests.cs`（多寵物、多塊地）；執行 `scripts/run-tests.sh`

## 規劃中、專案裡找不到程式的功能

| 功能 | 狀態 |
|---|---|
| 抽蛋（5.24 機率池、保底） | 沒做；商店的蛋是指定品種，買了放蛋籃、可以孵（2026-12-07） |
| 每人免費 3 個空間，之後每間 1,000 金幣（5.24 ⑧） | 已做；每間都附隨機蛋，僅計本人建立的空間（2026-12-08） |
| 營地數量上限與付費解鎖（5.18 ①、5.24 ⑧） | 沒做 |
| 特殊反應（5.2：派對、殭屍、過胖、拉肚子、每日活動） | 沒做 |
| 推播 | 沒做（有 `Editor/com.unity.mobile.notifications` 設定資料夾；設定頁通知開關只存在手機）；目前只有 App 內通知 |
