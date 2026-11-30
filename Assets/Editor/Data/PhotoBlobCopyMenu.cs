using UnityEditor;
using UnityEngine;

namespace BlockPet.EditorTools
{
    /// <summary>
    /// 舊照片複製到 PhotoBlobs（docs/design/blockpet-data-split-spec.md 2.2 A，2026-11-28）。
    /// 要在 Play 模式、已登入時執行；複製我所屬的每個營地，只複製、不刪 SharedPhotos 的 imageBase64Jpg。可以重複執行。
    /// </summary>
    public static class PhotoBlobCopyMenu
    {
        const string MenuPath = "BlockPet/資料/複製舊照片到 PhotoBlobs";

        [MenuItem(MenuPath)]
        static void Run()
        {
            var fb = FirebaseManager.Instance;
            if (fb == null || string.IsNullOrEmpty(fb.GetUserId()))
            {
                EditorUtility.DisplayDialog("複製舊照片", "請先按 Play、等登入完成再執行。", "好");
                return;
            }
            if (!EditorUtility.DisplayDialog("複製舊照片",
                    "會把你所屬每個營地 SharedPhotos 裡的照片圖片複製到 PhotoBlobs。\n\n" +
                    "• 只複製，不刪也不改 SharedPhotos 的舊欄位\n" +
                    "• 可以重複執行，不會多出資料\n" +
                    "• 會整份讀一次 SharedPhotos（很大，一次性）\n\n" +
                    "建議先在 Firebase 主控台把整個資料庫匯出 JSON 備份。", "開始複製", "取消"))
                return;

            Debug.Log("[PhotoBlobs] 開始複製舊照片…");
            fb.CopyLegacyPhotoBlobs(
                line => Debug.Log("[PhotoBlobs] " + line),
                r =>
                {
                    string msg = r.error != null
                        ? "沒有完成：" + r.error
                        : $"完成：{r.rooms} 個營地，複製 {r.copied} 張、失敗 {r.failed} 張、已經是新格式 {r.skipped} 筆。";
                    Debug.Log("[PhotoBlobs] " + msg);
                    EditorUtility.DisplayDialog("複製舊照片", msg, "好");
                });
        }

        [MenuItem(MenuPath, true)]
        static bool Validate() => Application.isPlaying;
    }
}
