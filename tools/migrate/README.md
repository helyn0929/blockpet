# 搬遷：Realtime Database → Firestore

對照表：`docs/superpowers/specs/2026-12-06-firestore-mapping.md`

這支程式**只複製**資料：從 Realtime Database 的 `Users`、`Rooms`、`CampProfiles`、`CampCodes` 複製到 Firestore，另外寫一份成員鏡像 `roomMembers`。舊節點不改、不刪。

## 先在模擬器上跑

```bash
tests/firebase/run.sh        # 全部測試（規則、成員鏡像、搬遷）
```

## 正式資料（切換那天）

1. 到 Firebase 主控台 → 專案設定 → 服務帳戶 → 產生新的私密金鑰。
   - **存在專案資料夾外面**，例如 `~/secrets/blockpet-migrate.json`。
   - 不要放進 git。
2. 先在 Realtime Database 主控台匯出整個資料庫的 JSON 備份。
3. 照對照表「切換」那節的順序：先部署 Firestore 規則和索引，再部署 `database.cutover.rules.json`（舊節點變唯讀）。
4. 先只看計畫，不寫入：
   ```bash
   cd tools/migrate
   GOOGLE_APPLICATION_CREDENTIALS=~/secrets/blockpet-migrate.json node migrate.mjs --prod --dry-run
   ```
5. 真的搬，搬完寫入切換時間：
   ```bash
   GOOGLE_APPLICATION_CREDENTIALS=~/secrets/blockpet-migrate.json node migrate.mjs --prod --cutover
   ```
   - 會問兩次，每次都要輸入 `yes`。
6. **到 Google Cloud 主控台 → IAM 與管理 → 服務帳戶，刪掉這把金鑰**，電腦上的金鑰檔也刪掉。

## 保護

- 沒有設定模擬器、也沒加 `--prod`，就不執行。
- 切換後（`system/migration.cutoverAt` 有值）拒絕執行：避免把玩家在 Firestore 刪掉的東西從舊資料補回來。
- 切換前可以重跑：同一個 ID 會覆寫，不會多出重複的資料。
