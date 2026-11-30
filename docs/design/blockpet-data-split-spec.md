# BlockPet 資料庫分工規格：Realtime Database＋Firestore（可檢查版）

更新日期：2026-11-28（第三版：加入 2026-11-28 程式盤點結果，見 2.0；新增 2.2 先在 Spark 上止血）
狀態：方向與規則定案；各節點欄位依盤點結果補上；2.2 待 Helyn 確認
用途：給 Claude Code 搬遷資料層用。**本檔是「哪些資料放哪個資料庫」的唯一依據**；架構文件第 7 節「核心資料表」的存放位置以本檔為準。

標記說明：
- **【定案】** 可以直接照做、寫成測試
- **【未定】** 先用「暫用值」，Claude Code 遇到要先問，不可自行決定
- **【先盤點】** 要先看現有資料和程式才能決定，Claude Code 先回報
- **【待確認】** 已有建議做法，Helyn 同意後才能做

---

## 1. 決定【定案】

| 資料庫 | 放什麼 | 為什麼 |
|---|---|---|
| **Realtime Database** | 聊天訊息（**包含照片留言**，見 3.3）、emoji 反應、在線狀態（派對模式）、聊天已讀位置 | 很頻繁的小更新；照下載量收費，小訊息便宜；內建「斷線自動標記離線」 |
| **Firestore** | 其他所有遊戲資料：玩家、營地、成員、邀請碼、寵物、照片紀錄、錢包、商店、圖鑑、明信片／旅行 | 需要查詢（相簿篩選、配對、圖鑑）；照讀寫次數收費，可只拿符合條件的資料；自動擴充 |
| **Cloud Storage** | 照片檔案（小縮圖 300／中圖 600／大圖 1080 px）、明信片圖、頭像 | 檔案不放資料庫，資料庫只存路徑 |

原則：
- 兩個資料庫用**同一個 roomId、同一個 uid**，彼此只存對方的 ID，不重複存資料內容。
- 遊戲程式**不直接呼叫資料庫**，一律透過資料層（例如 `RoomRepository`、`ChatRepository`、`PhotoRepository`）。以後要換資料庫，只改資料層。

---

## 2. 現有資料怎麼搬

### 2.0 盤點結果（2026-11-28，Claude Code 依程式碼盤點）

**實際節點（與舊版規格假設不同的地方）**
- 聊天**不在** `ChatRoom`，而是在 `Rooms/{roomId}/Chat/{id}`（含 reactions）。
- 照片在 `Rooms/{roomId}/SharedPhotos/{pushId}`（`CloudPhotoRecord`，FirebaseManager.cs:1618）。欄位：fileName、timestamp、takerAvatarFileName、userId、displayName、category、categoryConfidence、categoryVersion、fisheye、**imageBase64Jpg**（照片本身）。
- 照片格式：Base64 JPEG，長邊最多 1024 px，品質從 80 往下降到檔案 < 450 KB（最低約 35）；加上 Base64 每筆最多約 600 KB。
- 其他 Base64 圖片：明信片 `Rooms/{roomId}/postcardImg/{id}`；頭像 `Users/{uid}/avatarBase64`（舊）與 `Users/{uid}/avatarThumb`。

**各節點欄位**
- `Users/{uid}`：nickname、account、rooms/{roomId}（我加入的營地索引）、avatarBase64、avatarThumb
- `Rooms/{roomId}`：
  - meta：roomId、name、petName、ownerUserId、createdAt、lastActiveAt、campCode
  - members/{uid}: true
  - petState：petIndex、hearts、heartsAt、egg、startingPhotoCount（另有舊欄位 currentHealth、lastUpdateTime）
  - economy/coins、economy/ledger/{id}
  - Chat/{id}、SharedPhotos/{id}
  - polaroid/{photoKey}/style|stickers
  - decorations/{id}、campScene、roomState、shop、dex、evolution、outfit
  - 明信片與旅行：trip、tripLast、guests、passport、friends、matchIn、matchOut、blocked、blockedBy、postcards、postcardImg、postcardMeta（含 unlocks）、sent
- `CampProfiles/{roomId}`：roomId、name、pet、breed、members（人數）、top（最常拍的類別）、country、at
- `CampCodes/{code}`：值是 roomId（6 碼營地代碼 → 營地）

**重複的資料**
- CampProfiles 的 roomId、name、pet、breed、members 在 Rooms 都有（meta.roomId、meta.name、meta.petName、petState.petIndex、成員數）；只有 top、country 是 CampProfiles 獨有。
- meta.campCode 和 CampCodes/{code} 互相指向。

**直接呼叫 Firebase 的程式**
- Scripts/FirebaseManager.cs 與 FirebaseManager.Evolution.cs、.Outfit.cs、.Polaroid.cs、.Postcard.cs
- Scripts/Decoration/DecorationManager.cs（自己取 Rooms 參照，處理 decorations、campScene）
- Scripts/UI/Room/RoomRingController.cs（自己持有 _userRoomsRef）
- Scripts/AvatarManager.cs（頭像備份）
- 已不用但仍引用 Firebase：Scripts/UI/Room/RoomUIController.cs、Scripts/UI/Room/WebView/RoomWebViewBridge.cs

**每人每天 97 MB 的原因**
- **主因：照片監聽每次啟動都重新下載 200 張完整照片。** `TryStartListeningForPhotos`（FirebaseManager.cs:1642）用 `SharedPhotos.OrderByChild("timestamp").LimitToLast(200)`＋ChildAdded；ChildAdded 一開始會把現有的每一筆完整送來（含 imageBase64Jpg），`HandlePhotoChildAdded`（:1728）是資料到了才檢查手機上有沒有。每張 300～600 KB × 200 張 ≈ 每次 60～120 MB。
- 啟動時機：每次登入、每次開 App、每次切換營地（:1804），另外 135、262、367、471、694、710、1784、1816、1840 行也會呼叫。
- 次要：聊天監聽一直開著、每次讀 200 則（純文字，小）；轉盤每個營地讀 40 則聊天（RoomRingController.cs:728）；選明信片照片時 GetAllPolaroids 讀整個 polaroid；配對時 CampProfiles LimitToLast(200)；舊的 Base64 頭像。

### 2.1 搬遷總則【定案 2026-11-13】

現有資料是 Helyn 和共同開發者的測試資料，**要保留**，所以要寫搬遷程式：
1. 搬之前先備份：Realtime Database 主控台匯出整個資料庫成 JSON，存到專案外安全的地方。
2. 搬遷程式只**複製**到新位置，**不刪除、不修改**舊節點。
3. 搬遷程式可以重複執行：已經搬過的資料不會重複建立。
4. 搬完比對數量（使用者數、營地數、成員數、邀請碼數、照片數）兩邊一致。
5. 舊節點保留，等新版穩定後由 Helyn 自己決定是否刪除。

| 現有節點 | 去向 |
|---|---|
| `Users/{uid}`（不含頭像圖） | Firestore `users/{uid}` |
| `Rooms/{roomId}/meta`、`members` | Firestore `rooms/{roomId}`、`rooms/{roomId}/members/{uid}` |
| `CampProfiles/{roomId}` | 併入 Firestore `rooms/{roomId}`（top、country 另存欄位，其餘以 Rooms 為準） |
| `CampCodes/{code}` | Firestore `inviteCodes/{code}` → roomId |
| `Rooms/{roomId}/petState`、`economy`、`dex`、`evolution`、`outfit`、`shop`、`decorations`、`campScene`、`roomState`、`polaroid`、明信片與旅行各節點 | Firestore `rooms/{roomId}` 底下對應的子集合（欄位名稱沿用） |
| `Rooms/{roomId}/SharedPhotos` 的文字欄位 | Firestore `rooms/{roomId}/photos/{photoId}` |
| `Rooms/{roomId}/SharedPhotos` 的 imageBase64Jpg、`postcardImg`、頭像 | Cloud Storage（見 2.3） |
| `Rooms/{roomId}/Chat` | **留在 Realtime Database**，見 3.1 |

### 2.2 先在 Spark 上止血【待確認】

主因是照片監聽，不是聊天。下面兩步不用升級方案就能做，而且能消掉大部分下載量：

**A. 照片圖片和照片紀錄分開（Realtime Database 內）**
- 新節點 `PhotoBlobs/{roomId}/{photoId}`：只放 imageBase64Jpg。
- `Rooms/{roomId}/SharedPhotos/{photoId}`：新照片不再寫 imageBase64Jpg，只留文字欄位。
- 照片監聽只收文字欄位；手機上**沒有**這張照片時，才去 `PhotoBlobs` 讀一次圖片，存到手機。
- 舊照片：寫一支複製程式，把每筆的 imageBase64Jpg 複製到 `PhotoBlobs`；舊欄位先保留（照 2.1）。**注意：只要舊欄位還在 SharedPhotos 裡，監聽仍會下載它**，所以複製完、確認新版正常後，要 Helyn 同意才移除 SharedPhotos 裡的 imageBase64Jpg（先備份 JSON）。
- 之後搬到 Cloud Storage 時，只要把 `PhotoBlobs` 換成 Storage 路徑（2.3），資料層 `PhotoRepository` 只改一個地方。

**B. 減少監聽重啟與聊天讀取**
- 照片監聽只在進入營地時啟動一次，同一個營地不重複啟動（整理 FirebaseManager 裡各處的呼叫）。
- 聊天：離開聊天室就停止監聽；打開時只載最新 50 則。
- 離開聊天室後保留只收新訊息的小監聽，作為 chatRead、photoReplies 完成前的過渡做法（2026-11-28 定案）
- 轉盤：每個營地的彈幕只讀最新 5 則，不要讀 40 則。

驗收條件：
- 重開 App、手機上已有全部照片 → 不下載任何照片圖片
- 有人新拍一張 → 其他成員只下載這一張的圖片一次
- 切換營地再切回來 → 不重新下載已有的照片
- 一週後 Realtime Database 每人每天下載量明顯下降（目標：比 97 MB 少 90% 以上）

### 2.3 照片搬到 Cloud Storage【定案 2026-11-13】

1. **照片搬遷開工前才升級 Blaze**（Cloud Storage 必須 Blaze），升級後立刻設預算警示。在那之前專案留在 Spark。
2. 建立 Cloud Storage。【未定】地區：asia-east1（台灣，較快，從第一 GB 計費）或 us-central1（有永久免費額度，從台灣連較慢）。暫用：asia-east1。
3. 搬遷程式：讀出每張照片 → 轉回圖片 → 產生小 300／中 600／大 1080 px（長邊）三種尺寸 → 上傳到 `rooms/{roomId}/photos/{photoId}/{small|medium|large}.jpg`。明信片圖、頭像一起搬。
4. Firestore 照片紀錄存三個路徑；聊天餵食訊息只留 `photoId`。
5. 舊的照片文字**保留不刪**，新版穩定後由 Helyn 決定刪除。
6. 新程式**不再**把照片寫進 Realtime Database。

驗收條件：
- 搬遷後 → Cloud Storage 每張舊照片都有三種尺寸，數量和舊資料一致
- 搬遷後 → 用舊帳號打開營地，看得到所有舊照片
- 新拍一張照片 → 只上傳到 Cloud Storage，Realtime Database 裡沒有新的照片文字
- 相簿列表 → 只下載小縮圖或中圖；點開才下載大圖

---

## 3. 結構

### 3.1 Realtime Database【定案方向；路徑沿用現有的 Rooms/{roomId}/Chat】

```
Rooms/{roomId}/Chat/{messageId}
    senderUid, text, timestamp, replyTo(可選，回覆某則訊息),
    type(text｜feed｜system｜photoReply),
    photoId(餵食訊息、照片留言才有)
    reactions/{emoji}/{uid}: true
Rooms/{roomId}/photoReplies/{photoId}/{messageId}: timestamp   ← 照片留言索引（見 3.3）
presence/{roomId}/{uid}
    online: true/false, lastSeen
chatRead/{roomId}/{uid}: 最後讀到的 messageId 或時間（算未讀數用）
roomMembers/{roomId}/{uid}: true      ← 成員鏡像，給安全規則用（見 4.1）
```

- 訊息**一定要放在營地底下**，監聽時只監聽自己營地。
- 打開聊天室只載最新 50 則（limitToLast），往上捲再載更多；離開聊天室停止監聽。
- 餵食訊息只存 `photoId`，照片資料和縮圖路徑從 Firestore 讀。
- 搬遷完成後，`Rooms/{roomId}` 底下只剩 Chat 和 photoReplies（其他舊節點保留到 Helyn 決定刪除）。

### 3.2 Firestore【定案方向，欄位依 2.0 盤點結果】

```
users/{uid}                        nickname、account、rooms（我加入的營地）、頭像 Storage 路徑
inviteCodes/{code}                 → roomId
rooms/{roomId}                     名稱、寵物名、建立者、建立時間、最後活動、營地代碼、場景、top、country、成員數
rooms/{roomId}/members/{uid}       加入時間、角色（建立者／成員）
rooms/{roomId}/pets/{petId}        petIndex、愛心、heartsAt、蛋、進化、穿搭、狀態（一個營地一次一隻，保留歷代）
rooms/{roomId}/photos/{photoId}    類別、信心值、模型版本、魚眼、拍的人、時間、是否命中、三種尺寸的 Storage 路徑、replyCount、拍立得樣式與貼紙
rooms/{roomId}/wallet/main         金幣
rooms/{roomId}/ledger/{entryId}    每筆收入與花費、誰
rooms/{roomId}/dex/{entryId}       圖鑑
rooms/{roomId}/furniture/…         佈置、場景、商店購買紀錄
rooms/{roomId}/postcards/…         明信片、護照、好友、配對、封鎖
```

- 照片放在**營地底下**，不要全站一個大集合。
- 明信片配對：查 `rooms` 裡可配對的營地，加 limit。

### 3.3 照片留言＝聊天室裡回覆那張照片的訊息【定案 2026-11-13】

照片留言**不另外存一份**，就是聊天訊息（`type: photoReply`、帶 `photoId`）。所以：
- 在照片底下留言（設計文件 5.26 拍立得）→ 聊天室同時出現這則訊息，訊息上顯示回覆的是哪張照片（小縮圖＋「回覆照片」）。
- 在聊天室回覆餵食照片訊息 → 也算這張照片的留言，照片底下看得到。
- 畫面樣式不變，只是資料來源變成聊天。

為了不用翻整個聊天紀錄找某張照片的留言：
- **留言索引**：每則照片留言同時寫 `Rooms/{roomId}/photoReplies/{photoId}/{messageId}`。打開照片時只讀這張照片的索引，再拿對應的訊息。
- **留言數**：Firestore 照片紀錄的 `replyCount`，每留一則 +1（相簿卡片的留言數就讀這個）。
- 寫一則照片留言＝三件事：寫聊天訊息、寫留言索引、`replyCount` +1。收回訊息時三件都要還原。

【未定】收回照片留言時，`replyCount` 也 −1（暫用：是）。

---

## 4. 兩個資料庫怎麼接起來

### 4.1 成員鏡像【定案】
Realtime Database 的安全規則**讀不到 Firestore**，所以「誰是這個營地的成員」要在 Realtime Database 也存一份（`roomMembers/{roomId}/{uid}`），聊天和在線狀態的規則才能檢查。

- 加入營地：Firestore `members` 新增 → Realtime Database `roomMembers` 新增
- 離開營地：兩邊都移除
- 【定案 2026-11-13】由誰寫鏡像：
  - **現階段：手機寫。** 加入／離開時兩邊一起寫；每次進入營地檢查兩邊是否一致，不一致就以 Firestore 為準補上。
  - **之後升級成 Cloud Functions**：Firestore 成員變動時自動寫 Realtime Database。升級時機見開發者日記 2026-11-13「什麼時候升級 Cloud Functions」。
  - 寫鏡像的程式集中在資料層一個地方（例：`MembershipSync`），之後換成 Cloud Functions 只改這裡。

### 4.2 餵食【定案】
1. 照片上傳到 Storage（三種尺寸）
2. Firestore 寫照片紀錄、更新寵物和錢包（同一個交易）
3. Realtime Database 寫一則 `type: feed` 的聊天訊息，只帶 `photoId`

### 4.3 會多人同時寫的地方【定案】
寵物文件、錢包：一律用 Firestore 交易（transaction）。營地人數少，平常不會塞車；壓力測試要特別測多人同時餵食。

---

## 5. 安全規則【定案】

- 兩個資料庫**各自**有安全規則，都要寫、都要測。
- 規則用 Firebase 模擬器測試（Emulator Suite 兩個資料庫都支援），不對正式資料庫測。
- 非成員不能讀寫營地的任何資料（聊天、在線狀態、照片、留言、錢包）。

---

## 6. 驗收條件（每一行就是一個測試）

### 權限
- 非成員讀取某營地聊天 → 拒絕
- 非成員讀取某營地照片紀錄 → 拒絕
- 成員讀取自己營地聊天 → 成功
- 成員離開營地後再讀聊天 → 拒絕

### 成員鏡像
- 用邀請碼加入營地 → Firestore `members` 有這個人，且 Realtime Database `roomMembers` 也有
- 離開營地 → 兩邊都沒有
- 兩邊不一致（只有 Firestore 有）→ 進入營地時自動補上 Realtime Database

### 聊天
- 打開聊天室 → 只下載這個營地最新 50 則，不下載其他營地的訊息
- 往上捲 → 再載 50 則
- 離開聊天室 → 停止監聽

### 照片下載（2.2）
- 重開 App、手機上已有全部照片 → 不下載任何照片圖片
- 有人新拍一張 → 其他成員只下載這一張一次
- 切換營地再切回來 → 不重新下載已有的照片

### 餵食
- 餵一張照片 → Firestore 多一筆照片紀錄、寵物和錢包更新，聊天多一則餵食訊息，訊息裡的 photoId 對得上
- 照片紀錄裡有三種尺寸的路徑

### 照片留言
- 在照片底下留言 → 聊天室多一則 `photoReply` 訊息、留言索引多一筆、照片 `replyCount` +1
- 在聊天室回覆餵食照片 → 這張照片底下看得到這則留言
- 打開一張照片的留言 → 只讀這張照片的索引和對應訊息，不下載整個聊天
- 收回一則照片留言 → 訊息、索引都移除，`replyCount` −1

### 搬遷（保留測試資料）
- 執行搬遷 → Firestore 的使用者、營地、成員、邀請碼、照片數量和 Realtime Database 舊資料一致
- 搬遷後 → 舊節點內容完全沒變
- 再執行一次搬遷 → 不會多出重複的資料
- 搬遷後用舊帳號登入 → 看得到原本的營地和成員；用舊邀請碼 → 能加入對的營地

### 未讀數（書籤方式）
- 打開聊天室並看到最新訊息 → `chatRead` 更新到最新那則
- 有 3 則新訊息、還沒打開聊天室 → 聊天按鈕顯示 3
- 自己發的訊息 → 不算未讀

### 相簿
- 篩選「美食＋小美」→ 只回傳符合的照片，一次 20 張
- 不篩選 → 依時間新到舊，一次 20 張

### 在線狀態與派對模式
- 玩家打開營地 → `presence` 變 online
- App 被關掉或斷線 → 一段時間內自動變 offline
- 營地所有成員都 online → 派對模式條件成立
- 有一位離線 → 條件不成立

---

## 7. 決定紀錄

2026-11-13 定案：
1. 現有資料：是測試資料，**要保留** → 寫搬遷程式，只複製不刪除（2.1）
2. 成員鏡像：**現階段手機寫**，之後升級 Cloud Functions（4.1）
3. 照片留言：**當成聊天室裡回覆那張照片的訊息**，放 Realtime Database（3.3）
4. 聊天訊息：**永久保留**，玩家可以一直往上翻；但每次只載 50 則
5. 未讀數：**書籤方式**，`chatRead` 記每人最後讀到的位置

2026-11-28：
6. 依程式盤點，聊天路徑沿用 `Rooms/{roomId}/Chat`（3.1），不另建 ChatRoom。
7. 下載量主因是照片監聽重下載 200 張完整照片（2.0）。

還沒定：
- 收回照片留言時 `replyCount` 是否 −1（暫用：是）
- 2.2 先在 Spark 上止血是否照做【待確認】
- Cloud Storage 地區（暫用 asia-east1）

---

## 8. 需要人看的（不寫測試）

- 聊天打字、收訊息的延遲感覺是否和搬遷前一樣
- 派對模式觸發時機是否自然
- Firebase 後台兩個資料庫的用量是否符合預期（搬遷後跑一週看）
