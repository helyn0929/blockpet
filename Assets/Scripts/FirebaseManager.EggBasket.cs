using System;
using System.Collections.Generic;
using BlockPet.Feed;
using Firebase.Database;
using UnityEngine;

/// <summary>
/// 營地蛋籃與寵物狀態的補充欄位（2026-12-07 從 FirebaseManager.Departure 搬過來；送寵物出發取消，設計 5.18 ②）。
/// - Rooms/{room}/eggBasket/{id}：蛋籃（egg、by、byName、at）；以前買的蛋（Rooms/{room}/shop 的數量）也算在蛋籃裡，顯示「之前買的」。
/// - 舊的 Rooms/{room}/departure、departures 資料留著，不再讀寫。
/// </summary>
public partial class FirebaseManager
{
    /// <summary>
    /// petState.eggFrom 的值：這顆蛋任何成員都能餵、孵出固定品種（eggBreed）。
    /// 名字沿用送寵物出發時的 "departure"，舊資料才認得。
    /// </summary>
    public const string EggFromDeparture = "departure";

    /// <summary>
    /// 追查編輯器 Play 當掉用（2026-12-05）：每個開查詢／監聽的地方記一行（只在編輯器）。
    /// 當掉時 Editor.log 最後一行「[FBListen]」就是最後開的查詢。找到原因後拿掉。
    /// </summary>
    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    static void TraceListen(string what) =>
        Debug.Log($"[FBListen] {what}（執行緒 {System.Threading.Thread.CurrentThread.ManagedThreadId}）");

    // ─── 寵物狀態上的欄位 ──────────────────────────────────────────

    /// <summary>目前的蛋任何成員都能餵、孵出固定品種（以前送寵物出發留下的蛋）。</summary>
    public bool IsDepartureEgg => IsEgg && _petState != null && _petState.eggFrom == EggFromDeparture;

    /// <summary>目前的蛋固定孵出的品種；不是就 -1。</summary>
    public int EggFixedBreed => IsDepartureEgg ? _petState.eggBreed : -1;

    /// <summary>第幾代（第一代 0）；幼年的家具愛好用它當隨機種子的一部分。</summary>
    public int PetGeneration => _petState != null ? _petState.generation : 0;

    /// <summary>這一代從什麼時候開始（伺服器毫秒）；0＝第一代，進化條從營地第一張照片算。</summary>
    public long GenerationStartAt => _petState != null ? _petState.genStartAt : 0;

    /// <summary>寵物出生（孵化）時間（伺服器毫秒）；舊寵物沒有就用營地建立時間；都不知道是 0。</summary>
    public long PetBornAt
    {
        get
        {
            if (_petState != null && _petState.bornAt > 0) return _petState.bornAt;
            var m = _roomMeta;
            if (m != null && DateTime.TryParse(m.createdAt, null, System.Globalization.DateTimeStyles.RoundtripKind, out var dt))
                return new DateTimeOffset(dt.ToUniversalTime()).ToUnixTimeMilliseconds();
            return 0;
        }
    }

    // ─── 蛋籃 ────────────────────────────────────────────────

    /// <summary>蛋籃裡的一顆蛋；legacy＝以前在商店買的（只有數量，沒有誰買的）。</summary>
    public class BasketEgg
    {
        public string key;
        public string egg;
        public string by, byName;
        public long at;
        public bool legacy;
    }

    DatabaseReference _basketRef;
    string _basketRoom;
    readonly List<BasketEgg> _basket = new List<BasketEgg>();
    readonly Dictionary<string, int> _legacyEggs = new Dictionary<string, int>();
    public IReadOnlyList<BasketEgg> Basket => _basket;
    public int BasketCount => _basket.Count;
    public static event Action OnBasketChanged;

    void StartEggBasketListening()
    {
        if (dbRef == null || string.IsNullOrEmpty(_roomId)) return;
        if (_basketRef != null && _basketRoom == _roomId) return;
        StopEggBasketListening();
        _basketRoom = _roomId;
        TraceListen("蛋籃：eggBasket");
        _basketRef = RoomRoot().Child("eggBasket");
        _basketRef.ValueChanged += HandleBasketChanged;
        RefreshLegacyEggs();
    }

    void StopEggBasketListening()
    {
        TraceListen("StopEggBasketListening");
        if (_basketRef != null) _basketRef.ValueChanged -= HandleBasketChanged;
        _basketRef = null;
        _basketRoom = null;
        _basket.Clear();
        _legacyEggs.Clear();
    }

    void HandleBasketChanged(object s, ValueChangedEventArgs e)
    {
        if (e.DatabaseError != null) return;
        var list = new List<BasketEgg>();
        if (e.Snapshot != null && e.Snapshot.Exists)
            foreach (var c in e.Snapshot.Children)
            {
                string egg = c.Child("egg").Value?.ToString();
                if (!EggRules.IsBasketEgg(egg)) continue;
                list.Add(new BasketEgg
                {
                    key = c.Key, egg = egg,
                    by = c.Child("by").Value?.ToString(), byName = c.Child("byName").Value?.ToString(),
                    at = ToLong(c.Child("at").Value),
                });
            }
        string room = _basketRoom;
        OnMain(() =>
        {
            if (room != _roomId) return;
            _basket.Clear();
            _basket.AddRange(list);
            AppendLegacyEggs();
            OnBasketChanged?.Invoke();
        });
    }

    /// <summary>以前在商店買的蛋（Rooms/{room}/shop 的數量）也放進蛋籃顯示。</summary>
    void RefreshLegacyEggs()
    {
        string room = _roomId;
        TraceListen("蛋籃：讀 shop");
        GetRoomShop(shop =>
        {
            if (room != _roomId || shop == null) return;
            _legacyEggs.Clear();
            foreach (var kv in shop) if (EggRules.IsBasketEgg(kv.Key) && kv.Value > 0) _legacyEggs[kv.Key] = kv.Value;
            _basket.RemoveAll(b => b.legacy);
            AppendLegacyEggs();
            OnBasketChanged?.Invoke();
        });
    }

    void AppendLegacyEggs()
    {
        foreach (var kv in _legacyEggs)
            for (int i = 0; i < kv.Value; i++)
                _basket.Add(new BasketEgg { key = "legacy:" + kv.Key + ":" + i, egg = kv.Key, legacy = true });
    }

    /// <summary>商店買了 count 顆蛋：放進蛋籃（誰買的、伺服器時間）。</summary>
    public void AddEggsToBasket(string eggType, int count)
    {
        TraceListen("AddEggsToBasket");
        if (dbRef == null || string.IsNullOrEmpty(_roomId) || !EggRules.IsBasketEgg(eggType)) return;
        var updates = new Dictionary<string, object>();
        for (int i = 0; i < Math.Max(1, count); i++)
        {
            string id = RoomRoot().Child("eggBasket").Push().Key;
            updates[id] = new Dictionary<string, object>
            {
                ["egg"] = eggType, ["by"] = GetUserId(), ["byName"] = GetDisplayName(), ["at"] = ServerValue.Timestamp,
            };
        }
        RoomRoot().Child("eggBasket").UpdateChildrenAsync(updates).ContinueWith(t =>
        {
            if (t.IsFaulted) Debug.LogWarning("[FirebaseManager] 放進蛋籃失敗：" + t.Exception?.GetBaseException().Message);
        });
    }

    /// <summary>蛋的名字（只說蛋，不說品種）。城市蛋商店不賣了（2026-12-06 狗的蛋都叫小狗蛋），已經放在蛋籃裡的用小狗蛋的名字。</summary>
    public static string EggName(string eggType) => BlockPet.UI.Market.MarketCatalog.Get(eggType == "egg_city" ? "egg_forest" : eggType)?.name ?? "蛋";

    // ─── 聊天室系統訊息 ──────────────────────────────────────────

    /// <summary>聊天室的系統訊息（置中灰色泡泡）。</summary>
    public void SendSystemMessage(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        SendChatMessage(new ChatMessage("", text) { kind = ChatMessage.KindSystem, senderId = "" });
    }
}
