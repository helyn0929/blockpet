# 敲開揭曉 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 進化和開蛋改成玩家連點 20 下敲開光繭（蛋）才揭曉，取代現在自動播放的動畫。

**Architecture:** 敲幾下會有什麼效果（進度、裂痕數、晃動強度、第 15 下之後自己發抖）放在純規則 `TapRevealRules`，有單元測試。畫面元件 `TapReveal` 由進化和開蛋兩個畫面共用：負責顯示殼、畫裂痕、處理點擊和震動，敲開時呼叫 callback。`EvolutionFlow` 和 `HatchScreen` 把原本「時間到就揭曉」的前半段，換成等 `TapReveal` 敲開；揭曉之後的部分（字、按鈕「好」、圖鑑畫面 B）照舊。

**Tech Stack:** Unity 2022.3.62f3、uGUI（執行時建立，設計座標 390×772）、TextMeshPro、NUnit EditMode 測試（`scripts/run-tests.sh`）。

**Spec:** `docs/superpowers/specs/2026-12-06-tap-to-reveal-design.md`

## Global Constraints

- 次數：敲 **20 下**才破開；**第 15 下**起殼自己發抖、發亮（spec）。
- 進化的裂痕透**主色**光，彩虹型五色輪流閃；**蛋的裂痕不透顏色**（品種要孵出來才揭曉）。
- 每一下：殼晃一下、手機輕震（`Haptics.Light()`，Editor 不震）、多一道裂痕；越接近 20 下，晃動和震動越大（第 15 下起改用 `Haptics.Medium()`，第 20 下用 `Haptics.Medium()`）。
- 結果在開始敲之前就寫好（`ClaimEvolution`／`HatchEgg` 交易不改）；20 下只是演出。
- 沒有時間限制、沒有跳過按鈕；殼敲開前不能關掉畫面。
- 中途關掉 App：下次再出現敲殼畫面，從 0 下開始。
- 其他家人補看進化也要自己敲（每人一次，`BlockPet.Evo.Seen.{room}` 照舊）；補看不跳圖鑑畫面 B。
- 開蛋只給孵出來的那個人看，和現在一樣。
- 進化判定、80% 預告、圖鑑畫面 B 都不改。
- 素材還沒有：殼用程式畫的圓形光暈（進化）或現在的蛋圖（開蛋），裂痕用細長的 Image 線條。
- UI 文字繁體中文：提示「敲開牠！」（進化）、「敲開蛋！」（開蛋）。
- 修改 C# 後執行 `scripts/run-tests.sh`（先關 Unity），全過才算完成。
- 只有使用者說要 commit 時才 commit。

## Review Focus

- **點太快或多指同時點**：已經 20 下就不再加，不會跳過揭曉，也不會誤按到還沒出現的「好」。`TapRevealRules.Tap` 封頂；「好」在揭曉後 0.5 秒才能按（照舊）。測試 `Tap_StopsAtTwenty`。
- **點到殼外面**：整個畫面任何地方點都算一下，小孩點不準也敲得開（我的判斷）。在 Task 2 手動測試。
- **敲到一半換營地**：進化照現在的 `Finish(false)`，不記看過，回來要重敲。開蛋畫面關掉，待開的蛋留著，回到那個營地再出現。手動測試在 Task 3、4。
- **敲到一半關 App**：進化沒記看過，下次補看要從 0 敲。開蛋用 PlayerPrefs 記「待開」，下次回首頁再出現。手動測試在 Task 3、4。
- **彩虹型的光**：五色輪流，不是只有一色。用 `EvolvedLook.TintFor(rec, time)`，它本來就會輪替，Task 3 手動測試。

---

### Task 1: 敲殼規則 `TapRevealRules`

**Files:**
- Create: `Assets/Scripts/Economy/TapRevealRules.cs`（`BlockPet.Economy` 組件，namespace `BlockPet.Feed`）
- Test: `Assets/Tests/EditMode/TapRevealRulesTests.cs`

**Interfaces:**
- Produces（`public static class TapRevealRules`）：
  - `const int Taps = 20`
  - `const int TrembleFrom = 15`
  - `int Tap(int taps)`：下一下之後的次數，最多 `Taps`
  - `bool IsOpen(int taps)`：`taps >= Taps`
  - `float Progress(int taps)`：`taps / 20`，夾在 0～1
  - `int CrackCount(int taps)`：畫幾道裂痕，`min(taps, Taps - 1)`（第 20 下是破開，不是多一道裂痕）
  - `float Intensity(int taps)`：晃動和光的強度 0～1，`clamp01(taps / 19f)`
  - `bool Trembling(int taps)`：`taps >= TrembleFrom && taps < Taps`

- [ ] **Step 1: 寫測試**

```csharp
[Test] public void Tap_StopsAtTwenty() { Assert.AreEqual(1, TapRevealRules.Tap(0)); Assert.AreEqual(20, TapRevealRules.Tap(19)); Assert.AreEqual(20, TapRevealRules.Tap(20)); }
[Test] public void IsOpen_OnlyAtTwenty() { Assert.IsFalse(TapRevealRules.IsOpen(19)); Assert.IsTrue(TapRevealRules.IsOpen(20)); }
[Test] public void Progress_Clamped() { Assert.AreEqual(0f, TapRevealRules.Progress(-3)); Assert.AreEqual(0.5f, TapRevealRules.Progress(10), 1e-5f); Assert.AreEqual(1f, TapRevealRules.Progress(25)); }
[Test] public void CrackCount_OnePerTapUntilBreak() { Assert.AreEqual(0, TapRevealRules.CrackCount(0)); Assert.AreEqual(7, TapRevealRules.CrackCount(7)); Assert.AreEqual(19, TapRevealRules.CrackCount(20)); }
[Test] public void Intensity_GrowsToOne() { Assert.AreEqual(0f, TapRevealRules.Intensity(0)); Assert.Less(TapRevealRules.Intensity(5), TapRevealRules.Intensity(14)); Assert.AreEqual(1f, TapRevealRules.Intensity(19), 1e-5f); }
[Test] public void Trembling_FromFifteenUntilOpen() { Assert.IsFalse(TapRevealRules.Trembling(14)); Assert.IsTrue(TapRevealRules.Trembling(15)); Assert.IsTrue(TapRevealRules.Trembling(19)); Assert.IsFalse(TapRevealRules.Trembling(20)); }
```

- [ ] **Step 2: 執行 `scripts/run-tests.sh`**，預期編譯失敗（`TapRevealRules` 不存在）。
- [ ] **Step 3: 在 `TapRevealRules.cs` 實作上面的介面**。檔頭註解寫：設計 `docs/superpowers/specs/2026-12-06-tap-to-reveal-design.md`、2026-12-06 使用者決定 20 下。
- [ ] **Step 4: 執行 `scripts/run-tests.sh`**，預期全部通過（203＋6）。

### Task 2: 共用的敲殼元件 `TapReveal`

**Files:**
- Create: `Assets/Scripts/UI/Home/TapReveal.cs`（namespace `BlockPet.UI.Home`）

**Interfaces:**
- Consumes：`TapRevealRules`（Task 1）、`Haptics.Light()`／`Haptics.Medium()`、`UIShapes`（`BlockPet.Hand`）
- Produces（`public class TapReveal : MonoBehaviour`）：
  - `static TapReveal Create(RectTransform parent, Vector2 center, Vector2 size, string hint, TMP_FontAsset font)`：建在呼叫端的設計座標層（`_design`）裡，中心點擺放；`hint` 顯示在殼下方約 120 的位置（大小 15、白色 85%）；`hint` 下方 22 是 20 個進度小點（直徑 6、間距 4，敲過的變不透明白）
  - `Image Shell`：殼的圖。進化由呼叫端放寵物剪影加光暈；開蛋放蛋圖
  - `void Begin(System.Func<Color> crackLight, System.Action onOpened)`：歸零、顯示；`crackLight` 每格取一次裂痕光的顏色（進化給主色或彩虹輪替；開蛋給 `null`，就是白色）；敲到 20 下呼叫 `onOpened` 一次
  - `void Hide()`
  - `int TapCount { get; }`
- 做法：
  - 用一張全螢幕透明的 `Image`（`raycastTarget = true`）加 `Button` 收點擊，整個畫面點哪裡都算一下。
  - 每一下：`count = TapRevealRules.Tap(count)`；殼的旋轉晃一下，振幅 `lerp(4, 14, Intensity)` 度，約 0.25 秒衰減；縮放跳 `1 + 0.06 * Intensity`。
  - 震動：還沒到 `TrembleFrom` 用 `Haptics.Light()`，之後用 `Haptics.Medium()`。
  - 裂痕：預先建 19 條細長 `Image`（寬 3、長 18～46），角度和位置用固定種子（`new System.Random(20261206)`）在殼裡面散開；顯示前 `CrackCount` 條；顏色是 `crackLight()`，alpha 是 `0.5 + 0.5 * Intensity`。
  - `Trembling` 時殼每格自己小抖（±2 度，約 18Hz），亮度跟著脈動。
  - 第 20 下：殼和裂痕隱藏，呼叫 `onOpened`。碎片和白光交給呼叫端，延用各畫面原本的揭曉動畫。

- [ ] **Step 1: 實作 `TapReveal.cs`**（照上面的介面和做法）。
- [ ] **Step 2: 執行 `scripts/run-tests.sh`**，預期全過（確認可以編譯）。

（畫面元件沒有單元測試；手動測試併在 Task 3、4。）

### Task 3: 進化改成敲光繭

**Files:**
- Modify: `Assets/Scripts/UI/Home/EvolutionFlow.cs`（`Play`、`Animate`、`BuildAnim`、`Finish`）

**Interfaces:**
- Consumes：`TapReveal.Create`／`Begin`／`Hide`（Task 2）、`EvolvedLook.TintFor(rec, Time.unscaledTime)`

- [ ] **Step 1: 在 `BuildAnim` 建 `TapReveal`**：
  - 中心 `(0, -280)`、大小 `240×210`、提示「敲開牠！」。
  - 殼的圖：用現在 `_glow` 的白色剪影（`WhiteMaterial()`），外面再加一層 `UIShapes.AddRounded` 圓形光暈（半徑 105、白色 35%）。
- [ ] **Step 2: 改 `Play(rec)`**：
  - 新增狀態 `bool _cracked`（開始時 false）和 `float _openedAt`。
  - 寵物圖 `_pet`、標題字、`_okRt` 先隱藏。
  - 呼叫 `_reveal.Begin(() => EvolvedLook.TintFor(_rec, Time.unscaledTime), OnCracked)`。
  - `OnCracked`：`_cracked = true; _openedAt = _t;`
- [ ] **Step 3: 改 `Animate()`**：
  - 遮罩照舊淡入。
  - 還沒 `_cracked`：只更新遮罩，不推進揭曉。
  - `_cracked` 之後：用 `_t - _openedAt` 當原本時間軸的 1.3 秒起點。白光一閃，寵物換成新樣子；字在 0.2～0.7 秒淡入；1.2 秒後出現「好」。
  - 拿掉原本 0.3～1.3 秒的發光彈跳（被敲殼取代）。
- [ ] **Step 4: `Finish` 呼叫 `_reveal.Hide()`**。看過的記錄照舊只在按「好」時寫，所以敲到一半換營地或關 App，回來會重敲。
- [ ] **Step 5: 執行 `scripts/run-tests.sh`**，預期全過。
- [ ] **Step 6: 手動測試（Unity，請使用者按 Play）**：
  - BlockPet/Debug/進化 → 滿 100 張（極致型）→ 點寵物：出現光繭和「敲開牠！」。
  - 敲 19 下沒破，裂痕透主色；第 15 下起自己發抖；第 20 下白光，寵物現身，接著出現字和「好」。
  - 點殼外面也算一下。
  - 用 Debug 選彩虹型：裂痕光五色輪替。
  - 清掉這支手機的看過記錄，回首頁：補看也要敲 20 下，而且沒有圖鑑畫面 B。
  - 敲到 10 下時切到別的營地再回來：從 0 下開始。

### Task 4: 開蛋改成敲蛋，中途關掉下次還會出現

**Files:**
- Modify: `Assets/Scripts/UI/Home/HatchScreen.cs`（`Show`、`Play`、`Animate`、`Build`、`Close`）
- Modify: `Assets/Scripts/UI/Home/EggHatchFlow.cs`（首頁檢查待開的蛋）

**Interfaces:**
- Consumes：`TapReveal`（Task 2）
- Produces：`HatchScreen.Show(int breed)` 簽名不變。新增 PlayerPrefs `BlockPet.Hatch.Pending.{room}`，值是品種數字；`Show` 時寫入，按「好」時刪除。

- [ ] **Step 1: 在 `Build` 建 `TapReveal`**：中心 `(0, -300)`、大小 `130×150`、提示「敲開蛋！」，殼用現在的 `_egg` 蛋圖（`PetBreedArt.Egg()`）。原本的 `_egg` 改由 `TapReveal.Shell` 取代。
- [ ] **Step 2: 改 `Play(breed)`**：
  - 寫 PlayerPrefs `BlockPet.Hatch.Pending.{FirebaseManager.Instance.RoomId}` = breed。
  - `_reveal.Begin(null, OnCracked)`；`OnCracked` 記下 `_openedAt = _t`。
- [ ] **Step 3: 改 `Animate()`**：
  - 拿掉原本 0～`ShakeEnd` 的自動搖蛋。
  - 敲開之前，時間軸停在 `ShakeEnd`。
  - 敲開之後，用 `_t - _openedAt + ShakeEnd` 跑原本的碎片、白光、寵物彈出、字、「好」。
- [ ] **Step 4: 按「好」（`Close`）時刪掉 `BlockPet.Hatch.Pending.{room}`**。換營地時：
  - `Update` 看到 `RoomId` 和開蛋時不同，就 `Close` 但不刪待開記錄。
  - `Play` 要記下開蛋時的營地。
- [ ] **Step 5: 在 `EggHatchFlow` 加首頁檢查**：
  - 用 `[RuntimeInitializeOnLoadMethod]` 掛一個小 runner，或在現有 `DepartureFlow.Update` 的首頁條件旁加，選一個就好。
  - 條件：在首頁、`!HatchScreen.IsOpen`、`!EvolutionFlow.Playing`、目前營地已經不是蛋（`!fb.IsEgg`）、PlayerPrefs 有 `BlockPet.Hatch.Pending.{room}`。
  - 符合就 `HatchScreen.Show(該品種)`。
- [ ] **Step 6: 執行 `scripts/run-tests.sh`**，預期全過。
- [ ] **Step 7: 手動測試（Unity）**：
  - 建新空間，餵第一張照片：出現蛋和「敲開蛋！」。
  - 敲的過程中裂痕是白色、沒有顏色；第 20 下破開，寵物出來，接著出現品種名和「好」。
  - 敲到一半停止 Play 再按 Play，回首頁：開蛋畫面又出現，從 0 開始；按「好」後不再出現。
  - 送寵物出發後留下的蛋，餵第一張照片的人一樣要敲。

### Task 5: 文件同步

**Files:**
- Modify: `docs/design/blockpet-design-doc.md`（5.17 ④-2 第 2 點、第 4 點畫面 A、第 5 點；最上面的更新日期；使用者 2026-12-06 同意修改）
- Modify: `docs/superpowers/specs/2026-11-15-new-room-egg-hatch-design.md`（開蛋演出改成敲 20 下、中途關掉下次再出現）
- Modify: `docs/feature_map.md`（第 72、189 行附近：加 `TapReveal`、`TapRevealRules`；第 220 行測試清單加 `TapRevealRulesTests.cs`）
- Modify: `Assets/CLAUDE.md`（「進化流程」和「新空間開蛋」兩條各加一句：2026-12-06 改成連點 20 下敲開，第 15 下起發抖，其他家人補看也要敲）

- [ ] **Step 1: 改上面四份文件**。5.17 ④-2 要寫的內容：
  - 點了先出現光繭。
  - 連點 20 下，裂痕透主色（彩虹型五色）。
  - 第 15 下起發抖。
  - 第 20 下白光，寵物現身，接原本的字和「好」。
  - 沒有時間限制、不能跳過。
  - 中途離開下次從 0 開始。
  - 補看也要敲。
- [ ] **Step 2: 再看一次 spec 每一節，確認文件都寫到了**。
