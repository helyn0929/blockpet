using System;
using System.Collections.Generic;
using BlockPet.Data;
using Firebase.Database;
using UnityEngine;

/// <summary>
/// 照片圖片和照片紀錄分開（docs/design/blockpet-data-split-spec.md 2.2 A，2026-11-28）：
/// - 圖片：PhotoBlobs/{roomId}/{photoId}＝Base64 JPEG（photoId＝SharedPhotos 的 push key）。
/// - 紀錄：Rooms/{roomId}/SharedPhotos/{photoId}，新照片只有文字欄位（CloudPhotoText）。
/// - 收到紀錄時手機上沒有這張，才讀一次圖片（規則在 <see cref="PhotoSync"/>）。
/// - 舊照片：<see cref="CopyLegacyPhotoBlobs"/> 把 imageBase64Jpg 複製到 PhotoBlobs，舊欄位不刪（2.1；要 Helyn 同意才移除）。
/// 之後搬到 Cloud Storage，只要換掉 <see cref="FirebasePhotoBlobSource"/> 和上傳的地方。
/// </summary>
public partial class FirebaseManager
{
    const string PhotoBlobsNode = "PhotoBlobs";

    PhotoSync _photoSyncImpl;
    PhotoSync PhotoSyncNow => _photoSyncImpl ??= new PhotoSync(new FirebasePhotoBlobSource(this));

    /// <summary>新照片寫進 SharedPhotos 的紀錄：和 CloudPhotoRecord 一樣但沒有 imageBase64Jpg。</summary>
    [Serializable]
    class CloudPhotoText
    {
        public string fileName;
        public string timestamp;
        public string takerAvatarFileName;
        public string userId;
        public string displayName;
        public string category;
        public float categoryConfidence;
        public string categoryVersion;
        public bool fisheye;
        public string pet;          // 餵給哪一隻（2026-12-07）
    }

    DatabaseReference PhotoBlobRef(string roomId, string photoId) =>
        dbRef.Child(PhotoBlobsNode).Child(roomId).Child(photoId);

    /// <summary>先寫圖片到 PhotoBlobs，成功後再寫紀錄到 SharedPhotos（別人收到紀錄時圖片一定已經在）。</summary>
    void UploadPhotoWithBlob(string roomId, CloudPhotoText rec, string base64Jpg)
    {
        if (dbRef == null || string.IsNullOrEmpty(roomId) || rec == null || string.IsNullOrEmpty(base64Jpg)) return;
        var recordRef = dbRef.Child("Rooms").Child(roomId).Child("SharedPhotos").Push();
        string photoId = recordRef.Key;
        string json = JsonUtility.ToJson(rec);
        PhotoBlobRef(roomId, photoId).SetValueAsync(base64Jpg).ContinueWith(t =>
        {
            if (t.IsFaulted || t.IsCanceled)
            {
                Debug.LogError("[FirebaseManager] 上傳照片圖片失敗（Firebase 規則要允許 PhotoBlobs）：" + (t.Exception?.GetBaseException().Message ?? "canceled"));
                return;
            }
            recordRef.SetRawJsonValueAsync(json).ContinueWith(t2 =>
            {
                if (t2.IsFaulted)
                    Debug.LogError("[FirebaseManager] Upload photo failed: " + (t2.Exception?.Flatten().InnerException?.Message ?? t2.Exception?.ToString()));
            });
        });
    }

    /// <summary>從 PhotoBlobs 讀一張圖片；回主執行緒交出 JPEG bytes（失敗是 null）。</summary>
    sealed class FirebasePhotoBlobSource : IPhotoBlobSource
    {
        readonly FirebaseManager _fb;
        public FirebasePhotoBlobSource(FirebaseManager fb) => _fb = fb;

        public void Fetch(string roomId, string photoId, Action<byte[]> done)
        {
            if (_fb.dbRef == null) { done?.Invoke(null); return; }
            TraceListen("照片圖片：PhotoBlobs/" + photoId);
            _fb.PhotoBlobRef(roomId, photoId).GetOnceAsync().ContinueWith(t =>
            {
                byte[] bytes = null;
                if (t.IsCompleted && !t.IsFaulted && !t.IsCanceled && t.Result != null && t.Result.Exists)
                {
                    try { bytes = Convert.FromBase64String(t.Result.Value.ToString()); } catch { bytes = null; }
                }
                else if (t.IsFaulted)
                    Debug.LogWarning("[FirebaseManager] 讀照片圖片失敗（Firebase 規則要允許 PhotoBlobs）：" + t.Exception?.GetBaseException().Message);
                _fb.OnMain(() => done?.Invoke(bytes));
            });
        }
    }

    // ─── 找跑錯營地的照片（2026-11-30；換營地時舊營地晚到的照片曾被放進新營地）────────

    readonly HashSet<string> _roomRecordFiles = new HashSet<string>();
    string _roomRecordRoom;
    long _roomRecordOldest;
    long _roomRecordLastUtc; // 最後收到紀錄的時間（判斷是不是收完了）

    /// <summary>照片監聽收到一筆紀錄（背景執行緒）：記下這個營地有哪些照片、最舊的時間。</summary>
    void NoteRoomRecord(string room, string fileName, string timestamp)
    {
        long t = DateTime.TryParse(timestamp, out var dt) ? dt.Ticks : 0L;
        lock (_roomRecordFiles)
        {
            if (_roomRecordRoom != room) { _roomRecordFiles.Clear(); _roomRecordOldest = 0; _roomRecordRoom = room; }
            _roomRecordFiles.Add(fileName);
            _roomRecordLastUtc = DateTime.UtcNow.Ticks;
            if (t > 0 && (_roomRecordOldest == 0 || t < _roomRecordOldest)) _roomRecordOldest = t;
        }
    }

    void ResetRoomRecords()
    {
        lock (_roomRecordFiles) { _roomRecordFiles.Clear(); _roomRecordOldest = 0; _roomRecordRoom = null; }
    }

    /// <summary>這個營地的照片紀錄收完了嗎：有收到、而且 5 秒沒有新的（還在收時檢查，沒收到的新照片會被誤判成跑錯營地）。</summary>
    public bool RoomRecordsSettled
    {
        get
        {
            lock (_roomRecordFiles)
                return _roomRecordRoom == _roomId && _roomRecordFiles.Count > 0
                    && DateTime.UtcNow.Ticks - _roomRecordLastUtc > TimeSpan.FromSeconds(5).Ticks;
        }
    }

    /// <summary>
    /// 檢查目前營地手機存檔裡跑錯營地的照片（只檢查，不改任何東西）。
    /// 比對的是這次進營地照片監聽收到的紀錄（最新 200 筆）；比最舊紀錄還舊的列為「不知道」。
    /// </summary>
    public WrongRoomReport CheckWrongRoomPhotos(out string room, out int recordCount)
    {
        room = _roomId;
        recordCount = 0;
        var photos = SaveManager.Instance?.data?.photos;
        var local = new List<LocalPhoto>();
        if (photos != null)
            foreach (var p in photos)
                if (p != null) local.Add(new LocalPhoto(p.fileName, DateTime.TryParse(p.timestamp, out var dt) ? dt.Ticks : 0L, p.takerUserId));
        HashSet<string> records;
        long oldest;
        lock (_roomRecordFiles)
        {
            bool same = _roomRecordRoom == _roomId;
            records = same ? new HashSet<string>(_roomRecordFiles) : new HashSet<string>();
            oldest = same ? _roomRecordOldest : 0;
        }
        recordCount = records.Count;
        return PhotoSync.FindWrongRoomPhotos(local, records, oldest, GetUserId());
    }

    // ─── 舊照片複製到 PhotoBlobs（2.2 A；只複製，不刪 SharedPhotos 的 imageBase64Jpg）────

    /// <summary>複製結果：copied＝寫進 PhotoBlobs 的張數；skipped＝已經是新格式（沒有圖片欄位）的紀錄；failed＝寫入失敗。</summary>
    public struct PhotoBlobCopyResult
    {
        public int rooms, copied, skipped, failed;
        public string error;
    }

    bool _copyingBlobs;

    /// <summary>
    /// 把我所屬的每個營地 SharedPhotos 裡的 imageBase64Jpg 複製到 PhotoBlobs/{roomId}/{photoId}。
    /// 可以重複執行：同一張寫同樣的內容，不會多出資料。舊欄位完全不動。
    /// 會讀整個 SharedPhotos（一次性，很大）；執行時先停掉照片監聽，做完再開。done 在主執行緒。
    /// </summary>
    public void CopyLegacyPhotoBlobs(Action<string> log, Action<PhotoBlobCopyResult> done)
    {
        var result = new PhotoBlobCopyResult();
        if (_copyingBlobs) { result.error = "已經在複製了"; done?.Invoke(result); return; }
        var roomsRef = UserRoomsRoot();
        if (dbRef == null || roomsRef == null) { result.error = "還沒登入 Firebase"; done?.Invoke(result); return; }
        _copyingBlobs = true;
        StopPhotoListening(); // 同一路徑同時監聽又整份讀，desktop 版 SDK 會斷言

        void Finish()
        {
            _copyingBlobs = false;
            TryStartListeningForPhotos();
            done?.Invoke(result);
        }

        roomsRef.GetOnceAsync().ContinueWith(t =>
        {
            var ids = new List<string>();
            if (t.IsCompleted && !t.IsFaulted && !t.IsCanceled && t.Result != null)
                foreach (var c in t.Result.Children) ids.Add(c.Key);
            OnMain(() =>
            {
                if (t.IsFaulted) { result.error = "讀我的營地失敗：" + t.Exception?.GetBaseException().Message; Finish(); return; }
                log?.Invoke($"要複製 {ids.Count} 個營地");
                CopyRoomBlobs(ids, 0, result, log, r => { result = r; Finish(); });
            });
        });
    }

    void CopyRoomBlobs(List<string> ids, int index, PhotoBlobCopyResult result, Action<string> log, Action<PhotoBlobCopyResult> done)
    {
        if (index >= ids.Count) { done(result); return; }
        string roomId = ids[index];
        dbRef.Child("Rooms").Child(roomId).Child("SharedPhotos").GetOnceAsync().ContinueWith(t =>
        {
            var blobs = new List<(string id, string b64)>();
            int skipped = 0;
            bool ok = t.IsCompleted && !t.IsFaulted && !t.IsCanceled && t.Result != null;
            if (ok)
                foreach (var c in t.Result.Children)
                {
                    var img = c.Child("imageBase64Jpg");
                    string b64 = img.Exists ? img.Value?.ToString() : null;
                    if (string.IsNullOrEmpty(b64)) skipped++;
                    else blobs.Add((c.Key, b64));
                }
            OnMain(() =>
            {
                result.rooms++;
                if (!ok)
                {
                    log?.Invoke($"營地 {roomId}：讀 SharedPhotos 失敗 {t.Exception?.GetBaseException().Message}");
                    CopyRoomBlobs(ids, index + 1, result, log, done);
                    return;
                }
                result.skipped += skipped;
                if (blobs.Count == 0)
                {
                    log?.Invoke($"營地 {roomId}：沒有要複製的（新格式 {skipped} 筆）");
                    CopyRoomBlobs(ids, index + 1, result, log, done);
                    return;
                }
                int remaining = blobs.Count, copied = 0, failed = 0;
                foreach (var (id, b64) in blobs)
                {
                    PhotoBlobRef(roomId, id).SetValueAsync(b64).ContinueWith(w =>
                    {
                        bool wok = w.IsCompleted && !w.IsFaulted && !w.IsCanceled;
                        OnMain(() =>
                        {
                            if (wok) copied++; else failed++;
                            if (--remaining > 0) return;
                            result.copied += copied;
                            result.failed += failed;
                            log?.Invoke($"營地 {roomId}：複製 {copied} 張、失敗 {failed} 張、新格式 {skipped} 筆");
                            CopyRoomBlobs(ids, index + 1, result, log, done);
                        });
                    });
                }
            });
        });
    }
}
