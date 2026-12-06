using System.Collections.Generic;

namespace BlockPet.Data
{
    /// <summary>
    /// 刪除 SharedPhotos 舊欄位 imageBase64Jpg（docs/design/blockpet-data-split-spec.md 2.1，2026-12-06 使用者同意）：
    /// PhotoBlobs 有同一張、而且內容完全一樣才刪；沒有或不一樣就跳過並列出。只刪這個欄位，紀錄其他欄位不動。
    /// </summary>
    public static class LegacyPhotoCleanup
    {
        public const string Field = "imageBase64Jpg";

        /// <summary>一次多路徑更新刪幾筆。</summary>
        public const int BatchSize = 50;

        public enum Verdict
        {
            /// <summary>PhotoBlobs 有同一張、內容一樣：可以刪。</summary>
            Delete,
            /// <summary>PhotoBlobs 沒有這張：跳過。</summary>
            SkipNoBlob,
            /// <summary>PhotoBlobs 有但內容不一樣：跳過。</summary>
            SkipDifferent,
            /// <summary>紀錄已經沒有舊欄位（新格式或刪過了）。</summary>
            AlreadyNew,
        }

        /// <summary>oldBase64＝紀錄裡的 imageBase64Jpg；blobBase64＝PhotoBlobs 裡同一張的內容（沒有就 null）。</summary>
        public static Verdict Decide(string oldBase64, string blobBase64)
        {
            if (string.IsNullOrEmpty(oldBase64)) return Verdict.AlreadyNew;
            if (string.IsNullOrEmpty(blobBase64)) return Verdict.SkipNoBlob;
            return string.Equals(oldBase64, blobBase64, System.StringComparison.Ordinal) ? Verdict.Delete : Verdict.SkipDifferent;
        }

        /// <summary>把照片 ID 分成每批 size 筆。</summary>
        public static List<List<string>> Batches(IList<string> ids, int size)
        {
            var result = new List<List<string>>();
            if (ids == null || size <= 0) return result;
            for (int i = 0; i < ids.Count; i += size)
            {
                var b = new List<string>();
                for (int j = i; j < ids.Count && j < i + size; j++) b.Add(ids[j]);
                result.Add(b);
            }
            return result;
        }

        /// <summary>要刪的欄位路徑（多路徑更新用，從資料庫根算）。</summary>
        public static string FieldPath(string roomId, string photoId) => $"Rooms/{roomId}/SharedPhotos/{photoId}/{Field}";
    }
}
