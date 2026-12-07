# BlockPet 開發流程規則

遊戲規則、現有程式盤點、待定事項等專案說明在 `Assets/CLAUDE.md`，一起遵守。

## 開始任務前

- 先讀 `docs/feature_map.md`，以及和任務相關的 `docs/design/` 文件。
- 需要了解整體架構（模組、資料流、後端）時，讀根目錄的 `blockpet-architecture.md`。
- 讀根目錄的 `blockpet-dev-journal.md`，了解開發流程、費用控管和之後的方向。日記裡標「待討論」的項目還沒定案，不可以自行實作。

## 設計文件

- `docs/design/` 是設計的唯一依據，只能讀、不能修改。
- 程式和設計不一致時，以設計為準，並回報給我。
- 設計中沒寫、或標【未定】的數值和規則，不可自行假設，必須先問我。

## 測試

- 修改 C# 後必須執行 `scripts/run-tests.sh`，測試沒全過不算完成。
- 執行前要先關閉 Unity 編輯器（腳本會檢查）。

## 程式規則

- 愛心乘數表（金幣和移動速度共用）只能在一個地方定義，其他腳本不可寫死數字。

## 需要先問我的操作

- 刪除檔案
- `git reset`、`git clean`
- 修改 `ProjectSettings/`

## 文件同步

- 新增或搬移功能時，同步更新 `docs/feature_map.md`。
