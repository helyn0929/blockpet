using System;
using System.Collections.Generic;

namespace BlockPet.Data
{
    /// <summary>照片圖片從哪裡拿（現在是 Realtime Database 的 PhotoBlobs，之後換成 Cloud Storage 只改實作）。</summary>
    public interface IPhotoBlobSource
    {
        /// <summary>讀一張照片的圖片（JPEG）；失敗回 null。done 要在主執行緒呼叫。</summary>
        void Fetch(string roomId, string photoId, Action<byte[]> done);
    }

    /// <summary>手機存檔裡的一張照片（找跑錯營地的照片用）：time＝拍照時間（可比大小的數字）。</summary>
    public readonly struct LocalPhoto
    {
        public readonly string fileName;
        public readonly long time;
        public readonly string takerUserId;
        public LocalPhoto(string fileName, long time, string takerUserId) { this.fileName = fileName; this.time = time; this.takerUserId = takerUserId; }
    }

    /// <summary>找跑錯營地照片的結果。</summary>
    public sealed class WrongRoomReport
    {
        /// <summary>別人拍的、不屬於這個營地：可以清。</summary>
        public readonly List<string> wrongRoom = new List<string>();
        /// <summary>自己拍的、營地紀錄裡沒有：可能跑錯，也可能是上傳失敗，讓使用者決定。</summary>
        public readonly List<string> wrongRoomMine = new List<string>();
        /// <summary>比收到的最舊紀錄還舊：無法確認，不清。</summary>
        public readonly List<string> unknown = new List<string>();
    }

    /// <summary>照片紀錄收到後要做什麼。</summary>
    public enum PhotoSyncAction
    {
        /// <summary>手機上已經有，或這張已經在下載：不用做事。</summary>
        Skip,
        /// <summary>舊紀錄裡還帶著圖片（imageBase64Jpg）：直接用，不另外下載。</summary>
        UseInline,
        /// <summary>新紀錄只有文字：去 PhotoBlobs 讀一次圖片。</summary>
        FetchBlob,
    }

    /// <summary>
    /// 照片同步的規則（docs/design/blockpet-data-split-spec.md 2.2 A、B，2026-11-28）：
    /// - 照片紀錄（SharedPhotos）只有文字；手機上沒有這張照片時，才去 PhotoBlobs 讀一次圖片。
    /// - 同一張照片同時收到兩次（例如監聽重開）只下載一次；下載失敗下次收到再試。
    /// - 照片監聽同一個營地只啟動一次，換營地才重開。
    /// 不碰 Firebase，測試用假的 <see cref="IPhotoBlobSource"/>。只在主執行緒用。
    /// </summary>
    public sealed class PhotoSync
    {
        /// <summary>照片監聽一次收最新幾筆紀錄（只有文字，很小）。</summary>
        public const int ListenLimit = 200;

        readonly IPhotoBlobSource _blobs;
        readonly HashSet<string> _requested = new HashSet<string>();
        string _listeningRoom;

        public PhotoSync(IPhotoBlobSource blobs) => _blobs = blobs;

        /// <summary>現在在聽哪個營地的照片（沒在聽是 null）。</summary>
        public string ListeningRoom => _listeningRoom;

        /// <summary>要不要啟動照片監聽：同一個營地已經在聽就不要（2.2 B）。</summary>
        public bool ShouldStartListening(string roomId) =>
            !string.IsNullOrEmpty(roomId) && roomId != _listeningRoom;

        public void MarkListening(string roomId) => _listeningRoom = roomId;

        public void MarkStopped() => _listeningRoom = null;

        /// <summary>
        /// 這筆照片紀錄可以放進現在的相簿嗎（2026-11-30 修：換營地時舊營地的事件晚到，照片跑進新營地）：
        /// 紀錄所在的營地（看紀錄路徑 Rooms/{roomId}/SharedPhotos）要等於目前營地，存檔也要已經切到這個營地。
        /// </summary>
        public static bool BelongsToCurrentRoom(string recordRoom, string currentRoom, string saveRoom) =>
            !string.IsNullOrEmpty(recordRoom) && recordRoom == currentRoom && recordRoom == saveRoom;

        /// <summary>
        /// 找出這個營地手機存檔裡跑錯營地的照片（2026-11-30，換營地時舊營地晚到的照片被放進新營地）：
        /// records＝這次監聽收到的營地照片紀錄（fileName）；oldestRecordTime＝收到的紀錄裡最舊的時間（0＝還沒收到）。
        /// 在紀錄裡＝屬於這裡；不在、而且比最舊紀錄新＝跑錯（自己拍的另外列）；比最舊紀錄舊＝不知道。
        /// </summary>
        public static WrongRoomReport FindWrongRoomPhotos(IEnumerable<LocalPhoto> local, ICollection<string> records, long oldestRecordTime, string me)
        {
            var r = new WrongRoomReport();
            if (local == null) return r;
            bool haveRecords = records != null && records.Count > 0 && oldestRecordTime > 0;
            foreach (var p in local)
            {
                if (string.IsNullOrEmpty(p.fileName)) continue;
                if (haveRecords && records.Contains(p.fileName)) continue;
                if (!haveRecords || p.time < oldestRecordTime) { r.unknown.Add(p.fileName); continue; }
                if (!string.IsNullOrEmpty(me) && p.takerUserId == me) r.wrongRoomMine.Add(p.fileName);
                else r.wrongRoom.Add(p.fileName);
            }
            return r;
        }

        public static PhotoSyncAction Decide(bool hasLocal, bool hasInlineImage) =>
            hasLocal ? PhotoSyncAction.Skip : hasInlineImage ? PhotoSyncAction.UseInline : PhotoSyncAction.FetchBlob;

        /// <summary>
        /// 收到一筆照片紀錄。要下載時呼叫 <see cref="IPhotoBlobSource.Fetch"/>，拿到圖片後交給 onImage（失敗是 null）。
        /// 回傳這次做了什麼（同一張已經在下載回 Skip）。
        /// </summary>
        public PhotoSyncAction Handle(string roomId, string photoId, bool hasLocal, bool hasInlineImage, Action<byte[]> onImage)
        {
            var action = Decide(hasLocal, hasInlineImage);
            if (action != PhotoSyncAction.FetchBlob) return action;
            if (string.IsNullOrEmpty(roomId) || string.IsNullOrEmpty(photoId)) return PhotoSyncAction.Skip;

            string id = roomId + "/" + photoId;
            if (!_requested.Add(id)) return PhotoSyncAction.Skip; // 已經在下載或下載過
            _blobs.Fetch(roomId, photoId, bytes =>
            {
                if (bytes == null || bytes.Length == 0)
                    _requested.Remove(id); // 失敗：下次收到再試
                onImage?.Invoke(bytes);
            });
            return action;
        }
    }
}
