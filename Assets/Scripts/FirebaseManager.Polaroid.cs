using System;
using System.Collections.Generic;
using BlockPet.Polaroid;
using Firebase.Database;
using UnityEngine;

/// <summary>
/// 拍立得分割畫面的資料（設計文件 5.26）：照片上的貼紙、拍照的人設定的畫框／濾鏡／標題，營地成員都看得到。
/// Rooms/{room}/polaroid/{照片鍵}/style＝{frame, filter, caption, by, at}；/stickers/{id}＝PolaroidSticker。
/// 照片鍵＝PolaroidRules.PhotoKey(檔名)。誰能改的規則在 PolaroidRules（畫面上先擋），這裡只負責讀寫。
/// </summary>
public partial class FirebaseManager
{
    /// <summary>正在看的那張照片的拍立得資料變了（參數＝照片檔名）。主執行緒。</summary>
    public static event Action<string> OnPolaroidChanged;

    DatabaseReference _polaroidRef;
    string _polaroidFile, _polaroidRoom;
    readonly List<PolaroidSticker> _polaroidStickers = new List<PolaroidSticker>();

    public PolaroidStyle PolaroidStyleNow { get; private set; } = new PolaroidStyle();
    public IReadOnlyList<PolaroidSticker> PolaroidStickersNow => _polaroidStickers;
    public string PolaroidFileNow => _polaroidFile;

    DatabaseReference PolaroidNode(string fileName) =>
        dbRef == null || string.IsNullOrEmpty(_roomId) || string.IsNullOrEmpty(fileName)
            ? null : RoomRoot().Child("polaroid").Child(PolaroidRules.PhotoKey(fileName));

    /// <summary>開始看某張照片的拍立得資料（換張就換監聽；同一張不重複）。</summary>
    public void WatchPolaroid(string fileName)
    {
        TraceListen("WatchPolaroid");
        if (fileName == _polaroidFile && _polaroidRoom == _roomId && _polaroidRef != null) return;
        StopPolaroid();
        var node = PolaroidNode(fileName);
        if (node == null || auth?.CurrentUser == null) return;
        _polaroidFile = fileName;
        _polaroidRoom = _roomId;
        _polaroidRef = node;
        _polaroidRef.ValueChanged += HandlePolaroidChanged;
    }

    public void StopPolaroid()
    {
        TraceListen("StopPolaroid");
        if (_polaroidRef != null) _polaroidRef.ValueChanged -= HandlePolaroidChanged;
        _polaroidRef = null;
        _polaroidFile = null;
        _polaroidRoom = null;
        _polaroidStickers.Clear();
        PolaroidStyleNow = new PolaroidStyle();
    }

    void HandlePolaroidChanged(object sender, ValueChangedEventArgs e)
    {
        if (e.DatabaseError != null) { Debug.LogWarning("[FirebaseManager] 讀拍立得失敗：" + e.DatabaseError.Message); return; }
        var style = new PolaroidStyle();
        var stickers = new List<PolaroidSticker>();
        var snap = e.Snapshot;
        if (snap != null && snap.Exists)
        {
            var st = snap.Child("style");
            if (st.Exists) try { style = JsonUtility.FromJson<PolaroidStyle>(st.GetRawJsonValue()) ?? style; } catch { }
            foreach (var c in snap.Child("stickers").Children)
            {
                try
                {
                    var s = JsonUtility.FromJson<PolaroidSticker>(c.GetRawJsonValue());
                    if (s == null || string.IsNullOrEmpty(s.kind)) continue;
                    s.id = c.Key;
                    stickers.Add(s);
                }
                catch { }
            }
            stickers.Sort((a, b) => a.at != b.at ? a.at.CompareTo(b.at) : string.CompareOrdinal(a.id, b.id));
        }
        var file = _polaroidFile;
        var room = _polaroidRoom;
        lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() =>
        {
            if (file != _polaroidFile || room != _polaroidRoom) return; // 已經換張
            PolaroidStyleNow = style;
            _polaroidStickers.Clear();
            _polaroidStickers.AddRange(stickers);
            OnPolaroidChanged?.Invoke(file);
        });
    }

    /// <summary>拍照的人換畫框／濾鏡／標題（整份 style 一起寫）。</summary>
    public void SetPolaroidStyle(string fileName, PolaroidStyle style, Action<bool> done = null)
    {
        var node = PolaroidNode(fileName);
        if (node == null || style == null) { done?.Invoke(false); return; }
        style.by = GetUserId();
        style.at = ServerNowMs;
        node.Child("style").SetRawJsonValueAsync(JsonUtility.ToJson(style)).ContinueWith(t =>
        {
            bool ok = !t.IsFaulted && !t.IsCanceled;
            if (!ok) Debug.LogWarning("[FirebaseManager] 存拍立得樣式失敗：" + t.Exception?.GetBaseException().Message);
            lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() => { if (ok) NoteCampPostcardEdited(fileName); done?.Invoke(ok); });
        });
    }

    /// <summary>貼一張貼紙；回傳新的 id（失敗是 null）。</summary>
    public string AddPolaroidSticker(string fileName, PolaroidSticker s)
    {
        var node = PolaroidNode(fileName);
        if (node == null || s == null) return null;
        var r = node.Child("stickers").Push();
        s.id = r.Key;
        s.by = GetUserId();
        s.byName = GetDisplayName();
        s.at = ServerNowMs;
        r.SetRawJsonValueAsync(JsonUtility.ToJson(s)).ContinueWith(t =>
        {
            if (t.IsFaulted) Debug.LogWarning("[FirebaseManager] 貼貼紙失敗：" + t.Exception?.GetBaseException().Message);
        });
        NoteCampPostcardEdited(fileName);
        return s.id;
    }

    /// <summary>拖完自己的貼紙：寫回新位置。</summary>
    public void MovePolaroidSticker(string fileName, string id, float x, float y)
    {
        var node = PolaroidNode(fileName);
        if (node == null || string.IsNullOrEmpty(id)) return;
        node.Child("stickers").Child(id).UpdateChildrenAsync(new Dictionary<string, object> { { "x", (double)x }, { "y", (double)y } });
        NoteCampPostcardEdited(fileName);
    }

    /// <summary>兩指縮放完自己的貼紙：寫回倍率和新的左上位置（縮放時中心不動，2026-12-07）。</summary>
    public void ResizePolaroidSticker(string fileName, string id, float x, float y, float scale)
    {
        var node = PolaroidNode(fileName);
        if (node == null || string.IsNullOrEmpty(id)) return;
        node.Child("stickers").Child(id).UpdateChildrenAsync(new Dictionary<string, object> { { "x", (double)x }, { "y", (double)y }, { "scale", (double)scale } });
        NoteCampPostcardEdited(fileName);
    }

    /// <summary>撕掉貼紙。</summary>
    public void RemovePolaroidSticker(string fileName, string id)
    {
        var node = PolaroidNode(fileName);
        if (node == null || string.IsNullOrEmpty(id)) return;
        node.Child("stickers").Child(id).RemoveValueAsync();
        NoteCampPostcardEdited(fileName);
    }

    // ─── 首頁最新照片貼紙的畫框（2026-11-26）：和上面看拍立得畫面的監聽分開，兩邊不互相換掉 ───

    DatabaseReference _latestStyleRef;
    string _latestStyleFile, _latestStyleRoom;

    /// <summary>首頁最新照片的拍立得樣式（還沒讀到是 null）；LatestPolaroidStyleFile＝是哪張的。主執行緒。</summary>
    public PolaroidStyle LatestPolaroidStyle { get; private set; }
    public string LatestPolaroidStyleFile => _latestStyleFile;

    /// <summary>開始聽首頁最新照片的拍立得樣式（同一張、同一個空間不重複；null＝停止）。</summary>
    public void WatchLatestPolaroidStyle(string fileName)
    {
        if (fileName == _latestStyleFile && _latestStyleRoom == _roomId && (_latestStyleRef != null || fileName == null)) return;
        if (_latestStyleRef != null) _latestStyleRef.ValueChanged -= HandleLatestStyleChanged;
        _latestStyleRef = null;
        _latestStyleFile = null;
        _latestStyleRoom = null;
        LatestPolaroidStyle = null;
        var node = PolaroidNode(fileName);
        if (node == null || auth?.CurrentUser == null) return;
        _latestStyleFile = fileName;
        _latestStyleRoom = _roomId;
        _latestStyleRef = node.Child("style");
        TraceListen("最新貼紙畫框：polaroid style");
        _latestStyleRef.ValueChanged += HandleLatestStyleChanged;
    }

    void HandleLatestStyleChanged(object sender, ValueChangedEventArgs e)
    {
        if (e.DatabaseError != null) { Debug.LogWarning("[FirebaseManager] 讀最新照片的拍立得樣式失敗：" + e.DatabaseError.Message); return; }
        var style = new PolaroidStyle();
        var snap = e.Snapshot;
        if (snap != null && snap.Exists) try { style = JsonUtility.FromJson<PolaroidStyle>(snap.GetRawJsonValue()) ?? style; } catch { }
        var file = _latestStyleFile;
        var room = _latestStyleRoom;
        lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() =>
        {
            if (file != _latestStyleFile || room != _latestStyleRoom) return; // 已經換張
            LatestPolaroidStyle = style;
        });
    }

    /// <summary>
    /// 讀營地全部照片的拍立得資料（寄明信片選照片時看哪些裝飾過，5.21）：照片鍵（PolaroidRules.PhotoKey）→ (樣式, 貼紙)。主執行緒。
    /// </summary>
    public void GetAllPolaroids(Action<Dictionary<string, (PolaroidStyle style, List<PolaroidSticker> stickers)>> done)
    {
        TraceListen("GetAllPolaroids");
        var result = new Dictionary<string, (PolaroidStyle, List<PolaroidSticker>)>();
        if (dbRef == null || string.IsNullOrEmpty(_roomId)) { done?.Invoke(result); return; }
        RoomRoot().Child("polaroid").GetOnceAsync().ContinueWith(t =>
        {
            if (t.IsCompleted && !t.IsFaulted && t.Result != null && t.Result.Exists)
                foreach (var photo in t.Result.Children)
                {
                    ReadPolaroidSnap(photo, out var style, out var stickers);
                    result[photo.Key] = (style, stickers);
                }
            lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() => done?.Invoke(result));
        });
    }

    /// <summary>讀一張照片的拍立得資料（營地明信片自動換新版用）。done 主執行緒；沒資料是預設樣式、沒有貼紙。</summary>
    public void GetPolaroid(string fileName, Action<PolaroidStyle, List<PolaroidSticker>> done)
    {
        var node = PolaroidNode(fileName);
        if (node == null) { done?.Invoke(new PolaroidStyle(), new List<PolaroidSticker>()); return; }
        node.GetOnceAsync().ContinueWith(t =>
        {
            PolaroidStyle style = new PolaroidStyle();
            List<PolaroidSticker> stickers = new List<PolaroidSticker>();
            if (t.IsCompleted && !t.IsFaulted && t.Result != null && t.Result.Exists) ReadPolaroidSnap(t.Result, out style, out stickers);
            lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() => done?.Invoke(style, stickers));
        });
    }

    /// <summary>
    /// 讀某個營地某張照片的拍立得樣式（畫框、濾鏡）：選擇寵物空間的投影用（5.8，2026-12-08）。
    /// 只讀 style、一次性；成員本來就能讀。done 主執行緒；沒資料是預設樣式（白框、沒濾鏡）。
    /// </summary>
    public void GetPolaroidStyleIn(string roomId, string fileName, Action<PolaroidStyle> done)
    {
        if (dbRef == null || auth?.CurrentUser == null || string.IsNullOrEmpty(roomId) || string.IsNullOrEmpty(fileName))
        { done?.Invoke(new PolaroidStyle()); return; }
        // 目前營地首頁最新那張已經在監聽：直接用（桌面版 SDK 對監聽中的路徑再讀會出錯）
        if (roomId == _roomId && fileName == _latestStyleFile && (_latestStyleRef != null || LatestPolaroidStyle != null))
        { done?.Invoke(LatestPolaroidStyle ?? new PolaroidStyle()); return; }
        if (roomId == _roomId && fileName == _polaroidFile && _polaroidRef != null)
        { done?.Invoke(PolaroidStyleNow ?? new PolaroidStyle()); return; }
        dbRef.Child("Rooms").Child(roomId).Child("polaroid").Child(PolaroidRules.PhotoKey(fileName)).Child("style")
            .GetOnceAsync().ContinueWith(t =>
            {
                var style = new PolaroidStyle();
                if (t.IsCompleted && !t.IsFaulted && t.Result != null && t.Result.Exists)
                    try { style = JsonUtility.FromJson<PolaroidStyle>(t.Result.GetRawJsonValue()) ?? style; } catch { }
                lock (_mainThreadQueue) _mainThreadQueue.Enqueue(() => done?.Invoke(style));
            });
    }

    static void ReadPolaroidSnap(DataSnapshot photo, out PolaroidStyle style, out List<PolaroidSticker> stickers)
    {
        style = new PolaroidStyle();
        var st = photo.Child("style");
        if (st.Exists) try { style = JsonUtility.FromJson<PolaroidStyle>(st.GetRawJsonValue()) ?? style; } catch { }
        stickers = new List<PolaroidSticker>();
        foreach (var c in photo.Child("stickers").Children)
            try
            {
                var sk = JsonUtility.FromJson<PolaroidSticker>(c.GetRawJsonValue());
                if (sk == null || string.IsNullOrEmpty(sk.kind)) continue;
                sk.id = c.Key;
                stickers.Add(sk);
            }
            catch { }
        stickers.Sort((a, b) => a.at != b.at ? a.at.CompareTo(b.at) : string.CompareOrdinal(a.id, b.id));
    }
}
