using BlockPet.Home;
using UnityEngine;

/// <summary>
/// 每個空間上次在營地顯示的樣子，記在手機上（2026-12-10 使用者決定，規則在 <see cref="RoomLookRules"/>）。
/// 進空間、Firebase 資料還沒回來時，營地寵物（CampEggView）和背景（DecorationManager）先照這個畫，不先閃預設的黑白牧羊犬和森林。
/// 只在主執行緒用（PlayerPrefs）。
/// </summary>
public partial class FirebaseManager
{
    string _lookRoom;
    RoomLook? _roomLook;

    /// <summary>目前空間手機記住的樣子；第一次進這個空間是 null。</summary>
    public RoomLook? CachedRoomLook
    {
        get
        {
            if (_lookRoom != _roomId)
            {
                _lookRoom = _roomId;
                _roomLook = !string.IsNullOrEmpty(_roomId)
                    && RoomLookRules.TryDecode(PlayerPrefs.GetString(RoomLookRules.PrefsPrefix + _roomId, ""), out var l)
                    ? l : (RoomLook?)null;
            }
            return _roomLook;
        }
    }

    /// <summary>畫營地用的品種：寵物資料讀到了照正式的，還沒讀到照手機記住的（都沒有＝0）。</summary>
    public int LookBreed
    {
        get
        {
            if (_petState != null) return CurrentBreed;
            var c = CachedRoomLook;
            return c.HasValue && c.Value.HasPet ? c.Value.breed : 0;
        }
    }

    /// <summary>營地寵物真的照正式資料顯示了：記下品種和進化型（蛋不記）。</summary>
    public void RememberRoomPet(int breed, string look)
    {
        var cur = CachedRoomLook;
        if (string.IsNullOrEmpty(_roomId) || (cur.HasValue && cur.Value.breed == breed && cur.Value.look == look)) return;
        SaveRoomLook(new RoomLook { breed = breed, look = look, scene = cur?.scene });
    }

    /// <summary>第 1 塊地的背景照正式資料換好了：記下來。</summary>
    public void RememberRoomScene(string scene)
    {
        var cur = CachedRoomLook;
        if (string.IsNullOrEmpty(_roomId) || string.IsNullOrEmpty(scene) || (cur.HasValue && cur.Value.scene == scene)) return;
        // 寵物還沒記到就先標「沒有寵物」：不能拿目前的品種代替，進化型還不知道
        SaveRoomLook(new RoomLook { breed = cur?.breed ?? RoomLook.NoPet, look = cur?.look, scene = scene });
    }

    void SaveRoomLook(RoomLook l)
    {
        _lookRoom = _roomId;
        _roomLook = l;
        PlayerPrefs.SetString(RoomLookRules.PrefsPrefix + _roomId, RoomLookRules.Encode(l));
        PlayerPrefs.Save();
    }
}
