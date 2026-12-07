# Realtime Database → Firestore 對照表（2026-12-06，第二版）

依據：`docs/design/blockpet-data-split-spec.md` 第 1、2.1、3.2、4.1、5 節。

使用者 2026-12-06 同意：
- 同一天切換，不雙寫。
- 寵物用代數當 ID。
- 舊節點各對應一個子集合。
- 送寵物出發、進化、穿搭、拍立得一起搬。
- 第二版依使用者修正 1～7 改寫；第三版（同日）：舊照片時間當台灣時間、搬遷用 Node 腳本、先做搬遷和規則；userCards 不放 account；新增「好友可以讀的」。

★＝規格沒寫，是建議做法。

**2026-12-06 使用者同意的五個決定**（全部照建議）：
1. 邀請碼＝營地 ID（`inviteCodes/{營地ID}`），`CampCodes` 搬到 `campCodes`。
2. 切換後（`system/migration.cutoverAt` 有值）搬遷程式拒絕執行。
3. 好友看得到寵物愛心數和家具「誰擺的」uid，不另外做「給好友看的營地」。
4. 新的明信片圖片格式 `postcardImg/{id}` ＝ `{ from, jpg }`；Realtime Database 這邊不檢查好友。
5. `roomMembers` 先由本人寫自己那一筆（規則只檢查是本人），升級 Cloud Functions 後改成只有伺服器能寫。

**2026-12-07 補充（寄明信片 5.21 改版新增的節點）**：
6. `CampFriendView/{營地}`（家具擺設 layout、營地明信片圖 postcardImg＋postcard）切換後**全部搬到 Firestore** `rooms/{營地}/friendView/{layout|postcard}`（使用者選的）：postcard 文件＝`{ at, jpg }`（base64，約 100～200 KB，在 1 MB 上限內），好友用 `isFriendReader` 讀，好友檢查照樣有效。Realtime Database 的 `CampFriendView` 切換後改唯讀（只有自己成員能讀）。第二階段資料層要改讀寫路徑。
7. `Rooms/{營地}/campPostcardTaken/{趟}` 搬到 `rooms/{營地}/campPostcardTaken/{趟}`：帶走的營地 A 的成員建立、B 的 `friends/{A}` 要存在、只能建立一次、欄位只有 from、at；只有 B 自己看得到。Realtime Database 那邊跟著其他已搬走的節點變唯讀。
8. `Users/{uid}/activeRoom`（好友讀取規則用）切換後用 Firestore `users/{uid}.activeRoom`（上面對照表已有）。

**2026-12-07 補充（多寵物、多塊地，計畫中、還沒實作；計畫見 `docs/superpowers/plans/2026-12-07-multi-pet-lands.md`）**：
9. 一個營地改成多隻寵物、多塊地：
   - `Rooms/{營地}/pets/{petId}` → `rooms/{營地}/pets/{petId}`。取代下面「一代一份 `gen{N}`」的規劃；`rooms/{營地}.currentPet` 不要了。
   - `Rooms/{營地}/lands/{landId}` → `rooms/{營地}/lands/{landId}`（order、scene、pet、env、createdAt）。只有成員能讀寫。
   - `schema` → `rooms/{營地}.schema`。
10. 舊的 `petState`、`evolution`、`outfit`、`campScene`：
    - 手機打開營地時已經轉成 `pets/p1`、`lands/l1`。
    - 搬遷腳本遇到還沒轉的營地（`schema` 不是 2），用同一套規則轉換。
    - 這四個舊節點本身不搬。
11. 送寵物出發停用：`departure`、`departures` 不搬（資料留在 Realtime Database）。
12. 只有第 1 塊地的主角會寄明信片出門（2026-12-07 決定），好友只看得到第 1 塊地，所以 `friendView/layout`、`guests` 和 Firestore 規則都不用改。
13. 欄位補充：
    - `decorations/{id}.land`：沒有這個欄位＝第 1 塊地。
    - `photos/{id}.pet`：沒有這個欄位＝第 1 隻。
14. Realtime Database 切換後的唯讀清單加上 `pets`、`lands`、`schema`（規則 JSON 不用改，沒列出的節點預設唯讀）。
15. `Users/{uid}/freeEggUsed`（第一個空間的免費蛋用過了）：搬到 users/{uid} 的 `freeEggUsed` 欄位。

原則：
- 欄位名稱沿用舊的。
- 文件 ID 沿用舊的 key（uid、roomId、pushId、代碼）。
- 舊節點搬遷時不改、不刪；切換那天改成唯讀（見「切換」）。

## 玩家、營地、成員、邀請碼

| Realtime Database | Firestore | 誰能讀寫 |
|---|---|---|
| `Users/{uid}`：nickname、account | `users/{uid}`：account、rooms（roomId 陣列）、activeRoom（現在在哪個營地，好友讀取規則用）；暱稱和小頭像只放 userCards，不重複存 | 只有本人能讀寫 |
| （同上，公開部分） | `userCards/{uid}`：**只放 nickname、avatarThumb**（2026-12-06 使用者決定；account 不公開） | 登入者可讀；只有本人能寫 |
| `Users/{uid}/avatarBase64` | 不搬 | |
| `Rooms/{roomId}/meta` | `rooms/{roomId}`：roomId、name、petName、ownerUserId、createdAt、lastActiveAt、campCode、memberCount、currentPet | **只有成員能讀寫** |
| `CampProfiles/{roomId}` | **`campProfiles/{roomId}`（公開）**：name、pet、breed、memberCount、top、country、at | 登入者可讀（可查詢，配對用）；只有該營地成員能寫 |
| `Rooms/{roomId}/members/{uid}` | `rooms/{roomId}/members/{uid}`：uid、role（owner／member）、joinedAt、code（用哪個邀請碼加入） | 見下方「加入營地」 |
| （每個營地） | `inviteCodes/{roomId}`：roomId | 登入者可以 **get 單筆**，**不能 list**；建立：該營地成員、而且代碼還不存在 |
| `CampCodes/{code}` | `campCodes/{code}`：roomId | 同上 |

**和規格不一樣（2026-12-06 使用者同意，見上面決定 1）**：
- 規格 2.1 把 `CampCodes` 當成邀請碼，但程式裡 `CampCodes` 是「營地代碼」：用來當旅行地圖的種子，以前用來加營地好友，現在已經不用。
- 現在「加入營地」是輸入**營地 ID**（例如 QNGV2Z），見 `FirebaseManager.JoinRoom`。
- 所以暫時這樣做：每個營地建一份 `inviteCodes/{營地ID}`，舊的營地 ID 照樣能加入；`CampCodes` 搬到 `campCodes`。

好友營地要看的寵物名（現在讀別人的 `meta/petName`）改讀 `campProfiles/{roomId}.pet`。

**加入營地（修正 3）**：登入者可以建立 `rooms/{roomId}/members/{自己的 uid}`，條件全部成立才行：
- 文件 ID 是自己的 uid，`role` 必須是 member。
- 文件裡的 `code` 對應的 `inviteCodes/{code}`，它的 roomId 等於這個 roomId。
- 不能改別人的成員文件。離開＝刪除自己的那一份。

## 寵物（一代一份文件）

> 2026-12-07 計畫改成多隻寵物、多塊地，見上面補充 9～14；這一節之後會換掉。

| Realtime Database | Firestore |
|---|---|
| `petState` | `rooms/{roomId}/pets/gen{N}`：petIndex、hearts、heartsAt、egg、eggFrom、eggBreed、bornAt、genStartAt、startingPhotoCount |
| `evolution`、`outfit` | 同一份文件的 `evolution`、`outfit` 欄位 |
| 目前是第幾代 | `rooms/{roomId}.currentPet` = `gen{N}`（N＝petState.generation，沒有就是 0） |
| `departure` | `rooms/{roomId}/state/departure` |
| `departures/{id}`、`eggBasket/{id}` | `rooms/{roomId}/departures/{id}`、`rooms/{roomId}/eggBasket/{id}` |

## 錢包、商店、圖鑑

| Realtime Database | Firestore |
|---|---|
| `economy/coins` | `rooms/{roomId}/wallet/main`：coins |
| `economy/ledger/{id}` | `rooms/{roomId}/ledger/{id}` |
| `shop` | `rooms/{roomId}/state/shop`：{itemId: 數量} |
| `dex/{系列}/{外型}/{紀錄}` | `rooms/{roomId}/dex/{系列}__{外型}__{紀錄}`：series、type，加上原本的欄位 |

## 佈置

| Realtime Database | Firestore |
|---|---|
| `decorations/{id}` | `rooms/{roomId}/decorations/{id}` |
| `campScene`、`roomState` | `rooms/{roomId}/state/scene`、`rooms/{roomId}/state/room` |
| `editingBy` | 留在 Realtime Database（斷線自動解鎖） |

## 照片（修正 6）

`rooms/{roomId}/photos/{id}` 的欄位：
- 原本的：fileName、timestamp、takerAvatarFileName、userId、displayName、category、categoryConfidence、categoryVersion、fisheye。
- **補預設**：`hit` = false、`replyCount` = 0。
- 拍立得：`polaroid`（style、stickers）。找不到對應照片的拍立得資料，放到 `rooms/{roomId}/polaroidOrphans/{photoKey}`。

圖片 `PhotoBlobs` 留在 Realtime Database。

**相簿篩選要的複合索引**：相簿可以依「類別」和「誰拍的」篩選，由新到舊、一次 20 張。

| 篩選 | 索引（集合 `photos`） |
|---|---|
| 不篩選 | `timestamp` 由新到舊（單欄位，自動有） |
| 只篩類別 | `category` ↑、`timestamp` ↓ |
| 只篩誰拍的 | `userId` ↑、`timestamp` ↓ |
| 類別＋誰拍的 | `category` ↑、`userId` ↑、`timestamp` ↓ |

寫在 `firestore.indexes.json`。

## 明信片與旅行（修正 2：會被別的營地寫入的）

自己營地才寫的：
- `state/{trip｜tripLast｜postcardMeta}`
- `passport/{id}`、`blocked/{id}`、`sent/{id}`

**會被別的營地寫入的**（照目前程式和現在的 Realtime Database 規則）：

| 子集合（在 B 營地底下） | 誰寫、什麼時候 | 文件 ID | 方案：允許條件（寫的人是 A 營地成員） |
|---|---|---|---|
| `matchIn/{A}` | A 按「加好友」通知 B；配對成功或封鎖時刪 | A 的 roomId | 文件 ID＝A，且寫的人是 A 的成員；B 沒封鎖 A（`blocked/{A}` 不存在） |
| `matchOut/{A}` | 雙方成為好友、或封鎖時，A 幫 B 刪掉 | A | 只能**刪**；文件 ID＝A，寫的人是 A 的成員 |
| `friends/{A}` | 成為好友時 A 幫 B 建立；封鎖時刪 | A | 文件 ID＝A，寫的人是 A 的成員。建立時 B 要有 `matchOut/{A}`（B 先按過加好友），或 B 已經有 `friends/{A}` 可以刪。欄位只能有 slot、since、name、trips；slot 必須是 -1 |
| `blockedBy/{A}` | A 封鎖 B | A | 文件 ID＝A，寫的人是 A 的成員；只能建立、內容只能是時間 |
| `guests/{A}` | A 的寵物到 B 營地作客；回家時刪 | A | 文件 ID＝A，寫的人是 A 的成員；**B 的 `friends/{A}` 要存在**（只有好友能來） |
| `postcards/{id}` | A 寄明信片給 B | 寄件編號 | 只能**建立**：欄位 `from`＝A、寫的人是 A 的成員、B 的 `friends/{A}` 存在。之後只有 B 的成員能改（已讀）或刪 |
| `postcardImg/{id}`（留在 Realtime Database） | A 寄明信片附的圖 | 同上 | 沿用現在的規則（看 `postcards/{id}/from`），另外加好友檢查 |
| `campPostcardTaken/{趟}`（2026-12-07） | A 的寵物帶走 B 的營地明信片 | 那一趟的寄出編號 | 只能**建立**：欄位 `from`＝A（只有 from、at）、寫的人是 A 的成員、B 的 `friends/{A}` 存在；只有 B 的成員能讀 |
| `friendView/{layout\|postcard}`（2026-12-07） | B 自己寫（營地有變動時） | — | B 的成員讀寫；好友營地的成員只能讀（`isFriendReader`） |

共通的檢查：
- 「寫的人是 A 的成員」＝ `exists(/rooms/{A}/members/{uid})`。
- A 只能動文件 ID 是 A 自己的那一份，不能改 B 營地的其他資料。
- B 營地其他所有子集合，只有 B 的成員能讀寫。

和現在的 Realtime Database 規則比，多了「要先是好友」「沒被封鎖」「欄位白名單」三種檢查。目前程式寫入的內容都符合這些條件，不用改流程。

## 好友可以讀的（寵物去朋友營地、好友面板、風景明信片）

設計 5.21 ④-1：點好友營地，面板顯示「對方營地場景＋寵物」；④-6：帶回「對方營地＋寵物的畫面」。所以好友營地的成員可以讀：

| 開放給好友讀 | 用途 |
|---|---|
| `rooms/{B}/state/scene`（背景） | 畫對方營地 |
| `rooms/{B}/decorations/*`（家具和格子位置） | 畫對方營地的家具 |
| `rooms/{B}/pets/*`（品種、進化樣子、穿搭） | 畫對方寵物。好友讀不到 `rooms/{B}`，不知道現在是第幾代，所以用 genStartAt 由新到舊取第一份 |

**不開放**：`rooms/{B}` 本身（裡面有邀請碼）、成員、照片、錢包、帳本、商店、圖鑑、護照、明信片、送寵物出發、蛋籃、聊天。

會一起被看到的小東西：寵物的愛心數、家具和進化紀錄裡「誰擺的／誰按的」uid（只是一串代號，看不到名字）。規則沒辦法只開放部分欄位；如果不想讓好友看到這些，要另外做一份「給好友看的營地」，由手機同步，比較容易不一致，所以建議先不做。

**規則怎麼判斷「你是 B 的好友營地成員」**：
- 讀的人在 `users/{uid}.activeRoom` 寫自己現在在哪個營地（A）。
- 規則檢查兩件事：
  1. `rooms/{B}/friends/{A}` 存在（B 把 A 當好友）。
  2. `rooms/{A}/members/{uid}` 存在（你真的是 A 的成員）。
- activeRoom 亂寫也沒用：第 2 點會直接查成員資格。每次讀多花 3 次規則查詢（算讀取次數），量很小。

注意：`Assets/CLAUDE.md` 和設計 5.21 寫「玩家不能直接參觀別的營地」。這裡只開放「讀」給面板和風景明信片用，不是做參觀模式；「寵物去朋友營地一起玩」的畫面設計還沒有，做之前要再確認。

## 時間（修正 7）

現在的資料有四種時間格式：
- 照片 `timestamp`：手機當地時間字串，例如 `"2026-11-30 00:09:59"`，沒有時區。
- 營地 `createdAt`：ISO 字串，UTC。
- 愛心、帳本、出發：毫秒數字。
- 聊天：秒數。聊天留在 Realtime Database，這次不動。

**Firestore 統一用 Firestore 的 Timestamp 型別**，資料層讀出來一律換成伺服器毫秒。

- **寫入**：
  - 「什麼時候發生」用伺服器時間（`FieldValue.ServerTimestamp`），包括送寵物出發的 `at`、`waitFrom`，蛋籃的 `at`，帳本，出發紀錄。
  - 遊戲計算需要先知道值的（例如 `heartsAt`），用 `ServerNowMs` 換成 Timestamp。
- **判斷**：逾時、掉心一律用 `ServerNowMs`。它是手機時間加上 Realtime Database 提供的伺服器時間差；這個時間差留在 Realtime Database。
- **搬遷時轉換**：
  - ISO 字串、毫秒數字照轉。
  - **照片的當地時間字串當成台灣時間（+08:00）**（2026-12-06 使用者確認）。
  - 時間欄位：at、bornAt、genStartAt、heartsAt、since、departAt、arriveAt、leaveAt、homeAt、visibleAt、first、createdAt、lastActiveAt、timestamp、waitFrom（uid → 時間）。值是 0 的代表「沒有」，搬過去不寫這個欄位，資料層讀到沒有就當 0。

## 搬遷程式（修正 4）

**改成 Node 腳本，不放在 Unity 選單**（2026-12-06 使用者同意）：`tools/migrate/`，用 Firebase Admin SDK。原因：
- 用玩家帳號在 Unity 搬，只搬得到自己加入的營地，共同開發者的營地搬不到。
- 而且 Firestore 規則不讓非成員寫。Admin SDK 可以讀整個 Realtime Database、寫整個 Firestore。
- 一樣先在模擬器上跑、測過才碰正式資料。

需要使用者到 Firebase 主控台下載一把「服務帳戶金鑰」（JSON），**放在專案外面，不進 git**。**搬完要提醒使用者到 Google Cloud 刪掉這把金鑰**（使用者要求）。

保護：
- Firestore `system/migration`：`cutoverAt`（切換時間）、`lastRun`、`lastCounts`。
- **切換前**：可以重跑，同 ID 覆寫，內容和 Realtime Database 一致。
- **切換後**（`cutoverAt` 有值）：**拒絕執行**。
  - 為什麼不做「只補不覆寫」：切換後玩家會在 Firestore 刪東西（離開營地、收起家具、用掉的蛋、略過的加好友）。只補缺的，會把這些從舊資料「補回來」，例如離開的人又變回成員。
- 沒有設定模擬器也沒加 `--prod` 就不執行；`--prod` 一定要有金鑰。
- 每次執行先印出要做什麼、數量，要輸入 `yes` 才寫；`--dry-run` 只印不寫。
- 跑完比對數量：使用者、營地、成員、邀請碼、照片。

## 切換（修正 5）

切換那天的順序：
1. 部署 Firestore 規則與索引（先部署沒關係，搬遷用管理員權限不受規則影響）。
2. 部署新的 Realtime Database 規則：舊節點變唯讀，舊版 App 從這一刻起不能改資料，搬遷時不會漏掉新寫入的東西。
3. 跑搬遷（`--prod --cutover`）：搬完比對數量，確認後寫入 `cutoverAt`。
4. 大家更新 App。
5. 到 Google Cloud 刪掉服務帳戶金鑰。

新的 Realtime Database 規則：

| 節點 | 切換後 |
|---|---|
| `Users`、`CampCodes`、`CampProfiles`、`Rooms/{roomId}` 底下已搬走的節點（meta、members、petState、economy、shop、dex、evolution、outfit、decorations、campScene、roomState、polaroid、SharedPhotos、departure、departures、eggBasket、明信片與旅行各節點） | **唯讀**（`.write: false`），讀的權限照舊 |
| `Rooms/{roomId}/Chat`、`PhotoBlobs`、`postcardImg`、`editingBy`、`photoReplies`、`presence`、`chatRead` | 可以寫。是否成員改用 `roomMembers/{roomId}/{uid}` 判斷，因為舊的 `members` 不再更新 |
| `postcardImg/{id}` | 明信片資料搬到 Firestore 後，Realtime Database 的規則看不到寄件營地，所以新寫入的圖改成 `{ from, jpg }`：寄件營地的成員可以建立（不能覆寫），收件營地的成員可以刪。舊的圖（只有字串）照樣讀得到。好友檢查做不到（好友名單在 Firestore） |
| `roomMembers/{roomId}/{uid}`（新增） | 搬遷程式先從舊的 `members` 寫一份。之後本人可以寫自己那一筆（`MembershipSync`），值只能是 true。★ 手機寫的階段，規則只能檢查「是本人」，沒辦法跨資料庫檢查 Firestore 的成員資格。現在的邀請碼就是營地 ID，知道營地 ID 本來就能加入，所以沒有比現在更鬆；升級 Cloud Functions 後改成只有伺服器能寫 |
| `Reports` | 照舊 |

舊版 App 寫入會失敗，所以切換當天大家一定要更新 App。

## 檔案與測試

- 規則與設定：`firebase/`（`firebase.json`、`firestore.rules`、`firestore.indexes.json`、`database.cutover.rules.json`（切換後）、`database.rules.current.json`（現在正式版，對照用））
- 搬遷程式：`tools/migrate/`（說明在 `tools/migrate/README.md`）
- 測試：`tests/firebase/run.sh`（模擬器；規則、成員鏡像、搬遷、對照轉換）

## 留在 Realtime Database（不搬）

- `Rooms/{roomId}/Chat`（含 emoji）、在線狀態、已讀位置
- `PhotoBlobs`、`postcardImg`、`editingBy`
- `.info/serverTimeOffset`
- `roomMembers`（新增）
- `Reports`
