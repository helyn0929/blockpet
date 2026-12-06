using System.Text;
using UnityEditor;
using UnityEngine;

namespace BlockPet.EditorTools
{
    /// <summary>
    /// 刪除 SharedPhotos 舊欄位 imageBase64Jpg（docs/design/blockpet-data-split-spec.md 2.1，2026-12-06 使用者同意）。
    /// 要在 Play 模式、已登入時執行。先檢查（只讀）→ 確認視窗顯示可以刪幾筆、跳過幾筆 → 按「刪除」才刪 → 回報。
    /// 只處理我所屬的營地；PhotoBlobs 有同一張、內容一樣才刪。可以重複執行。
    /// </summary>
    public static class LegacyPhotoCleanupMenu
    {
        const string MenuPath = "BlockPet/資料/刪除舊照片欄位（imageBase64Jpg）";
        const string Title = "刪除舊照片欄位";

        [MenuItem(MenuPath)]
        static void Run()
        {
            var fb = FirebaseManager.Instance;
            if (fb == null || string.IsNullOrEmpty(fb.GetUserId()))
            {
                EditorUtility.DisplayDialog(Title, "請先按 Play、等登入完成再執行。", "好");
                return;
            }
            if (!EditorUtility.DisplayDialog(Title,
                    "第一步：檢查（只讀，不改任何資料）。\n\n" +
                    "會讀你所屬每個營地的 SharedPhotos 和 PhotoBlobs（一次性，流量比較大），" +
                    "算出可以刪幾筆、要跳過幾筆。檢查完會再問你一次才刪。", "開始檢查", "取消"))
                return;

            Debug.Log("[舊照片欄位] 開始檢查…");
            fb.ScanLegacyPhotoFields(line => Debug.Log("[舊照片欄位] " + line), scan =>
            {
                if (scan.error != null) { Report("檢查沒有完成：" + scan.error); return; }
                LogSkipped(scan);
                int n = scan.DeletableCount;
                string summary = $"{scan.rooms} 個營地：可以刪 {n} 筆、跳過 {scan.skipped.Count} 筆（清單在 Console）、已經是新格式 {scan.alreadyNew} 筆。";
                Debug.Log("[舊照片欄位] 檢查完成：" + summary);
                if (n == 0) { Report("沒有可以刪的。\n\n" + summary); return; }
                if (!EditorUtility.DisplayDialog(Title,
                        summary + "\n\n" +
                        "第二步：刪除這 " + n + " 筆紀錄的 imageBase64Jpg 欄位（其他欄位、PhotoBlobs、跳過的都不動）。\n\n" +
                        "刪了無法復原。請確認已經在 Firebase 主控台匯出 JSON 備份。", "刪除", "取消"))
                {
                    Debug.Log("[舊照片欄位] 取消，沒有刪任何東西。");
                    return;
                }
                fb.DeleteLegacyPhotoFields(scan, line => Debug.Log("[舊照片欄位] " + line), r =>
                {
                    string msg = r.error != null
                        ? "刪除沒有完成：" + r.error
                        : $"完成：刪了 {r.deleted} 筆、寫入失敗 {r.failed} 筆、跳過 {scan.skipped.Count} 筆。" +
                          (r.failed > 0 ? "\n\n寫入失敗可能是 Firebase 安全規則不讓你改別人拍的照片紀錄。" : "");
                    Report(msg);
                });
            });
        }

        static void LogSkipped(FirebaseManager.LegacyPhotoScan scan)
        {
            if (scan.skipped.Count == 0) return;
            var sb = new StringBuilder($"[舊照片欄位] 跳過 {scan.skipped.Count} 筆：\n");
            foreach (var (room, photo, reason) in scan.skipped) sb.Append($"  營地 {room}／照片 {photo}：{reason}\n");
            Debug.LogWarning(sb.ToString());
        }

        static void Report(string msg)
        {
            Debug.Log("[舊照片欄位] " + msg);
            EditorUtility.DisplayDialog(Title, msg, "好");
        }

        [MenuItem(MenuPath, true)]
        static bool Validate() => Application.isPlaying;
    }
}
