# 新空間開蛋＋水族館 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 新房間先出現蛋，開房間的人餵第一張照片時開蛋，開出一般牧羊犬／茶色牧羊犬／小丑魚；狗住森林、魚住水族館（背景小魚群、海底家具、魚用游的）。

**Architecture:** 品種用 `petState.petIndex`（0/1/2），還是蛋用 `petState.egg == "egg"`（沒有欄位＝已孵化，舊房間自然成立）。開蛋用 petState transaction，只寫品種和 egg；**不寫 campScene**——沒存過背景時由品種推預設背景（狗 forest、魚 aquarium），所以不需要跨節點的原子寫入。品種的名字、種類、預設背景放在一個純規則類別 `PetBreeds`；品種圖放在一個 Resources 資產 `PetBreedArt`，所有畫面都從這裡拿圖。

**Tech Stack:** Unity 2022.3、uGUI（runtime 建 UI）、Firebase RTDB、NUnit EditMode（`scripts/run-tests.sh`）。

**Spec:** `docs/superpowers/specs/2026-11-15-new-room-egg-hatch-design.md`

## Global Constraints

- `docs/design/` 只能讀。和設計文件 5.24 ⑦ 的差異以 spec 為準（使用者 2026-11-15 確認）。
- 品種：`0` 一般牧羊犬 `character_dog_00`、`1` 茶色牧羊犬 `character_dog_01`、`2` 小丑魚 `character_fish_00`，各 1/3。
- 蛋還沒開時的營地底色 #FFF8EC；不能佈置；其他家人點蛋說「等{開房間的人名字}來打開我」。
- 開蛋畫面：暗背景徑向 #6B4A2E → #2A1E14；蛋 130 × 150 搖 1.4 秒 → 裂開 →「孵出來了！」→ 寵物 180 × 170 上下輕跳 → 品種名 Huninn 34 →「好」。其他家人不播。
- 背景與家具照寵物分：dog＝forest、meadow、現有家具；fish＝aquarium、15 件海底家具。沒標種類的一律算 dog。
- 海底家具名字／格子／價格照 spec 表（50／100／150）。
- 每次改 C# 後跑 `scripts/run-tests.sh`（Unity 要先關），全過才算完成。
- 新增功能同步更新 `docs/feature_map.md`。改 `ProjectSettings/`、刪檔前先問使用者。
- 單元測試只測純規則；畫面和玩法由使用者手動測（memory: Testing Scope）。
- 不 commit／push，除非使用者說要（下面的 Commit 步驟改成「停下來回報，等使用者說」）。

## Review Focus

1. **兩台手機同時開蛋／重開 App**：只能開出一種。`EggRules.Hatch` 測「已孵化就沿用現有品種」；transaction 用它決定（Task 2）。
2. **舊房間**：petState 沒有 `egg` 欄位＝已孵化的一般牧羊犬，背景照原本存的。`EggRules.IsEgg(null)` 是 false（Task 1）。
3. **魚房間存的背景是 forest／meadow**（例如資料殘留）：`CampSceneRules.Resolve` 要回到魚的預設 aquarium，不是 forest（Task 6）。
4. **不是開房間的人用首頁相機或分割畫面快門餵**（不經過點蛋）：`FeedGate.Check` 要擋（Task 3）。
5. **petIndex 超出範圍**（舊資料 5、-1）：`PetBreeds.Normalize` 回 0，圖和名字不會壞（Task 1）。

---

### Task 1: 品種與蛋的純規則

**Files:**
- Create: `Assets/Scripts/Economy/PetBreeds.cs`（namespace `BlockPet.Feed`，在 BlockPet.Economy asmdef 裡）
- Create: `Assets/Scripts/Economy/EggRules.cs`
- Test: `Assets/Tests/EditMode/PetBreedsTests.cs`

**Interfaces:**
- Produces:
  - `PetBreeds.Count = 3`
  - `PetBreeds.Normalize(int i) -> int`（超出 0..2 回 0）
  - `PetBreeds.Name(int i) -> string`、`PetBreeds.Kind(int i) -> string`（`PetBreeds.Dog = "dog"`、`PetBreeds.Fish = "fish"`）、`PetBreeds.DefaultScene(int i) -> string`（"forest"／"aquarium"）
  - `PetBreeds.Roll(System.Random rng) -> int`（`(int)(rng.NextDouble() * Count)`，夾到 0..2）
  - `PetBreeds.KindMatches(string itemKind, string petKind) -> bool`（null／空字串當 dog）
  - `EggRules.EggValue = "egg"`、`EggRules.IsEgg(string egg) -> bool`
  - `EggRules.Hatch(string currentEgg, int currentIndex, int rolled) -> (bool write, int breed)`（還是蛋 → (true, rolled)；已孵化 → (false, currentIndex)）
  - `EggRules.CanFeed(bool isEgg, bool isOwner) -> bool`
  - `EggRules.WaitLine(string ownerName) -> string`（"等" + 名字 + "來打開我"；名字空白用「開房間的人」）

- [ ] **Step 1: 寫測試** `PetBreedsTests`（用 FurnitureLikeRulesTests 裡的 FixedRandom 寫法）：
  - `Name(0)=="一般牧羊犬"`、`Name(1)=="茶色牧羊犬"`、`Name(2)=="小丑魚"`
  - `Kind(0)==Kind(1)=="dog"`、`Kind(2)=="fish"`；`DefaultScene(0)=="forest"`、`DefaultScene(2)=="aquarium"`
  - `Normalize(5)==0`、`Normalize(-1)==0`、`Name(7)=="一般牧羊犬"`
  - `Roll(Fixed(0.0))==0`、`Roll(Fixed(0.34))==1`、`Roll(Fixed(0.67))==2`、`Roll(Fixed(0.9999))==2`
  - `KindMatches(null,"dog")`、`KindMatches("","dog")` 為 true；`KindMatches(null,"fish")`、`KindMatches("fish","dog")` 為 false；`KindMatches("fish","fish")` true
  - `IsEgg("egg")` true；`IsEgg(null)`、`IsEgg("")` false
  - `Hatch("egg",0,2)==(true,2)`；`Hatch(null,1,2)==(false,1)`
  - `CanFeed(true,true)`、`CanFeed(false,false)` true；`CanFeed(true,false)` false
  - `WaitLine("小美")=="等小美來打開我"`、`WaitLine("")=="等開房間的人來打開我"`
- [ ] **Step 2: 跑 `scripts/run-tests.sh`**，預期編譯失敗（類別不存在）。
- [ ] **Step 3: 實作** 兩個檔案。
- [ ] **Step 4: 跑 `scripts/run-tests.sh`**，預期全過。
- [ ] **Step 5: 停下來回報**（不 commit）。

### Task 2: Firebase：蛋的狀態、開蛋、房主

**Files:**
- Modify: `Assets/Scripts/FirebaseManager.cs`
  - `RoomPetState`（約 1753 行）加 `public string egg;`
  - `RoomSummary`（約 730 行）加 `public string egg;`，房間清單讀取（約 1132 行）一起填
  - `CreateRoom`（約 804 行）initPet 加 `egg = EggRules.EggValue`
  - `CreateDefaultPetState` 不動（舊房間沒有 petState 時 → 已孵化的狗）
  - `HandlePetStateChanged`（約 2738 行）：套用後觸發新事件

**Interfaces:**
- Consumes: Task 1 `EggRules`、`PetBreeds`
- Produces（都在主執行緒）:
  - `bool FirebaseManager.IsEgg`（`_petState` 還沒載入時 false）
  - `int FirebaseManager.CurrentBreed`（`PetBreeds.Normalize(_petState.petIndex)`）
  - `string FirebaseManager.RoomOwnerId`（`_roomMeta?.ownerUserId`）
  - `bool FirebaseManager.IsRoomOwner`（RoomOwnerId == 目前 uid）
  - `event Action FirebaseManager.OnPetStateApplied`（每次 petState 套用後）
  - `void FirebaseManager.HatchEgg(int rolled, Action<bool ok, int breed> done)`：在 `_petRef` 上跑 transaction，用 `EggRules.Hatch(dict["egg"], dict["petIndex"], rolled)`。write＝true 時設 `petIndex=rolled`、移除 `egg`；false 時 Abort，回呼帶現有品種。
  - `void FirebaseManager.GetMemberName(string uid, Action<string> done)`：如果已經有現成的成員名字查詢就用現成的，不要新寫

- [ ] **Step 1: 實作上面的欄位、屬性、事件、方法。** 寫法照現有的 `MigratePetHearts` transaction 和 `_mainThreadQueue`。
- [ ] **Step 2: 跑 `scripts/run-tests.sh`**，預期全過（這個 task 沒有新測試，Hatch 的判斷在 Task 1 測過）。
- [ ] **Step 3: 停下來回報。**

### Task 3: 蛋的狀態（營地、點蛋、擋餵食、佈置）

**Files:**
- Create: `Assets/Scripts/UI/Home/CampEggView.cs`（namespace `BlockPet.UI.Home`）
  - 掛在營地寵物 GameObject（Feed.unity 的 Zapup，SpriteRenderer fileID 269151622 那個）上。
  - `IsEgg` 時：隱藏寵物圖，在同位置顯示蛋（`Assets/Art/UI/Market/Sprites/egg_forest.png`），以底部為軸左右搖 ±6°、週期 2.4 秒；`AIController.Instance.SetStill(true)`。
  - 孵化後：恢復寵物圖，`SetStill(false)`。
  - 聽 `OnPetStateApplied`。
- Modify: `Assets/Scripts/Decoration/CampBackground.cs`：`FirebaseManager.IsEgg` 時背景改成素色 #FFF8EC（1×1 白色 sprite 上色，然後 `FitWidth.Fit()`）。
- Modify: `Assets/Scripts/Feed/FeedGate.cs`：在 `Check()` 最前面加：還是蛋、又不是房主 → 顯示 `EggRules.WaitLine(房主名字)` 的提示，回傳 false。
- Modify: `Assets/Scripts/Hand/HandController.Pet.cs`
  - `enum Say` 加 `Egg`。
  - `OnPetTapped`：還是蛋、又不是房主 → `SayFor(Say.Egg, ReactionHold)`，內容是 WaitLine。
  - 還是蛋時不顯示「好餓…」，進化預告也不顯示。
- Modify: `Assets/Scripts/UI/Home/RoomEditorController.cs`：進佈置模式的入口，`IsEgg` 時出 toast「蛋打開之後才能佈置」，然後不進去。
- Modify: `Assets/Scenes/Feed.unity`：在 Zapup 上加 CampEggView（用 batch 的 `-executeMethod` 或 YAML，做法跟之前加 CampBackground 一樣）。

**Interfaces:**
- Consumes: Task 2 `IsEgg`、`IsRoomOwner`、`RoomOwnerId`、`GetMemberName`、`OnPetStateApplied`；Task 1 `EggRules.WaitLine`、`EggRules.CanFeed`

- [ ] **Step 1: 實作。**
- [ ] **Step 2: 跑 `scripts/run-tests.sh`**，預期全過。
- [ ] **Step 3: 停下來回報**，請使用者手動測：
  - 新房間看到蛋＋素色底。
  - 用另一個帳號點蛋，看到提示。
  - 用另一個帳號按相機，被擋下。
  - 還是蛋時不能佈置。

### Task 4: 開蛋流程＋開蛋畫面

**Files:**
- Create: `Assets/Scripts/UI/Home/EggHatchFlow.cs`
  - 靜態類別，`RuntimeInitializeOnLoadMethod` 訂閱 `FeedSettlement.OnSettled`。
  - 觸發條件：`IsEgg && IsRoomOwner`，而且結果不是 dead。
  - 觸發後：`PetBreeds.Roll(new System.Random())` → `HatchEgg` → 成功後 `HatchScreen.Show(breed)`。
  - 失敗：toast「開蛋失敗，再餵一張試試」。
- Create: `Assets/Scripts/UI/Home/HatchScreen.cs`
  - 全螢幕 overlay，runtime 建 uGUI。
  - 數值照 Global Constraints 的開蛋畫面。
  - 裂開：蛋圖縮放＋淡出，加兩片白色碎片往兩側飛（0.4 秒）。目前沒有素材，用簡單動畫代替。
  - 字型：Huninn 用現有 Dex／Evolution 畫面用的那一套。
  - 按「好」關掉畫面。
- Modify: `Assets/Scripts/Hand/HandController.Pet.cs`：開蛋那一次的餵食反應泡泡不要蓋在開蛋畫面上。HatchScreen 開著時，把泡泡延後到畫面關掉才顯示。

**Interfaces:**
- Consumes: Task 1 `PetBreeds.Roll`、`PetBreeds.Name`；Task 2 `HatchEgg`；Task 5 `PetBreedArt.Sprite(int)`（Task 5 還沒做好時，先用 Resources 直接載入圖）
- Produces: `HatchScreen.IsOpen`（static bool）

- [ ] **Step 1: 實作。**
- [ ] **Step 2: 跑 `scripts/run-tests.sh`**，預期全過。
- [ ] **Step 3: 停下來回報**，請使用者手動測：
  - 房主餵第一張照片會播開蛋畫面。
  - 按「好」之後寵物出現。
  - 另一台手機不播開蛋畫面，直接看到寵物。

### Task 5: 品種圖用在所有畫面

**Files:**
- Create: `Assets/Scripts/UI/PetBreedArt.cs`
  - ScriptableObject，`Sprite[] sprites`（依品種順序）。
  - `static PetBreedArt.Sprite(int breed)`：從 `Resources.Load<PetBreedArt>("Pets/PetBreedArt")` 讀，用 `PetBreeds.Normalize`。
  - `static PetBreedArt.Current()`：`Sprite(FirebaseManager.CurrentBreed)`。
- Create: `Assets/Resources/Pets/PetBreedArt.asset`：放 dog00、dog01、fish00 三張圖。
- Modify: `character_dog_01.png.meta`、`character_fish_00.png.meta`：匯入設定照 dog00（textureType 8、spriteMode 1、PPU 220、alphaIsTransparency 1）。
- Create: `Assets/Scripts/UI/Home/PetBreedSprite.cs`：掛在 Zapup 上，品種變了就換 SpriteRenderer 的圖。
- Modify（換成 `PetBreedArt.Sprite(petIndex)` 或 `PetBreedArt.Current()`，各畫面原本的 sprite 或清單留著，當拿不到品種圖時的 fallback）：
  - `HomeTopBar.GetPetSprite`、`HomeTopBar` 約 63 行
  - `RoomRingController.PetSprite`
    - 還是蛋的房間（`RoomSummary.egg`）改顯示蛋圖，年紀膠囊寫「還沒孵化」
  - `RoomUIController` 約 236 行
  - `MarketScreenController` 的寵物圖
  - `SettingsScreenController`、`RoomInfoScreenController`、`ChatScreenController`、`PetSettingPageController` 裡用到 `petSprites[...]` 的地方
  - `PolaroidScreen.Panel.cs:160`、`PolaroidCard.cs:158`（`_skin.pet` 換成 Current）
  - `DexScreen.cs:489`（`petPlaceholder` 換成 Current）
  - `TravelHomeOverlay.cs:247`、`TravelScreen.Draw.cs:196`（自己的寵物）
    - 別人營地的明信片（`PostcardArt`、`TravelScreen.Postcard`）不改
- Modify: `PetCollectionManager.GetPetDisplayName(int)`：改回傳 `PetBreeds.Name(petIndex)`。
- Modify: `Assets/Scenes/Feed.unity`：在 Zapup 上加 PetBreedSprite。

**Interfaces:**
- Consumes: Task 1、Task 2
- Produces: `PetBreedArt.Sprite(int) -> Sprite`、`PetBreedArt.Current() -> Sprite`

- [ ] **Step 1: 實作。**
- [ ] **Step 2: 跑 `scripts/run-tests.sh`**，預期全過。
- [ ] **Step 3: 停下來回報**，請使用者手動測：在 Firebase 手動把 petIndex 改成 1、2，看每個畫面的寵物圖有沒有跟著換。

### Task 6: 背景和家具照寵物分

**Files:**
- Modify: `Assets/Scripts/Decoration/Grid/CampGrid.cs`：加 `public string petKind = "dog";`
- Modify: `Assets/Scripts/Decoration/Grid/CampGridRules.cs`（`CampSceneRules`）
  - `Available(IEnumerable<(string id, string unlock, string kind)> scenes, ICollection<string> owned, string petKind)`：kind 用 `PetBreeds` 同一套規則（null 當 dog）。CampGrid asmdef 不能引用 Economy，所以在 CampSceneRules 裡寫一個私有的同樣判斷。
  - `Resolve(string stored, IList<string> available, string fallback)`：舊的兩個參數版本刪掉。
- Modify: `Assets/Tests/EditMode/CampSceneRulesTests.cs`
  - 舊測試改成新簽名。
  - 加測試：
    - fish 只拿到 aquarium。
    - dog 拿不到 aquarium。
    - `Resolve("forest", ["aquarium"], "aquarium") == "aquarium"`（Review Focus 3）。
- Modify: `DecorationManager`
  - `ApplyScene` 和 `Grid` 的 fallback 改成 `PetBreeds.DefaultScene(CurrentBreed)`。
  - 沒存過 campScene 時，用品種的預設背景。
  - 聽 `OnPetStateApplied`，重新套用背景。
- Modify: `RoomEditorController.AvailableScenes`：傳 petKind 進去。
- Modify: 家具面板列出擁有的家具時，用 `PetBreeds.KindMatches(MarketCatalog.Get(id)?.petKind, kind)` 篩選。
- Modify: `MarketCatalog`
  - `MarketEntry` 加 `public string petKind;`
  - 加 `InTab(MarketTab tab, string petKind)`
  - `env_meadow` 不用填 petKind（空的就是 dog）
- Modify: `MarketScreenController`：三處 `InTab(_tab)`／`InTab(tab)` 改成帶目前寵物的種類，`MarketCatalog.cs:608` 的 index 計算也一起改。
- Modify: `Assets/Resources/Camp/CampGrid_forest.asset`、`CampGrid_meadow.asset`：`petKind: dog`。

**Interfaces:**
- Consumes: Task 1 `PetBreeds`；Task 2 `CurrentBreed`、`OnPetStateApplied`
- Produces: `CampGrid.petKind`、`MarketEntry.petKind`、`MarketCatalog.InTab(tab, petKind)`

- [ ] **Step 1: 改測試**（新簽名＋新案例）。
- [ ] **Step 2: 跑 `scripts/run-tests.sh`**，預期編譯失敗。
- [ ] **Step 3: 實作。**
- [ ] **Step 4: 跑 `scripts/run-tests.sh`**，預期全過。
- [ ] **Step 5: 停下來回報。**

### Task 7: 水族館背景、格子、背景小魚群

**Files:**
- 複製素材：先把 `docs/aquarium/blockpet_aquarium_pack.zip` 解壓到 scratchpad。
  - `background/bg_aquarium.png` → `Assets/Art/Background/bg_aquarium.png`，匯入設定照 bg_forest（sprite、PPU 250、mipmaps 關）
  - `fish/*.png` → `Assets/Art/Background/AquariumFish/`
- Create: `Assets/Resources/Camp/CampGrid_aquarium.asset`
  - sceneId `aquarium`、displayName「水族館」、petKind `fish`、unlockItemId 空白
  - worldOrigin 和 tileWorldWidth 跟 forest 一樣
  - cells 只放沙地
    - 沙地在原圖大約是 y 1340～1600 那條帶子，左高右低
    - 換算成格子的方法跟做 meadow 時一樣
    - 放到 Unity 裡用佈置模式看，格子不能超出沙地
- Create: `Assets/Scripts/Decoration/AquariumFishSchool.cs`
  - 掛在 MainRoomBackground_world（CampBackground 同一個物件）。
  - 只有 `SceneId == "aquarium"` 時才生小魚。
  - 4 群，每群 4～7 條；顏色從 6 色隨機混；每條魚在 `_1`、`_2` 之間交替，約每秒 6 格。
  - 魚群橫著游過畫面，出界就從另一側、換個高度再進來；高度限制在水面到海草頂之間。
  - sortingOrder 在背景上面一點、家具和寵物下面；沒有 collider。
  - 群數、速度、大小照 `aquarium_fish_preview.mp4` 調。
- Modify: `Assets/Scenes/Feed.unity`：加 AquariumFishSchool，sprites 陣列接好。

- [ ] **Step 1: 複製素材、建 grid asset、實作 AquariumFishSchool、接場景。**
- [ ] **Step 2: 跑 `scripts/run-tests.sh`**，預期全過。
- [ ] **Step 3: 停下來回報**，請使用者手動測：在 Firebase 把 petIndex 改成 2、刪掉 egg，看水族館背景、小魚群和格子。

### Task 8: 海底家具上架

**Files:**
- 複製素材：`furniture/*.png` → `Assets/Art/UI/Market/Sprites/furn_{檔名}.png`（例如 `furn_anemone.png`）。
- Modify: `Assets/Scripts/UI/Market/MarketCatalog.cs`
  - 加 15 個 `F(...)`，名字、說明、價格照 spec 表，加 `petKind = "fish"`。
  - tone 用 0xD8ECF4（淡水藍）。這是我的 call，回報時告訴使用者。
- 跑 `MarketScreenBuilder.BuildBatch`（batch `-executeMethod BlockPet.EditorTools.TopBar.MarketScreenBuilder.BuildBatch`）：會建立 DecorationItem，並加進 Decoration Database。
- Modify: `Assets/Data/Market/furn_coral_tube_orange.asset`、`furn_rock_seaweed.asset`：`footprintW: 2`、`footprintD: 1`。
- worldScale 先用預設 2，放進營地看大小再調。

- [ ] **Step 1: 複製圖、加清單、跑 builder、改格子數。**
- [ ] **Step 2: 跑 `scripts/run-tests.sh`**，預期全過。
- [ ] **Step 3: 停下來回報**，請使用者手動測：
  - 魚的房間商店看得到 15 件，狗的房間看不到。
  - 買了能擺在沙地上。

### Task 9: 小丑魚游動

**Files:**
- Modify: `Assets/Scripts/AIController.cs`
  - 加 `[SerializeField] Collider2D swimBounds;`、`public void SetSwimming(bool on)`。
  - 游的時候：目標點從 swimBounds 抽；移動用平滑插值，不要小步跳；不呼叫 PetHop。
  - 身體上下浮動：正弦，週期約 2 秒，幅度約 0.08 世界單位。
  - 整隻輕微左右擺：±4°，週期約 0.8 秒。
  - 面向移動方向翻轉。
- 影子：如果寵物有影子物件，游的時候影子往下多偏一點，跟浮動同步縮放和淡化；沒有影子物件就跳過，回報時說明。
- Modify: `Assets/Scenes/Feed.unity`：建 `SwimBounds` PolygonCollider2D（isTrigger），範圍是水面以下、沙地以上，接到 AIController。
- 品種是魚時 `SetSwimming(true)`：在 PetBreedSprite（Task 5）換圖時一起呼叫。
- 家具愛好：沿用 GoTo（游到家具旁邊停一下），不另外改。

**Interfaces:**
- Consumes: Task 5 `PetBreedSprite`；Task 1 `PetBreeds.Kind`
- Produces: `AIController.SetSwimming(bool)`

- [ ] **Step 1: 實作。**
- [ ] **Step 2: 跑 `scripts/run-tests.sh`**，預期全過。
- [ ] **Step 3: 停下來回報**，請使用者手動測小丑魚游動的樣子。

### Task 10: 文件同步

- [ ] 更新 `docs/feature_map.md`
  - 開蛋、品種表（PetBreeds／PetBreedArt）
  - CampEggView、HatchScreen、EggHatchFlow
  - petKind 篩選、水族館、AquariumFishSchool、海底家具、游動
- [ ] 更新 `Assets/CLAUDE.md`
  - 現有程式盤點加上述檔案
  - 記下「和設計 5.24 ⑦ 的差異以 spec 為準」
- [ ] 跑 `scripts/run-tests.sh`，全過；回報使用者，等他說要不要 commit。
