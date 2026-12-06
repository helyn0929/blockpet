using System;
using System.Collections.Generic;
using BlockPet.Data;
using UnityEngine;

/// <summary>
/// 刪除 SharedPhotos 舊欄位 imageBase64Jpg（docs/design/blockpet-data-split-spec.md 2.1，2026-12-06 使用者同意）。
/// 分兩段：<see cref="ScanLegacyPhotoFields"/> 只讀不改（算出可以刪、要跳過的）→ 使用者確認 → <see cref="DeleteLegacyPhotoFields"/>。
/// 判斷規則在 <see cref="LegacyPhotoCleanup"/>。只處理我所屬的營地。執行時先停掉照片監聽，做完再開（desktop 版 SDK 同路徑監聽又整份讀會斷言）。
/// </summary>
public partial class FirebaseManager
{
    public class LegacyPhotoScan
    {
        public int rooms, alreadyNew;
        /// <summary>營地 → 可以刪的照片 ID。</summary>
        public readonly Dictionary<string, List<string>> deletable = new Dictionary<string, List<string>>();
        /// <summary>跳過的：營地、照片 ID、原因。</summary>
        public readonly List<(string room, string photo, string reason)> skipped = new List<(string, string, string)>();
        public string error;

        public int DeletableCount
        {
            get { int n = 0; foreach (var kv in deletable) n += kv.Value.Count; return n; }
        }
    }

    public struct LegacyPhotoDeleteResult
    {
        public int deleted, failed;
        public string error;
    }

    bool _photoCleanupBusy;

    /// <summary>檢查（只讀）：我所屬的每個營地，有舊欄位的紀錄逐張和 PhotoBlobs 比對。done 在主執行緒。</summary>
    public void ScanLegacyPhotoFields(Action<string> log, Action<LegacyPhotoScan> done)
    {
        var scan = new LegacyPhotoScan();
        if (_photoCleanupBusy || _copyingBlobs) { scan.error = "另一個照片工具正在執行"; done?.Invoke(scan); return; }
        var roomsRef = UserRoomsRoot();
        if (dbRef == null || roomsRef == null) { scan.error = "還沒登入 Firebase"; done?.Invoke(scan); return; }
        _photoCleanupBusy = true;
        StopPhotoListening();

        void Finish()
        {
            _photoCleanupBusy = false;
            TryStartListeningForPhotos();
            done?.Invoke(scan);
        }

        roomsRef.GetValueAsync().ContinueWith(t =>
        {
            var ids = new List<string>();
            if (t.IsCompleted && !t.IsFaulted && !t.IsCanceled && t.Result != null)
                foreach (var c in t.Result.Children) ids.Add(c.Key);
            OnMain(() =>
            {
                if (t.IsFaulted) { scan.error = "讀我的營地失敗：" + t.Exception?.GetBaseException().Message; Finish(); return; }
                log?.Invoke($"要檢查 {ids.Count} 個營地");
                ScanRoom(ids, 0, scan, log, Finish);
            });
        });
    }

    void ScanRoom(List<string> ids, int index, LegacyPhotoScan scan, Action<string> log, Action finish)
    {
        if (index >= ids.Count) { finish(); return; }
        string roomId = ids[index];
        void Next() => ScanRoom(ids, index + 1, scan, log, finish);

        dbRef.Child("Rooms").Child(roomId).Child("SharedPhotos").GetValueAsync().ContinueWith(t =>
        {
            var old = new Dictionary<string, string>();
            int alreadyNew = 0;
            bool ok = t.IsCompleted && !t.IsFaulted && !t.IsCanceled && t.Result != null;
            if (ok)
                foreach (var c in t.Result.Children)
                {
                    var img = c.Child(LegacyPhotoCleanup.Field);
                    string b64 = img.Exists ? img.Value?.ToString() : null;
                    if (string.IsNullOrEmpty(b64)) alreadyNew++;
                    else old[c.Key] = b64;
                }
            // 下一個讀取回主執行緒才發（desktop 版在背景執行緒開查詢會崩潰）
            OnMain(() =>
            {
                scan.rooms++;
                if (!ok) { log?.Invoke($"營地 {roomId}：讀 SharedPhotos 失敗 {t.Exception?.GetBaseException().Message}"); Next(); return; }
                scan.alreadyNew += alreadyNew;
                if (old.Count == 0) { log?.Invoke($"營地 {roomId}：沒有舊欄位（新格式 {alreadyNew} 筆）"); Next(); return; }

                dbRef.Child(PhotoBlobsNode).Child(roomId).GetValueAsync().ContinueWith(tb =>
                {
                    bool bok = tb.IsCompleted && !tb.IsFaulted && !tb.IsCanceled && tb.Result != null;
                    var list = new List<string>();
                    var skipped = new List<(string, string, string)>();
                    if (bok)
                        foreach (var kv in old)
                        {
                            var blob = tb.Result.Child(kv.Key);
                            string b = blob.Exists ? blob.Value?.ToString() : null;
                            switch (LegacyPhotoCleanup.Decide(kv.Value, b))
                            {
                                case LegacyPhotoCleanup.Verdict.Delete: list.Add(kv.Key); break;
                                case LegacyPhotoCleanup.Verdict.SkipNoBlob: skipped.Add((roomId, kv.Key, "PhotoBlobs 沒有這張")); break;
                                case LegacyPhotoCleanup.Verdict.SkipDifferent: skipped.Add((roomId, kv.Key, "PhotoBlobs 內容不一樣")); break;
                            }
                        }
                    OnMain(() =>
                    {
                        if (!bok)
                        {
                            log?.Invoke($"營地 {roomId}：讀 PhotoBlobs 失敗，這個營地全部跳過 {tb.Exception?.GetBaseException().Message}");
                            foreach (var kv in old) scan.skipped.Add((roomId, kv.Key, "讀 PhotoBlobs 失敗"));
                            Next();
                            return;
                        }
                        if (list.Count > 0) scan.deletable[roomId] = list;
                        scan.skipped.AddRange(skipped);
                        log?.Invoke($"營地 {roomId}：可以刪 {list.Count} 筆、跳過 {skipped.Count} 筆、新格式 {alreadyNew} 筆");
                        Next();
                    });
                });
            });
        });
    }

    /// <summary>刪除：把檢查結果裡可以刪的 imageBase64Jpg 設成 null（每批 50 筆，多路徑更新）。done 在主執行緒。</summary>
    public void DeleteLegacyPhotoFields(LegacyPhotoScan scan, Action<string> log, Action<LegacyPhotoDeleteResult> done)
    {
        var result = new LegacyPhotoDeleteResult();
        if (scan == null || dbRef == null) { result.error = "沒有檢查結果或還沒登入"; done?.Invoke(result); return; }
        if (_photoCleanupBusy || _copyingBlobs) { result.error = "另一個照片工具正在執行"; done?.Invoke(result); return; }
        _photoCleanupBusy = true;
        StopPhotoListening();

        var batches = new List<(string room, List<string> ids)>();
        foreach (var kv in scan.deletable)
            foreach (var b in LegacyPhotoCleanup.Batches(kv.Value, LegacyPhotoCleanup.BatchSize))
                batches.Add((kv.Key, b));

        void Run(int i)
        {
            if (i >= batches.Count)
            {
                _photoCleanupBusy = false;
                TryStartListeningForPhotos();
                done?.Invoke(result);
                return;
            }
            var (room, ids) = batches[i];
            var updates = new Dictionary<string, object>();
            foreach (var id in ids) updates[LegacyPhotoCleanup.FieldPath(room, id)] = null;
            dbRef.UpdateChildrenAsync(updates).ContinueWith(t =>
            {
                bool ok = t.IsCompleted && !t.IsFaulted && !t.IsCanceled;
                OnMain(() =>
                {
                    if (ok) result.deleted += ids.Count;
                    else
                    {
                        result.failed += ids.Count;
                        log?.Invoke($"營地 {room}：這批 {ids.Count} 筆刪除失敗 {t.Exception?.GetBaseException().Message}");
                    }
                    log?.Invoke($"進度 {i + 1}/{batches.Count} 批");
                    Run(i + 1);
                });
            });
        }
        Run(0);
    }
}
